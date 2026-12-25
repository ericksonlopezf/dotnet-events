// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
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
public sealed class RandomCancellations_NoOrphanedTasksTests
{
    public sealed record CancellableStressEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class LongRunningCancellableHandler : IEventHandler<CancellableStressEvent>
    {
        private static int s_activeInFlight;
        public static int ActiveInFlight => Volatile.Read(ref s_activeInFlight);

        public async ValueTask HandleAsync(CancellableStressEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_activeInFlight);
            try
            {
                await Task.Delay(50, cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref s_activeInFlight);
            }
        }
    }

    [Fact]
    public async Task RandomCancellations_MidPipeline_LeavesZeroOrphanedTasksAndCleansUpResources()
    {
        // Arrange
        var unobservedFaults = new ConcurrentBag<Exception>();
        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            unobservedFaults.Add(e.Exception);
            e.SetObserved();
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;

        try
        {
            var services = new ServiceCollection();
            services.AddEventBus(opts => opts.ExecutionMode = EventExecutionMode.Parallel);
            services.AddEventHandler<CancellableStressEvent, LongRunningCancellableHandler>(ServiceLifetime.Transient);

            var sp = services.BuildServiceProvider();
            var bus = sp.GetRequiredService<IEventBus>();

            // Act: 30 iterations of non-deterministic random cancellations
            for (int i = 0; i < 30; i++)
            {
                using var cts = new CancellationTokenSource();
                cts.CancelAfter(Random.Shared.Next(5, 25));
                try
                {
                    await bus.PublishAsync(new CancellableStressEvent(EventId.New(), DateTimeOffset.UtcNow), cts.Token);
                }
                catch (OperationCanceledException)
                {
                    // Expected under chaos cancellation
                }
            }

            // Settle window for asynchronous completions
            await Task.Delay(250);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            // Assert: All in-flight handlers exited cleanly via finally blocks; zero orphaned tasks
            LongRunningCancellableHandler.ActiveInFlight.Should().Be(0, "All in-flight handlers must complete or exit via finally; zero orphaned tasks.");
            unobservedFaults.Should().BeEmpty("No unobserved task exceptions should escape from canceled pipelines.");

            // Subsequent publish with clean uncanceled token succeeds 100%
            await bus.PublishAsync(new CancellableStressEvent(EventId.New(), DateTimeOffset.UtcNow));
            LongRunningCancellableHandler.ActiveInFlight.Should().Be(0);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }
    }
}
