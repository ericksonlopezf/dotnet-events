// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;

namespace EricksonLopez.Events.Showcase.Support;

public sealed class OrderEmailNotificationHandler : IEventHandler<OrderPlacedIntegrationEvent>
{
    public bool Handled { get; private set; }
    public EventMetadata? CapturedMetadata { get; private set; }

    public ValueTask HandleAsync(OrderPlacedIntegrationEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        cancellationToken.ThrowIfCancellationRequested();
        Handled = true;
        CapturedMetadata = EventContext.Metadata;
        return ValueTask.CompletedTask;
    }
}

public sealed class OrderInventoryHandler : IEventHandler<OrderPlacedIntegrationEvent>
{
    public bool Handled { get; private set; }

    public ValueTask HandleAsync(OrderPlacedIntegrationEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        cancellationToken.ThrowIfCancellationRequested();
        Handled = true;
        return ValueTask.CompletedTask;
    }
}

public sealed class ThreadSafeAuditHandler : IEventHandler<OrderPlacedIntegrationEvent>
{
    private int _invocationCount;
    public int InvocationCount => Volatile.Read(ref _invocationCount);

    public ValueTask HandleAsync(OrderPlacedIntegrationEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _invocationCount);
        return ValueTask.CompletedTask;
    }
}

public sealed class ThreadSafeMetricsHandler : IEventHandler<OrderPlacedIntegrationEvent>
{
    private int _invocationCount;
    public int InvocationCount => Volatile.Read(ref _invocationCount);

    public ValueTask HandleAsync(OrderPlacedIntegrationEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _invocationCount);
        return ValueTask.CompletedTask;
    }
}

public sealed class FailingPaymentHandler : IEventHandler<PaymentAttemptedEvent>
{
    public ValueTask HandleAsync(PaymentAttemptedEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        throw new InvalidOperationException($"Simulated payment gateway timeout for order '{eventInstance.OrderId}'.");
    }
}

public sealed class PaymentAuditHandler : IEventHandler<PaymentAttemptedEvent>
{
    public bool Handled { get; private set; }

    public ValueTask HandleAsync(PaymentAttemptedEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        Handled = true;
        return ValueTask.CompletedTask;
    }
}

public sealed class PaymentLedgerHandler : IEventHandler<PaymentAttemptedEvent>
{
    public bool Handled { get; private set; }

    public ValueTask HandleAsync(PaymentAttemptedEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        Handled = true;
        return ValueTask.CompletedTask;
    }
}

public sealed class CancellationAwareOrderHandler : IEventHandler<OrderPlacedIntegrationEvent>
{
    public bool Completed { get; private set; }

    public async ValueTask HandleAsync(OrderPlacedIntegrationEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Delay(1, cancellationToken);
        Completed = true;
    }
}

public sealed class OrderShippedEnvelopeAuditHandler : IEnvelopeEventHandler<OrderShippedIntegrationEvent>
{
    public ConcurrentQueue<string> AuditTrail { get; } = new();

    public ValueTask HandleAsync(IEventEnvelope<OrderShippedIntegrationEvent> envelope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        cancellationToken.ThrowIfCancellationRequested();

        string tenant = envelope.Metadata.TenantId.IsEmpty ? "default" : envelope.Metadata.TenantId.Value;
        AuditTrail.Enqueue($"{envelope.Type}@v{envelope.Version}|tenant={tenant}|tracking={envelope.Payload.TrackingNumber}");
        return ValueTask.CompletedTask;
    }
}

public sealed class TelemetryHeartbeatHandler : IEventHandler<TelemetryHeartbeatEvent>
{
    private int _receivedCount;
    public int ReceivedCount => Volatile.Read(ref _receivedCount);

    public ValueTask HandleAsync(TelemetryHeartbeatEvent eventInstance, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _receivedCount);
        return ValueTask.CompletedTask;
    }
}

public sealed class PolymorphicAuditHandler : IEventHandler<AuditBaseEvent>
{
    public List<EventId> RecordedIds { get; } = new();

    public ValueTask HandleAsync(AuditBaseEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        cancellationToken.ThrowIfCancellationRequested();
        RecordedIds.Add(eventInstance.Id);
        return ValueTask.CompletedTask;
    }
}

public sealed class InventoryReservedHandler : IEventHandler<InventoryReservedIntegrationEvent>
{
    public bool Reserved { get; private set; }

    public ValueTask HandleAsync(InventoryReservedIntegrationEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        cancellationToken.ThrowIfCancellationRequested();
        Reserved = true;
        return ValueTask.CompletedTask;
    }
}

public sealed class OrderCancelledDomainHandler : IEventHandler<OrderCancelledDomainEvent>
{
    public bool Recorded { get; private set; }

    public ValueTask HandleAsync(OrderCancelledDomainEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        cancellationToken.ThrowIfCancellationRequested();
        Recorded = true;
        return ValueTask.CompletedTask;
    }
}

public sealed class OrderPlacedDomainHandler : IEventHandler<OrderPlacedDomainEvent>
{
    public bool Recorded { get; private set; }

    public ValueTask HandleAsync(OrderPlacedDomainEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        cancellationToken.ThrowIfCancellationRequested();
        Recorded = true;
        return ValueTask.CompletedTask;
    }
}

public sealed class CascadeHopHandler : IEventHandler<CascadeHopEvent>
{
    private readonly IEventBus _bus;

    public CascadeHopHandler(IEventBus bus)
    {
        _bus = bus;
    }

    public ValueTask HandleAsync(CascadeHopEvent eventInstance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        if (eventInstance.RemainingHops > 0)
        {
            return _bus.PublishAsync(
                new CascadeHopEvent(EventId.New(), eventInstance.RemainingHops - 1, DateTimeOffset.UtcNow),
                cancellationToken);
        }

        return ValueTask.CompletedTask;
    }
}
