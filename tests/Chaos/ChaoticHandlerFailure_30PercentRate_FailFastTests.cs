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
public sealed class ChaoticHandlerFailure_30PercentRate_FailFastTests
{
    public sealed record ChaosFailFastEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class ChaosTransientException(string message) : Exception(message);

    public abstract class ChaoticFailFastHandler(int handlerIndex, bool shouldFail, ConcurrentBag<int> executedHandlers) : IEventHandler<ChaosFailFastEvent>
    {
        public async ValueTask HandleAsync(ChaosFailFastEvent eventInstance, CancellationToken cancellationToken = default)
        {
            if (shouldFail)
            {
                await Task.Yield();
                throw new ChaosTransientException($"Chaos failure from handler {handlerIndex}");
            }

            await Task.Delay(50, cancellationToken);
            executedHandlers.Add(handlerIndex);
        }
    }

    public sealed class FailFastHandler0(ConcurrentBag<int> executed) : ChaoticFailFastHandler(0, false, executed);
    public sealed class FailFastHandler1(ConcurrentBag<int> executed) : ChaoticFailFastHandler(1, false, executed);
    public sealed class FailFastHandler2(ConcurrentBag<int> executed) : ChaoticFailFastHandler(2, false, executed);
    public sealed class FailFastHandler3(ConcurrentBag<int> executed) : ChaoticFailFastHandler(3, true, executed);
    public sealed class FailFastHandler4(ConcurrentBag<int> executed) : ChaoticFailFastHandler(4, false, executed);
    public sealed class FailFastHandler5(ConcurrentBag<int> executed) : ChaoticFailFastHandler(5, false, executed);
    public sealed class FailFastHandler6(ConcurrentBag<int> executed) : ChaoticFailFastHandler(6, true, executed);
    public sealed class FailFastHandler7(ConcurrentBag<int> executed) : ChaoticFailFastHandler(7, false, executed);
    public sealed class FailFastHandler8(ConcurrentBag<int> executed) : ChaoticFailFastHandler(8, false, executed);
    public sealed class FailFastHandler9(ConcurrentBag<int> executed) : ChaoticFailFastHandler(9, true, executed);

    [Fact]
    public async Task ChaoticHandlerFailure_30PercentRate_FailFast_AbortsImmediatelyAndPropagatesOriginalException()
    {
        // Arrange
        var executedHandlers = new ConcurrentBag<int>();
        var services = new ServiceCollection();

        services.AddSingleton(executedHandlers);
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ErrorPolicy = ErrorHandlingPolicy.FailFast;
        });

        // Register 10 handlers: indices 3, 6, 9 fault (30% failure rate); 7 healthy
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler0>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler1>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler2>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler3>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler4>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler5>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler6>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler7>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler8>(ServiceLifetime.Singleton);
        services.AddEventHandler<ChaosFailFastEvent, FailFastHandler9>(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // Act
        Func<Task> act = async () =>
            await bus.PublishAsync(new ChaosFailFastEvent(EventId.New(), DateTimeOffset.UtcNow));

        // Assert: Throws original unhandled exception directly
        await act.Should().ThrowAsync<ChaosTransientException>();

        // Under FailFast, peer execution was aborted upon failure before all healthy handlers completed
        executedHandlers.Count.Should().BeLessThan(7, "FailFast must cancel in-flight healthy handlers before all 7 complete");
    }
}
