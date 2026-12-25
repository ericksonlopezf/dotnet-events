// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Diagnostics;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.UnitTests.Common;
using Xunit;

namespace EricksonLopez.Events.UnitTests.Dispatch;

[Collection("DiagnosticsAndStaticRegistry")]
[Trait("Category", "Unit")]
public sealed class InMemoryEventPublisherTests
{
    private sealed record TestPublisherEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    [Fact]
    public async Task InMemoryEventPublisher_PreCanceledToken_WithZeroSubscribers_ThrowsOperationCanceledException_AndRecordsZeroMetrics()
    {
        using var meterScope = new MeterTestScope(EventsDiagnostics.SourceName);
        var publisher = new InMemoryEventPublisher();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ev = new TestPublisherEvent(EventId.New(), DateTimeOffset.UtcNow);

        Func<Task> act = async () => await publisher.PublishAsync(ev, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        meterScope.GetLongMeasurementsForEvent("events.published.count", nameof(TestPublisherEvent)).Should().BeEmpty();
    }
}
