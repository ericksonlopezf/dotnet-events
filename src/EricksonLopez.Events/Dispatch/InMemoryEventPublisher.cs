// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Diagnostics;

namespace EricksonLopez.Events.Dispatch;

/// <summary>
/// Provides a lightweight in-memory event publisher and subscriber backed by a copy-on-write subscription list.
/// </summary>
/// <remarks>
/// <para>
/// For dependency-injection and enterprise middleware scenarios, prefer <see cref="IEventBus"/>.
/// <see cref="InMemoryEventPublisher"/> is intended for standalone, DI-free in-memory pub/sub scenarios.
/// </para>
/// <para>
/// Subscriptions and publications are thread-safe and compare handler instances strictly by reference identity
/// (<see cref="object.ReferenceEquals"/>). Handlers are invoked sequentially in subscription order.
/// </para>
/// </remarks>
public sealed class InMemoryEventPublisher : IEventPublisher, IEventSubscriber
{
    private readonly ConcurrentDictionary<Type, CopyOnWriteList> _subscriptions = new();
    private readonly AsyncLocal<int> _reentrancyDepth = new();
    private int _maxReentrancyDepth = 10;

    /// <summary>
    /// Gets or sets the maximum allowable reentrancy depth before publication is aborted to prevent stack overflow.
    /// </summary>
    /// <value>
    /// A positive integer specifying the maximum nested publish depth in call levels. The default value is <c>10</c>.
    /// Must be greater than zero.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">Assigned value is less than or equal to zero.</exception>
    public int MaxReentrancyDepth
    {
        get => _maxReentrancyDepth;
        set
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "MaxReentrancyDepth must be greater than zero.");
            }
            _maxReentrancyDepth = value;
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
    public void Subscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        var list = _subscriptions.GetOrAdd(typeof(TEvent), static _ => new CopyOnWriteList());
        list.Add(handler);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
    public void Unsubscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (_subscriptions.TryGetValue(typeof(TEvent), out var list))
        {
            list.Remove(handler);
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
    public void Subscribe<TEvent>(IEnvelopeEventHandler<TEvent> handler) where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        var list = _subscriptions.GetOrAdd(typeof(TEvent), static _ => new CopyOnWriteList());
        list.Add(handler);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
    public void Unsubscribe<TEvent>(IEnvelopeEventHandler<TEvent> handler) where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (_subscriptions.TryGetValue(typeof(TEvent), out var list))
        {
            list.Remove(handler);
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="eventInstance"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The reentrancy depth limit was exceeded.</exception>
    public ValueTask PublishAsync<TEvent>(TEvent eventInstance, CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        return PublishCoreAsync(explicitEnvelope: null, eventInstance, cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="envelope"/> or its payload is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The reentrancy depth limit was exceeded.</exception>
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

        int currentDepth = _reentrancyDepth.Value;
        if (currentDepth >= MaxReentrancyDepth)
        {
            throw new InvalidOperationException(
                $"InMemoryEventPublisher maximum reentrancy depth limit ({MaxReentrancyDepth}) exceeded while publishing '{typeof(TEvent).Name}'. Possible cyclic event cascade.");
        }

        Envelopes.IEventEnvelope<TEvent> activeEnvelope;
        if (explicitEnvelope is not null)
        {
            activeEnvelope = explicitEnvelope;
        }
        else if (Context.EventContext.Current is { } parentEnvelope)
        {
            var childMetadata = Metadata.EventMetadata.CreateChildFrom(parentEnvelope);
            activeEnvelope = Envelopes.EventEnvelope.Create(eventInstance, childMetadata);
        }
        else
        {
            activeEnvelope = Envelopes.EventEnvelope.Create(eventInstance, Metadata.EventMetadata.Empty);
        }

        using var contextScope = Context.EventContext.SetCurrent(activeEnvelope);
        _reentrancyDepth.Value = currentDepth + 1;
        try
        {
            using var activity = EventsDiagnostics.StartPublishActivity(eventInstance, activeEnvelope.Metadata);
            EventsDiagnostics.RecordEventPublished(typeof(TEvent).Name);

            if (!_subscriptions.TryGetValue(typeof(TEvent), out var list) || list.Items.Length == 0)
            {
                return;
            }

            var handlers = list.Items;
            for (int i = 0; i < handlers.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var handlerObj = handlers[i];
                var handlerType = handlerObj.GetType();
                if (Context.EventContext.IsHandlerCompleted(eventInstance.Id, handlerType))
                {
                    continue;
                }

                if (handlerObj is IEventHandler<TEvent> typedHandler)
                {
                    long startTimestamp = Stopwatch.GetTimestamp();
                    bool success = false;
                    try
                    {
                        await typedHandler.HandleAsync(eventInstance, cancellationToken).ConfigureAwait(false);
                        Context.EventContext.MarkHandlerCompleted(eventInstance.Id, handlerType);
                        success = true;
                    }
                    finally
                    {
                        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
                        EventsDiagnostics.RecordEventHandled(typeof(TEvent).Name, elapsedMs, success);
                    }
                }
                else if (handlerObj is IEnvelopeEventHandler<TEvent> envelopeHandler)
                {
                    var envelope = Context.EventContext.Current as Envelopes.IEventEnvelope<TEvent>
                        ?? activeEnvelope;

                    long startTimestamp = Stopwatch.GetTimestamp();
                    bool success = false;
                    try
                    {
                        await envelopeHandler.HandleAsync(envelope, cancellationToken).ConfigureAwait(false);
                        Context.EventContext.MarkHandlerCompleted(eventInstance.Id, handlerType);
                        success = true;
                    }
                    finally
                    {
                        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
                        EventsDiagnostics.RecordEventHandled(typeof(TEvent).Name, elapsedMs, success);
                    }
                }
            }
        }
        finally
        {
            _reentrancyDepth.Value = currentDepth;
        }
    }

    private sealed class CopyOnWriteList
    {
        private readonly Lock _lock = new();
        private volatile object[] _items = Array.Empty<object>();

        public object[] Items => _items;

        public void Add(object item)
        {
            lock (_lock)
            {
                if (IndexOfReference(_items, item) >= 0)
                {
                    return;
                }

                var newArray = new object[_items.Length + 1];
                Array.Copy(_items, newArray, _items.Length);
                newArray[^1] = item;
                _items = newArray;
            }
        }

        public void Remove(object item)
        {
            lock (_lock)
            {
                int index = IndexOfReference(_items, item);
                if (index < 0)
                {
                    return;
                }

                if (_items.Length == 1)
                {
                    _items = Array.Empty<object>();
                    return;
                }

                var newArray = new object[_items.Length - 1];
                Array.Copy(_items, 0, newArray, 0, index);
                Array.Copy(_items, index + 1, newArray, index, _items.Length - index - 1);
                _items = newArray;
            }
        }

        private static int IndexOfReference(object[] array, object target)
        {
            for (int i = 0; i < array.Length; i++)
            {
                if (ReferenceEquals(array[i], target))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
