// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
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
/// Executes registered handlers for an event one at a time in registration order,
/// applying the configured <see cref="ErrorHandlingPolicy"/> upon handler failures.
/// </summary>
public sealed class SequentialExecutionStrategy : IExecutionStrategy
{
    internal static readonly SequentialExecutionStrategy Instance = new();
    private static readonly Action<ILogger, string?, string?, Exception?> s_logUnresolvedHandler =
        LoggerMessage.Define<string?, string?>(
            LogLevel.Warning,
            new Microsoft.Extensions.Logging.EventId(2, "UnresolvedEventHandler"),
            "Handler '{HandlerType}' registered for event '{EventType}' could not be resolved from service provider (GetService returned null). Skipping handler.");

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    /// <paramref name="handlers"/>, <paramref name="eventInstance"/>, <paramref name="serviceProvider"/>, or <paramref name="options"/> is <see langword="null"/>.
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
        cancellationToken.ThrowIfCancellationRequested();

        List<Exception>? exceptions = null;
        ILogger? logger = null;
        bool loggerResolved = false;

        var scopeFactory = options.ScopePolicy == HandlerScopePolicy.CreatePerHandler
            ? serviceProvider.GetService(typeof(IServiceScopeFactory)) as IServiceScopeFactory
            : null;

        var fallbackCache = scopeFactory is null && handlers.Count > 1
            ? new Dictionary<Type, object?>(handlers.Count)
            : null;

        for (int i = 0; i < handlers.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var descriptor = handlers[i];
            if (Context.EventContext.IsHandlerCompleted(eventInstance.Id, descriptor.HandlerType))
            {
                continue;
            }

            IServiceScope? scope = scopeFactory?.CreateScope();
            object? handlerInstance = null;
            bool ownsCreatedInstance = false;

            try
            {
                var currentProvider = scope?.ServiceProvider ?? serviceProvider;
                handlerInstance = HandlerResolutionHelper.ResolveHandler<TEvent>(
                    currentProvider,
                    descriptor,
                    out ownsCreatedInstance,
                    fallbackCache,
                    isIsolatedScope: scope is not null);

                if (handlerInstance is null)
                {
                    if (!loggerResolved)
                    {
                        logger = serviceProvider.GetService(typeof(ILogger<SequentialExecutionStrategy>)) as ILogger;
                        loggerResolved = true;
                    }

                    if (logger is not null)
                    {
                        s_logUnresolvedHandler(logger, descriptor.HandlerType.FullName, typeof(TEvent).FullName, null);
                    }

                    continue;
                }

                try
                {
                    var task = descriptor.TypedInvoker is HandlerInvoker<TEvent> typedInvoker
                        ? typedInvoker(handlerInstance, eventInstance, cancellationToken)
                        : descriptor.Invoker(handlerInstance, eventInstance, cancellationToken);

                    if (!task.IsCompletedSuccessfully)
                    {
                        await task.ConfigureAwait(false);
                    }

                    Context.EventContext.MarkHandlerCompleted(eventInstance.Id, descriptor.HandlerType);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    if (options.ErrorPolicy == ErrorHandlingPolicy.FailFast)
                    {
                        throw;
                    }

                    exceptions ??= new List<Exception>();
                    exceptions.Add(ex);
                }
            }
            finally
            {
                if (ownsCreatedInstance)
                {
                    if (handlerInstance is IAsyncDisposable asyncHandler)
                    {
                        await asyncHandler.DisposeAsync().ConfigureAwait(false);
                    }
                    else if (handlerInstance is IDisposable syncHandler)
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
                    scope?.Dispose();
                }
            }
        }

        if (exceptions is not null)
        {
            throw new EventDispatchException(typeof(TEvent), exceptions);
        }
    }
}
