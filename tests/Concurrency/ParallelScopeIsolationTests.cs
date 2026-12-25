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
public sealed class ParallelScopeIsolationTests
{
    public sealed record ScopeIsolationEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class ScopedTrackerService : IDisposable
    {
        public Guid ScopeId { get; } = Guid.NewGuid();
        private int _isDisposed;
        public bool IsDisposed => Volatile.Read(ref _isDisposed) == 1;

        public void Dispose() => Interlocked.Exchange(ref _isDisposed, 1);
    }

    public abstract class BaseIsolationHandler : IEventHandler<ScopeIsolationEvent>
    {
        private readonly ScopedTrackerService _tracker;
        private readonly ConcurrentBag<Guid> _observedIds;

        protected BaseIsolationHandler(ScopedTrackerService tracker, ConcurrentBag<Guid> observedIds)
        {
            _tracker = tracker;
            _observedIds = observedIds;
        }

        public async ValueTask HandleAsync(ScopeIsolationEvent @event, CancellationToken cancellationToken = default)
        {
            _observedIds.Add(_tracker.ScopeId);
            await Task.Delay(20, cancellationToken); // simulate concurrent overlap
        }
    }

    public sealed class IsolationHandler1(ScopedTrackerService tracker, ConcurrentBag<Guid> bag) : BaseIsolationHandler(tracker, bag);
    public sealed class IsolationHandler2(ScopedTrackerService tracker, ConcurrentBag<Guid> bag) : BaseIsolationHandler(tracker, bag);
    public sealed class IsolationHandler3(ScopedTrackerService tracker, ConcurrentBag<Guid> bag) : BaseIsolationHandler(tracker, bag);
    public sealed class IsolationHandler4(ScopedTrackerService tracker, ConcurrentBag<Guid> bag) : BaseIsolationHandler(tracker, bag);

    [Fact]
    public async Task ParallelExecutionStrategy_WithCreatePerHandlerPolicy_ProvidesStrictChildScopeIsolationForEachHandler()
    {
        // Arrange
        var observedIds = new ConcurrentBag<Guid>();
        var services = new ServiceCollection();

        services.AddScoped<ScopedTrackerService>();
        services.AddSingleton(observedIds);

        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });

        services.AddEventHandler<ScopeIsolationEvent, IsolationHandler1>(ServiceLifetime.Scoped);
        services.AddEventHandler<ScopeIsolationEvent, IsolationHandler2>(ServiceLifetime.Scoped);
        services.AddEventHandler<ScopeIsolationEvent, IsolationHandler3>(ServiceLifetime.Scoped);
        services.AddEventHandler<ScopeIsolationEvent, IsolationHandler4>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();

        // Create a parent scope
        using var parentScope = sp.CreateScope();
        var parentTracker = parentScope.ServiceProvider.GetRequiredService<ScopedTrackerService>();
        var bus = parentScope.ServiceProvider.GetRequiredService<IEventBus>();

        // Act: Publish event under parallel execution with CreatePerHandler scope policy
        await bus.PublishAsync(new ScopeIsolationEvent(EventId.New(), DateTimeOffset.UtcNow));

        // Assert: All 4 handlers executed within their own dedicated, distinct child scopes
        observedIds.Count.Should().Be(4);
        observedIds.Distinct().Count().Should().Be(4, "Each parallel handler must execute in a distinct child IServiceScope.");
        observedIds.Should().NotContain(parentTracker.ScopeId, "Child handlers must never reuse parent scope instances.");
    }
}
