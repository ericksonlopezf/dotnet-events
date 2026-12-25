// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Metadata;

namespace EricksonLopez.Events.Bus.Diagnostics;

/// <summary>
/// Provides OpenTelemetry ActivitySource and Metrics instruments for the EventBus.
/// </summary>
public static class EventBusDiagnostics
{
    /// <summary>
    /// Gets the canonical name of the EventBus telemetry source and meter.
    /// </summary>
    public const string SourceName = "EricksonLopez.Events.Bus";

    /// <summary>
    /// Gets the current version of the EventBus telemetry source.
    /// </summary>
    public const string SourceVersion = "2.0.0";

    internal static readonly ActivitySource ActivitySource = new(SourceName, SourceVersion);
    internal static readonly Meter Meter = new(SourceName, SourceVersion);

    private static readonly Counter<long> PublishedEventsCounter = Meter.CreateCounter<long>(
        "eventbus.events.published",
        unit: "{event}",
        description: "Number of events published through the EventBus");

    private static readonly Counter<long> FailedEventsCounter = Meter.CreateCounter<long>(
        "eventbus.events.failed",
        unit: "{event}",
        description: "Number of events that failed during dispatch");

    private static readonly Histogram<double> DispatchDurationHistogram = Meter.CreateHistogram<double>(
        "eventbus.dispatch.duration",
        unit: "ms",
        description: "Duration of event dispatch including all handlers in milliseconds");

    private static readonly Counter<long> ExecutedHandlersCounter = Meter.CreateCounter<long>(
        "eventbus.handlers.executed",
        unit: "{handler}",
        description: "Number of individual event handlers executed");

    private static Func<string, object?, object?>? s_tagRedactor;

    /// <summary>
    /// Gets or sets an optional thread-safe tag redactor or sanitizer delegate for telemetry tags
    /// (including <c>tenant.id</c>, <c>correlation.id</c>, and <c>exception.message</c>).
    /// </summary>
    public static Func<string, object?, object?>? TagRedactor
    {
        get => Volatile.Read(ref s_tagRedactor);
        set => Volatile.Write(ref s_tagRedactor, value);
    }

    /// <summary>
    /// Starts an OpenTelemetry activity for event publication, linking or parenting to any W3C <c>traceparent</c>
    /// carried in ambient <see cref="EventMetadata"/>.
    /// </summary>
    /// <typeparam name="TEvent">The type of the event being published.</typeparam>
    /// <param name="eventInstance">The event instance to trace.</param>
    /// <returns>An active <see cref="Activity"/> if listeners are configured; otherwise, <see langword="null"/>.</returns>
    public static Activity? StartPublishActivity<TEvent>(TEvent eventInstance) where TEvent : IEvent
    {
        if (!ActivitySource.HasListeners())
        {
            return null;
        }

        var ambientEnv = Context.EventContext.Current;
        Activity? activity;
        if (TryExtractRemoteContext(ambientEnv?.Metadata, out var remoteContext))
        {
            if (Activity.Current is null)
            {
                activity = ActivitySource.StartActivity("EventBus.Publish", ActivityKind.Internal, remoteContext);
            }
            else
            {
                var links = (Activity.Current.TraceId != remoteContext.TraceId || Activity.Current.SpanId != remoteContext.SpanId)
                    ? new[] { new ActivityLink(remoteContext) }
                    : null;
                activity = ActivitySource.StartActivity(
                    "EventBus.Publish",
                    ActivityKind.Internal,
                    Activity.Current.Context,
                    links: links);
            }
        }
        else
        {
            activity = ActivitySource.StartActivity("EventBus.Publish", ActivityKind.Internal);
        }

        if (activity is not null && activity.IsAllDataRequested)
        {
            SetTagSanitized(activity, "event.type", typeof(TEvent).FullName);
            SetTagSanitized(activity, "event.name", typeof(TEvent).Name);
            if (!EqualityComparer<TEvent>.Default.Equals(eventInstance, default))
            {
                SetTagSanitized(activity, "event.id", eventInstance.Id.ToString());
            }

            if (ambientEnv is not null)
            {
                if (!ambientEnv.Metadata.TenantId.IsEmpty)
                {
                    SetTagSanitized(activity, "tenant.id", ambientEnv.Metadata.TenantId.Value);
                }
                if (!ambientEnv.Metadata.CorrelationId.IsEmpty)
                {
                    SetTagSanitized(activity, "correlation.id", ambientEnv.Metadata.CorrelationId.Value);
                }
                if (!ambientEnv.Metadata.CausationId.IsEmpty)
                {
                    SetTagSanitized(activity, "causation.id", ambientEnv.Metadata.CausationId.Value);
                }
            }
        }

        return activity;
    }

    internal static string? SanitizeTagString(string key, string? value)
    {
        var redactor = Volatile.Read(ref s_tagRedactor);
        if (redactor is null)
        {
            return value;
        }

        return redactor(key, value)?.ToString();
    }

    internal static bool TryExtractRemoteContext(EventMetadata? metadata, out ActivityContext remoteContext)
    {
        if (metadata is not null &&
            metadata.TryGetHeader("traceparent", out var traceParent) &&
            !string.IsNullOrWhiteSpace(traceParent))
        {
            metadata.TryGetHeader("tracestate", out var traceState);
            if (ActivityContext.TryParse(traceParent, traceState, isRemote: true, out remoteContext))
            {
                return true;
            }
        }

        remoteContext = default;
        return false;
    }

    private static void SetTagSanitized(Activity activity, string key, object? value)
    {
        var redactor = Volatile.Read(ref s_tagRedactor);
        var sanitized = redactor is not null ? redactor(key, value) : value;
        if (sanitized is not null)
        {
            activity.SetTag(key, sanitized);
        }
    }

    /// <summary>
    /// Records telemetry metrics for a completed event publication.
    /// </summary>
    /// <param name="eventType">The type name of the event.</param>
    /// <param name="durationMs">The elapsed dispatch time in milliseconds.</param>
    /// <param name="handlerCount">The number of handlers executed.</param>
    /// <param name="success"><see langword="true"/> if dispatch completed successfully; otherwise, <see langword="false"/>.</param>
    public static void RecordPublish(string eventType, double durationMs, int handlerCount, bool success)
    {
        if (!PublishedEventsCounter.Enabled && !DispatchDurationHistogram.Enabled && !FailedEventsCounter.Enabled && !ExecutedHandlersCounter.Enabled)
        {
            return;
        }

        var tagType = new KeyValuePair<string, object?>("event.type", eventType);

        if (PublishedEventsCounter.Enabled)
        {
            PublishedEventsCounter.Add(1, tagType, new KeyValuePair<string, object?>("status", success ? "success" : "failed"));
        }

        if (DispatchDurationHistogram.Enabled)
        {
            DispatchDurationHistogram.Record(durationMs, tagType);
        }

        if (!success && FailedEventsCounter.Enabled)
        {
            FailedEventsCounter.Add(1, tagType);
        }

        if (handlerCount > 0 && ExecutedHandlersCounter.Enabled)
        {
            ExecutedHandlersCounter.Add(handlerCount, tagType);
        }
    }
}
