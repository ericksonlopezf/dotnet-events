// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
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
public sealed class HandlerResolutionConcurrencyTests
{
    public sealed record ColdStartStormEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class StormAuditorHandler : IEventHandler<ColdStartStormEvent>
    {
        private static int s_invocations;
        public static int Invocations => Volatile.Read(ref s_invocations);
        public static void Reset() => Volatile.Write(ref s_invocations, 0);

        public ValueTask HandleAsync(ColdStartStormEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_invocations);
            return ValueTask.CompletedTask;
        }
    }

    public sealed class StormNotifierHandler : IEventHandler<ColdStartStormEvent>
    {
        private static int s_invocations;
        public static int Invocations => Volatile.Read(ref s_invocations);
        public static void Reset() => Volatile.Write(ref s_invocations, 0);

        public ValueTask HandleAsync(ColdStartStormEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_invocations);
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task EventBus_ConcurrentPublish_ColdStartPublicationStorm_DoesNotDuplicateHandlerInvocations()
    {
        // Arrange
        StormAuditorHandler.Reset();
        StormNotifierHandler.Reset();

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });

        services.AddEventHandler<ColdStartStormEvent, StormAuditorHandler>(ServiceLifetime.Scoped);
        services.AddEventHandler<ColdStartStormEvent, StormNotifierHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        const int concurrency = 100;
        var startSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = new Task[concurrency];

        // Act: Prime 100 concurrent publishers at starting line, released simultaneously without thread starvation
        for (int i = 0; i < concurrency; i++)
        {
            tasks[i] = Task.Run(async () =>
            {
                await startSignal.Task;
                await bus.PublishAsync(new ColdStartStormEvent(EventId.New(), DateTimeOffset.UtcNow));
            });
        }

        startSignal.SetResult();
        await Task.WhenAll(tasks);

        // Assert: Exactly 100 invocations for each handler (total 200 across both), zero duplicate storm
        StormAuditorHandler.Invocations.Should().Be(concurrency);
        StormNotifierHandler.Invocations.Should().Be(concurrency);
    }

    [Fact]
    public async Task HandlerResolution_ConcurrentChildScopes_ProducesIdempotentInstancesPerScope()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventHandler<ColdStartStormEvent, StormAuditorHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        const int taskCount = 50;
        var resolvedInstances = new ConcurrentBag<StormAuditorHandler>();

        // Act: Concurrently resolve handlers from distinct scopes
        await Parallel.ForEachAsync(Enumerable.Range(0, taskCount), async (_, _) =>
        {
            using var scope = sp.CreateScope();
            var handler = scope.ServiceProvider.GetRequiredService<StormAuditorHandler>();
            resolvedInstances.Add(handler);
            await Task.Yield();
        });

        // Assert: 50 distinct instances resolved with zero collisions or race conditions
        resolvedInstances.Count.Should().Be(taskCount);
        resolvedInstances.Distinct().Count().Should().Be(taskCount);
    }
}
