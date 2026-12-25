// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EricksonLopez.Events.Bus.Execution;

/// <summary>
/// Executes all registered handlers for an event concurrently, collecting and aggregating any handler exceptions
/// into a single <see cref="EventDispatchException"/>, or failing fast if configured.
/// </summary>
public sealed class ParallelExecutionStrategy : IExecutionStrategy
{
    internal static readonly ParallelExecutionStrategy Instance = new();
    private static readonly Action<ILogger, string?, string?, Exception?> s_logUnresolvedHandler =
        LoggerMessage.Define<string?, string?>(
            LogLevel.Warning,
            new Microsoft.Extensions.Logging.EventId(2, "UnresolvedEventHandler"),
            "Handler '{HandlerType}' registered for event '{EventType}' could not be resolved from service provider (GetService returned null). Skipping handler.");

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    /// <paramref name="handlers"/>, <paramref name="eventInstance"/>, <paramref name="serviceProvider"/>, or <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="EventBusOptions.ScopePolicy"/> is set to <see cref="HandlerScopePolicy.ReuseAmbientScope"/>.
    /// </exception>
    /// <exception cref="EventDispatchException">
    /// One or more handlers failed and <see cref="EventBusOptions.ErrorPolicy"/> is <see cref="ErrorHandlingPolicy.AggregateAndContinue"/>.
    /// </exception>
    public async ValueTask ExecuteAsync<TEvent>(
        IReadOnlyList<HandlerDescriptor> handlers,
        TEvent eventInstance,
        IServiceProvider serviceProvider,
        EventBusOptions options,
        CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(eventInstance);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(options);

        if (options.ScopePolicy == HandlerScopePolicy.ReuseAmbientScope)
        {
            throw new InvalidOperationException(
                $"Configuring {nameof(EventExecutionMode.Parallel)} execution with {nameof(HandlerScopePolicy.ReuseAmbientScope)} is forbidden. " +
                $"Use '{nameof(HandlerScopePolicy.CreatePerHandler)}' or '{nameof(HandlerScopePolicy.Auto)}' instead.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var scopeFactory = serviceProvider.GetService(typeof(IServiceScopeFactory)) as IServiceScopeFactory;

        switch (handlers.Count)
        {
            case 0:
                return;

            case 1:
                {
                    var descriptor = handlers[0];
                    if (Context.EventContext.IsHandlerCompleted(eventInstance.Id, descriptor.HandlerType))
                    {
                        return;
                    }

                    IServiceScope? singleScope = scopeFactory?.CreateScope();
                    object? instance = null;
                    bool ownsCreatedInstance = false;

                    try
                    {
                        var provider = singleScope?.ServiceProvider ?? serviceProvider;
                        instance = HandlerResolutionHelper.ResolveHandler<TEvent>(
                            provider,
                            descriptor,
                            out ownsCreatedInstance,
                            isIsolatedScope: singleScope is not null);

                        if (instance is not null)
                        {
                            try
                            {
                                var vt = descriptor.TypedInvoker is HandlerInvoker<TEvent> typedInvoker
                                    ? typedInvoker(instance, eventInstance, cancellationToken)
                                    : descriptor.Invoker(instance, eventInstance, cancellationToken);
                                if (!vt.IsCompletedSuccessfully)
                                {
                                    await vt.ConfigureAwait(false);
                                }

                                Context.EventContext.MarkHandlerCompleted(eventInstance.Id, descriptor.HandlerType);
                            }
                            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                            {
                                throw;
                            }
                            catch (Exception ex) when (options.ErrorPolicy == ErrorHandlingPolicy.AggregateAndContinue)
                            {
                                throw new EventDispatchException(typeof(TEvent), new[] { ex });
                            }
                        }
                        else
                        {
                            var logger = serviceProvider.GetService(typeof(ILogger<ParallelExecutionStrategy>)) as ILogger;
                            if (logger is not null)
                            {
                                s_logUnresolvedHandler(logger, descriptor.HandlerType.FullName, typeof(TEvent).FullName, null);
                            }
                        }
                    }
                    finally
                    {
                        if (ownsCreatedInstance)
                        {
                            if (instance is IAsyncDisposable asyncHandler)
                            {
                                await asyncHandler.DisposeAsync().ConfigureAwait(false);
                            }
                            else if (instance is IDisposable syncHandler)
                            {
                                syncHandler.Dispose();
                            }
                        }

                        if (singleScope is IAsyncDisposable asyncSingle)
                        {
                            await asyncSingle.DisposeAsync().ConfigureAwait(false);
                        }
                        else
                        {
                            singleScope?.Dispose();
                        }
                    }

                    return;
                }

            default:
                {
                    var tasks = new Task[handlers.Count];
                    ILogger? multiLogger = null;
                    bool loggerResolved = false;
                    Lock loggerSync = new();
                    var failureTracker = options.ErrorPolicy == ErrorHandlingPolicy.FailFast
                        ? new FailFastState()
                        : null;

                    using var linkedCts = options.ErrorPolicy == ErrorHandlingPolicy.FailFast
                        ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
                        : null;

                    var effectiveToken = linkedCts?.Token ?? cancellationToken;

                    using var throttler = options.MaxDegreeOfParallelism > 0
                        ? new SemaphoreSlim(options.MaxDegreeOfParallelism, options.MaxDegreeOfParallelism)
                        : null;

                    object?[]? preResolvedInstances = null;
                    if (scopeFactory is null)
                    {
                        preResolvedInstances = new object?[handlers.Count];
                        var fallbackCache = new Dictionary<Type, object?>(handlers.Count);
                        for (int i = 0; i < handlers.Count; i++)
                        {
                            preResolvedInstances[i] = HandlerResolutionHelper.ResolveHandler<TEvent>(
                                serviceProvider,
                                handlers[i],
                                fallbackCache,
                                isIsolatedScope: false);
                        }
                    }

                    for (int i = 0; i < handlers.Count; i++)
                    {
                        var desc = handlers[i];
                        object? preResolvedInstance = preResolvedInstances is not null ? preResolvedInstances[i] : null;

                        tasks[i] = ExecuteSingleHandlerAsync(
                            desc,
                            eventInstance,
                            scopeFactory,
                            preResolvedInstance,
                            linkedCts,
                            failureTracker,
                            () =>
                            {
                                ILogger? loggerToUse;
                                lock (loggerSync)
                                {
                                    if (!loggerResolved)
                                    {
                                        multiLogger = serviceProvider.GetService(typeof(ILogger<ParallelExecutionStrategy>)) as ILogger;
                                        loggerResolved = true;
                                    }

                                    loggerToUse = multiLogger;
                                }

                                if (loggerToUse is not null)
                                {
                                    s_logUnresolvedHandler(loggerToUse, desc.HandlerType.FullName, typeof(TEvent).FullName, null);
                                }
                            },
                            effectiveToken,
                            throttler);
                    }

                    try
                    {
                        await Task.WhenAll(tasks).ConfigureAwait(false);
                    }
                    catch
                    {
                        var exceptions = new List<Exception>();
                        for (int i = 0; i < tasks.Length; i++)
                        {
                            if (tasks[i].Exception is { } ex)
                            {
                                exceptions.AddRange(ex.Flatten().InnerExceptions);
                            }
                        }

                        if (cancellationToken.IsCancellationRequested &&
                            exceptions.All(e => e is OperationCanceledException))
                        {
                            throw new OperationCanceledException(cancellationToken);
                        }

                        if (exceptions.Count > 0)
                        {
                            if (options.ErrorPolicy == ErrorHandlingPolicy.FailFast)
                            {
                                var primary = failureTracker?.PrimaryFailure ?? exceptions[0];
                                ExceptionDispatchInfo.Capture(primary).Throw();
                            }

                            throw new EventDispatchException(typeof(TEvent), exceptions);
                        }

                        throw;
                    }

                    return;
                }
        }
    }

    private static async Task ExecuteSingleHandlerAsync<TEvent>(
        HandlerDescriptor descriptor,
        TEvent eventInstance,
        IServiceScopeFactory? scopeFactory,
        object? preResolvedInstance,
        CancellationTokenSource? linkedCts,
        FailFastState? failureTracker,
        Action onUnresolved,
        CancellationToken cancellationToken,
        SemaphoreSlim? throttler = null)
        where TEvent : IEvent
    {
        if (Context.EventContext.IsHandlerCompleted(eventInstance.Id, descriptor.HandlerType))
        {
            return;
        }

        if (throttler is not null)
        {
            await throttler.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            if (scopeFactory is not null)
            {
                var scope = scopeFactory.CreateScope();
                object? instance = null;
                bool ownsCreatedInstance = false;

                try
                {
                    instance = HandlerResolutionHelper.ResolveHandler<TEvent>(
                        scope.ServiceProvider,
                        descriptor,
                        out ownsCreatedInstance,
                        isIsolatedScope: true);

                    if (instance is not null)
                    {
                        var vt = descriptor.TypedInvoker is HandlerInvoker<TEvent> typedInvoker
                            ? typedInvoker(instance, eventInstance, cancellationToken)
                            : descriptor.Invoker(instance, eventInstance, cancellationToken);
                        if (!vt.IsCompletedSuccessfully)
                        {
                            await vt.ConfigureAwait(false);
                        }

                        Context.EventContext.MarkHandlerCompleted(eventInstance.Id, descriptor.HandlerType);
                    }
                    else
                    {
                        onUnresolved();
                    }
                }
                finally
                {
                    if (ownsCreatedInstance)
                    {
                        if (instance is IAsyncDisposable asyncHandler)
                        {
                            await asyncHandler.DisposeAsync().ConfigureAwait(false);
                        }
                        else if (instance is IDisposable syncHandler)
                        {
                            syncHandler.Dispose();
                        }
                    }

                    if (scope is IAsyncDisposable asyncScope)
                    {
                        await asyncScope.DisposeAsync().ConfigureAwait(false);
                    }
                    else
                    {
                        scope.Dispose();
                    }
                }
            }
            else
            {
                var instance = preResolvedInstance;
                if (instance is not null)
                {
                    var vt = descriptor.TypedInvoker is HandlerInvoker<TEvent> typedInvoker
                        ? typedInvoker(instance, eventInstance, cancellationToken)
                        : descriptor.Invoker(instance, eventInstance, cancellationToken);
                    if (!vt.IsCompletedSuccessfully)
                    {
                        await vt.ConfigureAwait(false);
                    }

                    Context.EventContext.MarkHandlerCompleted(eventInstance.Id, descriptor.HandlerType);
                }
                else
                {
                    onUnresolved();
                }
            }
        }
        catch (Exception ex)
        {
            if (failureTracker is not null)
            {
                var unwrapped = ex is AggregateException agg && agg.InnerExceptions.Count == 1
                    ? agg.InnerExceptions[0]
                    : ex;
                Interlocked.CompareExchange(ref failureTracker.PrimaryFailure, unwrapped, null);
            }

            try { linkedCts?.Cancel(); } catch (ObjectDisposedException) { }
            throw;
        }
        finally
        {
            throttler?.Release();
        }
    }

    private sealed class FailFastState
    {
        public Exception? PrimaryFailure;
    }
}
