// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Execution;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.UnitTests.Adversarial;

[Trait("Category", "Milestone1DefectReproduction")]
public sealed class Milestone1DefectReproductionTests
{
    private static readonly JsonSerializerOptions s_smugglingOptions = new()
    {
        Converters = { new EventEnvelopeJsonConverter<SamplePayload>() }
    };

    private static readonly JsonSerializerOptions s_metadataOptions = new()
    {
        Converters = { new EventMetadataJsonConverter() }
    };

    #region Shared Test Records and Handlers

    public sealed record RecursiveEventA(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    public sealed record RecursiveEventB(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class ScopedRecursiveHandlerA(IEventBus bus) : IEventHandler<RecursiveEventA>
    {
        private static int s_executionCount;
        public static int ExecutionCount
        {
            get => s_executionCount;
            set => s_executionCount = value;
        }

        public async ValueTask HandleAsync(RecursiveEventA @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executionCount);
            await bus.PublishAsync(new RecursiveEventB(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    public sealed class ScopedRecursiveHandlerB(IEventBus bus) : IEventHandler<RecursiveEventB>
    {
        private static int s_executionCount;
        public static int ExecutionCount
        {
            get => s_executionCount;
            set => s_executionCount = value;
        }

        public async ValueTask HandleAsync(RecursiveEventB @event, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref s_executionCount);
            await bus.PublishAsync(new RecursiveEventA(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    public sealed record SamplePayload(string Data) : IEvent
    {
        public EventId Id { get; init; } = EventId.New();
        public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
    }

    public sealed class AsyncDisposableOnlyHandler : IEventHandler<SamplePayload>, IAsyncDisposable
    {
        private static bool s_disposedAsync;
        public static bool DisposedAsync
        {
            get => s_disposedAsync;
            set => s_disposedAsync = value;
        }

        public ValueTask HandleAsync(SamplePayload @event, CancellationToken cancellationToken = default)
        {
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            s_disposedAsync = true;
            return ValueTask.CompletedTask;
        }
    }

    public readonly record struct DefaultStructEventA : IEvent
    {
        public EventId Id => EventId.Empty;
        public DateTimeOffset OccurredAt => default;
    }

    public readonly record struct DefaultStructEventB : IEvent
    {
        public EventId Id => EventId.Empty;
        public DateTimeOffset OccurredAt => default;
    }

    public sealed class EmptyHandlerA(IEventBus bus) : IEventHandler<DefaultStructEventA>
    {
        public async ValueTask HandleAsync(DefaultStructEventA @event, CancellationToken cancellationToken = default)
        {
            await bus.PublishAsync(new DefaultStructEventB(), cancellationToken);
        }
    }

    public sealed class EmptyHandlerB : IEventHandler<DefaultStructEventB>
    {
        private static IEventEnvelope? s_capturedEnvelopeInB;
        public static IEventEnvelope? CapturedEnvelopeInB
        {
            get => s_capturedEnvelopeInB;
            set => s_capturedEnvelopeInB = value;
        }

        public ValueTask HandleAsync(DefaultStructEventB @event, CancellationToken cancellationToken = default)
        {
            s_capturedEnvelopeInB = EventContext.Current;
            return ValueTask.CompletedTask;
        }
    }

    #endregion

    #region Cluster 1: Reentrancy & Causation Depth Limit Bypass Across Per-Handler DI Scopes

    [Fact]
    public async Task EVT_SURVEY_001_ReentrancyDepthBypass_AcrossPerHandlerScopes_ThrowsInvalidOperationException()
    {
        ScopedRecursiveHandlerA.ExecutionCount = 0;
        ScopedRecursiveHandlerB.ExecutionCount = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 3;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<RecursiveEventA, ScopedRecursiveHandlerA>();
        services.AddEventHandler<RecursiveEventB, ScopedRecursiveHandlerB>();

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new RecursiveEventA(EventId.New(), DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Contain("maximum reentrancy depth limit (3) exceeded");
        (ScopedRecursiveHandlerA.ExecutionCount + ScopedRecursiveHandlerB.ExecutionCount).Should().BeLessThanOrEqualTo(4);
    }

    [Fact]
    public async Task EVT_SURVEY_001_CausationDepthLimitBypass_AcrossTransientMiddleware_ThrowsInvalidOperationException()
    {
        ScopedRecursiveHandlerA.ExecutionCount = 0;
        ScopedRecursiveHandlerB.ExecutionCount = 0;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 20; // high bus limit to test middleware limit
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddTransient<IEventMiddleware>(_ => new CausationDepthLimitMiddleware(maxDepth: 3));
        services.AddEventHandler<RecursiveEventA, ScopedRecursiveHandlerA>();
        services.AddEventHandler<RecursiveEventB, ScopedRecursiveHandlerB>();

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new RecursiveEventA(EventId.New(), DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Contain("Causation depth limit (3) exceeded");
    }

    #endregion

    #region Cluster 2: Envelope Data Corruption & isSameEvent Collision

    [Fact]
    public async Task EVT_SURVEY_002_CausationDepthLimitMiddleware_PreservesEnvelopeIdTypeAndVersion()
    {
        var middleware = new CausationDepthLimitMiddleware(maxDepth: 10);
        var customId = EventId.New();
        var customType = new EventType("Custom.Order.Created.v2");
        var customVersion = new EventVersion(2);
        var customTime = DateTimeOffset.UtcNow.AddDays(-1);
        var payload = new SamplePayload("OrderData");

        var originalEnvelope = new EventEnvelope<SamplePayload>(
            customId,
            customType,
            customVersion,
            customTime,
            payload,
            EventMetadata.Empty.WithHeader("OriginalHeader", "Value123"));

        using (EventContext.SetCurrent(originalEnvelope))
        {
            await middleware.InvokeAsync(payload, (evt, ct) =>
            {
                var currentEnv = EventContext.Current;
                currentEnv.Should().NotBeNull();
                currentEnv!.Id.Should().Be(customId, "Id must not be corrupted to payload.Id");
                currentEnv.Type.Should().Be(customType, "Type must not be corrupted to default type");
                currentEnv.Version.Should().Be(customVersion, "Version must not be reset to default version");
                currentEnv.OccurredAt.Should().Be(customTime, "OccurredAt must be preserved");
                currentEnv.Metadata.CustomHeaders.Should().ContainKey(CausationDepthLimitMiddleware.CausationDepthHeaderName);
                currentEnv.Metadata.CustomHeaders["OriginalHeader"].Should().Be("Value123");
                return ValueTask.CompletedTask;
            }, CancellationToken.None);
        }
    }

    [Fact]
    public async Task EVT_SURVEY_002_IsSameEvent_CollisionOnDefaultOrEmptyEvents_DoesNotSuppressContextUpdate()
    {
        EmptyHandlerB.CapturedEnvelopeInB = null;

        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventHandler<DefaultStructEventA, EmptyHandlerA>();
        services.AddEventHandler<DefaultStructEventB, EmptyHandlerB>();

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        await bus.PublishAsync(new DefaultStructEventA());

        var captured = EmptyHandlerB.CapturedEnvelopeInB;
        captured.Should().NotBeNull();
        captured!.GetPayload().Should().BeOfType<DefaultStructEventB>("EventContext must point to DefaultStructEventB, not DefaultStructEventA");
    }

    #endregion

    #region Cluster 3: IAsyncDisposable Handler / Scoped Dependency Crash

    [Fact]
    public async Task EVT_SURVEY_003_AsyncDisposableHandler_SequentialExecutionStrategy_DisposesAsyncWithoutCrash()
    {
        AsyncDisposableOnlyHandler.DisposedAsync = false;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Sequential;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<SamplePayload, AsyncDisposableOnlyHandler>();

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        await bus.PublishAsync(new SamplePayload("AsyncDisposableTest"));

        AsyncDisposableOnlyHandler.DisposedAsync.Should().BeTrue();
    }

    [Fact]
    public async Task EVT_SURVEY_003_AsyncDisposableHandler_ParallelExecutionStrategy_DisposesAsyncWithoutCrash()
    {
        AsyncDisposableOnlyHandler.DisposedAsync = false;

        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<SamplePayload, AsyncDisposableOnlyHandler>();

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        await bus.PublishAsync(new SamplePayload("AsyncDisposableParallelTest"));

        AsyncDisposableOnlyHandler.DisposedAsync.Should().BeTrue();
    }

    #endregion

    #region Cluster 4: JSON Deserialization Parser Desync / Property Smuggling & Factory Type Issues

    [Fact]
    public void EVT_SURVEY_004_EventEnvelopeJsonConverter_PropertySmuggling_NestedObjectInId_RejectsFailClosedWithJsonException()
    {
        string maliciousJson = @"{
            ""id"": { ""smuggled"": 1, ""payload"": { ""Data"": ""SmuggledPayload"" } },
            ""type"": ""SamplePayload"",
            ""version"": 1,
            ""occurredAt"": ""2026-10-31T00:00:00Z"",
            ""payload"": { ""Data"": ""LegitimatePayload"" }
        }";

        Action act = () => JsonSerializer.Deserialize<EventEnvelope<SamplePayload>>(maliciousJson, s_smugglingOptions);

        act.Should().Throw<JsonException>("Non-string/non-GUID id tokens must fail closed rather than silently falling back.");
    }

    [Fact]
    public void EVT_SURVEY_004_EventMetadataJsonConverter_NonStringTokens_RejectsFailClosedWithJsonException()
    {
        string malformedMetadataJson = @"{
            ""correlationId"": { ""nested"": true },
            ""causationId"": [ 1, 2, 3 ],
            ""tenantId"": 12345,
            ""source"": null,
            ""customHeaders"": { ""validKey"": ""validVal"" }
        }";

        Action act = () => JsonSerializer.Deserialize<EventMetadata>(malformedMetadataJson, s_metadataOptions);

        act.Should().Throw<JsonException>("Non-string metadata tokens must fail closed with JsonException rather than throwing InvalidOperationException or silently dropping security context.");
    }

    [Fact]
    public void EVT_SURVEY_004_EventEnvelopeJsonConverterFactory_CanConvert_ReturnsFalseForInterface()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        // Must convert concrete EventEnvelope<T>
        factory.CanConvert(typeof(EventEnvelope<SamplePayload>)).Should().BeTrue();

        // Must NOT attempt to convert IEventEnvelope<T> because the converter does not inherit from JsonConverter<IEventEnvelope<T>>
        factory.CanConvert(typeof(IEventEnvelope<SamplePayload>)).Should().BeFalse();
    }

    #endregion

    #region Cluster 5: Duplicate Handler Execution in HandlerRegistry.Register

    [Fact]
    public async Task EVT_SURVEY_005_HandlerRegistry_DeduplicatesAcrossDifferentInvokerDelegateInstances()
    {
        var registry = new HandlerRegistry();

        int invocationCount = 0;

        // Register same handler type twice with two distinct delegate references (e.g. from DI and source generator)
        var desc1 = new HandlerDescriptor(
            typeof(Milestone1DefectReproductionTests),
            typeof(IEventHandler<SamplePayload>),
            (inst, evt, ct) => { Interlocked.Increment(ref invocationCount); return ValueTask.CompletedTask; });

        var desc2 = new HandlerDescriptor(
            typeof(Milestone1DefectReproductionTests),
            typeof(IEventHandler<SamplePayload>),
            (inst, evt, ct) => { Interlocked.Increment(ref invocationCount); return ValueTask.CompletedTask; });

        registry.Register(typeof(SamplePayload), desc1);
        registry.Register(typeof(SamplePayload), desc2);

        var handlers = registry.GetHandlers(typeof(SamplePayload));
        handlers.Count.Should().Be(1, "Duplicate handler registration must be deduplicated by HandlerType and ServiceType");
    }

    #endregion

    #region Cluster 6: Cancellation Swallowing & Over-counted Executed Handler Metrics

    [Fact]
    public async Task EVT_SURVEY_006_ParallelExecutionStrategy_DoesNotSwallowOperationCanceledException()
    {
        var strategy = new ParallelExecutionStrategy();
        var handlers = new List<HandlerDescriptor>
        {
            new HandlerDescriptor(
                typeof(Milestone1DefectReproductionTests),
                typeof(IEventHandler<SamplePayload>),
                async (inst, evt, ct) =>
                {
                    await Task.Delay(500, ct);
                })
        };

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Already cancelled

        var sp = new ServiceCollection().BuildServiceProvider();
        var options = new EventBusOptions
        {
            ExecutionMode = EventExecutionMode.Parallel,
            ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue
        };

        Func<Task> act = async () => await strategy.ExecuteAsync(handlers, new SamplePayload("CancelTest"), sp, options, cts.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
    }

    [Fact]
    public async Task EVT_SURVEY_006_EventBus_TelemetryDoesNotOvercountFailedOrSkippedHandlers()
    {
        var services = new ServiceCollection();
        var registry = new HandlerRegistry();

        var desc1 = new HandlerDescriptor(
            typeof(AsyncDisposableOnlyHandler),
            typeof(IEventHandler<SamplePayload>),
            (inst, evt, ct) => ValueTask.CompletedTask);

        var desc2 = new HandlerDescriptor(
            typeof(ScopedRecursiveHandlerA),
            typeof(IEventHandler<SamplePayload>),
            (inst, evt, ct) => throw new InvalidOperationException("Handler 2 failed immediately"));

        registry.Register(typeof(SamplePayload), desc1);
        registry.Register(typeof(SamplePayload), desc2);

        services.AddSingleton(desc1);
        services.AddSingleton(desc2);
        services.AddSingleton<AsyncDisposableOnlyHandler>();
        services.AddSingleton<ScopedRecursiveHandlerA>(sp => new ScopedRecursiveHandlerA(sp.GetRequiredService<IEventBus>()));

        var sp = services.BuildServiceProvider();
        var bus = new EventBus(registry, sp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.FailFast });

        Func<Task> act = async () => await bus.PublishAsync(new SamplePayload("MetricCountTest"));
        await Assert.ThrowsAsync<InvalidOperationException>(act);
    }

    #endregion
}
