// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Showcase.Support;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 00: Explains the invariants, boundaries, and architectural rationale of EricksonLopez.Events.
/// </summary>
public sealed class Level00_ConceptualAndInvariantFoundation : ILevel
{
    public int LevelNumber => 0;
    public string Title => "Conceptual & Invariant Foundation";

    public Task RunAsync()
    {
        Console.WriteLine("Problem: Traditional event buses couple domain facts to reflection, heap boxing, and external brokers.");
        Console.WriteLine("Invariant: Events are immutable past-tense facts with monotonic RFC 9562 UUIDv7 identity and zero-reflection dispatch.");

        // Contrast: pure immutable domain fact vs cross-boundary integration envelope
        var domainEvent = new OrderPlacedDomainEvent(
            EventId.New(),
            OrderId.New(),
            CustomerId.New(),
            Money.Usd(149.95m),
            DateTimeOffset.UtcNow);

        ShowcaseAssert.True(domainEvent is IDomainEvent, "Domain events implement IDomainEvent.");
        ShowcaseAssert.True(!domainEvent.Id.IsEmpty, "EventId.New() produces non-empty UUIDv7.");
        ShowcaseAssert.Equal(7, domainEvent.Id.Value.Version, "EventId must use RFC 9562 UUID Version 7.");

        var metadata = EventMetadata.Create(
            correlationId: CorrelationId.New(),
            causationId: CausationId.From(domainEvent.Id),
            tenantId: TenantId.From("tenant-foundation"),
            source: "ordering-domain");

        var envelope = EventEnvelope.Create(domainEvent, metadata);
        ShowcaseAssert.Equal(domainEvent.Id, envelope.Id, "Envelope inherits payload EventId.");
        ShowcaseAssert.Equal(EventVersion.V1, envelope.Version, "Default version resolves to V1.");

        Console.WriteLine($"  DomainEvent Id (UUIDv7): {domainEvent.Id}");
        Console.WriteLine($"  Envelope Type/Version  : {envelope.Type} @ v{envelope.Version}");
        Console.WriteLine("  Boundary (ADR-002)     : EricksonLopez.Events handles in-process dispatch; Outbox/Messaging handle durable transport.");
        return Task.CompletedTask;
    }
}
