// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Diagnostics;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.UnitTests.Common;
using Xunit;

namespace EricksonLopez.Events.UnitTests.Dispatch;

[Collection("DiagnosticsAndStaticRegistry")]
[Trait("Category", "Unit")]
public sealed class InMemoryEventPublisherAdversarialPreCancellationTests
{
    private static readonly int[] ExpectedExecutedIndices = [0, 1];

    private sealed record AdversarialTestEvent(EventId Id, DateTimeOffset OccurredAt, string Payload) : IEvent;
    private sealed record PriorAmbientEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    private sealed class CountingHandler<TEvent> : IEventHandler<TEvent> where TEvent : IEvent
    {
        private int _executionCount;
        public int ExecutionCount => _executionCount;

        private readonly Action<TEvent, CancellationToken>? _onHandle;

        public CountingHandler(Action<TEvent, CancellationToken>? onHandle = null)
        {
            _onHandle = onHandle;
        }

        public ValueTask HandleAsync(TEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _executionCount);
            _onHandle?.Invoke(@event, cancellationToken);
            return ValueTask.CompletedTask;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(20)]
    public async Task PreCancelledToken_AcrossSubscriberCounts_ThrowsOperationCanceledException_AndInvokesZeroHandlers(int subscriberCount)
    {
        // Arrange
        using var meterScope = new MeterTestScope(EventsDiagnostics.SourceName);
        var publisher = new InMemoryEventPublisher();
        var handlers = new List<CountingHandler<AdversarialTestEvent>>();

        for (int i = 0; i < subscriberCount; i++)
        {
            var handler = new CountingHandler<AdversarialTestEvent>();
            handlers.Add(handler);
            publisher.Subscribe(handler);
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Pre-cancel before entry

        var ev = new AdversarialTestEvent(EventId.New(), DateTimeOffset.UtcNow, $"Data-{subscriberCount}");

        // Act
        Func<Task> act = async () => await publisher.PublishAsync(ev, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();

        foreach (var handler in handlers)
        {
            handler.ExecutionCount.Should().Be(0, "pre-cancellation must prevent any handler from executing");
        }

        // Verify metrics: zero publish metrics recorded
        meterScope.GetLongMeasurementsForEvent("events.published.count", nameof(AdversarialTestEvent))
            .Should().BeEmpty("events.published.count must not be recorded when token is pre-cancelled at entry");

        // Verify EventContext: no residual ambient context leaks
        EventContext.Current.Should().BeNull("EventContext.Current must not leak after pre-cancellation exception");
    }

    [Fact]
    public async Task PreCancelledToken_WithPreExistingAmbientContext_PreservesPriorContextWithoutCorruption()
    {
        // Arrange
        var publisher = new InMemoryEventPublisher();
        for (int i = 0; i < 5; i++)
        {
            publisher.Subscribe(new CountingHandler<AdversarialTestEvent>());
        }

        var priorEvent = new PriorAmbientEvent(EventId.New(), DateTimeOffset.UtcNow);
        var priorEnvelope = EventEnvelope.Create(priorEvent, EventMetadata.Create(
            correlationId: CorrelationId.New(),
            causationId: CausationId.From(EventId.New()),
            tenantId: TenantId.From("tenant-ambient-prior")));

        using var priorScope = EventContext.SetCurrent(priorEnvelope);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ev = new AdversarialTestEvent(EventId.New(), DateTimeOffset.UtcNow, "ShouldNotPublish");

        // Act
        Func<Task> act = async () => await publisher.PublishAsync(ev, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();

        // Prior ambient context must remain intact
        EventContext.Current.Should().NotBeNull();
        EventContext.Current.Should().BeSameAs(priorEnvelope);
        EventContext.TenantId.Should().Be(TenantId.From("tenant-ambient-prior"));
    }

    [Fact]
    public async Task MidExecutionCancellation_VersusEntryCancellation_DivergesCorrectlyOnMetricsAndInvocations()
    {
        // Challenge: compare entry cancellation (0 handlers, 0 metrics) vs mid-execution cancellation (k handlers, 1 metric)
        using var meterScope = new MeterTestScope(EventsDiagnostics.SourceName);
        var publisher = new InMemoryEventPublisher();
        var executedList = new List<int>();

        using var cts = new CancellationTokenSource();

        // 5 handlers: Handler 2 requests cancellation
        for (int i = 0; i < 5; i++)
        {
            int index = i;
            publisher.Subscribe<AdversarialTestEvent>(new CountingHandler<AdversarialTestEvent>((_, _) =>
            {
                executedList.Add(index);
                if (index == 1) // Handler 2 cancels the token mid-stream
                {
                    cts.Cancel();
                }
            }));
        }

        var ev = new AdversarialTestEvent(EventId.New(), DateTimeOffset.UtcNow, "MidCancelEvent");

        // Act
        Func<Task> act = async () => await publisher.PublishAsync(ev, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();

        // Only handler 0 and 1 executed; handlers 2, 3, 4 were aborted by cancellation check
        executedList.Should().Equal(ExpectedExecutedIndices);

        // Metric: Since publication did start and passed entry, events.published.count WAS incremented exactly once
        var measurements = meterScope.GetLongMeasurementsForEvent("events.published.count", nameof(AdversarialTestEvent));
        measurements.Should().HaveCount(1, "events.published.count must record entry when mid-execution cancellation occurs");
        measurements[0].Value.Should().Be(1);

        // Ambient context must be cleaned up properly despite mid-execution abort
        EventContext.Current.Should().BeNull("EventContext.Current must be cleaned up after mid-execution cancellation");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    public async Task PublishEnvelopeAsync_PreCancelledToken_ThrowsOperationCanceledException_AndLeavesNoResidualContext(int subscriberCount)
    {
        // Arrange
        using var meterScope = new MeterTestScope(EventsDiagnostics.SourceName);
        var publisher = new InMemoryEventPublisher();
        var handlers = new List<CountingHandler<AdversarialTestEvent>>();

        for (int i = 0; i < subscriberCount; i++)
        {
            var handler = new CountingHandler<AdversarialTestEvent>();
            handlers.Add(handler);
            publisher.Subscribe(handler);
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ev = new AdversarialTestEvent(EventId.New(), DateTimeOffset.UtcNow, "EnvelopePreCancel");
        var envelope = EventEnvelope.Create(ev);

        // Act
        Func<Task> act = async () => await publisher.PublishEnvelopeAsync(envelope, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();

        foreach (var handler in handlers)
        {
            handler.ExecutionCount.Should().Be(0);
        }

        meterScope.GetLongMeasurementsForEvent("events.published.count", nameof(AdversarialTestEvent))
            .Should().BeEmpty();

        EventContext.Current.Should().BeNull("Ambient context must not leak after PublishEnvelopeAsync pre-cancellation");
    }
}
