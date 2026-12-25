// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Diagnostics;
using EricksonLopez.Events.Bus.Execution;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Exceptions;
using Microsoft.Extensions.Logging;

namespace EricksonLopez.Events.Bus;

/// <summary>
/// Provides an in-process event bus for dispatching events to registered handlers through a configurable middleware pipeline.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="EventBus"/> enforces configurable reentrancy depth (<see cref="EventBusOptions.MaxReentrancyDepth"/>)
/// and total cascade dispatch (<see cref="EventBusOptions.MaxTotalCascadeDispatches"/>) limits using
/// <see cref="AsyncLocal{T}"/> to prevent cyclic event cascades and exponential amplification bombs across asynchronous execution contexts.
/// </para>
/// <para>
/// Middleware registered via <see cref="IEventMiddleware"/> is applied in the order returned by the service collection
/// and wraps all handler dispatch, including both <see cref="EventExecutionMode.Sequential"/> and <see cref="EventExecutionMode.Parallel"/> strategies.
/// </para>
/// <para>
/// All event handlers must be registered explicitly during startup via
/// <see cref="Extensions.EventBusServiceCollectionExtensions.AddEventHandler{TEvent,THandler}(Microsoft.Extensions.DependencyInjection.IServiceCollection,Microsoft.Extensions.DependencyInjection.ServiceLifetime)"/>
/// or the source-generated <c>AddGeneratedEventHandlers()</c> extension.
/// </para>
/// </remarks>
public sealed class EventBus : IEventBus
{
    private static readonly AsyncLocal<int> s_reentrancyDepth = new();
    private static readonly Action<ILogger, string, string, Exception?> s_logEventDispatchError =
        LoggerMessage.Define<string, string>(
            LogLevel.Error,
            new Microsoft.Extensions.Logging.EventId(1, "EventDispatchError"),
            "Error occurred while dispatching event '{EventType}': {ErrorMessage}");

    private readonly IHandlerRegistry _registry;
    private readonly IServiceProvider _serviceProvider;
    private readonly EventBusOptions _options;
    private readonly IExecutionStrategy _sequentialStrategy;
    private readonly IExecutionStrategy _parallelStrategy;
    private readonly Func<IReadOnlyList<IEventMiddleware>>? _middlewareFactory;
    private IReadOnlyList<IEventMiddleware>? _middlewares;
    private readonly ILogger<EventBus>? _logger;
    private ConcurrentDictionary<Type, object>? _pipelineCache;

    /// <summary>
    /// Initializes a new instance of the <see cref="EventBus"/> class with the specified dependencies and options.
    /// </summary>
    /// <param name="registry">The handler registry containing event-to-handler mappings.</param>
    /// <param name="serviceProvider">The service provider for resolving scoped handler instances.</param>
    /// <param name="options">The event bus configuration options.</param>
    /// <param name="middlewares">The optional collection of middlewares to execute around event dispatching.</param>
    /// <param name="logger">The optional logger instance.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/>, <paramref name="serviceProvider"/>, or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="options"/> fails validation in <see cref="EventBusOptions.Validate"/>.</exception>
    public EventBus(
        IHandlerRegistry registry,
        IServiceProvider serviceProvider,
        EventBusOptions options,
        IEnumerable<IEventMiddleware>? middlewares = null,
        ILogger<EventBus>? logger = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _options.Validate();
        _sequentialStrategy = SequentialExecutionStrategy.Instance;
        _parallelStrategy = ParallelExecutionStrategy.Instance;
        _middlewares = middlewares switch
        {
            null => Array.Empty<IEventMiddleware>(),
            IReadOnlyList<IEventMiddleware> list => list,
            _ => new List<IEventMiddleware>(middlewares)
        };
        _logger = logger;
    }

    private EventBus(
        IHandlerRegistry registry,
        IServiceProvider serviceProvider,
        EventBusOptions options,
        Func<IReadOnlyList<IEventMiddleware>>? middlewareFactory,
        ILogger<EventBus>? logger,
        bool fromContainer)
    {
        _ = fromContainer;
        _registry = registry;
        _serviceProvider = serviceProvider;
        _options = options;
        _sequentialStrategy = SequentialExecutionStrategy.Instance;
        _parallelStrategy = ParallelExecutionStrategy.Instance;
        _middlewareFactory = middlewareFactory;
        if (middlewareFactory is null)
        {
            _middlewares = Array.Empty<IEventMiddleware>();
        }
        _logger = logger;
    }

    internal static EventBus CreateFromContainer(
        IHandlerRegistry registry,
        IServiceProvider serviceProvider,
        EventBusOptions options,
        Func<IReadOnlyList<IEventMiddleware>>? middlewareFactory,
        ILogger<EventBus>? logger) =>
        new(registry, serviceProvider, options, middlewareFactory, logger, fromContainer: true);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="eventInstance"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The reentrancy depth or cascade dispatch limit was exceeded.</exception>
    /// <exception cref="EventTypeNotFoundException">No handlers were registered and <see cref="EventBusOptions.ThrowOnUnregisteredEvent"/> is enabled.</exception>
    public ValueTask PublishAsync<TEvent>(TEvent eventInstance, CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        return PublishCoreAsync(explicitEnvelope: null, eventInstance, cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="envelope"/> or its payload is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The reentrancy depth or cascade dispatch limit was exceeded.</exception>
    /// <exception cref="EventTypeNotFoundException">No handlers were registered and <see cref="EventBusOptions.ThrowOnUnregisteredEvent"/> is enabled.</exception>
    public ValueTask PublishEnvelopeAsync<TEvent>(Envelopes.IEventEnvelope<TEvent> envelope, CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        ArgumentNullException.ThrowIfNull(payload, nameof(envelope));
        return PublishCoreAsync(envelope, payload, cancellationToken);
    }

    private async ValueTask PublishCoreAsync<TEvent>(
        Envelopes.IEventEnvelope<TEvent>? explicitEnvelope,
        TEvent eventInstance,
        CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        cancellationToken.ThrowIfCancellationRequested();

        int currentDepth = s_reentrancyDepth.Value;
        if (currentDepth >= _options.MaxReentrancyDepth)
        {
            throw new InvalidOperationException(
                $"EventBus maximum reentrancy depth limit ({_options.MaxReentrancyDepth}) exceeded while publishing '{typeof(TEvent).Name}'. Possible cyclic event cascade.");
        }

        var executionTracker = new PublishExecutionTracker(Context.EventContext.ExecutionTracker);
        if (executionTracker.TotalCascadeDispatches > _options.MaxTotalCascadeDispatches)
        {
            throw new InvalidOperationException(
                $"EventBus maximum total cascade dispatches limit ({_options.MaxTotalCascadeDispatches}) exceeded while publishing '{typeof(TEvent).Name}'. Possible exponential event amplification cascade.");
        }

        Envelopes.IEventEnvelope activeEnvelope;
        if (explicitEnvelope is not null)
        {
            activeEnvelope = explicitEnvelope;
        }
        else if (Context.EventContext.Current is { } parentEnvelope)
        {
            var childMetadata = Metadata.EventMetadata.CreateChildFrom(parentEnvelope, _options.PropagatedHeaderFilter);
            activeEnvelope = Envelopes.EventEnvelope.Create(eventInstance, childMetadata);
        }
        else
        {
            activeEnvelope = Envelopes.EventEnvelope.Create(eventInstance, Metadata.EventMetadata.Empty);
        }

        using var contextScope = Context.EventContext.SetCurrent(activeEnvelope);
        s_reentrancyDepth.Value = currentDepth + 1;
        using var trackerScope = Context.EventContext.SetExecutionTracker(executionTracker);
        long startTimestamp = Stopwatch.GetTimestamp();
        using var activity = EventBusDiagnostics.StartPublishActivity(eventInstance);

        bool success = false;
        try
        {
            var handlers = _registry.GetHandlers(typeof(TEvent));
            if (handlers.Count == 0)
            {
                if (_options.ThrowOnUnregisteredEvent)
                {
                    throw new EventTypeNotFoundException(
                        Events.Registry.StaticEventTypeRegistry.GetEventType<TEvent>(),
                        $"No handlers registered for event type '{typeof(TEvent).FullName}'. " +
                        $"Register a handler using services.AddEventHandler<{typeof(TEvent).Name}, THandler>() " +
                        "or services.AddGeneratedEventHandlers() (source generator). " +
                        "Set EventBusOptions.ThrowOnUnregisteredEvent = false to suppress this exception.");
                }

                EventBusDiagnostics.RecordPublish(typeof(TEvent).Name, 0, 0, true);
                return;
            }

            var strategy = _options.ExecutionMode == EventExecutionMode.Parallel
                ? _parallelStrategy
                : _sequentialStrategy;

            var middlewares = ResolveMiddlewares();
            if (middlewares.Count == 0)
            {
                var dispatchTask = strategy.ExecuteAsync(handlers, eventInstance, _serviceProvider, _options, cancellationToken);
                if (!dispatchTask.IsCompletedSuccessfully)
                {
                    await dispatchTask.ConfigureAwait(false);
                }
            }
            else
            {
                var cache = LazyInitializer.EnsureInitialized(ref _pipelineCache, static () => new ConcurrentDictionary<Type, object>());
                var pipeline = (EventMiddlewareDelegate<TEvent>)cache.GetOrAdd(typeof(TEvent), _ =>
                {
                    EventMiddlewareDelegate<TEvent> terminalDelegate = (evt, ct) =>
                    {
                        var currentHandlers = _registry.GetHandlers(typeof(TEvent));
                        return strategy.ExecuteAsync(currentHandlers, evt, _serviceProvider, _options, ct);
                    };

                    return MiddlewarePipeline.Build(middlewares, terminalDelegate);
                });

                await pipeline(eventInstance, cancellationToken).ConfigureAwait(false);
            }

            success = true;
        }
        catch (Exception ex)
        {
            var rawErrorMessage = ex is AggregateException agg
                ? string.Join("; ", agg.Flatten().InnerExceptions.Select(e => e.Message))
                : ex.Message;

            var sanitizedErrorMessage = EventBusDiagnostics.SanitizeTagString("exception.message", rawErrorMessage)
                ?? "[redacted]";

            activity?.SetStatus(ActivityStatusCode.Error, sanitizedErrorMessage);
            activity?.AddEvent(new ActivityEvent("exception", tags: new ActivityTagsCollection
            {
                { "exception.message", sanitizedErrorMessage },
                { "exception.type", ex.GetType().FullName }
            }));
            if (_logger is not null)
            {
                s_logEventDispatchError(_logger, typeof(TEvent).Name, sanitizedErrorMessage, ex);
            }
            throw;
        }
        finally
        {
            s_reentrancyDepth.Value = currentDepth;
            double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
            EventBusDiagnostics.RecordPublish(typeof(TEvent).Name, elapsedMs, executionTracker.CompletedCount, success);
        }
    }

    private IReadOnlyList<IEventMiddleware> ResolveMiddlewares()
    {
        if (_middlewares is not null)
        {
            return _middlewares;
        }

        var resolved = _middlewareFactory is not null
            ? _middlewareFactory()
            : Array.Empty<IEventMiddleware>();
        _middlewares = resolved;
        return resolved;
    }

    private sealed class PublishExecutionTracker : Context.IEventExecutionTracker
    {
        private readonly Context.IEventExecutionTracker? _inner;
        private readonly PublishExecutionTracker _root;
        private int _completedCount;
        private int _totalCascadeDispatches;

        public PublishExecutionTracker(Context.IEventExecutionTracker? inner)
        {
            _inner = inner;
            if (inner is PublishExecutionTracker parent)
            {
                _root = parent._root;
                TotalCascadeDispatches = Interlocked.Increment(ref _root._totalCascadeDispatches);
            }
            else
            {
                _root = this;
                _totalCascadeDispatches = 1;
                TotalCascadeDispatches = 1;
            }
        }

        public int CompletedCount => _completedCount;

        public int TotalCascadeDispatches { get; }

        public bool IsCompleted(Identifiers.EventId eventId, Type handlerType) =>
            _inner?.IsCompleted(eventId, handlerType) ?? false;

        public void MarkCompleted(Identifiers.EventId eventId, Type handlerType)
        {
            Interlocked.Increment(ref _completedCount);
            _inner?.MarkCompleted(eventId, handlerType);
        }
    }
}
