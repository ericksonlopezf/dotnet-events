// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Diagnostics;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Exceptions;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.UnitTests.Common;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.UnitTests;

[Collection("DiagnosticsSequential")]
[Trait("Category", "Unit")]
public sealed class ForensicRemediationRegressionTests
{
    public sealed record SampleDomainEvent(EventId Id, DateTimeOffset OccurredAt, string Name) : IDomainEvent;

    public sealed record FanoutCascadeEvent(EventId Id, DateTimeOffset OccurredAt, int RemainingDepth) : IEvent;

    [Fact]
    public void EventId_New_IntraMillisecondBurst_IsStrictlyMonotonicAcrossAllTfms()
    {
        var fixedTimestamp = new DateTimeOffset(2026, 12, 7, 15, 30, 0, TimeSpan.Zero);
        var ids = new EventId[1024];

        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = EventId.New(fixedTimestamp);
        }

        for (int i = 1; i < ids.Length; i++)
        {
            (ids[i] > ids[i - 1]).Should().BeTrue($"UUIDv7 at index {i} ({ids[i]}) must be strictly greater than index {i - 1} ({ids[i - 1]})");
            ((ids[i].Value.ToByteArray()[7] >> 4) & 0x0F).Should().Be(7);
        }
    }

    [Fact]
    public void EventMetadata_WithHeaderAndInit_EnforcesReadOnlyDictionaryAndStripsOriginalCloudEventIdOnChild()
    {
        var parent = new EventMetadataBuilder()
            .WithCorrelationId("corr-parent")
            .WithTenantId("  tenant-canonical  ")
            .WithHeader("originalceid", "legacy-non-guid-id")
            .WithHeader("X-Trace", "123")
            .Build();

        parent.TenantId.Value.Should().Be("tenant-canonical");

        var updated = parent.WithHeader("X-Extra", "456");
        Action mutateAttempt = () => ((IDictionary<string, string>)updated.CustomHeaders)["Injected"] = "Evil";
        mutateAttempt.Should().Throw<NotSupportedException>();

        var nullInit = updated with { CustomHeaders = null! };
        nullInit.CustomHeaders.Should().NotBeNull();
        nullInit.CustomHeaders.Should().BeEmpty();

        var parentEnvelope = EventEnvelope.Create(
            new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "Parent"),
            parent);
        var child = EventMetadata.CreateChildFrom(parentEnvelope);
        child.CustomHeaders.Should().ContainKey("X-Trace");
        child.CustomHeaders.Should().NotContainKey("originalceid");
    }

    [Fact]
    public void EventContext_EmptyIdentifiersReturnNull_EmptyEventIdDoesNotPoison_AndOutOfOrderDisposeIsSafe()
    {
        EventContext.Clear();

        var emptyEnvelope = new EventEnvelope<SampleDomainEvent>(
            EventId.New(),
            EventType.From("sample.domain"),
            EventVersion.V1,
            DateTimeOffset.UtcNow,
            new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "EmptyMeta"),
            EventMetadata.Empty);

        using (EventContext.SetCurrent(emptyEnvelope))
        {
            EventContext.CorrelationId.Should().BeNull();
            EventContext.CausationId.Should().BeNull();
            EventContext.TenantId.Should().BeNull();

            EventContext.MarkHandlerCompleted(EventId.Empty, typeof(ForensicRemediationRegressionTests));
            EventContext.IsHandlerCompleted(EventId.Empty, typeof(ForensicRemediationRegressionTests)).Should().BeFalse();
        }

        // Out-of-order Scope.Dispose() must not overwrite inner active scope
        var outerMeta = new EventMetadataBuilder().WithTenantId("outer-tenant").Build();
        var innerMeta = new EventMetadataBuilder().WithTenantId("inner-tenant").Build();
        var outerEnv = EventEnvelope.Create(new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "Outer"), outerMeta);
        var innerEnv = EventEnvelope.Create(new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "Inner"), innerMeta);

        var outerScope = EventContext.SetCurrent(outerEnv);
        var innerScope = EventContext.SetCurrent(innerEnv);

        outerScope.Dispose();
        EventContext.TenantId?.Value.Should().Be("inner-tenant");

        innerScope.Dispose();
        EventContext.Clear();
        EventContext.Current.Should().BeNull();
    }

    [Fact]
    public async Task EventBus_MaxTotalCascadeDispatches_BlocksExponentialFanoutDoS()
    {
        var services = new ServiceCollection();
        int dispatches = 0;

        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 16;
            opts.MaxTotalCascadeDispatches = 15;
        });

        services.AddSingleton<Action>(() => Interlocked.Increment(ref dispatches));
        services.AddEventHandler<FanoutCascadeEvent, FanoutHandler>();

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new FanoutCascadeEvent(EventId.New(), DateTimeOffset.UtcNow, 5));

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*exponential event amplification cascade*");
        dispatches.Should().BeLessThanOrEqualTo(16);
    }

    [Fact]
    public async Task ParallelExecutionStrategy_SingleHandler_AggregateAndContinue_WrapsInEventDispatchException()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<SampleDomainEvent, AlwaysFailingHandler>();

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "SingleFail"));

        var ex = (await act.Should().ThrowAsync<EventDispatchException>()).Which;
        ex.InnerExceptions.Should().ContainSingle();
    }

    [Fact]
    public async Task ParallelExecutionStrategy_FailFast_PreservesPrimaryFailureOverCanceledSibling()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ErrorPolicy = ErrorHandlingPolicy.FailFast;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<SampleDomainEvent, ImmediateDomainExceptionHandler>();
        services.AddEventHandler<SampleDomainEvent, SlowCancellationSensitiveHandler>();

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "FailFastRace"));

        await act.Should().ThrowAsync<ArithmeticException>().WithMessage("PrimaryDomainFailure");
    }

    [Fact]
    public async Task EventBus_PolymorphicInterfaceHandlerAndDiDecorator_DispatchesCorrectly()
    {
        var log = new List<string>();
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddEventBus();

        // Polymorphic base interface handler
        services.AddEventHandler<IDomainEvent, PolymorphicDomainAuditHandler>();

        // Concrete handler registered via source-generator token pattern and wrapped by a DI decorator
        services.AddScoped<ConcreteSampleHandler>();
        services.AddScoped<IEventHandler<SampleDomainEvent>>(sp =>
            new SampleHandlerDecorator(sp.GetRequiredService<ConcreteSampleHandler>(), sp.GetRequiredService<List<string>>()));
        services.AddSingleton(new HandlerRegistrationToken(
            typeof(SampleDomainEvent),
            new EricksonLopez.Events.Bus.Registry.HandlerDescriptor(
                typeof(ConcreteSampleHandler),
                typeof(IEventHandler<SampleDomainEvent>),
                static (inst, evt, ct) => ((IEventHandler<SampleDomainEvent>)inst).HandleAsync((SampleDomainEvent)evt, ct))));

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        await bus.PublishAsync(new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "PolyTest"));

        log.Should().Contain("Decorator:Before");
        log.Should().Contain("Concrete:PolyTest");
        log.Should().Contain("Decorator:After");
        log.Should().Contain("Polymorphic:PolyTest");
    }

    [Fact]
    public async Task EventBus_ThrowOnUnregisteredEvent_ThrowsEventTypeNotFoundException()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts => opts.ThrowOnUnregisteredEvent = true);

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () => await bus.PublishAsync(new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "Unregistered"));

        var ex = (await act.Should().ThrowAsync<EventTypeNotFoundException>()).Which;
        ex.EventType.Value.Should().Contain(nameof(SampleDomainEvent));
    }

    [Fact]
    public async Task EventBusDiagnostics_TagRedactor_SanitizesExceptionMessageTag()
    {
        var previousRedactor = EventBusDiagnostics.TagRedactor;
        try
        {
            EventBusDiagnostics.TagRedactor = (key, val) =>
                key == "exception.message" ? "[REDACTED]" : val;

            using var activityScope = new ActivityTestScope(EventBusDiagnostics.SourceName);

            var services = new ServiceCollection();
            services.AddEventBus();
            services.AddEventHandler<SampleDomainEvent, SecretLeakingExceptionHandler>();

            using var sp = services.BuildServiceProvider();
            var bus = sp.GetRequiredService<IEventBus>();

            Func<Task> act = async () => await bus.PublishAsync(new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "PII"));
            await act.Should().ThrowAsync<InvalidOperationException>();

            activityScope.StoppedActivities.Should().NotBeEmpty();
            foreach (var activity in activityScope.StoppedActivities)
            {
                var statusDescription = activity.StatusDescription ?? string.Empty;
                statusDescription.Should().NotContain("ssn=123-45-6789");

                var msgTag = activity.TagObjects.FirstOrDefault(t => t.Key == "exception.message").Value as string;
                if (msgTag is not null)
                {
                    msgTag.Should().Be("[REDACTED]");
                }
            }
        }
        finally
        {
            EventBusDiagnostics.TagRedactor = previousRedactor;
        }
    }

    [Fact]
    public async Task InMemoryEventPublisher_ValueEqualRecordHandlers_UnsubscribesExactReferenceOnly()
    {
        var invocations = new List<int>();
        var handlerA = new ValueEqualRecordHandler("shared", () => invocations.Add(1));
        var handlerB = new ValueEqualRecordHandler("shared", () => invocations.Add(2));

        handlerA.Equals(handlerB).Should().BeTrue();
        ReferenceEquals(handlerA, handlerB).Should().BeFalse();

        var publisher = new InMemoryEventPublisher();
        publisher.Subscribe(handlerA);
        publisher.Subscribe(handlerB);

        publisher.Unsubscribe(handlerA);

        await publisher.PublishAsync(new SampleDomainEvent(EventId.New(), DateTimeOffset.UtcNow, "RefEq"));

        invocations.Should().Equal(2);
    }

    private sealed class FanoutHandler(IEventBus bus, Action onHandle) : IEventHandler<FanoutCascadeEvent>
    {
        public async ValueTask HandleAsync(FanoutCascadeEvent eventInstance, CancellationToken cancellationToken = default)
        {
            onHandle();
            if (eventInstance.RemainingDepth > 0)
            {
                for (int i = 0; i < 4; i++)
                {
                    await bus.PublishAsync(
                        new FanoutCascadeEvent(EventId.New(), DateTimeOffset.UtcNow, eventInstance.RemainingDepth - 1),
                        cancellationToken);
                }
            }
        }
    }

    private sealed class AlwaysFailingHandler : IEventHandler<SampleDomainEvent>
    {
        public ValueTask HandleAsync(SampleDomainEvent eventInstance, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Boom");
    }

    private sealed class ImmediateDomainExceptionHandler : IEventHandler<SampleDomainEvent>
    {
        public ValueTask HandleAsync(SampleDomainEvent eventInstance, CancellationToken cancellationToken = default)
            => throw new ArithmeticException("PrimaryDomainFailure");
    }

    private sealed class SlowCancellationSensitiveHandler : IEventHandler<SampleDomainEvent>
    {
        public async ValueTask HandleAsync(SampleDomainEvent eventInstance, CancellationToken cancellationToken = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
        }
    }

    private sealed class PolymorphicDomainAuditHandler(List<string> log) : IEventHandler<IDomainEvent>
    {
        public ValueTask HandleAsync(IDomainEvent eventInstance, CancellationToken cancellationToken = default)
        {
            if (eventInstance is SampleDomainEvent sample)
            {
                log.Add($"Polymorphic:{sample.Name}");
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class ConcreteSampleHandler(List<string> log) : IEventHandler<SampleDomainEvent>
    {
        public ValueTask HandleAsync(SampleDomainEvent eventInstance, CancellationToken cancellationToken = default)
        {
            log.Add($"Concrete:{eventInstance.Name}");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class SampleHandlerDecorator(IEventHandler<SampleDomainEvent> inner, List<string> log) : IEventHandler<SampleDomainEvent>
    {
        public async ValueTask HandleAsync(SampleDomainEvent eventInstance, CancellationToken cancellationToken = default)
        {
            log.Add("Decorator:Before");
            await inner.HandleAsync(eventInstance, cancellationToken);
            log.Add("Decorator:After");
        }
    }

    private sealed class SecretLeakingExceptionHandler : IEventHandler<SampleDomainEvent>
    {
        public ValueTask HandleAsync(SampleDomainEvent eventInstance, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Sensitive failure for ssn=123-45-6789");
    }

    private sealed record ValueEqualRecordHandler(string Key) : IEventHandler<SampleDomainEvent>
    {
        private readonly Action _callback = static () => { };

        public ValueEqualRecordHandler(string key, Action callback)
            : this(key)
        {
            _callback = callback;
        }

        public bool Equals(ValueEqualRecordHandler? other) => other is not null && string.Equals(Key, other.Key, StringComparison.Ordinal);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Key);

        public ValueTask HandleAsync(SampleDomainEvent eventInstance, CancellationToken cancellationToken = default)
        {
            _callback();
            return ValueTask.CompletedTask;
        }
    }
}
