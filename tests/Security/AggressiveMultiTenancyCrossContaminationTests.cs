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
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Security.Tests;

[Trait("Category", "Security")]
[Trait("SubCategory", "MultiTenancy")]
public sealed class AggressiveMultiTenancyCrossContaminationTests
{
    public sealed record MultiTenantOrderEvent(
        EventId Id,
        DateTimeOffset OccurredAt,
        TenantId ExpectedTenant,
        string OrderNumber) : IEvent;

    public interface ITenantScopedService
    {
        TenantId CurrentTenant { get; set; }
        string TrackingId { get; }
    }

    public sealed class TenantScopedService : ITenantScopedService
    {
        public TenantId CurrentTenant { get; set; } = TenantId.Empty;
        public string TrackingId { get; } = Guid.NewGuid().ToString("N");
    }

    public sealed class MultiTenantAuditingHandler : IEventHandler<MultiTenantOrderEvent>
    {
        private readonly ITenantScopedService _scopedService;
        public static readonly ConcurrentBag<(TenantId Expected, TenantId ObservedAmbient, TenantId ObservedScoped)> Contaminations = new();
        public static readonly ConcurrentBag<string> SeenScopeIds = new();

        public MultiTenantAuditingHandler(ITenantScopedService scopedService)
        {
            _scopedService = scopedService;
        }

        public async ValueTask HandleAsync(MultiTenantOrderEvent @event, CancellationToken cancellationToken = default)
        {
            _scopedService.CurrentTenant = @event.ExpectedTenant;
            SeenScopeIds.Add(_scopedService.TrackingId);

            await Task.Yield();
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);

            var ambientTenant = EventContext.TenantId ?? TenantId.Empty;
            var scopedTenant = _scopedService.CurrentTenant;

            if (ambientTenant != @event.ExpectedTenant || scopedTenant != @event.ExpectedTenant)
            {
                Contaminations.Add((@event.ExpectedTenant, ambientTenant, scopedTenant));
            }
        }

        public static void Reset()
        {
            Contaminations.Clear();
            SeenScopeIds.Clear();
        }
    }

    [Fact]
    public async Task MultiTenant_MassiveConcurrentDispatch_NeverLeaksTenantContextAcrossThreads()
    {
        // Arrange
        MultiTenantAuditingHandler.Reset();

        var services = new ServiceCollection();
        services.AddScoped<ITenantScopedService, TenantScopedService>();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
        });
        services.AddEventHandler<MultiTenantOrderEvent, MultiTenantAuditingHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        const int tenantCount = 10;
        const int eventsPerTenant = 100;
        var tenants = new List<TenantId>();
        for (int t = 0; t < tenantCount; t++)
        {
            tenants.Add(TenantId.From($"tenant-cluster-{t}"));
        }

        var tasks = new List<Task>();

        // Act: Concurrently blast 1,000 events interleaved across 10 distinct tenants
        for (int i = 0; i < eventsPerTenant; i++)
        {
            foreach (var tenant in tenants)
            {
                var capturedTenant = tenant;
                int seq = i;

                tasks.Add(Task.Run(async () =>
                {
                    var evt = new MultiTenantOrderEvent(
                        EventId.New(),
                        DateTimeOffset.UtcNow,
                        capturedTenant,
                        $"ORD-{capturedTenant}-{seq}");

                    var meta = new EventMetadataBuilder()
                        .WithTenantId(capturedTenant)
                        .WithCorrelationId($"corr-{capturedTenant}-{seq}")
                        .Build();

                    var env = EventEnvelope.Create(evt, meta);
                    await bus.PublishEnvelopeAsync(env);
                }));
            }
        }

        await Task.WhenAll(tasks);

        // Assert: 1,000 distinct handler invocations ran with ZERO cross-contamination
        MultiTenantAuditingHandler.SeenScopeIds.Count.Should().Be(tenantCount * eventsPerTenant);
        MultiTenantAuditingHandler.SeenScopeIds.Distinct().Count().Should().Be(
            tenantCount * eventsPerTenant,
            "Each handler invocation under CreatePerHandler must execute within a completely unique IServiceScope instance.");
        MultiTenantAuditingHandler.Contaminations.Should().BeEmpty(
            "Ambient EventContext.TenantId and scoped service tenant identity must never cross-contaminate concurrent dispatch flows.");
    }

    [Fact]
    public void MultiTenant_NestedChildPublish_PreservesParentTenantByDefaultAndAllowsExplicitOverride()
    {
        // Arrange
        var parentTenant = TenantId.From("tenant-parent-corp");
        var overriddenTenant = TenantId.From("tenant-subsidiary");

        TenantId? observedParentTenant = null;
        TenantId? observedInheritedChildTenant = null;
        TenantId? observedOverriddenChildTenant = null;

        var parentMeta = new EventMetadataBuilder().WithTenantId(parentTenant).Build();
        var parentEnv = EventEnvelope.Create(
            new MultiTenantOrderEvent(EventId.New(), DateTimeOffset.UtcNow, parentTenant, "PARENT-1"),
            parentMeta);

        // Act: Simulate parent event dispatching child events with ambient context
        using (EventContext.SetCurrent(parentEnv))
        {
            observedParentTenant = EventContext.TenantId;

            // 1. Child event published inheriting parent tenant
            var childMeta1 = EventMetadata.Create(tenantId: EventContext.TenantId);
            observedInheritedChildTenant = childMeta1.TenantId;

            // 2. Child event published with explicit override
            var childEvt2 = new MultiTenantOrderEvent(EventId.New(), DateTimeOffset.UtcNow, overriddenTenant, "CHILD-OVERRIDDEN");
            var childMeta2 = EventMetadata.Create(tenantId: overriddenTenant);
            using (EventContext.SetCurrent(EventEnvelope.Create(childEvt2, childMeta2)))
            {
                observedOverriddenChildTenant = EventContext.TenantId;
            }

            // Assert parent context was restored after inner scope disposed
            EventContext.TenantId.Should().Be(parentTenant);
        }

        // Assert
        observedParentTenant.Should().Be(parentTenant);
        observedInheritedChildTenant.Should().Be(parentTenant, "Child event should inherit parent ambient tenant");
        observedOverriddenChildTenant.Should().Be(overriddenTenant, "Child event should support explicit tenant override");
    }
}
