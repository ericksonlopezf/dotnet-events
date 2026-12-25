// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Concurrency.Tests;

[Trait("Category", "Milestone1Challenger")]
public sealed class Milestone1ConcurrencySafetyChallengeTests
{
    #region Test Events

    public sealed record CyclicEventA(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    public sealed record CyclicEventB(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    public sealed record CyclicEventC(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    public sealed record NonCyclicProbeEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed record HeavyAsyncWorkEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    public sealed record DisposableProbeEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    #endregion

    #region Handlers: Cyclic Cascades

    public sealed class ScopedCyclicHandlerA(IEventBus bus) : IEventHandler<CyclicEventA>
    {
        private static int s_executions;
        public static int Executions
        {
            get => s_executions;
            set => s_executions = value;
        }

        public async ValueTask HandleAsync(CyclicEventA @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executions);
            await bus.PublishAsync(new CyclicEventB(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    public sealed class ScopedCyclicHandlerB(IEventBus bus) : IEventHandler<CyclicEventB>
    {
        private static int s_executions;
        public static int Executions
        {
            get => s_executions;
            set => s_executions = value;
        }

        public async ValueTask HandleAsync(CyclicEventB @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executions);
            await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    public sealed class ScopedCyclicHandler3A(IEventBus bus) : IEventHandler<CyclicEventA>
    {
        private static int s_executions;
        public static int Executions
        {
            get => s_executions;
            set => s_executions = value;
        }

        public async ValueTask HandleAsync(CyclicEventA @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executions);
            await bus.PublishAsync(new CyclicEventB(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    public sealed class ScopedCyclicHandler3B(IEventBus bus) : IEventHandler<CyclicEventB>
    {
        private static int s_executions;
        public static int Executions
        {
            get => s_executions;
            set => s_executions = value;
        }

        public async ValueTask HandleAsync(CyclicEventB @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executions);
            await bus.PublishAsync(new CyclicEventC(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    public sealed class ScopedCyclicHandler3C(IEventBus bus) : IEventHandler<CyclicEventC>
    {
        private static int s_executions;
        public static int Executions
        {
            get => s_executions;
            set => s_executions = value;
        }

        public async ValueTask HandleAsync(CyclicEventC @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executions);
            await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    public sealed class NonCyclicProbeHandler : IEventHandler<NonCyclicProbeEvent>
    {
        private static int s_executions;
        public static int Executions
        {
            get => s_executions;
            set => s_executions = value;
        }

        public ValueTask HandleAsync(NonCyclicProbeEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executions);
            return ValueTask.CompletedTask;
        }
    }

    public sealed class InMemoryCyclicHandlerA(InMemoryEventPublisher publisher) : IEventHandler<CyclicEventA>
    {
        private static int s_executions;
        public static int Executions
        {
            get => s_executions;
            set => s_executions = value;
        }

        public async ValueTask HandleAsync(CyclicEventA @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executions);
            await publisher.PublishAsync(new CyclicEventB(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    public sealed class InMemoryCyclicHandlerB(InMemoryEventPublisher publisher) : IEventHandler<CyclicEventB>
    {
        private static int s_executions;
        public static int Executions
        {
            get => s_executions;
            set => s_executions = value;
        }

        public async ValueTask HandleAsync(CyclicEventB @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executions);
            await publisher.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    #endregion

    #region Handlers: IAsyncDisposable

    public sealed class AsyncOnlyDisposableHandler1 : IEventHandler<DisposableProbeEvent>, IAsyncDisposable
    {
        private static int s_handledCount;
        public static int HandledCount
        {
            get => s_handledCount;
            set => s_handledCount = value;
        }

        private static int s_disposedCount;
        public static int DisposedCount
        {
            get => s_disposedCount;
            set => s_disposedCount = value;
        }

        public async ValueTask HandleAsync(DisposableProbeEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_handledCount);
            await Task.Delay(5, cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await Task.Delay(5);
            Interlocked.Increment(ref s_disposedCount);
        }
    }

    public sealed class AsyncOnlyDisposableHandler2 : IEventHandler<DisposableProbeEvent>, IAsyncDisposable
    {
        private static int s_handledCount;
        public static int HandledCount
        {
            get => s_handledCount;
            set => s_handledCount = value;
        }

        private static int s_disposedCount;
        public static int DisposedCount
        {
            get => s_disposedCount;
            set => s_disposedCount = value;
        }

        public async ValueTask HandleAsync(DisposableProbeEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_handledCount);
            await Task.Delay(5, cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await Task.Delay(5);
            Interlocked.Increment(ref s_disposedCount);
        }
    }

    public sealed class ThrowingAsyncDisposableHandler : IEventHandler<DisposableProbeEvent>, IAsyncDisposable
    {
        private static int s_disposedCount;
        public static int DisposedCount
        {
            get => s_disposedCount;
            set => s_disposedCount = value;
        }

        public ValueTask HandleAsync(DisposableProbeEvent @event, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("Handler exploded during HandleAsync");
        }

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref s_disposedCount);
            return ValueTask.CompletedTask;
        }
    }

    public sealed class DualDisposableHandler : IEventHandler<DisposableProbeEvent>, IDisposable, IAsyncDisposable
    {
        private static int s_syncDisposeCount;
        public static int SyncDisposeCount
        {
            get => s_syncDisposeCount;
            set => s_syncDisposeCount = value;
        }

        private static int s_asyncDisposeCount;
        public static int AsyncDisposeCount
        {
            get => s_asyncDisposeCount;
            set => s_asyncDisposeCount = value;
        }

        public ValueTask HandleAsync(DisposableProbeEvent @event, CancellationToken cancellationToken = default)
        {
            return ValueTask.CompletedTask;
        }

        public void Dispose()
        {
            Interlocked.Increment(ref s_syncDisposeCount);
        }

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref s_asyncDisposeCount);
            return ValueTask.CompletedTask;
        }
    }

    #endregion

    #region Handlers: Cancellation & Errors

    public sealed class LongRunningCancellableHandler1 : IEventHandler<HeavyAsyncWorkEvent>
    {
        private static int s_invoked;
        public static int Invoked
        {
            get => s_invoked;
            set => s_invoked = value;
        }

        private static int s_completed;
        public static int Completed
        {
            get => s_completed;
            set => s_completed = value;
        }

        public async ValueTask HandleAsync(HeavyAsyncWorkEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_invoked);
            await Task.Delay(3000, cancellationToken);
            Interlocked.Increment(ref s_completed);
        }
    }

    public sealed class LongRunningCancellableHandler2 : IEventHandler<HeavyAsyncWorkEvent>
    {
        private static int s_invoked;
        public static int Invoked
        {
            get => s_invoked;
            set => s_invoked = value;
        }

        private static int s_completed;
        public static int Completed
        {
            get => s_completed;
            set => s_completed = value;
        }

        public async ValueTask HandleAsync(HeavyAsyncWorkEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_invoked);
            await Task.Delay(3000, cancellationToken);
            Interlocked.Increment(ref s_completed);
        }
    }

    public sealed class InternalCancelHandler : IEventHandler<HeavyAsyncWorkEvent>
    {
        public async ValueTask HandleAsync(HeavyAsyncWorkEvent @event, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            using var internalCts = new CancellationTokenSource();
            internalCts.Cancel();
            internalCts.Token.ThrowIfCancellationRequested();
        }
    }

    public sealed class QuickSucceedingHandler : IEventHandler<HeavyAsyncWorkEvent>
    {
        private static int s_completed;
        public static int Completed
        {
            get => s_completed;
            set => s_completed = value;
        }

        public ValueTask HandleAsync(HeavyAsyncWorkEvent @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_completed);
            return ValueTask.CompletedTask;
        }
    }

    public sealed class HardCrashingHandler : IEventHandler<HeavyAsyncWorkEvent>
    {
        public ValueTask HandleAsync(HeavyAsyncWorkEvent @event, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("Fatal hardware simulation fault");
        }
    }

    #endregion

    #region 1. Reentrancy & Causation Depth Limit Tests

    [Fact]
    public async Task ReentrancyLimit_CyclicChain_A_B_A_B_CreatePerHandler_DeterministicallyTriggersWithoutStackOverflow()
    {
        ScopedCyclicHandlerA.Executions = 0;
        ScopedCyclicHandlerB.Executions = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 6;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<CyclicEventA, ScopedCyclicHandlerA>(ServiceLifetime.Scoped);
        services.AddEventHandler<CyclicEventB, ScopedCyclicHandlerB>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Contain("maximum reentrancy depth limit (6) exceeded");

        // Depth 0 -> A(1) -> B(2) -> A(3) -> B(4) -> A(5) -> B(6) -> A attempts 7 and throws.
        // Total executions before rejection should be <= 6.
        (ScopedCyclicHandlerA.Executions + ScopedCyclicHandlerB.Executions).Should().Be(6);
    }

    [Fact]
    public async Task ReentrancyLimit_3Cycle_A_B_C_A_CreatePerHandler_DeterministicallyTriggers()
    {
        ScopedCyclicHandler3A.Executions = 0;
        ScopedCyclicHandler3B.Executions = 0;
        ScopedCyclicHandler3C.Executions = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 4;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<CyclicEventA, ScopedCyclicHandler3A>(ServiceLifetime.Scoped);
        services.AddEventHandler<CyclicEventB, ScopedCyclicHandler3B>(ServiceLifetime.Scoped);
        services.AddEventHandler<CyclicEventC, ScopedCyclicHandler3C>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Contain("maximum reentrancy depth limit (4) exceeded");

        int total = ScopedCyclicHandler3A.Executions + ScopedCyclicHandler3B.Executions + ScopedCyclicHandler3C.Executions;
        total.Should().Be(4);
    }

    [Fact]
    public async Task ReentrancyLimit_ConcurrentStorm_MultipleParallelCyclicChains_RemainStrictlyIsolated()
    {
        const int concurrentCallers = 25;
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 5;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<CyclicEventA, ScopedCyclicHandlerA>(ServiceLifetime.Scoped);
        services.AddEventHandler<CyclicEventB, ScopedCyclicHandlerB>(ServiceLifetime.Scoped);
        services.AddEventHandler<NonCyclicProbeEvent, NonCyclicProbeHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        NonCyclicProbeHandler.Executions = 0;

        // Run 25 parallel cyclic publication cascades simultaneously
        var tasks = Enumerable.Range(0, concurrentCallers).Select(async _ =>
        {
            Func<Task> act = async () => await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow));
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
            ex.Message.Should().Contain("maximum reentrancy depth limit (5) exceeded");

            // Crucial verification: after catching the exception, the depth in this async context MUST be restored.
            // A non-cyclic publish must succeed immediately without reentrancy error!
            await bus.PublishAsync(new NonCyclicProbeEvent(EventId.New(), DateTimeOffset.UtcNow));
        });

        await Task.WhenAll(tasks);

        // Verify all 25 recovery probes succeeded
        NonCyclicProbeHandler.Executions.Should().Be(concurrentCallers);
    }

    [Fact]
    public async Task CausationDepthLimitMiddleware_DeterministicEnforcement_AndContextRestoration()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 50; // High bus limit so middleware triggers first
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddTransient<IEventMiddleware>(_ => new CausationDepthLimitMiddleware(maxDepth: 3));
        services.AddEventHandler<CyclicEventA, ScopedCyclicHandlerA>(ServiceLifetime.Scoped);
        services.AddEventHandler<CyclicEventB, ScopedCyclicHandlerB>(ServiceLifetime.Scoped);
        services.AddEventHandler<NonCyclicProbeEvent, NonCyclicProbeHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        NonCyclicProbeHandler.Executions = 0;

        Func<Task> act = async () => await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Contain("Causation depth limit (3) exceeded");

        // Verify subsequent publish in same context succeeds (middleware properly resets depth in finally)
        await bus.PublishAsync(new NonCyclicProbeEvent(EventId.New(), DateTimeOffset.UtcNow));
        NonCyclicProbeHandler.Executions.Should().Be(1);
    }

    #endregion

    #region 2. IAsyncDisposable Concurrency & Lifecycle Tests

    [Fact]
    public async Task IAsyncDisposable_AggressiveParallelDispatch_DisposesAllInstancesCleanly()
    {
        AsyncOnlyDisposableHandler1.HandledCount = 0;
        AsyncOnlyDisposableHandler1.DisposedCount = 0;
        AsyncOnlyDisposableHandler2.HandledCount = 0;
        AsyncOnlyDisposableHandler2.DisposedCount = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<DisposableProbeEvent, AsyncOnlyDisposableHandler1>(ServiceLifetime.Scoped);
        services.AddEventHandler<DisposableProbeEvent, AsyncOnlyDisposableHandler2>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        const int eventCount = 100;
        var tasks = Enumerable.Range(0, eventCount).Select(async _ =>
        {
            await bus.PublishAsync(new DisposableProbeEvent(EventId.New(), DateTimeOffset.UtcNow));
        });

        await Task.WhenAll(tasks);

        // Each event dispatches to 2 handlers = 200 total executions
        AsyncOnlyDisposableHandler1.HandledCount.Should().Be(eventCount);
        AsyncOnlyDisposableHandler2.HandledCount.Should().Be(eventCount);

        // When PublishAsync returns, all DisposeAsync calls MUST have completed!
        AsyncOnlyDisposableHandler1.DisposedCount.Should().Be(eventCount, "Every AsyncOnlyDisposableHandler1 must be disposed asynchronously.");
        AsyncOnlyDisposableHandler2.DisposedCount.Should().Be(eventCount, "Every AsyncOnlyDisposableHandler2 must be disposed asynchronously.");
    }

    [Fact]
    public async Task IAsyncDisposable_SequentialExecution_DisposesAllInstancesCleanly()
    {
        AsyncOnlyDisposableHandler1.HandledCount = 0;
        AsyncOnlyDisposableHandler1.DisposedCount = 0;
        AsyncOnlyDisposableHandler2.HandledCount = 0;
        AsyncOnlyDisposableHandler2.DisposedCount = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Sequential;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<DisposableProbeEvent, AsyncOnlyDisposableHandler1>(ServiceLifetime.Scoped);
        services.AddEventHandler<DisposableProbeEvent, AsyncOnlyDisposableHandler2>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        const int eventCount = 50;
        for (int i = 0; i < eventCount; i++)
        {
            await bus.PublishAsync(new DisposableProbeEvent(EventId.New(), DateTimeOffset.UtcNow));
        }

        AsyncOnlyDisposableHandler1.HandledCount.Should().Be(eventCount);
        AsyncOnlyDisposableHandler2.HandledCount.Should().Be(eventCount);

        AsyncOnlyDisposableHandler1.DisposedCount.Should().Be(eventCount);
        AsyncOnlyDisposableHandler2.DisposedCount.Should().Be(eventCount);
    }

    [Fact]
    public async Task IAsyncDisposable_HandlerFault_StillGuaranteesAsynchronousDisposal()
    {
        ThrowingAsyncDisposableHandler.DisposedCount = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<DisposableProbeEvent, ThrowingAsyncDisposableHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new DisposableProbeEvent(EventId.New(), DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Be("Handler exploded during HandleAsync");

        // Disposal must have executed even though the handler threw!
        ThrowingAsyncDisposableHandler.DisposedCount.Should().Be(1);
    }

    [Fact]
    public async Task IAsyncDisposable_DualDisposable_PrefersAsyncDisposal()
    {
        DualDisposableHandler.SyncDisposeCount = 0;
        DualDisposableHandler.AsyncDisposeCount = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<DisposableProbeEvent, DualDisposableHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        await bus.PublishAsync(new DisposableProbeEvent(EventId.New(), DateTimeOffset.UtcNow));

        // When disposed via IAsyncDisposable scope, DisposeAsync should be called, not synchronous Dispose
        DualDisposableHandler.AsyncDisposeCount.Should().Be(1);
        DualDisposableHandler.SyncDisposeCount.Should().Be(0);
    }

    #endregion

    #region 3. Cancellation & Exception Handling Tests

    [Fact]
    public async Task Cancellation_MidFlight_ParallelStrategy_RethrowsOperationCanceledExceptionWithoutMasking()
    {
        LongRunningCancellableHandler1.Invoked = 0;
        LongRunningCancellableHandler1.Completed = 0;
        LongRunningCancellableHandler2.Invoked = 0;
        LongRunningCancellableHandler2.Completed = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue; // Even with AggregateAndContinue!
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<HeavyAsyncWorkEvent, LongRunningCancellableHandler1>(ServiceLifetime.Scoped);
        services.AddEventHandler<HeavyAsyncWorkEvent, LongRunningCancellableHandler2>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        using var cts = new CancellationTokenSource();
        cts.CancelAfter(50); // Cancel mid-flight

        Func<Task> act = async () => await bus.PublishAsync(new HeavyAsyncWorkEvent(EventId.New(), DateTimeOffset.UtcNow), cts.Token);

        // Must throw OperationCanceledException directly, NOT EventDispatchException
        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);

        LongRunningCancellableHandler1.Invoked.Should().Be(1);
        LongRunningCancellableHandler2.Invoked.Should().Be(1);
        LongRunningCancellableHandler1.Completed.Should().Be(0, "Handler 1 was aborted mid-flight");
        LongRunningCancellableHandler2.Completed.Should().Be(0, "Handler 2 was aborted mid-flight");
    }

    [Fact]
    public async Task Cancellation_PreCancelledToken_DoesNotInvokeAnyHandlers()
    {
        LongRunningCancellableHandler1.Invoked = 0;

        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventHandler<HeavyAsyncWorkEvent, LongRunningCancellableHandler1>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Already cancelled

        Func<Task> act = async () => await bus.PublishAsync(new HeavyAsyncWorkEvent(EventId.New(), DateTimeOffset.UtcNow), cts.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
        LongRunningCancellableHandler1.Invoked.Should().Be(0, "No handler should be invoked when token is pre-cancelled.");
    }

    [Fact]
    public async Task Cancellation_InternalHandlerCancellation_RethrowsOperationCanceledExceptionWithoutMasking()
    {
        QuickSucceedingHandler.Completed = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<HeavyAsyncWorkEvent, InternalCancelHandler>(ServiceLifetime.Scoped);
        services.AddEventHandler<HeavyAsyncWorkEvent, QuickSucceedingHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // When a handler throws OperationCanceledException, it must be rethrown directly, NOT masked as EventDispatchException
        Func<Task> act = async () => await bus.PublishAsync(new HeavyAsyncWorkEvent(EventId.New(), DateTimeOffset.UtcNow), CancellationToken.None);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
        QuickSucceedingHandler.Completed.Should().Be(1, "Second handler should still complete under AggregateAndContinue.");
    }

    [Fact]
    public async Task ExceptionHandling_FailFast_WithConcurrentPeerCancellation_PreservesRootFault()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ErrorPolicy = ErrorHandlingPolicy.FailFast;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<HeavyAsyncWorkEvent, HardCrashingHandler>(ServiceLifetime.Scoped);
        services.AddEventHandler<HeavyAsyncWorkEvent, LongRunningCancellableHandler1>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new HeavyAsyncWorkEvent(EventId.New(), DateTimeOffset.UtcNow), CancellationToken.None);

        // Must throw the root InvalidOperationException, NOT the linked OperationCanceledException from the second handler
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Be("Fatal hardware simulation fault");
    }

    [Fact]
    public async Task ReentrancyLimit_DeepNesting_100Depth_CreatePerHandler_DoesNotStackOverflow()
    {
        ScopedCyclicHandlerA.Executions = 0;
        ScopedCyclicHandlerB.Executions = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 100;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<CyclicEventA, ScopedCyclicHandlerA>(ServiceLifetime.Scoped);
        services.AddEventHandler<CyclicEventB, ScopedCyclicHandlerB>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Contain("maximum reentrancy depth limit (100) exceeded");
        (ScopedCyclicHandlerA.Executions + ScopedCyclicHandlerB.Executions).Should().Be(100);
    }

    [Fact]
    public async Task ReentrancyLimit_HighConcurrencyStorm_50ParallelCallers_NoDepthBleed()
    {
        const int concurrentCallers = 50;
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 8;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<CyclicEventA, ScopedCyclicHandlerA>(ServiceLifetime.Scoped);
        services.AddEventHandler<CyclicEventB, ScopedCyclicHandlerB>(ServiceLifetime.Scoped);
        services.AddEventHandler<NonCyclicProbeEvent, NonCyclicProbeHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        NonCyclicProbeHandler.Executions = 0;

        var tasks = Enumerable.Range(0, concurrentCallers).Select(async _ =>
        {
            Func<Task> act = async () => await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow));
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
            ex.Message.Should().Contain("maximum reentrancy depth limit (8) exceeded");

            // Verify clean context depth reset
            await bus.PublishAsync(new NonCyclicProbeEvent(EventId.New(), DateTimeOffset.UtcNow));
        });

        await Task.WhenAll(tasks);
        NonCyclicProbeHandler.Executions.Should().Be(concurrentCallers);
    }

    [Fact]
    public async Task IAsyncDisposable_MassiveScale_500Events_1000Handlers_AllDisposedAsyncCleanly()
    {
        AsyncOnlyDisposableHandler1.HandledCount = 0;
        AsyncOnlyDisposableHandler1.DisposedCount = 0;
        AsyncOnlyDisposableHandler2.HandledCount = 0;
        AsyncOnlyDisposableHandler2.DisposedCount = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<DisposableProbeEvent, AsyncOnlyDisposableHandler1>(ServiceLifetime.Scoped);
        services.AddEventHandler<DisposableProbeEvent, AsyncOnlyDisposableHandler2>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        const int eventCount = 500;
        var tasks = Enumerable.Range(0, eventCount).Select(async _ =>
        {
            await bus.PublishAsync(new DisposableProbeEvent(EventId.New(), DateTimeOffset.UtcNow));
        });

        await Task.WhenAll(tasks);

        AsyncOnlyDisposableHandler1.HandledCount.Should().Be(eventCount);
        AsyncOnlyDisposableHandler2.HandledCount.Should().Be(eventCount);
        AsyncOnlyDisposableHandler1.DisposedCount.Should().Be(eventCount);
        AsyncOnlyDisposableHandler2.DisposedCount.Should().Be(eventCount);
    }

    [Fact]
    public async Task Cancellation_HighConcurrencyBurst_MidFlightCancellation_NoOrphanedTasksOrMaskedErrors()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<HeavyAsyncWorkEvent, LongRunningCancellableHandler1>(ServiceLifetime.Scoped);
        services.AddEventHandler<HeavyAsyncWorkEvent, LongRunningCancellableHandler2>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        const int callerCount = 20;
        var tasks = Enumerable.Range(0, callerCount).Select(async i =>
        {
            using var cts = new CancellationTokenSource();
            cts.CancelAfter(10 + (i * 2)); // Varied mid-flight cancellation triggers

            Func<Task> act = async () => await bus.PublishAsync(new HeavyAsyncWorkEvent(EventId.New(), DateTimeOffset.UtcNow), cts.Token);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
        });

        await Task.WhenAll(tasks);
    }

    [Fact]
    public async Task InMemoryPublisher_CyclicReentrancy_DeterministicallyTriggersWithoutStackOverflow()
    {
        InMemoryCyclicHandlerA.Executions = 0;
        InMemoryCyclicHandlerB.Executions = 0;

        var publisher = new InMemoryEventPublisher { MaxReentrancyDepth = 5 };
        var handlerA = new InMemoryCyclicHandlerA(publisher);
        var handlerB = new InMemoryCyclicHandlerB(publisher);

        publisher.Subscribe<CyclicEventA>(handlerA);
        publisher.Subscribe<CyclicEventB>(handlerB);

        Func<Task> act = async () => await publisher.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Contain("InMemoryEventPublisher maximum reentrancy depth limit (5) exceeded");

        (InMemoryCyclicHandlerA.Executions + InMemoryCyclicHandlerB.Executions).Should().Be(5);
    }

    #endregion
}
