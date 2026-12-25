// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

[assembly: EventSource("showcase-platform")]

namespace EricksonLopez.Events.Showcase.Support;

public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.CreateVersion7());
}

public readonly record struct CustomerId(Guid Value)
{
    public static CustomerId New() => new(Guid.CreateVersion7());
}

public readonly record struct Money(decimal Amount, string Currency)
{
    public static Money Usd(decimal amount) => new(amount, "USD");
}

public sealed record OrderPlacedDomainEvent(
    EventId Id,
    OrderId OrderId,
    CustomerId CustomerId,
    Money TotalAmount,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record OrderCancelledDomainEvent(
    EventId Id,
    OrderId OrderId,
    string Reason,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed class OrderAggregate
{
    private readonly List<IDomainEvent> _domainEvents = new();

    public OrderId Id { get; }
    public CustomerId CustomerId { get; }
    public Money Total { get; }
    public bool IsCancelled { get; private set; }
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public OrderAggregate(OrderId id, CustomerId customerId, Money total)
    {
        Id = id;
        CustomerId = customerId;
        Total = total;

        _domainEvents.Add(new OrderPlacedDomainEvent(
            EventId.New(),
            id,
            customerId,
            total,
            DateTimeOffset.UtcNow));
    }

    public void Cancel(string reason)
    {
        if (IsCancelled)
        {
            return;
        }

        IsCancelled = true;
        _domainEvents.Add(new OrderCancelledDomainEvent(
            EventId.New(),
            Id,
            reason,
            DateTimeOffset.UtcNow));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}

[EventName("showcase.orders.order-placed")]
[EventVersion(1)]
[EventSource("ordering-service")]
public sealed record OrderPlacedIntegrationEvent(
    EventId Id,
    Guid OrderId,
    Guid CustomerId,
    decimal TotalAmount,
    string Currency,
    ImmutableArray<string> LineItems,
    DateTimeOffset OccurredAt) : IIntegrationEvent;

[EventName("showcase.orders.order-shipped")]
[EventVersion(1)]
[EventSource("fulfillment-service")]
public sealed record OrderShippedIntegrationEvent(
    EventId Id,
    Guid OrderId,
    string TrackingNumber,
    string CarrierCode,
    DateTimeOffset OccurredAt) : IIntegrationEvent;

[EventName("showcase.inventory.stock-reserved")]
[EventVersion(2)]
[EventSource("inventory-service")]
public sealed record InventoryReservedIntegrationEvent(
    EventId Id,
    Guid OrderId,
    string WarehouseCode,
    int Quantity,
    DateTimeOffset OccurredAt) : IIntegrationEvent;

[EventName("showcase.telemetry.heartbeat")]
[EventVersion(1)]
public readonly record struct TelemetryHeartbeatEvent(
    EventId Id,
    string NodeName,
    int ActiveWorkers,
    DateTimeOffset OccurredAt) : IEvent;

[EventName("showcase.audit.base")]
[EventVersion(1)]
public abstract record AuditBaseEvent(
    EventId Id,
    string ActorId,
    DateTimeOffset OccurredAt) : IEvent;

[EventName("showcase.audit.user-security")]
[EventVersion(1)]
[EventSource("identity-service")]
public sealed record UserSecurityAuditEvent(
    EventId Id,
    string ActorId,
    string Action,
    DateTimeOffset OccurredAt) : AuditBaseEvent(Id, ActorId, OccurredAt);

[EventName("showcase.diagnostics.unhandled")]
[EventVersion(1)]
public sealed record UnhandledDiagnosticEvent(
    EventId Id,
    string Category,
    DateTimeOffset OccurredAt) : IDomainEvent;

[EventName("showcase.cascade.hop")]
[EventVersion(1)]
public sealed record CascadeHopEvent(
    EventId Id,
    int RemainingHops,
    DateTimeOffset OccurredAt) : IDomainEvent;

[EventName("showcase.payments.attempted")]
[EventVersion(1)]
[EventSource("payments-service")]
public sealed record PaymentAttemptedEvent(
    EventId Id,
    Guid OrderId,
    decimal Amount,
    DateTimeOffset OccurredAt) : IIntegrationEvent;
