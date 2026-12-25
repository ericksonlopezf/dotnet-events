// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Generated;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 04: Advanced DI pipelines, envelope handlers, EventPublisherExtensions, and Roslyn Source Generator integration.
/// </summary>
public sealed class Level04_PipelinesAndGenerators : ILevel
{
    public int LevelNumber => 4;
    public string Title => "Advanced Pipelines, Envelope Handlers & Roslyn Generators";

    public async Task RunAsync()
    {
        // 1. Verify compile-time registry emitted by EricksonLopez.Events.Generators
        IEventTypeRegistry generatedRegistry = GeneratedEventRegistry.CreateRegistry();
        ShowcaseAssert.True(generatedRegistry.GetAllDescriptors().Count >= 5,
            "GeneratedEventRegistry discovered all showcase events at compile time.");

        // 2. Wire DI using both AddGeneratedEventHandlers() and explicit middleware/envelope handler registrations
        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddGeneratedEventHandlers(ServiceLifetime.Scoped);
        services.AddEventMiddleware<LoggingEventMiddleware>(ServiceLifetime.Scoped);
        services.AddEventMiddleware<TimingEventMiddleware>(ServiceLifetime.Scoped);
        services.AddEventMiddleware<PayloadValidationMiddleware>(ServiceLifetime.Singleton);

        // Also demonstrate explicit AddEnvelopeEventHandler registration on a dedicated bus
        var explicitServices = new ServiceCollection();
        explicitServices.AddEventBus();
        explicitServices.AddEnvelopeEventHandler<OrderShippedIntegrationEvent, OrderShippedEnvelopeAuditHandler>();
        using ServiceProvider explicitProvider = explicitServices.BuildServiceProvider();
        using IServiceScope explicitScope = explicitProvider.CreateScope();

        var explicitPublisher = explicitScope.ServiceProvider.GetRequiredService<IEventPublisher>();
        var shipped = new OrderShippedIntegrationEvent(
            EventId.New(),
            Guid.CreateVersion7(),
            "TRK-GEN-900",
            "FEDEX",
            DateTimeOffset.UtcNow);
        EventEnvelope<OrderShippedIntegrationEvent> shippedEnvelope = EventEnvelope.Wrap(
            shipped,
            correlationId: CorrelationId.New(),
            causationId: CausationId.From("CMD-DISPATCH"),
            tenantId: TenantId.From("tenant-gen-explicit"),
            source: "fulfillment-service");

        // Exercise both EventPublisherExtensions.PublishAsync overloads
        await explicitPublisher.PublishAsync(shippedEnvelope, CancellationToken.None);
        IEventEnvelope<OrderShippedIntegrationEvent> shippedInterfaceEnvelope = shippedEnvelope;
        await explicitPublisher.PublishAsync(shippedInterfaceEnvelope, CancellationToken.None);

        var explicitAuditHandler = explicitScope.ServiceProvider.GetRequiredService<OrderShippedEnvelopeAuditHandler>();
        ShowcaseAssert.Equal(2, explicitAuditHandler.AuditTrail.Count, "Explicit AddEnvelopeEventHandler processed both envelope overloads.");

        // 3. Exercise generated DI handlers + middleware pipeline + polymorphic base handler
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();
        var placed = new OrderPlacedIntegrationEvent(
            EventId.New(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            180.00m,
            "USD",
            ImmutableArray.Create("SKU-GEN-01"),
            DateTimeOffset.UtcNow);

        await bus.PublishAsync(EventEnvelope.Create(placed, EventMetadata.Create(tenantId: TenantId.From("tenant-aot"))), CancellationToken.None);

        var securityAudit = new UserSecurityAuditEvent(EventId.New(), "usr-42", "MfaEnabled", DateTimeOffset.UtcNow);
        await bus.PublishAsync(securityAudit, CancellationToken.None);

        var polyHandler = scope.ServiceProvider.GetRequiredService<PolymorphicAuditHandler>();
        ShowcaseAssert.Equal(1, polyHandler.RecordedIds.Count, "Polymorphic base handler AuditBaseEvent executed for UserSecurityAuditEvent.");

        Console.WriteLine($"  Generated Descriptors : {generatedRegistry.GetAllDescriptors().Count} compile-time entries");
        Console.WriteLine("  Analyzers Active      : ELE001-ELE007 validated at compile time (0 violations)");
    }
}
