// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Text.Json.Serialization;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;

namespace EricksonLopez.Events.Showcase.Support;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    WriteIndented = false,
    Converters =
    [
        typeof(EventIdJsonConverter),
        typeof(EventTypeJsonConverter),
        typeof(EventVersionJsonConverter),
        typeof(CorrelationIdJsonConverter),
        typeof(CausationIdJsonConverter),
        typeof(TenantIdJsonConverter),
        typeof(EventMetadataJsonConverter),
        typeof(PolymorphicEventEnvelopeJsonConverter)
    ])]
[JsonSerializable(typeof(EventId))]
[JsonSerializable(typeof(EventType))]
[JsonSerializable(typeof(EventVersion))]
[JsonSerializable(typeof(CorrelationId))]
[JsonSerializable(typeof(CausationId))]
[JsonSerializable(typeof(TenantId))]
[JsonSerializable(typeof(EventMetadata))]
[JsonSerializable(typeof(IEventEnvelope))]
[JsonSerializable(typeof(OrderPlacedIntegrationEvent))]
[JsonSerializable(typeof(OrderShippedIntegrationEvent))]
[JsonSerializable(typeof(InventoryReservedIntegrationEvent))]
[JsonSerializable(typeof(TelemetryHeartbeatEvent))]
[JsonSerializable(typeof(UserSecurityAuditEvent))]
[JsonSerializable(typeof(EventEnvelope<OrderPlacedIntegrationEvent>))]
[JsonSerializable(typeof(EventEnvelope<OrderShippedIntegrationEvent>))]
[JsonSerializable(typeof(EventEnvelope<InventoryReservedIntegrationEvent>))]
[JsonSerializable(typeof(EventEnvelope<TelemetryHeartbeatEvent>))]
[JsonSerializable(typeof(EventEnvelope<UserSecurityAuditEvent>))]
[JsonSerializable(typeof(Dictionary<EventId, string>))]
[JsonSerializable(typeof(Dictionary<EventType, string>))]
[JsonSerializable(typeof(Dictionary<EventVersion, string>))]
[JsonSerializable(typeof(Dictionary<CorrelationId, string>))]
[JsonSerializable(typeof(Dictionary<CausationId, string>))]
[JsonSerializable(typeof(Dictionary<TenantId, string>))]
internal sealed partial class ShowcaseJsonContext : JsonSerializerContext
{
}
