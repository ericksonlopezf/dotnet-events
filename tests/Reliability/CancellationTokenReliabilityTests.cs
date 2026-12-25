// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Reliability.Tests;

[Trait("Category", "Reliability")]
[Trait("SubCategory", "Cancellation")]
public sealed class CancellationTokenReliabilityTests
{
    public sealed record ReliabilityEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public interface IScopeTrackingService
    {
        int ScopeCreationCount { get; }
    }

    public sealed class ScopeTrackingService : IScopeTrackingService
    {
        private static int s_instancesCreated;
        public static int InstancesCreated
        {
            get => Volatile.Read(ref s_instancesCreated);
            set => Volatile.Write(ref s_instancesCreated, value);
        }

        public ScopeTrackingService() => Interlocked.Increment(ref s_instancesCreated);
        public int ScopeCreationCount => InstancesCreated;
    }

    public sealed class CountingReliabilityHandler : IEventHandler<ReliabilityEvent>
    {
        private static int s_invocations;
        public static int Invocations
        {
            get => Volatile.Read(ref s_invocations);
            set => Volatile.Write(ref s_invocations, value);
        }

        private readonly IScopeTrackingService _scopeTracker;

        public CountingReliabilityHandler(IScopeTrackingService scopeTracker)
        {
            _scopeTracker = scopeTracker;
        }

        public ValueTask HandleAsync(ReliabilityEvent eventInstance, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_invocations);
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task PublishAsync_PreCanceledToken_SequentialMode_ThrowsOperationCanceledImmediatelyWithoutAllocatingScopes()
    {
        // Arrange
        ScopeTrackingService.InstancesCreated = 0;
        CountingReliabilityHandler.Invocations = 0;

        var services = new ServiceCollection();
        services.AddScoped<IScopeTrackingService, ScopeTrackingService>();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Sequential;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<ReliabilityEvent, CountingReliabilityHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Pre-cancel

        var evt = new ReliabilityEvent(EventId.New(), DateTimeOffset.UtcNow);

        // Act
        Func<Task> act = async () => await bus.PublishAsync(evt, cts.Token);

        // Assert: Throws OperationCanceledException immediately
        var sw = Stopwatch.StartNew();
        await act.Should().ThrowAsync<OperationCanceledException>();
        sw.Stop();

        // Must exit fast
        sw.ElapsedMilliseconds.Should().BeLessThan(250);

        // ZERO handlers invoked, ZERO child scopes allocated
        CountingReliabilityHandler.Invocations.Should().Be(0, "Pre-canceled token must never invoke handlers");
        ScopeTrackingService.InstancesCreated.Should().Be(0, "Pre-canceled token must never allocate child IServiceScopes");
        EventContext.Current.Should().BeNull("Pre-canceled token must not set or leak ambient context");
    }

    [Fact]
    public async Task PublishAsync_PreCanceledToken_ParallelMode_ThrowsOperationCanceledImmediately()
    {
        // Arrange
        ScopeTrackingService.InstancesCreated = 0;
        CountingReliabilityHandler.Invocations = 0;

        var services = new ServiceCollection();
        services.AddScoped<IScopeTrackingService, ScopeTrackingService>();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<ReliabilityEvent, CountingReliabilityHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var evt = new ReliabilityEvent(EventId.New(), DateTimeOffset.UtcNow);

        // Act
        Func<Task> act = async () => await bus.PublishAsync(evt, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        CountingReliabilityHandler.Invocations.Should().Be(0);
        ScopeTrackingService.InstancesCreated.Should().Be(0);
    }

    [Fact]
    public async Task InMemoryEventPublisher_PreCanceledToken_ThrowsImmediately()
    {
        // Arrange
        var publisher = new InMemoryEventPublisher();
        int handlerCalled = 0;

        publisher.Subscribe<ReliabilityEvent>(new SimpleLambdaHandler<ReliabilityEvent>(_ =>
        {
            Interlocked.Increment(ref handlerCalled);
            return ValueTask.CompletedTask;
        }));

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act
        Func<Task> act = async () => await publisher.PublishAsync(new ReliabilityEvent(EventId.New(), DateTimeOffset.UtcNow), cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        handlerCalled.Should().Be(0);
    }

    public sealed class CancellingMidPipelineHandler(CancellationTokenSource cts) : IEventHandler<ReliabilityEvent>
    {
        private static int s_executed;
        public static bool Executed
        {
            get => Volatile.Read(ref s_executed) == 1;
            set => Volatile.Write(ref s_executed, value ? 1 : 0);
        }

        public ValueTask HandleAsync(ReliabilityEvent eventInstance, CancellationToken cancellationToken = default)
        {
            Executed = true;
            cts.Cancel();
            return ValueTask.CompletedTask;
        }
    }

    public sealed class SkippedMidPipelineHandler : IEventHandler<ReliabilityEvent>
    {
        private static int s_executed;
        public static bool Executed
        {
            get => Volatile.Read(ref s_executed) == 1;
            set => Volatile.Write(ref s_executed, value ? 1 : 0);
        }

        public ValueTask HandleAsync(ReliabilityEvent eventInstance, CancellationToken cancellationToken = default)
        {
            Executed = true;
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task PublishAsync_MidPipelineCancellation_SequentialMode_StopsSubsequentHandlersCleanly()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        CancellingMidPipelineHandler.Executed = false;
        SkippedMidPipelineHandler.Executed = false;

        var services = new ServiceCollection();
        services.AddSingleton(cts);
        services.AddEventBus(opts => opts.ExecutionMode = EventExecutionMode.Sequential);
        services.AddEventHandler<ReliabilityEvent, CancellingMidPipelineHandler>(ServiceLifetime.Singleton);
        services.AddEventHandler<ReliabilityEvent, SkippedMidPipelineHandler>(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // Act
        Func<Task> act = async () => await bus.PublishAsync(new ReliabilityEvent(EventId.New(), DateTimeOffset.UtcNow), cts.Token);

        // Assert: Throws OperationCanceledException when checking token before Handler 2
        await act.Should().ThrowAsync<OperationCanceledException>();

        CancellingMidPipelineHandler.Executed.Should().BeTrue();
        SkippedMidPipelineHandler.Executed.Should().BeFalse("Handler 2 must be skipped when pipeline is canceled mid-stream");
        EventContext.Current.Should().BeNull("Ambient context must be cleaned up on canceled pipelines");
    }

    public sealed class StoppingTokenTrackingHandler(CancellationTokenSource stoppingCts) : IEventHandler<ReliabilityEvent>
    {
        private static int s_cancellationObservedInHandler;
        public static bool CancellationObservedInHandler
        {
            get => Volatile.Read(ref s_cancellationObservedInHandler) == 1;
            set => Volatile.Write(ref s_cancellationObservedInHandler, value ? 1 : 0);
        }

        public async ValueTask HandleAsync(ReliabilityEvent eventInstance, CancellationToken cancellationToken = default)
        {
            stoppingCts.Cancel();
            await Task.Yield();
            if (cancellationToken.IsCancellationRequested)
            {
                CancellationObservedInHandler = true;
            }
        }
    }

    [Fact]
    public async Task EventBus_StoppingToken_PropagatedToHandlers_ShutdownCleanly()
    {
        // Arrange
        using var stoppingCts = new CancellationTokenSource();
        StoppingTokenTrackingHandler.CancellationObservedInHandler = false;

        var services = new ServiceCollection();
        services.AddSingleton(stoppingCts);
        services.AddEventBus();
        services.AddEventHandler<ReliabilityEvent, StoppingTokenTrackingHandler>(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // Act
        await bus.PublishAsync(new ReliabilityEvent(EventId.New(), DateTimeOffset.UtcNow), stoppingCts.Token);

        // Assert
        StoppingTokenTrackingHandler.CancellationObservedInHandler.Should().BeTrue("StoppingToken must be faithfully propagated to handler CancellationToken");
    }

    private sealed class SimpleLambdaHandler<T> : IEventHandler<T> where T : IEvent
    {
        private readonly Func<CancellationToken, ValueTask> _action;
        public SimpleLambdaHandler(Func<CancellationToken, ValueTask> action) => _action = action;
        public ValueTask HandleAsync(T eventInstance, CancellationToken cancellationToken = default) => _action(cancellationToken);
    }
}
