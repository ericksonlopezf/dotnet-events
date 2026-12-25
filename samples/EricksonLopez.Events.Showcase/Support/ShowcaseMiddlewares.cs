// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Exceptions;

namespace EricksonLopez.Events.Showcase.Support;

public sealed class LoggingEventMiddleware : IEventMiddleware
{
    public ConcurrentQueue<string> Entries { get; } = new();

    public async ValueTask InvokeAsync<TEvent>(
        TEvent eventInstance,
        EventMiddlewareDelegate<TEvent> nextHandler,
        CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        ArgumentNullException.ThrowIfNull(nextHandler);

        Entries.Enqueue($"BEFORE:{typeof(TEvent).Name}:{eventInstance.Id}");
        await nextHandler(eventInstance, cancellationToken);
        Entries.Enqueue($"AFTER:{typeof(TEvent).Name}:{eventInstance.Id}");
    }
}

public sealed class TimingEventMiddleware : IEventMiddleware
{
    public double LastElapsedMs { get; private set; }

    public async ValueTask InvokeAsync<TEvent>(
        TEvent eventInstance,
        EventMiddlewareDelegate<TEvent> nextHandler,
        CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(nextHandler);
        long start = Stopwatch.GetTimestamp();
        try
        {
            await nextHandler(eventInstance, cancellationToken);
        }
        finally
        {
            LastElapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
    }
}

public sealed class PayloadValidationMiddleware : IEventMiddleware
{
    public ValueTask InvokeAsync<TEvent>(
        TEvent eventInstance,
        EventMiddlewareDelegate<TEvent> nextHandler,
        CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        ArgumentNullException.ThrowIfNull(nextHandler);

        if (eventInstance is OrderPlacedIntegrationEvent placed && placed.TotalAmount < 0m)
        {
            throw new EventValidationException($"Order total amount cannot be negative (received {placed.TotalAmount}).");
        }

        return nextHandler(eventInstance, cancellationToken);
    }
}
