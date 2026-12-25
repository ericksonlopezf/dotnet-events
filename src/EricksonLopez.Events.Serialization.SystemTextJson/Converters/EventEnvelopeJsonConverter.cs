// Copyright © Erickson Lopez. MIT License.
using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;

namespace EricksonLopez.Events.Serialization.SystemTextJson.Converters;

/// <summary>
/// Provides Native AOT compatible JSON conversion for <see cref="EventEnvelope{TEvent}"/>.
/// </summary>
/// <typeparam name="TEvent">The type of the event payload.</typeparam>
public sealed class EventEnvelopeJsonConverter<TEvent> : JsonConverter<EventEnvelope<TEvent>>
    where TEvent : IEvent
{
    /// <inheritdoc />
    public override EventEnvelope<TEvent> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException($"Expected StartObject token when deserializing {nameof(EventEnvelope<TEvent>)}.");
        }

        var id = EventId.Empty;
        var type = EventType.Empty;
        EventVersion version = default;
        var occurredAt = default(DateTimeOffset);
        TEvent? payload = default;
        bool hasPayload = false;
        EventMetadata? metadata = null;

        var payloadTypeInfo = (JsonTypeInfo<TEvent>)options.GetTypeInfo(typeof(TEvent));
        var metadataTypeInfo = (JsonTypeInfo<EventMetadata>)options.GetTypeInfo(typeof(EventMetadata));

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                break;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException($"Expected PropertyName token when deserializing {nameof(EventEnvelope<TEvent>)}, but encountered '{reader.TokenType}'.");
            }

            var propName = reader.GetString();
            if (!reader.Read())
            {
                throw new JsonException($"Unexpected end of JSON data reading value for property '{propName}'.");
            }

            if (string.Equals(propName, "id", StringComparison.OrdinalIgnoreCase))
            {
                if (reader.TokenType == JsonTokenType.Null)
                {
                    id = EventId.Empty;
                }
                else if (reader.TokenType == JsonTokenType.String && reader.TryGetGuid(out var guid))
                {
                    id = new EventId(guid);
                }
                else
                {
                    throw new JsonException($"Invalid 'id' property when deserializing {nameof(EventEnvelope<TEvent>)}; expected valid UUID string or null.");
                }
            }
            else if (string.Equals(propName, "type", StringComparison.OrdinalIgnoreCase))
            {
                if (reader.TokenType == JsonTokenType.Null)
                {
                    type = EventType.Empty;
                }
                else if (reader.TokenType == JsonTokenType.String)
                {
                    var val = reader.GetString();
                    try
                    {
                        type = new EventType(val!);
                    }
                    catch (ArgumentException ex)
                    {
                        throw new JsonException($"Invalid 'type' property when deserializing {nameof(EventEnvelope<TEvent>)}: {ex.Message}", ex);
                    }
                }
                else
                {
                    throw new JsonException($"Property 'type' in {nameof(EventEnvelope<TEvent>)} must be a non-empty string or null, but encountered '{reader.TokenType}'.");
                }
            }
            else if (string.Equals(propName, "version", StringComparison.OrdinalIgnoreCase))
            {
                if (reader.TokenType == JsonTokenType.Null)
                {
                    version = default;
                }
                else if (reader.TokenType == JsonTokenType.Number)
                {
                    if (!reader.TryGetUInt32(out var verVal) || verVal == 0)
                    {
                        throw new JsonException($"Property 'version' in {nameof(EventEnvelope<TEvent>)} must be an integer greater than or equal to 1.");
                    }

                    version = new EventVersion(verVal);
                }
                else if (reader.TokenType == JsonTokenType.String)
                {
                    var rawVer = reader.GetString();
                    if (!uint.TryParse(rawVer, NumberStyles.None, CultureInfo.InvariantCulture, out var strVer) || strVer == 0)
                    {
                        throw new JsonException($"Property 'version' in {nameof(EventEnvelope<TEvent>)} must be an integer greater than or equal to 1, but got '{rawVer}'.");
                    }

                    version = new EventVersion(strVer);
                }
                else
                {
                    throw new JsonException($"Property 'version' in {nameof(EventEnvelope<TEvent>)} must be a positive integer, numeric string, or null, but encountered '{reader.TokenType}'.");
                }
            }
            else if (string.Equals(propName, "occurredAt", StringComparison.OrdinalIgnoreCase))
            {
                if (reader.TokenType == JsonTokenType.Null)
                {
                    occurredAt = default;
                }
                else if (reader.TokenType == JsonTokenType.String && reader.TryGetDateTimeOffset(out var dto))
                {
                    occurredAt = dto;
                }
                else
                {
                    throw new JsonException($"Property 'occurredAt' in {nameof(EventEnvelope<TEvent>)} must be a valid ISO-8601 DateTimeOffset string or null.");
                }
            }
            else if (string.Equals(propName, "payload", StringComparison.OrdinalIgnoreCase))
            {
                payload = JsonSerializer.Deserialize(ref reader, payloadTypeInfo);
                hasPayload = true;
            }
            else if (string.Equals(propName, "metadata", StringComparison.OrdinalIgnoreCase))
            {
                if (reader.TokenType == JsonTokenType.Null)
                {
                    metadata = null;
                }
                else if (reader.TokenType == JsonTokenType.StartObject)
                {
                    metadata = JsonSerializer.Deserialize(ref reader, metadataTypeInfo);
                }
                else
                {
                    throw new JsonException($"Property 'metadata' in {nameof(EventEnvelope<TEvent>)} must be a JSON object or null, but encountered '{reader.TokenType}'.");
                }
            }
            else
            {
                reader.Skip();
            }
        }

        if (!hasPayload || payload is null)
        {
            throw new JsonException($"Missing payload property when deserializing {nameof(EventEnvelope<TEvent>)}.");
        }

        try
        {
            return new EventEnvelope<TEvent>(
                id,
                type,
                version,
                occurredAt,
                payload,
                metadata);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException($"Invalid {nameof(EventEnvelope<TEvent>)} state: {ex.Message}", ex);
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, EventEnvelope<TEvent> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(options);

        var payloadTypeInfo = (JsonTypeInfo<TEvent>)options.GetTypeInfo(typeof(TEvent));
        var metadataTypeInfo = (JsonTypeInfo<EventMetadata>)options.GetTypeInfo(typeof(EventMetadata));

        writer.WriteStartObject();

        writer.WriteString("id", value.Id.Value);
        writer.WriteString("type", value.Type.Value);
        writer.WriteNumber("version", value.Version.Value);
        writer.WriteString("occurredAt", value.OccurredAt);

        writer.WritePropertyName("payload");
        JsonSerializer.Serialize(writer, value.Payload, payloadTypeInfo);

        if (value.Metadata != EventMetadata.Empty)
        {
            writer.WritePropertyName("metadata");
            JsonSerializer.Serialize(writer, value.Metadata, metadataTypeInfo);
        }

        writer.WriteEndObject();
    }
}
