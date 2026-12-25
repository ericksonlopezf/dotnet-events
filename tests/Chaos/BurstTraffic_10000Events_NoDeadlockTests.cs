// Copyright © Erickson Lopez. MIT License.
using System;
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

namespace EricksonLopez.Events.Chaos.Tests;

[Trait("Category", "Chaos")]
public sealed class BurstTraffic_10000Events_NoDeadlockTests
{
    public sealed record ChaosBurstEvent(EventId Id, DateTimeOffset OccurredAt, int Idx) : IEvent;

    public sealed class ChaosBurstConsumer : IEventHandler<ChaosBurstEvent>
    {
        private static long s_handledCount;
        public static long HandledCount => Interlocked.Read(ref s_handledCount);
        public static void Reset() => Interlocked.Exchange(ref s_handledCount, 0);

        public ValueTask HandleAsync(ChaosBurstEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_handledCount);
            return ValueTask.CompletedTask;
        }
    }

    [Fact(Timeout = 30_000)]
    public async Task BurstTraffic_10000Events_NoDeadlock_CompletesWithin30SecondsWithoutDeadlockOrStarvation()
    {
        // Arrange
        ChaosBurstConsumer.Reset();

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.MaxDegreeOfParallelism = Environment.ProcessorCount * 2;
        });

        services.AddEventHandler<ChaosBurstEvent, ChaosBurstConsumer>(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        const int totalBurst = 10_000;
        var startSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = new Task[totalBurst];

        for (int i = 0; i < totalBurst; i++)
        {
            int index = i;
            tasks[i] = Task.Run(async () =>
            {
                await startSignal.Task;
                var evt = new ChaosBurstEvent(EventId.New(), DateTimeOffset.UtcNow, index);
                await bus.PublishAsync(evt);
            });
        }

        // Act: Fire the starting gun to unleash 10,000 tasks simultaneously
        startSignal.SetResult();
        await Task.WhenAll(tasks);

        // Assert: All 10,000 events processed cleanly without deadlock or starvation
        ChaosBurstConsumer.HandledCount.Should().Be(totalBurst);
    }
}
