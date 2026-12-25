// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;

namespace EricksonLopez.Events.CloudEvents.Serialization;

/// <summary>
/// Provides a source-generated <see cref="JsonSerializerContext"/> with Native AOT serialization metadata
/// for standard CNCF CloudEvents v1.0 envelopes carrying <see cref="JsonElement"/>, <see cref="string"/>,
/// or binary payloads.
/// </summary>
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
        typeof(EventMetadataJsonConverter)
    ])]
[JsonSerializable(typeof(CloudEvent<JsonElement>))]
[JsonSerializable(typeof(CloudEvent<string>))]
[JsonSerializable(typeof(CloudEvent<byte[]>))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(Dictionary<string, object?>))]
public sealed partial class CloudEventsJsonSerializerContext : JsonSerializerContext
{
}
