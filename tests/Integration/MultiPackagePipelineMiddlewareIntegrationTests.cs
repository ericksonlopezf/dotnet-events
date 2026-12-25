// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Integration.Tests;

[EventName("integration.pipeline-test")]
[EventVersion(1)]
public sealed record PipelineTestEvent(EventId Id, DateTimeOffset OccurredAt, int Value) : IEvent;

public sealed class PipelineSuccessHandler : IEventHandler<PipelineTestEvent>
{
    public static int HandledCount { get; set; }

    public ValueTask HandleAsync(PipelineTestEvent eventInstance, CancellationToken cancellationToken = default)
    {
        HandledCount++;
        return ValueTask.CompletedTask;
    }
}

public sealed class PipelineFailingHandler : IEventHandler<PipelineTestEvent>
{
    public ValueTask HandleAsync(PipelineTestEvent eventInstance, CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException("Simulated handler crash");
    }
}

public sealed class RecursivePublishingHandler : IEventHandler<PipelineTestEvent>
{
    public static IEventBus? BusInstance { get; set; }

    public async ValueTask HandleAsync(PipelineTestEvent eventInstance, CancellationToken cancellationToken = default)
    {
        if (BusInstance != null)
        {
            await BusInstance.PublishAsync(new PipelineTestEvent(EventId.New(), DateTimeOffset.UtcNow, eventInstance.Value + 1), cancellationToken);
        }
    }
}

[Trait("Category", "Integration")]
public sealed class MultiPackagePipelineMiddlewareIntegrationTests
{
    [Fact]
    public async Task Pipeline_CausationDepthLimit_HaltsInfiniteRecursiveCascades()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 5;
            opts.ExecutionMode = EventExecutionMode.Sequential;
        });

        // Handler recursively publishes itself to test recursion ceiling
        services.AddEventHandler<PipelineTestEvent, RecursivePublishingHandler>(ServiceLifetime.Singleton);
        services.AddEventHandler<PipelineTestEvent, PipelineSuccessHandler>(ServiceLifetime.Transient);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();
        RecursivePublishingHandler.BusInstance = bus;
        var evt = new PipelineTestEvent(EventId.New(), DateTimeOffset.UtcNow, 1);

        // Act & Assert
        Func<Task> act = async () => await bus.PublishAsync(evt);
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*reentrancy depth limit*");
    }

    [Fact]
    public async Task Pipeline_ErrorPolicy_AggregateAndContinue_AggregatesExceptions()
    {
        // Arrange
        PipelineSuccessHandler.HandledCount = 0;
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
            opts.ExecutionMode = EventExecutionMode.Sequential;
        });

        services.AddEventHandler<PipelineTestEvent, PipelineFailingHandler>(ServiceLifetime.Transient);
        services.AddEventHandler<PipelineTestEvent, PipelineSuccessHandler>(ServiceLifetime.Transient);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();
        var evt = new PipelineTestEvent(EventId.New(), DateTimeOffset.UtcNow, 42);

        // Act & Assert
        Func<Task> act = async () => await bus.PublishAsync(evt);
        var ex = await act.Should().ThrowAsync<EventDispatchException>();
        ex.Which.InnerExceptions.Should().ContainSingle()
            .Which.Message.Should().Be("Simulated handler crash");

        PipelineSuccessHandler.HandledCount.Should().Be(1, "AggregateAndContinue must execute remaining handlers despite earlier failures");
    }
}
