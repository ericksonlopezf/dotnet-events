// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Chaos.Tests;

[Trait("Category", "Chaos")]
public sealed class ChaoticHandlerFailure_30PercentRate_ContinueOnErrorTests
{
    public sealed record ChaosContinueEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class ChaosFaultException(string message) : Exception(message);

    public abstract class ChaoticContinueHandler(int index, bool shouldFail, ConcurrentBag<int> executed) : IEventHandler<ChaosContinueEvent>
    {
        public async ValueTask HandleAsync(ChaosContinueEvent eventInstance, CancellationToken cancellationToken = default)
        {
            if (shouldFail)
            {
                await Task.Yield();
                throw new ChaosFaultException($"Handler {index} faulted");
            }

            await Task.Delay(10, cancellationToken);
            executed.Add(index);
        }
    }

    public sealed class ContinueHandler0(ConcurrentBag<int> executed) : ChaoticContinueHandler(0, false, executed);
    public sealed class ContinueHandler1(ConcurrentBag<int> executed) : ChaoticContinueHandler(1, false, executed);
    public sealed class ContinueHandler2(ConcurrentBag<int> executed) : ChaoticContinueHandler(2, true, executed);
    public sealed class ContinueHandler3(ConcurrentBag<int> executed) : ChaoticContinueHandler(3, false, executed);
    public sealed class ContinueHandler4(ConcurrentBag<int> executed) : ChaoticContinueHandler(4, false, executed);
    public sealed class ContinueHandler5(ConcurrentBag<int> executed) : ChaoticContinueHandler(5, true, executed);
    public sealed class ContinueHandler6(ConcurrentBag<int> executed) : ChaoticContinueHandler(6, false, executed);
    public sealed class ContinueHandler7(ConcurrentBag<int> executed) : ChaoticContinueHandler(7, false, executed);
    public sealed class ContinueHandler8(ConcurrentBag<int> executed) : ChaoticContinueHandler(8, true, executed);
    public sealed class ContinueHandler9(ConcurrentBag<int> executed) : ChaoticContinueHandler(9, false, executed);

    [Fact]
    public async Task ChaoticHandlerFailure_30PercentRate_ContinueOnError_ExecutesAllHealthyHandlersAndAggregatesFailures()
    {
        // Arrange
        var executed = new ConcurrentBag<int>();
        var services = new ServiceCollection();

        services.AddSingleton(executed);
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
        });

        // Register 10 handlers (indices 2, 5, 8 configured to throw; 7 healthy)
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler0>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler1>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler2>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler3>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler4>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler5>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler6>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler7>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler8>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosContinueEvent, ContinueHandler9>(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // Act
        Func<Task> act = async () =>
            await bus.PublishAsync(new ChaosContinueEvent(EventId.New(), DateTimeOffset.UtcNow));

        // Assert: Throws EventDispatchException aggregating all 3 handler failures
        var ex = await act.Should().ThrowAsync<EventDispatchException>();
        ex.Which.InnerExceptions.Should().HaveCount(3);
        ex.Which.InnerExceptions.Should().AllBeOfType<ChaosFaultException>();
        ex.Which.EventType.Should().Be(typeof(ChaosContinueEvent));

        // All 7 healthy handlers ran to completion without interruption
        executed.Count.Should().Be(7);
    }
}
