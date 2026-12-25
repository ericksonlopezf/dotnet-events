// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus.Diagnostics;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.OpenTelemetry;
using EricksonLopez.Events.UnitTests.Common;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.OpenTelemetry.Tests;

[Collection("DiagnosticsSequential")]
[Trait("Category", "Unit")]
public sealed class ForensicTracePropagationRegressionTests
{
    public sealed record PaymentSettledEvent(EventId Id, DateTimeOffset OccurredAt) : IIntegrationEvent;

    [Fact]
    public void EventTraceContextPropagator_InjectAndExtract_RoundtripsW3CTraceParentAndState()
    {
        using var source = new ActivitySource("EricksonLopez.Events.PropagatorTest");
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "EricksonLopez.Events.PropagatorTest",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);

        using var activity = source.StartActivity("upstream-operation", ActivityKind.Producer);
        activity.Should().NotBeNull();
        activity!.TraceStateString = "vendor=events";

        var enriched = EventTraceContextPropagator.Inject(EventMetadata.Empty, activity);
        enriched.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out var traceParent).Should().BeTrue();
        traceParent.Should().NotBeNullOrWhiteSpace();

        var extracted = EventTraceContextPropagator.Extract(enriched);
        extracted.HasActivityContext.Should().BeTrue();
        extracted.ActivityContext.TraceId.Should().Be(activity.TraceId);
        extracted.ActivityContext.SpanId.Should().Be(activity.SpanId);
        extracted.ActivityContext.TraceState.Should().Be("vendor=events");
    }

    [Fact]
    public async Task TraceContextPropagationMiddleware_AndRemoteEnvelopeParenting_PropagateDistributedTraceId()
    {
        using var busScope = new ActivityTestScope(EventBusDiagnostics.SourceName);
        using var upstreamSource = new ActivitySource("EricksonLopez.Events.Upstream");
        using var upstreamListener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "EricksonLopez.Events.Upstream",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(upstreamListener);

        string? capturedHandlerTraceParent = null;
        var services = new ServiceCollection();
        services.AddSingleton<Action<string?>>(tp => capturedHandlerTraceParent = tp);
        services.AddEventBus();
        services.AddEventsTracePropagation();
        services.AddEventHandler<PaymentSettledEvent, HeaderInspectingHandler>();

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // 1. Outbound ambient activity injects traceparent into EventContext.Current.Metadata via TraceContextPropagationMiddleware
        using (var upstream = upstreamSource.StartActivity("http-request", ActivityKind.Server))
        {
            upstream.Should().NotBeNull();
            await bus.PublishAsync(new PaymentSettledEvent(EventId.New(), DateTimeOffset.UtcNow));
            capturedHandlerTraceParent.Should().NotBeNullOrWhiteSpace();
            capturedHandlerTraceParent.Should().Contain(upstream!.TraceId.ToHexString());
        }

        // 2. Inbound remote envelope without active Activity.Current adopts remote W3C TraceId
        Activity.Current = null;
        var remoteTraceId = ActivityTraceId.CreateRandom();
        var remoteSpanId = ActivitySpanId.CreateRandom();
        string remoteTraceParent = $"00-{remoteTraceId.ToHexString()}-{remoteSpanId.ToHexString()}-01";

        var remoteEnvelope = EventEnvelope.Create(
            new PaymentSettledEvent(EventId.New(), DateTimeOffset.UtcNow),
            new EventMetadataBuilder().WithHeader("traceparent", remoteTraceParent).Build());

        await bus.PublishEnvelopeAsync(remoteEnvelope);

        busScope.StoppedActivities.Should().Contain(a => a.TraceId == remoteTraceId);
    }

    [Fact]
    public void AddEventsTracePropagation_WhenServicesNull_ThrowsArgumentNullException()
    {
        Action act = () => ((IServiceCollection)null!).AddEventsTracePropagation();
        act.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("services");
    }

    [Fact]
    public async Task TraceContextPropagationMiddleware_WhenNextHandlerNull_ThrowsArgumentNullException()
    {
        var middleware = new TraceContextPropagationMiddleware();
        var ev = new PaymentSettledEvent(EventId.New(), DateTimeOffset.UtcNow);
        Func<Task> act = () => middleware.InvokeAsync(ev, null!, CancellationToken.None).AsTask();
        var ex = (await act.Should().ThrowExactlyAsync<ArgumentNullException>()).Which;
        ex.ParamName.Should().Be("nextHandler");
    }

    [Fact]
    public async Task TraceContextPropagationMiddleware_AfterExecution_DisposesAmbientScope()
    {
        using var source = new ActivitySource("EricksonLopez.Events.ScopeDisposeTest");
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "EricksonLopez.Events.ScopeDisposeTest",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);

        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventsTracePropagation();
        services.AddEventHandler<PaymentSettledEvent, HeaderInspectingHandler>();
        services.AddSingleton<Action<string?>>(_ => { });
        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        var originalMeta = new EventMetadataBuilder().WithHeader("x-orig", "yes").Build();
        var outerEnvelope = EventEnvelope.Create(new PaymentSettledEvent(EventId.New(), DateTimeOffset.UtcNow), originalMeta);
        using var outerScope = EventContext.SetCurrent(outerEnvelope);

        using var activity = source.StartActivity("outer", ActivityKind.Producer);
        activity.Should().NotBeNull();

        await bus.PublishEnvelopeAsync(outerEnvelope);

        EventContext.Current.Should().BeSameAs(outerEnvelope);
        EventContext.Metadata!.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out _).Should().BeFalse();

        // Direct middleware invocation must also dispose enrichedScope rather than leaking updatedEnvelope into caller scope
        var middleware = new TraceContextPropagationMiddleware();
        await middleware.InvokeAsync(outerEnvelope.Payload, static (_, _) => ValueTask.CompletedTask, CancellationToken.None);
        EventContext.Current.Should().BeSameAs(outerEnvelope);
        EventContext.Metadata!.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out _).Should().BeFalse();
    }

    [Fact]
    public async Task TraceContextPropagationMiddleware_WithCustomSyncContext_DoesNotCaptureContext()
    {
        var trackingSync = new TrackingSynchronizationContext();
        var postCount = await RunWithTrackingSyncAsync(trackingSync, () =>
        {
            var middleware = new TraceContextPropagationMiddleware();
            var ev = new PaymentSettledEvent(EventId.New(), DateTimeOffset.UtcNow);
            return middleware.InvokeAsync(
                ev,
                static (_, ct) => new ValueTask(Task.Delay(5, ct)),
                CancellationToken.None);
        });

        postCount.Should().Be(0);
    }

    private static async Task<int> RunWithTrackingSyncAsync(TrackingSynchronizationContext trackingSync, Func<ValueTask> action)
    {
        var prevSync = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(trackingSync);
            await action().ConfigureAwait(false);
            return trackingSync.PostCount;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prevSync);
        }
    }

    [Fact]
    public void EventTraceContextPropagator_InjectEdgeCases_CoverNullsActivityFallbackAndFilters()
    {
        Activity.Current = null;

        var baseMeta = new EventMetadataBuilder().WithHeader("x-keep", "1").Build();
        var noActivityResult = EventTraceContextPropagator.Inject(baseMeta, null);
        noActivityResult.Should().BeSameAs(baseMeta);

        using var source = new ActivitySource("EricksonLopez.Events.EdgeTest");
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "EricksonLopez.Events.EdgeTest",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);

        using var currentAct = source.StartActivity("current-act", ActivityKind.Internal);
        currentAct.Should().NotBeNull();
        currentAct!.AddBaggage("user.tier", "gold");

        var nullMetaInjected = EventTraceContextPropagator.Inject((EventMetadata?)null, null);
        nullMetaInjected.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out var currentTp).Should().BeTrue();
        currentTp.Should().Contain(currentAct.TraceId.ToHexString());

        var basePreserved = EventTraceContextPropagator.Inject(baseMeta, null);
        basePreserved.TryGetHeader("x-keep", out var kept).Should().BeTrue();
        kept.Should().Be("1");

        using var explicitAct = source.StartActivity("explicit-act", ActivityKind.Producer);
        explicitAct.Should().NotBeNull();

        // Explicit activity overrides Activity.Current (and vice versa)
        Activity.Current = currentAct;
        var explicitMeta = EventTraceContextPropagator.Inject(baseMeta, explicitAct);
        explicitMeta.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out var explicitTp).Should().BeTrue();
        explicitTp.Should().Contain(explicitAct!.SpanId.ToHexString());
        explicitTp.Should().NotContain(currentAct.SpanId.ToHexString());

        // Null envelope throws; no-op envelope returns exact reference
        Action actNullEnv = () => EventTraceContextPropagator.Inject<PaymentSettledEvent>(null!, explicitAct);
        actNullEnv.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("envelope");

        Activity.Current = null;
        var env = EventEnvelope.Create(new PaymentSettledEvent(EventId.New(), DateTimeOffset.UtcNow), baseMeta);
        var unchangedEnv = EventTraceContextPropagator.Inject(env, null);
        ReferenceEquals(unchangedEnv, env).Should().BeTrue();

        var enrichedEnv = EventTraceContextPropagator.Inject(env, explicitAct);
        ReferenceEquals(enrichedEnv, env).Should().BeFalse();
        enrichedEnv.Metadata.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out var envTp).Should().BeTrue();
        envTp.Should().Contain(explicitAct.TraceId.ToHexString());

        // Custom propagator exercises invalid field filtering + W3C fallback + traceState + non-W3C + unstarted
        var originalPropagator = DistributedContextPropagator.Current;
        try
        {
            DistributedContextPropagator.Current = new FilteringTestPropagator();
            explicitAct.TraceStateString = "rojo=1";

            var fallbackWithState = EventTraceContextPropagator.Inject(EventMetadata.Empty, explicitAct);
            fallbackWithState.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out var fbTp).Should().BeTrue();
            fbTp.Should().Be(explicitAct.Id);
            fallbackWithState.TryGetHeader(EventTraceContextPropagator.TraceStateHeaderName, out var fbTs).Should().BeTrue();
            fbTs.Should().Be("rojo=1");
            fallbackWithState.TryGetHeader("x-valid", out var xValid).Should().BeTrue();
            xValid.Should().Be("ok");
            fallbackWithState.CustomHeaders.Should().NotContainKey("x-empty");
            fallbackWithState.CustomHeaders.Keys.Should().OnlyContain(k => !string.IsNullOrWhiteSpace(k));

            explicitAct.TraceStateString = string.Empty;
            var fallbackWithoutState = EventTraceContextPropagator.Inject(EventMetadata.Empty, explicitAct);
            fallbackWithoutState.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out _).Should().BeTrue();
            fallbackWithoutState.TryGetHeader(EventTraceContextPropagator.TraceStateHeaderName, out _).Should().BeFalse();

            var alreadyHasTp = new EventMetadataBuilder().WithHeader(EventTraceContextPropagator.TraceParentHeaderName, "00-11111111111111111111111111111111-1111111111111111-01").Build();
            var preservedTp = EventTraceContextPropagator.Inject(alreadyHasTp, explicitAct);
            preservedTp.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out var existingTp).Should().BeTrue();
            existingTp.Should().Be("00-11111111111111111111111111111111-1111111111111111-01");

            using var hierAct = new Activity("hier-op").SetIdFormat(ActivityIdFormat.Hierarchical).Start();
            var hierMeta = EventTraceContextPropagator.Inject(EventMetadata.Empty, hierAct);
            hierMeta.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out _).Should().BeFalse();

            using var unstartedW3c = new Activity("unstarted").SetIdFormat(ActivityIdFormat.W3C);
            var unstartedMeta = EventTraceContextPropagator.Inject(EventMetadata.Empty, unstartedW3c);
            unstartedMeta.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out _).Should().BeFalse();
        }
        finally
        {
            DistributedContextPropagator.Current = originalPropagator;
        }
    }

    [Fact]
    public void EventTraceContextPropagator_ExtractEdgeCases_HandlesNullEmptyRemoteAndBaggage()
    {
        var nullCtx = EventTraceContextPropagator.Extract(null);
        nullCtx.HasActivityContext.Should().BeFalse();
        nullCtx.Baggage.Should().BeEmpty();

        var emptyCtx = EventTraceContextPropagator.Extract(EventMetadata.Empty);
        emptyCtx.HasActivityContext.Should().BeFalse();
        emptyCtx.Baggage.Should().BeEmpty();

        var noTraceMeta = new EventMetadataBuilder().WithHeader("x-unrelated", "value").Build();
        var noTraceCtx = EventTraceContextPropagator.Extract(noTraceMeta);
        noTraceCtx.HasActivityContext.Should().BeFalse();
        noTraceCtx.Baggage.Should().BeEmpty();

        var traceId = ActivityTraceId.CreateRandom();
        var spanId = ActivitySpanId.CreateRandom();
        string tp = $"00-{traceId.ToHexString()}-{spanId.ToHexString()}-01";
        var fullMeta = new EventMetadataBuilder()
            .WithHeader(EventTraceContextPropagator.TraceParentHeaderName, tp)
            .WithHeader(EventTraceContextPropagator.TraceStateHeaderName, "vendor=test")
            .WithHeader(EventTraceContextPropagator.BaggageHeaderName, "tenant=acme,tier=pro")
            .Build();

        var extracted = EventTraceContextPropagator.Extract(fullMeta);
        extracted.HasActivityContext.Should().BeTrue();
        extracted.ActivityContext.IsRemote.Should().BeTrue();
        extracted.ActivityContext.TraceId.Should().Be(traceId);
        extracted.ActivityContext.SpanId.Should().Be(spanId);
        extracted.ActivityContext.TraceState.Should().Be("vendor=test");
        extracted.Baggage.Should().Contain(kvp => kvp.Key == "tenant" && kvp.Value == "acme");
        extracted.Baggage.Should().Contain(kvp => kvp.Key == "tier" && kvp.Value == "pro");
    }

    private sealed class TrackingSynchronizationContext : SynchronizationContext
    {
        public int PostCount { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            PostCount++;
            base.Post(d, state);
        }
    }

    private sealed class FilteringTestPropagator : DistributedContextPropagator
    {
        public override IReadOnlyCollection<string> Fields { get; } = ["traceparent", "tracestate", "baggage"];

        public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter)
        {
            if (setter is null) return;
            setter(carrier, string.Empty, "ignored-empty-key");
            setter(carrier, "   ", "ignored-ws-key");
            setter(carrier, "x-empty", string.Empty);
            setter(carrier, "x-valid", "ok");
        }

        public override void ExtractTraceIdAndState(object? carrier, PropagatorGetterCallback? getter, out string? traceId, out string? traceState)
        {
            traceId = null;
            traceState = null;
        }

        public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(object? carrier, PropagatorGetterCallback? getter) => null;
    }

    private sealed class HeaderInspectingHandler(Action<string?> onHeader) : IEventHandler<PaymentSettledEvent>
    {
        public ValueTask HandleAsync(PaymentSettledEvent eventInstance, CancellationToken cancellationToken = default)
        {
            string? tp = null;
            EventContext.Metadata?.TryGetHeader("traceparent", out tp);
            onHeader(tp);
            return ValueTask.CompletedTask;
        }
    }
}
