// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Generated;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.OpenTelemetry;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 10: Enterprise Reference Architecture — Clean Architecture + Polymorphic Outbox + W3C Causality + Native AOT.
/// </summary>
public sealed class Level10_EnterpriseReferenceArchitecture : ILevel
{
    public int LevelNumber => 10;
    public string Title => "Enterprise Reference Architecture (End-to-End Clean Architecture)";

    public async Task RunAsync()
    {
        // 1. Initialize global registry safely from compile-time generated descriptors
        IEventTypeRegistry generatedRegistry = GeneratedEventRegistry.CreateRegistry();
        StaticEventTypeRegistry.SetCurrent(generatedRegistry, allowOverride: true);

        // 2. Configure enterprise DI container (AOT-ready handlers, W3C tracing, causality limit, validation)
        var services = new ServiceCollection();
        services.AddEventBus(options =>
        {
            options.ExecutionMode = EventExecutionMode.Sequential;
            options.ErrorPolicy = ErrorHandlingPolicy.FailFast;
            options.MaxReentrancyDepth = 10;
            options.MaxTotalCascadeDispatches = 512;
        });
        services.AddGeneratedEventHandlers(ServiceLifetime.Scoped);
        services.AddEventsTracePropagation();
        services.AddEventMiddleware<PayloadValidationMiddleware>(ServiceLifetime.Singleton);
        services.AddSingleton<CausationDepthLimitMiddleware>(_ => new CausationDepthLimitMiddleware(maxDepth: 16));
        services.AddSingleton<IEventMiddleware>(sp => sp.GetRequiredService<CausationDepthLimitMiddleware>());

        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();
        var outbox = new InMemoryOutboxStore(EventsJsonSerializerOptionsExtensions.CreateDefaultOptions(generatedRegistry));

        // 3. Domain Layer raises pure domain fact
        var order = new OrderAggregate(OrderId.New(), CustomerId.New(), Money.Usd(1250.00m));

        // 4. Application Layer translates domain fact to integration event + causal metadata
        using var requestActivity = new Activity("Enterprise.Checkout")
            .SetIdFormat(ActivityIdFormat.W3C)
            .Start();

        var rootMetadata = new EventMetadataBuilder()
            .WithCorrelationId(CorrelationId.New())
            .WithCausationId(CausationId.From("HTTP-POST-CHECKOUT"))
            .WithTenantId(TenantId.From("tenant-enterprise-prod"))
            .WithSource("checkout-api")
            .WithContentType("application/json")
            .WithHeader("X-Idempotency-Key", "idem-99182")
            .Build();

        var placedIntegration = new OrderPlacedIntegrationEvent(
            EventId.New(),
            order.Id.Value,
            order.CustomerId.Value,
            order.Total.Amount,
            order.Total.Currency,
            ImmutableArray.Create("SKU-ENTERPRISE-LICENSE"),
            DateTimeOffset.UtcNow);

        EventEnvelope<OrderPlacedIntegrationEvent> rootEnvelope = EventEnvelope.Create(placedIntegration, rootMetadata);

        // Publish through full enterprise pipeline
        await bus.PublishAsync(rootEnvelope, CancellationToken.None);

        // Create causal child event metadata using EventMetadata.CreateChildFrom
        EventMetadata childMetadata = EventMetadata.CreateChildFrom(rootEnvelope);
        ShowcaseAssert.Equal(rootEnvelope.Metadata.CorrelationId, childMetadata.CorrelationId, "Child inherits CorrelationId.");
        ShowcaseAssert.Equal(CausationId.From(rootEnvelope.Id), childMetadata.CausationId, "Child CausationId links to parent EventId.");

        var shippedIntegration = new OrderShippedIntegrationEvent(
            EventId.New(),
            order.Id.Value,
            "TRK-ENT-777",
            "UPS",
            DateTimeOffset.UtcNow);
        EventEnvelope<OrderShippedIntegrationEvent> childEnvelope = EventEnvelope.Create(shippedIntegration, childMetadata);

        // 5. Infrastructure Layer persists heterogeneous envelopes polymorphically and deserializes without reflection
        await outbox.EnqueueAsync(rootEnvelope, CancellationToken.None);
        await outbox.EnqueueAsync(childEnvelope, CancellationToken.None);
        order.ClearDomainEvents();

        int deserializedCount = 0;
        foreach (OutboxMessageRecord record in outbox.Records)
        {
            IEventEnvelope? restored = outbox.DeserializeRecord(record);
            ShowcaseAssert.True(restored is not null && restored.Id == record.Id, "Polymorphic IEventEnvelope roundtrip succeeds.");
            deserializedCount++;
        }

        ShowcaseAssert.Equal(2, deserializedCount, "Both heterogeneous outbox records deserialized polymorphically.");
        Console.WriteLine($"  Enterprise Flow       : Domain -> EventBus -> Child Envelope -> Polymorphic Outbox ({deserializedCount} msgs)");
    }
}
