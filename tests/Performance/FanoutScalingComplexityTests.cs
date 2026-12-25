// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Performance.Tests;

[EventName("perf.test.fanout-event")]
[EventVersion(1)]
public sealed record PerfFanoutTestEvent(EventId Id, DateTimeOffset OccurredAt, int Value) : IEvent;

public sealed class PerfCountingHandler : IEventHandler<PerfFanoutTestEvent>
{
    private int _invocations;
    public int Invocations => _invocations;

    public ValueTask HandleAsync(PerfFanoutTestEvent eventInstance, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _invocations);
        return ValueTask.CompletedTask;
    }
}

[Trait("Category", "Performance")]
public sealed class FanoutScalingComplexityTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(50)]
    public async Task InMemoryEventPublisher_Fanout_AllocationProfile_RemainsBoundedAcrossSubscriberCounts(int subscriberCount)
    {
        // Arrange
        var publisher = new InMemoryEventPublisher();
        var handlers = new List<PerfCountingHandler>(subscriberCount);
        for (int i = 0; i < subscriberCount; i++)
        {
            var handler = new PerfCountingHandler();
            handlers.Add(handler);
            publisher.Subscribe(handler);
        }

        var evt = new PerfFanoutTestEvent(EventId.New(), DateTimeOffset.UtcNow, 42);

        // Warm up
        await publisher.PublishAsync(evt);

        // Act
        long before = GC.GetAllocatedBytesForCurrentThread();
        await publisher.PublishAsync(evt);
        long after = GC.GetAllocatedBytesForCurrentThread();

        long allocatedBytes = after - before;

        // Assert
        // In InMemoryEventPublisher, dispatching uses an internal ImmutableHandlerList array.
        // Array iteration does not allocate. Constant overhead comes strictly from Activity/EventContext (~624 B in baseline benchmarks).
        allocatedBytes.Should().BeLessThanOrEqualTo(1024, "Fanout dispatch in InMemoryEventPublisher must not introduce per-subscriber heap churn");

        foreach (var h in handlers)
        {
            h.Invocations.Should().Be(2); // 1 warmup + 1 act
        }
    }

    [Fact]
    public async Task InMemoryEventPublisher_Fanout_InvokesAllSubscribersExactlyOnce()
    {
        // Arrange
        const int subscriberCount = 100;
        var publisher = new InMemoryEventPublisher();
        var handlers = new List<PerfCountingHandler>(subscriberCount);
        for (int i = 0; i < subscriberCount; i++)
        {
            var h = new PerfCountingHandler();
            handlers.Add(h);
            publisher.Subscribe(h);
        }

        var evt = new PerfFanoutTestEvent(EventId.New(), DateTimeOffset.UtcNow, 99);

        // Act
        await publisher.PublishAsync(evt);

        // Assert
        for (int i = 0; i < subscriberCount; i++)
        {
            handlers[i].Invocations.Should().Be(1, $"Handler #{i} must be executed exactly once");
        }
    }

    [Fact]
    public async Task EventBus_SequentialFanout_ExecutesAllHandlersDeterministically()
    {
        // Arrange
        var tracker = new OrderTracker();
        var services = new ServiceCollection();
        services.AddSingleton(tracker);
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Sequential;
            opts.ThrowOnUnregisteredEvent = true;
        });

        // Register 3 distinct handlers tracking order via AddEventHandler
        services.AddEventHandler<PerfFanoutTestEvent, SequentialHandler1>(ServiceLifetime.Transient);
        services.AddEventHandler<PerfFanoutTestEvent, SequentialHandler2>(ServiceLifetime.Transient);
        services.AddEventHandler<PerfFanoutTestEvent, SequentialHandler3>(ServiceLifetime.Transient);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();
        var evt = new PerfFanoutTestEvent(EventId.New(), DateTimeOffset.UtcNow, 100);

        // Act
        await bus.PublishAsync(evt);

        // Assert
        tracker.Order.Should().Equal(1, 2, 3);
    }

    public sealed class OrderTracker
    {
        private readonly List<int> _order = new();
        public IReadOnlyList<int> Order
        {
            get { lock (_order) return _order.ToArray(); }
        }

        public void Record(int id)
        {
            lock (_order) _order.Add(id);
        }
    }

    public sealed class SequentialHandler1(OrderTracker tracker) : IEventHandler<PerfFanoutTestEvent>
    {
        public ValueTask HandleAsync(PerfFanoutTestEvent eventInstance, CancellationToken cancellationToken = default)
        {
            tracker.Record(1);
            return ValueTask.CompletedTask;
        }
    }

    public sealed class SequentialHandler2(OrderTracker tracker) : IEventHandler<PerfFanoutTestEvent>
    {
        public ValueTask HandleAsync(PerfFanoutTestEvent eventInstance, CancellationToken cancellationToken = default)
        {
            tracker.Record(2);
            return ValueTask.CompletedTask;
        }
    }

    public sealed class SequentialHandler3(OrderTracker tracker) : IEventHandler<PerfFanoutTestEvent>
    {
        public ValueTask HandleAsync(PerfFanoutTestEvent eventInstance, CancellationToken cancellationToken = default)
        {
            tracker.Record(3);
            return ValueTask.CompletedTask;
        }
    }
}
