// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Metadata;

namespace EricksonLopez.Events.OpenTelemetry;

/// <summary>
/// Provides W3C Trace Context (<c>traceparent</c>, <c>tracestate</c>) and W3C Baggage (<c>baggage</c>)
/// injection and extraction over immutable <see cref="EventMetadata"/> and <see cref="EventEnvelope{TEvent}"/> carriers.
/// </summary>
public static class EventTraceContextPropagator
{
    /// <summary>
    /// Gets the canonical W3C Trace Context header key (<c>traceparent</c>).
    /// </summary>
    public const string TraceParentHeaderName = "traceparent";

    /// <summary>
    /// Gets the canonical W3C Trace State header key (<c>tracestate</c>).
    /// </summary>
    public const string TraceStateHeaderName = "tracestate";

    /// <summary>
    /// Gets the canonical W3C Baggage header key (<c>baggage</c>).
    /// </summary>
    public const string BaggageHeaderName = "baggage";

    /// <summary>
    /// Injects the W3C trace context and baggage from <paramref name="activity"/> (or <see cref="Activity.Current"/> when omitted)
    /// into a new <see cref="EventMetadata"/> instance.
    /// </summary>
    /// <param name="metadata">The base metadata carrier, or <see langword="null"/> to start from <see cref="EventMetadata.Empty"/>.</param>
    /// <param name="activity">The activity whose trace context should be injected, or <see langword="null"/> to use <see cref="Activity.Current"/>.</param>
    /// <returns>A new <see cref="EventMetadata"/> carrying W3C propagation headers, or the original metadata if no active W3C activity exists.</returns>
    public static EventMetadata Inject(EventMetadata? metadata, Activity? activity = null)
    {
        var currentMeta = metadata ?? EventMetadata.Empty;
        var sourceActivity = activity ?? Activity.Current;
        if (sourceActivity is null)
        {
            return currentMeta;
        }

        var updated = currentMeta;
        DistributedContextPropagator.Current.Inject(
            sourceActivity,
            carrier: null,
            (object? _, string fieldName, string fieldValue) =>
            {
                if (!string.IsNullOrWhiteSpace(fieldName) && !string.IsNullOrEmpty(fieldValue))
                {
                    updated = updated.WithHeader(fieldName, fieldValue);
                }
            });

        if (sourceActivity.IdFormat == ActivityIdFormat.W3C &&
            !string.IsNullOrEmpty(sourceActivity.Id) &&
            !updated.TryGetHeader(TraceParentHeaderName, out _))
        {
            updated = updated.WithHeader(TraceParentHeaderName, sourceActivity.Id);
            if (!string.IsNullOrEmpty(sourceActivity.TraceStateString))
            {
                updated = updated.WithHeader(TraceStateHeaderName, sourceActivity.TraceStateString);
            }
        }

        return updated;
    }

    /// <summary>
    /// Injects the W3C trace context and baggage into an <see cref="EventEnvelope{TEvent}"/>.
    /// </summary>
    /// <typeparam name="TEvent">The event payload type.</typeparam>
    /// <param name="envelope">The envelope to enrich.</param>
    /// <param name="activity">The optional activity to inject (defaults to <see cref="Activity.Current"/>).</param>
    /// <returns>An enriched <see cref="EventEnvelope{TEvent}"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="envelope"/> is <see langword="null"/>.</exception>
    public static EventEnvelope<TEvent> Inject<TEvent>(EventEnvelope<TEvent> envelope, Activity? activity = null)
        where TEvent : Contracts.IEvent
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var updatedMetadata = Inject(envelope.Metadata, activity);
        return ReferenceEquals(updatedMetadata, envelope.Metadata)
            ? envelope
            : envelope with { Metadata = updatedMetadata };
    }

    /// <summary>
    /// Extracts W3C <see cref="ActivityContext"/> and baggage entries from the specified <see cref="EventMetadata"/>.
    /// </summary>
    /// <param name="metadata">The metadata carrier to extract from.</param>
    /// <returns>An <see cref="EventTracePropagationContext"/> containing any parsed <see cref="ActivityContext"/> and baggage items.</returns>
    public static EventTracePropagationContext Extract(EventMetadata? metadata)
    {
        if (metadata is null || metadata.CustomHeaders.Count == 0)
        {
            return new EventTracePropagationContext(default, Array.Empty<KeyValuePair<string, string?>>());
        }

        DistributedContextPropagator.Current.ExtractTraceIdAndState(
            metadata,
            static (object? carrier, string fieldName, out string? fieldValue, out IEnumerable<string>? fieldValues) =>
            {
                fieldValues = null;
                var meta = (EventMetadata)carrier!;
                _ = meta.TryGetHeader(fieldName, out fieldValue);
            },
            out var traceParent,
            out var traceState);

        ActivityContext parsedContext = default;
        if (!string.IsNullOrWhiteSpace(traceParent))
        {
            ActivityContext.TryParse(traceParent, traceState, isRemote: true, out parsedContext);
        }

        var baggageItems = DistributedContextPropagator.Current.ExtractBaggage(
            metadata,
            static (object? carrier, string fieldName, out string? fieldValue, out IEnumerable<string>? fieldValues) =>
            {
                fieldValues = null;
                var meta = (EventMetadata)carrier!;
                _ = meta.TryGetHeader(fieldName, out fieldValue);
            });

        IReadOnlyList<KeyValuePair<string, string?>> baggageList;
        if (baggageItems is null)
        {
            baggageList = Array.Empty<KeyValuePair<string, string?>>();
        }
        else if (baggageItems is IReadOnlyList<KeyValuePair<string, string?>> roList)
        {
            baggageList = roList;
        }
        else
        {
            baggageList = new List<KeyValuePair<string, string?>>(baggageItems);
        }

        return new EventTracePropagationContext(parsedContext, baggageList);
    }
}
