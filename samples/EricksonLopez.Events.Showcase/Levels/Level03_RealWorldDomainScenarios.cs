// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Showcase.Support;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 03: Real-world Clean Architecture & DDD scenarios using InMemoryEventPublisher and local Outbox staging.
/// </summary>
public sealed class Level03_RealWorldDomainScenarios : ILevel
{
    public int LevelNumber => 3;
    public string Title => "Real-World Domain Scenarios (DDD & In-Memory Pub/Sub)";

    public async Task RunAsync()
    {
        // 1. Aggregate root emits pure domain events
        var order = new OrderAggregate(OrderId.New(), CustomerId.New(), Money.Usd(599.00m));
        order.Cancel("Customer requested modification");
        ShowcaseAssert.Equal(2, order.DomainEvents.Count, "Aggregate emitted OrderPlaced and OrderCancelled domain events.");

        // 2. Standalone InMemoryEventPublisher (DI-free) for both IEventHandler and IEnvelopeEventHandler
        var publisher = new InMemoryEventPublisher { MaxReentrancyDepth = 8 };
        var placedDomainHandler = new OrderPlacedDomainHandler();
        var cancelledDomainHandler = new OrderCancelledDomainHandler();
        var shippedEnvelopeHandler = new OrderShippedEnvelopeAuditHandler();

        publisher.Subscribe<OrderPlacedDomainEvent>(placedDomainHandler);
        publisher.Subscribe<OrderCancelledDomainEvent>(cancelledDomainHandler);
        publisher.Subscribe<OrderShippedIntegrationEvent>(shippedEnvelopeHandler);

        foreach (IDomainEvent domainEvent in order.DomainEvents)
        {
            await publisher.PublishAsync(domainEvent, CancellationToken.None);
            if (domainEvent is OrderPlacedDomainEvent placed)
            {
                await publisher.PublishAsync(placed, CancellationToken.None);
            }
            else if (domainEvent is OrderCancelledDomainEvent cancelled)
            {
                await publisher.PublishAsync(cancelled, CancellationToken.None);
            }
        }

        ShowcaseAssert.True(placedDomainHandler.Recorded, "OrderPlacedDomainHandler executed.");
        ShowcaseAssert.True(cancelledDomainHandler.Recorded, "OrderCancelledDomainHandler executed.");

        // 3. Publish envelope via InMemoryEventPublisher + stage to local outbox
        var shipped = new OrderShippedIntegrationEvent(
            EventId.New(),
            order.Id.Value,
            "TRK-SHOWCASE-001",
            "DHL",
            DateTimeOffset.UtcNow);

        var metadata = new EventMetadataBuilder()
            .WithCorrelationId(CorrelationId.New())
            .WithCausationId(CausationId.From("CMD-SHIP-ORDER"))
            .WithTenantId(TenantId.From("tenant-retail-eu"))
            .Build();

        var envelope = EventEnvelope.Create(shipped, metadata);
        await ((IEventPublisher)publisher).PublishEnvelopeAsync(envelope, CancellationToken.None);
        ShowcaseAssert.Equal(1, shippedEnvelopeHandler.AuditTrail.Count, "Envelope handler received envelope.");

        // Unsubscribe both handler kinds
        publisher.Unsubscribe<OrderPlacedDomainEvent>(placedDomainHandler);
        publisher.Unsubscribe<OrderShippedIntegrationEvent>(shippedEnvelopeHandler);

        // 4. Local Archetype III Outbox staging
        var outbox = new InMemoryOutboxStore(EventsJsonSerializerOptionsExtensions.CreateDefaultOptions());
        var integrationOrder = new OrderPlacedIntegrationEvent(
            EventId.New(),
            order.Id.Value,
            order.CustomerId.Value,
            order.Total.Amount,
            order.Total.Currency,
            ImmutableArray.Create("SKU-MONITOR-4K"),
            DateTimeOffset.UtcNow);
        await outbox.EnqueueAsync(EventEnvelope.Create(integrationOrder, metadata), CancellationToken.None);
        order.ClearDomainEvents();

        ShowcaseAssert.Equal(1, outbox.Records.Count, "Integration event staged in local InMemoryOutboxStore.");
        ShowcaseAssert.Equal(0, order.DomainEvents.Count, "Domain events cleared after staging.");
        Console.WriteLine($"  Outbox Staged Records : {outbox.Records.Count}");
        Console.WriteLine($"  Envelope Audit Trail  : {string.Join(", ", shippedEnvelopeHandler.AuditTrail)}");
    }
}
