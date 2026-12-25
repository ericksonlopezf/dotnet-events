// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Exceptions;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Registry;
using Xunit;

namespace EricksonLopez.Events.UnitTests;

[Trait("Category", "Unit")]
public sealed class ContractsMutationGapTests
{
    private sealed class DummyEvent : IEvent
    {
        public EventId Id { get; init; } = EventId.New();
        public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
    }

    private sealed class DummyPublisher : IEventPublisher
    {
        public IEvent? LastPublished { get; private set; }
        public CancellationToken LastToken { get; private set; }

        public ValueTask PublishAsync<TEvent>(TEvent eventInstance, CancellationToken cancellationToken = default)
            where TEvent : IEvent
        {
            LastPublished = eventInstance;
            LastToken = cancellationToken;
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task IEventPublisher_PublishEnvelopeAsync_DefaultImplementation_GuardsNullAndDelegates()
    {
        IEventPublisher publisher = new DummyPublisher();

        // 1. Guard against null envelope
        Func<Task> actNull = async () => await publisher.PublishEnvelopeAsync<DummyEvent>(null!);
        await actNull.Should().ThrowAsync<ArgumentNullException>();

        // 2. Delegate to PublishAsync with envelope.Payload and set ambient EventContext
        var dummy = new DummyEvent();
        var envelope = EventEnvelope.Create(dummy, EventMetadata.Empty);

        using var cts = new CancellationTokenSource();
        await publisher.PublishEnvelopeAsync(envelope, cts.Token);

        var dummyPub = (DummyPublisher)publisher;
        dummyPub.LastPublished.Should().BeSameAs(dummy);
        dummyPub.LastToken.Should().Be(cts.Token);
    }

    [Fact]
    public void EventContext_Scope_Dispose_IsIdempotent()
    {
        var dummy1 = new DummyEvent();
        var dummy2 = new DummyEvent();
        var env1 = EventEnvelope.Create(dummy1, EventMetadata.Empty);
        var env2 = EventEnvelope.Create(dummy2, EventMetadata.Empty);

        using (EventContext.SetCurrent(env1))
        {
            EventContext.Current.Should().BeSameAs(env1);

            var innerScope = EventContext.SetCurrent(env2);
            EventContext.Current.Should().BeSameAs(env2);

            innerScope.Dispose();
            EventContext.Current.Should().BeSameAs(env1);

            // Calling Dispose a second time must NOT re-apply or mutate current context
            innerScope.Dispose();
            EventContext.Current.Should().BeSameAs(env1);
        }

        EventContext.Current.Should().BeNull();
    }

    private sealed class DummyTracker : IEventExecutionTracker
    {
        public bool IsCompleted(EventId eventId, Type handlerType) => false;
        public void MarkCompleted(EventId eventId, Type handlerType) { }
    }

    [Fact]
    public void EventContext_TrackerScope_Dispose_IsIdempotent()
    {
        var tracker1 = new DummyTracker();
        var tracker2 = new DummyTracker();

        using (EventContext.SetExecutionTracker(tracker1))
        {
            EventContext.ExecutionTracker.Should().BeSameAs(tracker1);

            var innerScope = EventContext.SetExecutionTracker(tracker2);
            EventContext.ExecutionTracker.Should().BeSameAs(tracker2);

            innerScope.Dispose();
            EventContext.ExecutionTracker.Should().BeSameAs(tracker1);

            // Second dispose must be a no-op
            innerScope.Dispose();
            EventContext.ExecutionTracker.Should().BeSameAs(tracker1);
        }

        EventContext.ExecutionTracker.Should().BeNull();
    }

    [Fact]
    public void EventType_GetHashCode_DistinguishesValuesAndHandlesDefault()
    {
        var t1 = EventType.From("orders.created");
        var t2 = EventType.From("orders.cancelled");
        EventType defaultType = default;

        t1.GetHashCode().Should().NotBe(t2.GetHashCode());
        t1.GetHashCode().Should().NotBe(defaultType.GetHashCode());
        defaultType.GetHashCode().Should().Be(string.GetHashCode(string.Empty, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TenantId_FromGuid_ExplicitCast_And_ToString_Behaviors()
    {
        var guid = Guid.NewGuid();
        var tidFromGuid = TenantId.From(guid);
        var tidFromCast = (TenantId)guid;

        tidFromGuid.Value.Should().Be(guid.ToString("D"));
        tidFromCast.Value.Should().Be(guid.ToString("D"));
        tidFromGuid.ToString().Should().Be(guid.ToString("D"));

        TenantId empty = default;
        empty.ToString().Should().Be(string.Empty);
    }

    [Fact]
    public void TenantId_Equality_And_Comparison_WithEmptyAndNonEmpty()
    {
        var nonEmpty = TenantId.From("tenant-1");
        TenantId empty = default;
        TenantId explicitEmpty = TenantId.From("");

        // Equality
        nonEmpty.Equals(empty).Should().BeFalse();
        empty.Equals(nonEmpty).Should().BeFalse();
        empty.Equals(explicitEmpty).Should().BeTrue();

        // GetHashCode
        nonEmpty.GetHashCode().Should().NotBe(0);
        empty.GetHashCode().Should().Be(0);

        // Comparisons
        (nonEmpty.CompareTo(empty) > 0).Should().BeTrue();
        (empty.CompareTo(nonEmpty) < 0).Should().BeTrue();
        (empty.CompareTo(explicitEmpty) == 0).Should().BeTrue();
    }

    [Fact]
    public void EventMetadata_Equals_DistinguishesSameKeyCountWithDifferentValues()
    {
        var meta1 = EventMetadata.Create(
            CorrelationId.From("c1"),
            CausationId.From("ca1"),
            TenantId.From("t1"),
            "src",
            "json",
            new Dictionary<string, string> { ["key1"] = "val1" });

        var meta2 = EventMetadata.Create(
            CorrelationId.From("c1"),
            CausationId.From("ca1"),
            TenantId.From("t1"),
            "src",
            "json",
            new Dictionary<string, string> { ["key1"] = "val2" });

        meta1.Equals(meta2).Should().BeFalse();
        meta2.Equals(meta1).Should().BeFalse();
    }

    [EventName("gap.sourced")]
    [EventVersion(2)]
    [EventSource("https://source.example.com/events")]
    private sealed record SourcedGapEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    private sealed class YieldingPublisher : IEventPublisher
    {
        public async ValueTask PublishAsync<TEvent>(TEvent eventInstance, CancellationToken cancellationToken = default)
            where TEvent : IEvent
        {
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class TrackingSyncContext : SynchronizationContext
    {
        public int PostCount { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            PostCount++;
            base.Post(d, state);
        }
    }

    [Fact]
    public async Task IEventPublisher_DefaultPublishEnvelopeAsync_DoesNotCaptureSynchronizationContext()
    {
        var tracking = new TrackingSyncContext();
        var postCount = await RunWithTrackingSyncAsync(tracking, () =>
        {
            IEventPublisher pub = new YieldingPublisher();
            var env = EventEnvelope.Create(new DummyEvent(), EventMetadata.Empty);
            return pub.PublishEnvelopeAsync(env);
        });
        postCount.Should().Be(0);
    }

    private static async Task<int> RunWithTrackingSyncAsync(TrackingSyncContext tracking, Func<ValueTask> action)
    {
        var prev = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(tracking);
            await action().ConfigureAwait(false);
            return tracking.PostCount;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prev);
        }
    }

    [Fact]
    public void EventContext_OutOfOrderScopeDisposalAndNullHandlerTypeGuards_AreEnforced()
    {
        var env1 = EventEnvelope.Create(new DummyEvent(), EventMetadata.Empty);
        var env2 = EventEnvelope.Create(new DummyEvent(), EventMetadata.Empty);
        var s1 = EventContext.SetCurrent(env1);
        var s2 = EventContext.SetCurrent(env2);
        s1.Dispose(); // Disposing outer scope while inner is active must NOT revert s_current
        EventContext.Current.Should().BeSameAs(env2);
        s2.Dispose();
        EventContext.Current.Should().BeSameAs(env1);
        EventContext.Clear();
        EventContext.Current.Should().BeNull();

        var t1 = new DummyTracker();
        var t2 = new DummyTracker();
        var ts1 = EventContext.SetExecutionTracker(t1);
        var ts2 = EventContext.SetExecutionTracker(t2);
        ts1.Dispose();
        EventContext.ExecutionTracker.Should().BeSameAs(t2);
        ts2.Dispose();
        EventContext.ExecutionTracker.Should().BeSameAs(t1);
        EventContext.Clear();
        EventContext.ExecutionTracker.Should().BeNull();

        Action actIsCompleted = () => EventContext.IsHandlerCompleted(EventId.New(), null!);
        actIsCompleted.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("handlerType");

        Action actMark = () => EventContext.MarkHandlerCompleted(EventId.New(), null!);
        actMark.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("handlerType");

        using (EventContext.SetExecutionTracker(t1))
        {
            EventContext.IsHandlerCompleted(EventId.Empty, typeof(DummyEvent)).Should().BeFalse();
            EventContext.MarkHandlerCompleted(EventId.Empty, typeof(DummyEvent));
        }
    }

    [Fact]
    public void EventEnvelope_AndEventTypeNotFoundException_ValidateInvariantsAndSourcePropagation()
    {
        var sourcedEv = new SourcedGapEvent(EventId.New(), DateTimeOffset.UtcNow);
        var envWithSource = EventEnvelope.Create(sourcedEv);
        envWithSource.Metadata.Source.Should().Be("https://source.example.com/events");

        var envExplicitSource = EventEnvelope.Create(sourcedEv, new EventMetadataBuilder().WithSource("custom").Build());
        envExplicitSource.Metadata.Source.Should().Be("custom");

        Action emptyTypeInit = () => _ = envWithSource with { Type = EventType.Empty };
        emptyTypeInit.Should().ThrowExactly<ArgumentException>().Which.Message.Should().Contain("empty");

        Action uninitVerInit = () => _ = envWithSource with { Version = default };
        uninitVerInit.Should().ThrowExactly<ArgumentException>().Which.Message.Should().Contain("uninitialized");

        Action nullPayloadInit = () => _ = envWithSource with { Payload = null! };
        nullPayloadInit.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("Payload");

        Action nullPayloadCtor = () => _ = new EventEnvelope<DummyEvent>(null!);
        nullPayloadCtor.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("payload");

        var notFound = new EventTypeNotFoundException(EventType.From("evt.missing"), "missing", new InvalidOperationException("inner"));
        notFound.EventType.Value.Should().Be("evt.missing");
        notFound.Message.Should().Be("missing");
        notFound.InnerException.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public void StronglyTypedIdentifiers_TryFormatTryParseBoundaryControlsAndFactories_KillAllMutants()
    {
        // CausationId
        CausationId.From(EventId.Empty).Should().Be(CausationId.Empty);
        CausationId.From(Guid.Empty).Should().Be(CausationId.Empty);
        var sampleGuid = Guid.NewGuid();
        CausationId.From(EventId.From(sampleGuid)).Value.Should().Be(sampleGuid.ToString());
        CausationId.From(sampleGuid).Value.Should().Be(sampleGuid.ToString("D"));

        var cid = CausationId.From("caus-abc");
        Span<char> smallChars = stackalloc char[3];
        cid.TryFormat(smallChars, out int cw, default, null).Should().BeFalse();
        cw.Should().Be(0);
        Span<char> okChars = stackalloc char[16];
        cid.TryFormat(okChars, out cw, default, null).Should().BeTrue();
        new string(okChars[..cw]).Should().Be("caus-abc");

        Span<byte> smallBytes = stackalloc byte[3];
        ((IUtf8SpanFormattable)cid).TryFormat(smallBytes, out int bw, default, null).Should().BeFalse();
        bw.Should().Be(0);
        Span<byte> okBytes = stackalloc byte[16];
        ((IUtf8SpanFormattable)cid).TryFormat(okBytes, out bw, default, null).Should().BeTrue();
        Encoding.UTF8.GetString(okBytes[..bw]).Should().Be("caus-abc");

        CausationId.TryParse("ok space", null, out var parsedCausSpace).Should().BeTrue();
        parsedCausSpace.Value.Should().Be("ok space");
        CausationId.TryParse("bad\x1Fid", null, out _).Should().BeFalse();
        CausationId.TryParse("bad\x7Fid", null, out _).Should().BeFalse();
        CausationId.TryParse("bad\x1Fid".AsSpan(), null, out _).Should().BeFalse();
        CausationId.TryParse("bad\x7Fid".AsSpan(), null, out _).Should().BeFalse();
        CausationId.TryParse(ReadOnlySpan<char>.Empty, null, out var emptySpanCaus).Should().BeTrue();
        emptySpanCaus.Should().Be(CausationId.Empty);
        CausationId.TryParse("span-caus".AsSpan(), null, out var validSpanCaus).Should().BeTrue();
        validSpanCaus.Value.Should().Be("span-caus");

        // CorrelationId
        var fixedNow = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
        CorrelationId.New().IsEmpty.Should().BeFalse();
        CorrelationId.New(fixedNow).IsEmpty.Should().BeFalse();
        CorrelationId.New(TimeProvider.System).IsEmpty.Should().BeFalse();
        CorrelationId.From(sampleGuid).Value.Should().Be(sampleGuid.ToString("D"));
        CorrelationId.From(Guid.Empty).Value.Should().Be(Guid.Empty.ToString("D"));

        var cor = CorrelationId.From("corr-xyz");
        cor.TryFormat(smallChars, out int corw, default, null).Should().BeFalse();
        corw.Should().Be(0);
        cor.TryFormat(okChars, out corw, default, null).Should().BeTrue();
        ((IUtf8SpanFormattable)cor).TryFormat(smallBytes, out int corbw, default, null).Should().BeFalse();
        corbw.Should().Be(0);
        ((IUtf8SpanFormattable)cor).TryFormat(okBytes, out corbw, default, null).Should().BeTrue();

        CorrelationId.TryParse("ok space", null, out _).Should().BeTrue();
        CorrelationId.TryParse("bad\x1Fid", null, out _).Should().BeFalse();
        CorrelationId.TryParse("bad\x7Fid", null, out _).Should().BeFalse();
        CorrelationId.TryParse("bad\x1Fid".AsSpan(), null, out _).Should().BeFalse();
        CorrelationId.TryParse("bad\x7Fid".AsSpan(), null, out _).Should().BeFalse();
        CorrelationId.TryParse(ReadOnlySpan<char>.Empty, null, out var emptyCorSpan).Should().BeTrue();
        emptyCorSpan.Should().Be(CorrelationId.Empty);
        CorrelationId.TryParse("span-cor".AsSpan(), null, out var validCorSpan).Should().BeTrue();
        validCorSpan.Value.Should().Be("span-cor");

        // EventType
        var et = EventType.From("order.paid");
        et.TryFormat(smallChars, out int etw, default, null).Should().BeFalse();
        etw.Should().Be(0);
        et.TryFormat(okChars, out etw, default, null).Should().BeTrue();
        ((IUtf8SpanFormattable)et).TryFormat(smallBytes, out int etbw, default, null).Should().BeFalse();
        etbw.Should().Be(0);
        ((IUtf8SpanFormattable)et).TryFormat(okBytes, out etbw, default, null).Should().BeTrue();

        EventType.TryParse("valid type", null, out _).Should().BeTrue();
        EventType.TryParse("bad\x1Ft", null, out _).Should().BeFalse();
        EventType.TryParse("bad\x7Ft", null, out _).Should().BeFalse();
        EventType.TryParse("   ".AsSpan(), null, out _).Should().BeFalse();
        EventType.TryParse("bad\x1Ft".AsSpan(), null, out _).Should().BeFalse();
        EventType.TryParse("bad\x7Ft".AsSpan(), null, out _).Should().BeFalse();
        EventType.TryParse(" span.type ".AsSpan(), null, out var spanEt).Should().BeTrue();
        spanEt.Value.Should().Be("span.type");

        // TenantId
        TenantId.From(Guid.Empty).Should().Be(TenantId.Empty);
        TenantId.TryParse("  ", out var wsTenant).Should().BeTrue();
        wsTenant.Should().Be(TenantId.Empty);
        TenantId.TryParse("t space", out _).Should().BeTrue();
        TenantId.TryParse("bad\x1Ft", out _).Should().BeFalse();
        TenantId.TryParse("bad\x7Ft", out _).Should().BeFalse();
        TenantId.TryParse("  ".AsSpan(), null, out var wsSpanTenant).Should().BeTrue();
        wsSpanTenant.Should().Be(TenantId.Empty);
        TenantId.TryParse("bad\x1Ft".AsSpan(), null, out _).Should().BeFalse();
        TenantId.TryParse("bad\x7Ft".AsSpan(), null, out _).Should().BeFalse();
        TenantId.TryParse(" t-span ".AsSpan(), null, out var validSpanTenant).Should().BeTrue();
        validSpanTenant.Value.Should().Be("t-span");

        // EventVersion
        var evVer = EventVersion.From(42);
        evVer.ToString("D", CultureInfo.InvariantCulture).Should().Be("42");
        evVer.TryFormat(okChars, out int vw, default, CultureInfo.InvariantCulture).Should().BeTrue();
        new string(okChars[..vw]).Should().Be("42");
        ((IUtf8SpanFormattable)evVer).TryFormat(okBytes, out int vbw, default, CultureInfo.InvariantCulture).Should().BeTrue();
        Encoding.UTF8.GetString(okBytes[..vbw]).Should().Be("42");
        EventVersion.TryParse("   ", null, out _).Should().BeFalse();
        EventVersion.TryParse("0", null, out _).Should().BeFalse();
        EventVersion.TryParse("   ".AsSpan(), null, out _).Should().BeFalse();
        EventVersion.TryParse("0".AsSpan(), null, out _).Should().BeFalse();
        EventVersion.TryParse("7".AsSpan(), null, out var parsedVerSpan).Should().BeTrue();
        parsedVerSpan.Value.Should().Be(7u);

        // UuidV7Generator
        Action nullTp = () => UuidV7Generator.Create((TimeProvider)null!);
        nullTp.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("timeProvider");
        Action ctrlErr = () => _ = CorrelationId.From("a\x01b");
        ctrlErr.Should().ThrowExactly<ArgumentException>().Which.Message.Should().Contain("control character");
    }

    [Fact]
    public void EventMetadata_AndBuilder_ChildPropagationHeadersLimitsAndHashCode_AreCovered()
    {
        var gid = Guid.NewGuid();
        var builder = new EventMetadataBuilder()
            .WithCorrelationId(gid)
            .WithCausationId(EventId.From(gid))
            .WithCausationId(gid)
            .WithTenantId(gid)
            .WithSource(string.Empty)
            .WithContentType(string.Empty);
        var builtEmptySrc = builder.Build();
        builtEmptySrc.Source.Should().Be(string.Empty);
        builtEmptySrc.ContentType.Should().Be(string.Empty);
        builtEmptySrc.CorrelationId.Value.Should().Be(gid.ToString("D"));
        builtEmptySrc.CausationId.Value.Should().Be(gid.ToString("D"));
        builtEmptySrc.TenantId.Value.Should().Be(gid.ToString("D"));
        builtEmptySrc.CustomHeaders.Should().BeEmpty();

        // Exact MaxCustomHeaders (1024) boundary + overwrite existing key + overflow
        var maxBuilder = new EventMetadataBuilder();
        var maxDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < EventMetadata.MaxCustomHeaders; i++)
        {
            maxBuilder.WithHeader($"k-{i}", $"v-{i}");
            maxDict[$"k-{i}"] = $"v-{i}";
        }
        maxBuilder.WithHeader("K-0", "updated"); // Overwrite existing key at cap must succeed
        Action overMaxBuilder = () => maxBuilder.WithHeader("extra-over-cap", "v");
        overMaxBuilder.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.Message.Should().Contain(EventMetadata.MaxCustomHeaders.ToString(CultureInfo.InvariantCulture));

        var maxMeta = EventMetadata.Create(customHeaders: maxDict);
        maxMeta.CustomHeaders.Should().HaveCount(EventMetadata.MaxCustomHeaders);
        maxDict["over-cap"] = "x";
        Action overMaxDirect = () => EventMetadata.Create(customHeaders: maxDict);
        overMaxDirect.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.Message.Should().Contain(EventMetadata.MaxCustomHeaders.ToString(CultureInfo.InvariantCulture));

        // Null value in FrozenDictionary header normalization & NUL character rejection
        var frozenWithNull = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["n"] = null }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        var normFromFrozen = EventMetadata.Create(customHeaders: frozenWithNull!);
        normFromFrozen.CustomHeaders["n"].Should().BeEmpty();

        Action nulCharHeader = () => EventMetadata.ValidateHeaderEntry("k", "abc\0def");
        nulCharHeader.Should().ThrowExactly<ArgumentException>().Which.Message.Should().Contain("NUL");

        // CreateChildFrom branches
        Action nullParent = () => EventMetadata.CreateChildFrom(null!);
        nullParent.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("parent");

        var evWithEmptyId = EventEnvelope.Create(new DummyEvent { Id = EventId.Empty });
        var childFromEmptyIdParent = EventMetadata.CreateChildFrom(evWithEmptyId);
        childFromEmptyIdParent.CorrelationId.Should().Be(CorrelationId.Empty);
        childFromEmptyIdParent.CausationId.Should().Be(CausationId.Empty);

        var parentWithHeaders = EventEnvelope.Create(
            new DummyEvent(),
            new EventMetadataBuilder()
                .WithHeader("originalceid", "drop-me")
                .WithHeader("x-keep", "yes")
                .Build());
        var childFilteredDefault = EventMetadata.CreateChildFrom(parentWithHeaders);
        childFilteredDefault.CorrelationId.Value.Should().Be(parentWithHeaders.Id.ToString());
        childFilteredDefault.CausationId.Value.Should().Be(parentWithHeaders.Id.ToString());
        childFilteredDefault.CustomHeaders.Should().ContainKey("x-keep").And.NotContainKey("originalceid");

        var childCustomFilter = EventMetadata.CreateChildFrom(parentWithHeaders, static k => k == "originalceid");
        childCustomFilter.CustomHeaders.Should().ContainKey("originalceid").And.NotContainKey("x-keep");

        // GetHashCode sensitivity across CorrelationId, CausationId, TenantId, Source, ContentType, and header values
        var mBase = EventMetadata.Create(CorrelationId.From("c1"), CausationId.From("ca1"), TenantId.From("t1"), "s1", "ct1", new Dictionary<string, string> { ["a"] = "1" });
        mBase.GetHashCode().Should().NotBe((mBase with { CorrelationId = CorrelationId.From("c2") }).GetHashCode());
        mBase.GetHashCode().Should().NotBe((mBase with { CausationId = CausationId.From("ca2") }).GetHashCode());
        mBase.GetHashCode().Should().NotBe((mBase with { TenantId = TenantId.From("t2") }).GetHashCode());
        mBase.GetHashCode().Should().NotBe((mBase with { Source = "s2" }).GetHashCode());
        mBase.GetHashCode().Should().NotBe((mBase with { ContentType = "ct2" }).GetHashCode());
        mBase.GetHashCode().Should().NotBe(EventMetadata.Create(CorrelationId.From("c1"), CausationId.From("ca1"), TenantId.From("t1"), "s1", "ct1", new Dictionary<string, string> { ["a"] = "2" }).GetHashCode());
    }

    [Fact]
    public void EventTypeRegistry_AndStaticRegistry_ConflictVersionResolutionAndNullGuards_AreCovered()
    {
        Action nullList = () => _ = new EventTypeRegistry(new EventTypeDescriptor[] { null! });
        nullList.Should().ThrowExactly<ArgumentNullException>();

        var d1 = new EventTypeDescriptor(typeof(DummyEvent), EventType.From("evt.x"), EventVersion.From(1), null);
        var d2Conflict = new EventTypeDescriptor(typeof(SourcedGapEvent), EventType.From("evt.x"), EventVersion.From(1), null);
        Action conflict = () => _ = new EventTypeRegistry([d1, d2Conflict]);
        conflict.Should().ThrowExactly<InvalidOperationException>().Which.Message.Should().Contain("Conflicting CLR types");

        var dV2 = new EventTypeDescriptor(typeof(SourcedGapEvent), EventType.From("evt.x"), EventVersion.From(2), null);
        var regAscending = new EventTypeRegistry([d1, dV2]);
        regAscending.TryGetDescriptor(EventType.From("evt.x"), out var latestAsc).Should().BeTrue();
        latestAsc!.Version.Value.Should().Be(2u);

        var regDescending = new EventTypeRegistry([dV2, d1]);
        regDescending.TryGetDescriptor(EventType.From("evt.x"), out var latestDesc).Should().BeTrue();
        latestDesc!.Version.Value.Should().Be(2u);

        Action nullRegStatic = () => StaticEventTypeRegistry.SetCurrent(null!, allowOverride: true);
        nullRegStatic.Should().ThrowExactly<ArgumentNullException>();

        Action nullTryInit = () => StaticEventTypeRegistry.TryInitialize(null!);
        nullTryInit.Should().ThrowExactly<ArgumentNullException>();

        Action nullBuildType = () => new EventTypeRegistryBuilder().Register((EventTypeDescriptor)null!);
        nullBuildType.Should().ThrowExactly<ArgumentNullException>();

        try
        {
            StaticEventTypeRegistry.Reset();
            StaticEventTypeRegistry.TryInitialize(regAscending).Should().BeTrue();
            StaticEventTypeRegistry.TryInitialize(regDescending).Should().BeFalse();
            StaticEventTypeRegistry.Current.Should().BeSameAs(regAscending);
        }
        finally
        {
            StaticEventTypeRegistry.Reset();
        }
    }

    private sealed class TrackingFormatProvider : IFormatProvider
    {
        public int Calls { get; private set; }

        public object? GetFormat(Type? formatType)
        {
            Calls++;
            return CultureInfo.InvariantCulture.GetFormat(formatType);
        }
    }

    [Fact]
    public void Contracts_MetadataSourceCtSpanBoundariesAndRegistryTieBreak_KillRemainingMutants()
    {
        // 1. EventMetadata & EventMetadataBuilder WithSource / WithContentType control chars and null
        Action badBuilderSrc = () => new EventMetadataBuilder().WithSource("bad\x01src");
        badBuilderSrc.Should().ThrowExactly<ArgumentException>();
        Action badBuilderCt = () => new EventMetadataBuilder().WithContentType("bad\x01ct");
        badBuilderCt.Should().ThrowExactly<ArgumentException>();
        new EventMetadataBuilder().WithSource(null).Build().Source.Should().BeNull();
        new EventMetadataBuilder().WithContentType(null).Build().ContentType.Should().BeNull();

        var mBase = EventMetadata.Empty;
        Action badPropSrc = () => _ = mBase with { Source = "bad\x01src" };
        badPropSrc.Should().ThrowExactly<ArgumentException>();
        Action badPropCt = () => _ = mBase with { ContentType = "bad\x01ct" };
        badPropCt.Should().ThrowExactly<ArgumentException>();
        (mBase with { Source = null }).Source.Should().BeNull();
        (mBase with { Source = string.Empty }).Source.Should().Be(string.Empty);
        (mBase with { ContentType = null }).ContentType.Should().BeNull();
        (mBase with { ContentType = string.Empty }).ContentType.Should().Be(string.Empty);

        // 2. Span TryParse with space (0x20 valid vs <= 0x20 mutation) + TenantId.TryFormat
        CausationId.TryParse("ok space".AsSpan(), null, out var cSpanSpace).Should().BeTrue();
        cSpanSpace.Value.Should().Be("ok space");
        CorrelationId.TryParse("ok space".AsSpan(), null, out var corSpanSpace).Should().BeTrue();
        corSpanSpace.Value.Should().Be("ok space");
        EventType.TryParse("ok space".AsSpan(), null, out var etSpanSpace).Should().BeTrue();
        etSpanSpace.Value.Should().Be("ok space");
        TenantId.TryParse("ok space".AsSpan(), null, out var tSpanSpace).Should().BeTrue();
        tSpanSpace.Value.Should().Be("ok space");

        var tid = TenantId.From("tenant-fmt");
        Span<char> smallC = stackalloc char[3];
        tid.TryFormat(smallC, out _, default, null).Should().BeFalse();
        Span<char> okC = stackalloc char[16];
        tid.TryFormat(okC, out int tcw, default, null).Should().BeTrue();
        new string(okC[..tcw]).Should().Be("tenant-fmt");
        Span<byte> smallB = stackalloc byte[3];
        ((IUtf8SpanFormattable)tid).TryFormat(smallB, out _, default, null).Should().BeFalse();
        Span<byte> okB = stackalloc byte[16];
        ((IUtf8SpanFormattable)tid).TryFormat(okB, out int tbw, default, null).Should().BeTrue();
        Encoding.UTF8.GetString(okB[..tbw]).Should().Be("tenant-fmt");

        // 3. EventVersion Parse(ReadOnlySpan<char>) & custom IFormatProvider forwarding
        var frCulture = new CultureInfo("fr-FR");
        var vBig = EventVersion.From(1234);
        var invStr = vBig.ToString("N0", CultureInfo.InvariantCulture);
        var frStr = vBig.ToString("N0", frCulture);
        frStr.Should().NotBe(invStr);
        vBig.TryFormat(okC, out int vcw, "N0", frCulture).Should().BeTrue();
        new string(okC[..vcw]).Should().Be(frStr);
        ((IUtf8SpanFormattable)vBig).TryFormat(okB, out int vbw, "N0", frCulture).Should().BeTrue();
        Encoding.UTF8.GetString(okB[..vbw]).Should().Be(frStr);

        var spy = new TrackingFormatProvider();
        EventVersion.Parse("12", spy).Value.Should().Be(12u);
        int c1 = spy.Calls; c1.Should().BeGreaterThan(0);
        EventVersion.Parse("13".AsSpan(), spy).Value.Should().Be(13u);
        int c2 = spy.Calls; c2.Should().BeGreaterThan(c1);
        EventVersion.TryParse("14", spy, out var v14).Should().BeTrue();
        v14.Value.Should().Be(14u);
        int c3 = spy.Calls; c3.Should().BeGreaterThan(c2);
        EventVersion.TryParse("15".AsSpan(), spy, out var v15).Should().BeTrue();
        v15.Value.Should().Be(15u);
        spy.Calls.Should().BeGreaterThan(c3);

        Action parseSpanEmpty = () => EventVersion.Parse("   ".AsSpan(), null);
        parseSpanEmpty.Should().ThrowExactly<ArgumentException>();
        Action parseSpanZero = () => EventVersion.Parse("0".AsSpan(), null);
        parseSpanZero.Should().ThrowExactly<ArgumentOutOfRangeException>();

        // 4. EventMetadata.CreateChildFrom, WithHeaders boundaries, NUL at index 0, FrozenDictionary preservation
        var parentWithCorrAndEmptyId = EventEnvelope.Create(
            new DummyEvent { Id = EventId.Empty },
            new EventMetadataBuilder().WithCorrelationId("keep-corr").WithCausationId("keep-caus").Build());
        var childPreserved = EventMetadata.CreateChildFrom(parentWithCorrAndEmptyId);
        childPreserved.CorrelationId.Value.Should().Be("keep-corr");
        childPreserved.CausationId.Value.Should().Be("keep-caus");
        childPreserved.CustomHeaders.Should().BeEmpty();

        var maxDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < EventMetadata.MaxCustomHeaders; i++)
        {
            maxDict[$"h-{i}"] = $"v-{i}";
        }
        var withExactCap = EventMetadata.Create(customHeaders: maxDict).WithHeader("H-0", "updated");
        withExactCap.CustomHeaders.Should().HaveCount(EventMetadata.MaxCustomHeaders);
        Action withOverCap = () => withExactCap.WithHeader("h-over", "x");
        withOverCap.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.Message.Should().Contain("8192");

        Action nulAtZero = () => EventMetadata.ValidateHeaderEntry("k", "\0");
        nulAtZero.Should().ThrowExactly<ArgumentException>();

        var cleanFrozen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["x"] = "y" }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        var preservedFrozen = EventMetadata.Create(customHeaders: cleanFrozen);
        ReferenceEquals(preservedFrozen.CustomHeaders, cleanFrozen).Should().BeTrue();

        var badFrozen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["bad\x01k"] = "y" }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        Action badFrozenAct = () => EventMetadata.Create(customHeaders: badFrozen);
        badFrozenAct.Should().ThrowExactly<ArgumentException>();

        // 5. EventTypeRegistry same-version first-wins tie-break & Register<TEvent>()
        var dFirst = new EventTypeDescriptor(typeof(DummyEvent), EventType.From("tie.evt"), EventVersion.V1, "src1");
        var dSecond = new EventTypeDescriptor(typeof(DummyEvent), EventType.From("tie.evt"), EventVersion.V1, "src2");
        var tieReg = new EventTypeRegistry([dFirst, dSecond]);
        tieReg.TryGetDescriptor(EventType.From("tie.evt"), out var tieWinner).Should().BeTrue();
        ReferenceEquals(tieWinner, dFirst).Should().BeTrue();

        var attrReg = new EventTypeRegistryBuilder().Register<SourcedGapEvent>().Build();
        attrReg.TryGetDescriptor(EventType.From("gap.sourced"), EventVersion.From(2), out var attrDesc).Should().BeTrue();
        attrDesc!.Source.Should().Be("https://source.example.com/events");
    }

    [Fact]
    public void Contracts_MultiHeaderChildOrderIndependentHashAndFreeze_KillRemainingMutants()
    {
        // 1. EventVersion.Parse(ReadOnlySpan<char>) exact exception message
        Action badSpanVer = () => EventVersion.Parse("   ".AsSpan());
        badSpanVer.Should().ThrowExactly<ArgumentException>()
            .Which.Message.Should().Contain("Version span cannot be empty or whitespace.");

        // 2. EventMetadata.CreateChild preserving multiple headers (kills ??= -> = mutation)
        var parentHeaders = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["x-custom-one"] = "val-1",
            ["x-custom-two"] = "val-2",
        };
        var parentMeta = EventMetadata.Create(
            correlationId: CorrelationId.From("corr-1"),
            customHeaders: parentHeaders);
        var parentEnvelope = new EventEnvelope<DummyEvent>(new DummyEvent(), parentMeta);
        var childMeta = EventMetadata.CreateChildFrom(parentEnvelope);
        childMeta.CustomHeaders.Should().HaveCount(2);
        childMeta.CustomHeaders["x-custom-one"].Should().Be("val-1");
        childMeta.CustomHeaders["x-custom-two"].Should().Be("val-2");

        // 3. NormalizeHeaders validation on plain Dictionary (non-FrozenDictionary path)
        var badPlainDict = new Dictionary<string, string>(StringComparer.Ordinal) { ["bad\x01key"] = "v" };
        Action badPlainAct = () => EventMetadata.Create(customHeaders: badPlainDict);
        badPlainAct.Should().ThrowExactly<ArgumentException>();

        // 4. EventMetadata.GetHashCode() order-independence and header-count sensitivity
        var mOrderA = EventMetadata.Create(customHeaders: new Dictionary<string, string> { ["k1"] = "v1", ["k2"] = "v2" });
        var mOrderB = EventMetadata.Create(customHeaders: new Dictionary<string, string> { ["k2"] = "v2", ["k1"] = "v1" });
        mOrderA.GetHashCode().Should().Be(mOrderB.GetHashCode());
        mOrderA.GetHashCode().Should().NotBe(EventMetadata.Empty.GetHashCode());

        // 5. StaticEventTypeRegistry.Freeze() contract & clean reflection teardown for test isolation
        var frozenField = typeof(StaticEventTypeRegistry).GetField("s_isFrozen", BindingFlags.NonPublic | BindingFlags.Static)!;
        try
        {
            StaticEventTypeRegistry.Reset();
            StaticEventTypeRegistry.IsFrozen.Should().BeFalse();
            StaticEventTypeRegistry.Freeze();
            StaticEventTypeRegistry.IsFrozen.Should().BeTrue();

            Action setWhenFrozen = () => StaticEventTypeRegistry.SetCurrent(EventTypeRegistry.Empty, allowOverride: true);
            setWhenFrozen.Should().ThrowExactly<InvalidOperationException>()
                .Which.Message.Should().Contain("StaticEventTypeRegistry is frozen and cannot be modified.");

            Action resetWhenFrozen = () => StaticEventTypeRegistry.Reset();
            resetWhenFrozen.Should().ThrowExactly<InvalidOperationException>()
                .Which.Message.Should().Contain("StaticEventTypeRegistry is frozen and cannot be modified.");

            StaticEventTypeRegistry.TryInitialize(EventTypeRegistry.Empty).Should().BeFalse();
        }
        finally
        {
            frozenField.SetValue(null, false);
            StaticEventTypeRegistry.Reset();
        }
    }
}
