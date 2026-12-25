// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Concurrency.Tests;

[Trait("Category", "Concurrency")]
public sealed class Stress10kParallelPublishersTests
{
    public sealed record ParallelStressEvent(EventId Id, DateTimeOffset OccurredAt, int Sequence) : IEvent;

    public sealed class OrderValidationParallelHandler : IEventHandler<ParallelStressEvent>
    {
        private static long s_invocationCount;
        public static long InvocationCount => Interlocked.Read(ref s_invocationCount);
        public static void Reset() => Interlocked.Exchange(ref s_invocationCount, 0);

        public ValueTask HandleAsync(ParallelStressEvent eventInstance, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_invocationCount);
            return ValueTask.CompletedTask;
        }
    }

    public sealed class AuditLogParallelHandler : IEventHandler<ParallelStressEvent>
    {
        private static long s_invocationCount;
        public static long InvocationCount => Interlocked.Read(ref s_invocationCount);
        public static void Reset() => Interlocked.Exchange(ref s_invocationCount, 0);

        public ValueTask HandleAsync(ParallelStressEvent eventInstance, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_invocationCount);
            return ValueTask.CompletedTask;
        }
    }

    public sealed class NotificationParallelHandler : IEventHandler<ParallelStressEvent>
    {
        private static long s_invocationCount;
        public static long InvocationCount => Interlocked.Read(ref s_invocationCount);
        public static void Reset() => Interlocked.Exchange(ref s_invocationCount, 0);

        public ValueTask HandleAsync(ParallelStressEvent eventInstance, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_invocationCount);
            return ValueTask.CompletedTask;
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task EventBus_PublishAsync_10kConcurrentEventsWithMultipleHandlers_DispatchesAllEventsConcurrentlyWithoutLoss()
    {
        // Arrange
        OrderValidationParallelHandler.Reset();
        AuditLogParallelHandler.Reset();
        NotificationParallelHandler.Reset();

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
            opts.ThrowOnUnregisteredEvent = true;
            opts.MaxDegreeOfParallelism = Environment.ProcessorCount * 4;
        });

        services.AddEventHandler<ParallelStressEvent, OrderValidationParallelHandler>(ServiceLifetime.Scoped);
        services.AddEventHandler<ParallelStressEvent, AuditLogParallelHandler>(ServiceLifetime.Scoped);
        services.AddEventHandler<ParallelStressEvent, NotificationParallelHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        const int totalEvents = 10_000;

        // Act: Concurrently dispatch 10,000 events with balanced threadpool saturation
        await Parallel.ForEachAsync(
            Enumerable.Range(0, totalEvents),
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount * 8 },
            async (i, ct) =>
            {
                var evt = new ParallelStressEvent(EventId.New(), DateTimeOffset.UtcNow, i);
                await bus.PublishAsync(evt, ct);
            });

        // Assert: All 3 handlers executed exactly 10,000 times (30,000 invocations total)
        OrderValidationParallelHandler.InvocationCount.Should().Be(totalEvents);
        AuditLogParallelHandler.InvocationCount.Should().Be(totalEvents);
        NotificationParallelHandler.InvocationCount.Should().Be(totalEvents);

        long totalInvocations = OrderValidationParallelHandler.InvocationCount
            + AuditLogParallelHandler.InvocationCount
            + NotificationParallelHandler.InvocationCount;

        totalInvocations.Should().Be(30_000);
    }
}
