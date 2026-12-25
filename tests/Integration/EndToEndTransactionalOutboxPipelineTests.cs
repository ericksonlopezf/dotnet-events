// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Integration.Tests;

[EventName("integration.order-placed")]
[EventVersion(1)]
[EventSource("https://orders.service.ericksonlopez.dev")]
public sealed record OrderPlacedIntegrationEvent(
    EventId Id,
    DateTimeOffset OccurredAt,
    string OrderId,
    string CustomerId,
    decimal TotalAmount) : IIntegrationEvent;

public interface IOrderAuditService
{
    void RecordProcessed(string orderId, string? tenantId);
    IReadOnlyList<string> ProcessedOrders { get; }
}

public sealed class ScopedOrderAuditService : IOrderAuditService
{
    private readonly List<string> _processed = new();
    public IReadOnlyList<string> ProcessedOrders => _processed;

    public void RecordProcessed(string orderId, string? tenantId)
    {
        _processed.Add($"{tenantId}:{orderId}");
    }
}

public sealed class OrderPlacedIntegrationHandler(IOrderAuditService auditService) : IEventHandler<OrderPlacedIntegrationEvent>
{
    public static int Invocations { get; set; }

    public ValueTask HandleAsync(OrderPlacedIntegrationEvent eventInstance, CancellationToken cancellationToken = default)
    {
        Invocations++;
        auditService.RecordProcessed(eventInstance.OrderId, Context.EventContext.TenantId?.Value);
        return ValueTask.CompletedTask;
    }
}

public sealed class OrderPlacedEnvelopeAuditHandler : IEnvelopeEventHandler<OrderPlacedIntegrationEvent>
{
    public static int EnvelopeInvocations { get; set; }
    public static string? LastObservedCorrelation { get; set; }

    public ValueTask HandleAsync(IEventEnvelope<OrderPlacedIntegrationEvent> envelope, CancellationToken cancellationToken = default)
    {
        EnvelopeInvocations++;
        LastObservedCorrelation = envelope.Metadata.CorrelationId.Value;
        return ValueTask.CompletedTask;
    }
}

public sealed class TransactionAuditingMiddleware : IEventMiddleware
{
    public static int MiddlewareInvocations { get; set; }

    public async ValueTask InvokeAsync<TEvent>(
        TEvent eventInstance,
        EventMiddlewareDelegate<TEvent> nextHandler,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        MiddlewareInvocations++;
        await nextHandler(eventInstance, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class InMemoryOutboxRecord
{
    public required EventId Id { get; init; }
    public required EventType Type { get; init; }
    public required string EnvelopeJson { get; init; }
    public required string CloudEventJson { get; init; }
    public bool Dispatched { get; set; }
}

public sealed class TestEventExecutionTracker : IEventExecutionTracker
{
    private readonly ConcurrentDictionary<(EventId, Type), bool> _completed = new();

    public bool IsCompleted(EventId eventId, Type handlerType) =>
        _completed.ContainsKey((eventId, handlerType));

    public void MarkCompleted(EventId eventId, Type handlerType) =>
        _completed.TryAdd((eventId, handlerType), true);
}

[Trait("Category", "Integration")]
public sealed class EndToEndTransactionalOutboxPipelineTests
{
    [Fact]
    public async Task MultiPackagePipeline_OutboxHandoff_ExecutesEndToEndWithIdempotency()
    {
        // 1. Arrange - Setup DI Container with Events + Middleware + Handlers + Serialization
        var executionTracker = new TestEventExecutionTracker();
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Sequential;
            opts.ThrowOnUnregisteredEvent = true;
        });

        services.AddSingleton<IEventExecutionTracker>(executionTracker);
        services.AddScoped<IOrderAuditService, ScopedOrderAuditService>();
        services.AddEventMiddleware<TransactionAuditingMiddleware>();
        services.AddEventHandler<OrderPlacedIntegrationEvent, OrderPlacedIntegrationHandler>(ServiceLifetime.Scoped);
        services.AddEnvelopeEventHandler<OrderPlacedIntegrationEvent, OrderPlacedEnvelopeAuditHandler>(ServiceLifetime.Scoped);

        var sp = services.BuildServiceProvider();

        var jsonOptions = new JsonSerializerOptions();
        jsonOptions.AddEventsConverters();

        var cloudOptions = new JsonSerializerOptions().ConfigureForCloudEvents();
        cloudOptions.AddEventsConverters();

        // 2. Act Phase A: Command Handler publishes to simulated Outbox within transactional Unit of Work
        var orderEvent = new OrderPlacedIntegrationEvent(EventId.New(), DateTimeOffset.UtcNow, "ORD-777", "CUST-01", 1250.00m);
        var correlationId = CorrelationId.New();
        var tenantId = TenantId.From("tenant-enterprise");

        var metadata = new EventMetadataBuilder()
            .WithCorrelationId(correlationId)
            .WithTenantId(tenantId)
            .WithHeader("X-Outbox-Staged", "true")
            .Build();

        var envelope = EventEnvelope.Create(orderEvent, metadata);

        // Serialize envelope to JSON
        string envelopeJson = JsonSerializer.Serialize(envelope, jsonOptions);

        // Convert to CNCF CloudEvent and serialize to JSON
        var cloudEvent = envelope.ToCloudEvent(new Uri("https://orders.service.ericksonlopez.dev"));
        string cloudEventJson = JsonSerializer.Serialize(cloudEvent, cloudOptions);

        var outboxTable = new List<InMemoryOutboxRecord>
        {
            new()
            {
                Id = envelope.Id,
                Type = envelope.Type,
                EnvelopeJson = envelopeJson,
                CloudEventJson = cloudEventJson,
                Dispatched = false
            }
        };

        // 3. Act Phase B: Outbox Relay Worker processes record and dispatches to EventBus
        OrderPlacedIntegrationHandler.Invocations = 0;
        OrderPlacedEnvelopeAuditHandler.EnvelopeInvocations = 0;
        TransactionAuditingMiddleware.MiddlewareInvocations = 0;

        foreach (var record in outboxTable)
        {
            // Reconstruct envelope from CloudEvent JSON
            var deserializedCloud = JsonSerializer.Deserialize<CloudEvent<OrderPlacedIntegrationEvent>>(record.CloudEventJson, cloudOptions);
            deserializedCloud.Should().NotBeNull();
            var restoredEnvelope = deserializedCloud!.ToEventEnvelope();

            using var scope = sp.CreateScope();
            using var trackerScope = Context.EventContext.SetExecutionTracker(executionTracker);

            var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();
            await bus.PublishEnvelopeAsync(restoredEnvelope);

            record.Dispatched = true;

            var auditService = scope.ServiceProvider.GetRequiredService<IOrderAuditService>();
            auditService.ProcessedOrders.Should().ContainSingle().Which.Should().Be("tenant-enterprise:ORD-777");
        }

        // 4. Assert Phase A: Handlers and middlewares executed successfully
        outboxTable[0].Dispatched.Should().BeTrue();
        OrderPlacedIntegrationHandler.Invocations.Should().Be(1);
        OrderPlacedEnvelopeAuditHandler.EnvelopeInvocations.Should().Be(1);
        OrderPlacedEnvelopeAuditHandler.LastObservedCorrelation.Should().Be(correlationId.Value);
        TransactionAuditingMiddleware.MiddlewareInvocations.Should().Be(1);

        // 5. Act Phase C: Simulate At-Least-Once Redelivery / Retry
        // The outbox relay resends the exact same envelope
        using (var retryScope = sp.CreateScope())
        using (var trackerScope = Context.EventContext.SetExecutionTracker(executionTracker))
        {
            var retryBus = retryScope.ServiceProvider.GetRequiredService<IEventBus>();
            await retryBus.PublishEnvelopeAsync(envelope);
        }

        // 6. Assert Phase B: Idempotency enforced via IEventExecutionTracker
        // Handlers were NOT invoked a second time!
        OrderPlacedIntegrationHandler.Invocations.Should().Be(1, "Idempotent tracking must prevent duplicate execution on redelivery");
        OrderPlacedEnvelopeAuditHandler.EnvelopeInvocations.Should().Be(1);
    }
}
