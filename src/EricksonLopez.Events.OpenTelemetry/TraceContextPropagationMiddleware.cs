// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;

namespace EricksonLopez.Events.OpenTelemetry;

/// <summary>
/// Provides a stateless, singleton-safe event middleware that automatically injects active W3C Trace Context
/// (<c>traceparent</c>, <c>tracestate</c>, and <c>baggage</c>) into the ambient <see cref="EventContext.Current"/> envelope
/// so downstream outbox writers and message-broker publishers propagate distributed traces.
/// </summary>
public sealed class TraceContextPropagationMiddleware : IEventMiddleware
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="nextHandler"/> is <see langword="null"/>.</exception>
    public async ValueTask InvokeAsync<TEvent>(
        TEvent eventInstance,
        EventMiddlewareDelegate<TEvent> nextHandler,
        CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(nextHandler);

        IDisposable? enrichedScope = null;
        if (Activity.Current is { } currentActivity &&
            EventContext.Current is { } activeEnvelope &&
            !activeEnvelope.Metadata.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out _))
        {
            var enrichedMetadata = EventTraceContextPropagator.Inject(activeEnvelope.Metadata, currentActivity);
            if (!ReferenceEquals(enrichedMetadata, activeEnvelope.Metadata))
            {
                var updatedEnvelope = new EventEnvelope<TEvent>(
                    activeEnvelope.Id,
                    activeEnvelope.Type,
                    activeEnvelope.Version,
                    activeEnvelope.OccurredAt,
                    eventInstance,
                    enrichedMetadata);
                enrichedScope = EventContext.SetCurrent(updatedEnvelope);
            }
        }

        try
        {
            await nextHandler(eventInstance, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            enrichedScope?.Dispose();
        }
    }
}
