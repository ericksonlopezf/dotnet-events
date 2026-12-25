// Copyright © Erickson Lopez. MIT License.
using System;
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

namespace EricksonLopez.Events.Reliability.Tests;

[Trait("Category", "Reliability")]
[Trait("SubCategory", "ErrorAggregation")]
public sealed class MultiHandlerFailureAggregationTests
{
    public sealed record MultiFailEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class FaultingHandler1 : IEventHandler<MultiFailEvent>
    {
        public ValueTask HandleAsync(MultiFailEvent eventInstance, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Failure from Handler 1");
    }

    public sealed class SuccessfulHandler2 : IEventHandler<MultiFailEvent>
    {
        private static bool s_executed;
        public static bool Executed
        {
            get => Volatile.Read(ref s_executed);
            set => Volatile.Write(ref s_executed, value);
        }

        public ValueTask HandleAsync(MultiFailEvent eventInstance, CancellationToken cancellationToken = default)
        {
            Executed = true;
            return ValueTask.CompletedTask;
        }
    }

    public sealed class FaultingHandler3 : IEventHandler<MultiFailEvent>
    {
        public ValueTask HandleAsync(MultiFailEvent eventInstance, CancellationToken cancellationToken = default) =>
            throw new ArgumentException("Failure from Handler 3");
    }

    [Fact]
    public async Task Sequential_AggregateAndContinue_AggregatesAllFaultedHandlersIntoEventDispatchException()
    {
        // Arrange
        SuccessfulHandler2.Executed = false;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Sequential;
            opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
        });

        services.AddEventHandler<MultiFailEvent, FaultingHandler1>(ServiceLifetime.Singleton);
        services.AddEventHandler<MultiFailEvent, SuccessfulHandler2>(ServiceLifetime.Singleton);
        services.AddEventHandler<MultiFailEvent, FaultingHandler3>(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // Act
        Func<Task> act = async () => await bus.PublishAsync(new MultiFailEvent(EventId.New(), DateTimeOffset.UtcNow));

        // Assert: Throws EventDispatchException which inherits from AggregateException
        var ex = await act.Should().ThrowAsync<EventDispatchException>();
        ex.Which.Should().BeAssignableTo<AggregateException>();
        ex.Which.EventType.Should().Be(typeof(MultiFailEvent));
        ex.Which.InnerExceptions.Should().HaveCount(2);
        ex.Which.InnerExceptions.Should().Contain(e => e is InvalidOperationException && e.Message == "Failure from Handler 1");
        ex.Which.InnerExceptions.Should().Contain(e => e is ArgumentException && e.Message == "Failure from Handler 3");

        // Successful Handler 2 continued execution despite Handler 1 failure:
        SuccessfulHandler2.Executed.Should().BeTrue("AggregateAndContinue must execute non-faulting handlers");
    }

    [Fact]
    public async Task Parallel_AggregateAndContinue_AggregatesConcurrentHandlerExceptions()
    {
        // Arrange
        SuccessfulHandler2.Executed = false;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
        });

        services.AddEventHandler<MultiFailEvent, FaultingHandler1>(ServiceLifetime.Singleton);
        services.AddEventHandler<MultiFailEvent, SuccessfulHandler2>(ServiceLifetime.Singleton);
        services.AddEventHandler<MultiFailEvent, FaultingHandler3>(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // Act
        Func<Task> act = async () => await bus.PublishAsync(new MultiFailEvent(EventId.New(), DateTimeOffset.UtcNow));

        // Assert
        var ex = await act.Should().ThrowAsync<EventDispatchException>();
        ex.Which.InnerExceptions.Should().HaveCount(2);
        SuccessfulHandler2.Executed.Should().BeTrue();
    }

    [Fact]
    public async Task Sequential_FailFast_AbortsOnFirstFailureAndPreservesOriginalException()
    {
        // Arrange
        SuccessfulHandler2.Executed = false;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Sequential;
            opts.ErrorPolicy = ErrorHandlingPolicy.FailFast;
        });

        services.AddEventHandler<MultiFailEvent, FaultingHandler1>(ServiceLifetime.Singleton);
        services.AddEventHandler<MultiFailEvent, SuccessfulHandler2>(ServiceLifetime.Singleton);
        services.AddEventHandler<MultiFailEvent, FaultingHandler3>(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // Act
        Func<Task> act = async () => await bus.PublishAsync(new MultiFailEvent(EventId.New(), DateTimeOffset.UtcNow));

        // Assert: In FailFast, raw InvalidOperationException is thrown immediately (NOT wrapped in EventDispatchException)
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Failure from Handler 1");

        // Subsequent handlers were NOT invoked
        SuccessfulHandler2.Executed.Should().BeFalse();
    }
}
