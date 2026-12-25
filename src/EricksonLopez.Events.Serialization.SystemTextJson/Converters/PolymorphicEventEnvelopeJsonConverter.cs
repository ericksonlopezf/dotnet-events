// Copyright © Erickson Lopez. MIT License.
using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Registry;

namespace EricksonLopez.Events.Serialization.SystemTextJson.Converters;

/// <summary>
/// Provides polymorphic JSON serialization and deserialization for untyped <see cref="IEventEnvelope"/> instances
/// (such as Transactional Outbox, Inbox, and message-broker consumers) by resolving <c>(type, version)</c>
/// against an <see cref="IEventTypeRegistry"/>.
/// </summary>
public sealed class PolymorphicEventEnvelopeJsonConverter : JsonConverter<IEventEnvelope>
{
    private readonly IEventTypeRegistry? _registry;

    /// <summary>
    /// Initializes a new instance of the <see cref="PolymorphicEventEnvelopeJsonConverter"/> class
    /// resolving event types dynamically from <see cref="StaticEventTypeRegistry.Current"/>.
    /// </summary>
    public PolymorphicEventEnvelopeJsonConverter()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PolymorphicEventEnvelopeJsonConverter"/> class
    /// backed by the specified <see cref="IEventTypeRegistry"/>.
    /// </summary>
    /// <param name="registry">The optional registry used to resolve <c>(type, version)</c> descriptors. When <see langword="null"/>, <see cref="StaticEventTypeRegistry.Current"/> is used.</param>
    public PolymorphicEventEnvelopeJsonConverter(IEventTypeRegistry? registry)
    {
        _registry = registry;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The JSON payload is malformed, missing a valid <c>type</c> discriminator, or references an unregistered event type.</exception>
    /// <exception cref="NotSupportedException">Dynamic code generation is disabled and no AOT converter was pre-registered for the resolved event type.</exception>
    public override IEventEnvelope Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException($"Expected StartObject token when deserializing polymorphic {nameof(IEventEnvelope)}.");
        }

        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;

        if (!TryGetPropertyCaseInsensitive(root, "type", out var typeElement) ||
            typeElement.ValueKind != JsonValueKind.String)
        {
            throw new JsonException($"Missing or non-string 'type' discriminator when deserializing polymorphic {nameof(IEventEnvelope)}.");
        }

        var rawType = typeElement.GetString();
        EventType eventType;
        try
        {
            eventType = new EventType(rawType!);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException($"Invalid 'type' discriminator when deserializing polymorphic {nameof(IEventEnvelope)}: {ex.Message}", ex);
        }

        bool hasExplicitVersion = false;
        EventVersion version = EventVersion.V1;
        if (TryGetPropertyCaseInsensitive(root, "version", out var versionElement) &&
            versionElement.ValueKind != JsonValueKind.Null)
        {
            hasExplicitVersion = true;
            if (versionElement.ValueKind == JsonValueKind.Number)
            {
                if (!versionElement.TryGetUInt32(out uint verNum) || verNum == 0)
                {
                    throw new JsonException($"Property 'version' in polymorphic {nameof(IEventEnvelope)} must be an integer >= 1.");
                }

                version = new EventVersion(verNum);
            }
            else if (versionElement.ValueKind == JsonValueKind.String)
            {
                var verStr = versionElement.GetString();
                if (!uint.TryParse(verStr, NumberStyles.None, CultureInfo.InvariantCulture, out uint verParsed) || verParsed == 0)
                {
                    throw new JsonException($"Property 'version' in polymorphic {nameof(IEventEnvelope)} must be an integer >= 1, but got '{verStr}'.");
                }

                version = new EventVersion(verParsed);
            }
            else
            {
                throw new JsonException($"Property 'version' in polymorphic {nameof(IEventEnvelope)} must be a positive integer or numeric string.");
            }
        }

        var activeRegistry = _registry ?? StaticEventTypeRegistry.Current;
        EventTypeDescriptor? descriptor;
        bool found = hasExplicitVersion
            ? activeRegistry.TryGetDescriptor(eventType, version, out descriptor)
            : activeRegistry.TryGetDescriptor(eventType, out descriptor);

        if (!found)
        {
            string versionDisplay = hasExplicitVersion ? version.ToString() : "latest";
            throw new JsonException(
                $"Event type '{eventType}' (version: {versionDisplay}) is not registered in IEventTypeRegistry when deserializing polymorphic {nameof(IEventEnvelope)}.");
        }

        if (EventEnvelopeJsonConverterFactory.TryDeserializePolymorphic(descriptor!.ClrType, root, options, out var envelope))
        {
            return envelope;
        }

        throw new NotSupportedException(
            $"No AOT-compiled EventEnvelopeJsonConverter<{descriptor.ClrType.FullName}> is registered for polymorphic deserialization. " +
            "Reference 'EricksonLopez.Events.Generators' or call EventEnvelopeJsonConverterFactory.RegisterConverter<TEvent>() at startup.");
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="value"/>, <paramref name="options"/>, or the envelope payload is <see langword="null"/>.</exception>
    public override void Write(Utf8JsonWriter writer, IEventEnvelope value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(options);

        if (EventEnvelopeJsonConverterFactory.TrySerializePolymorphic(writer, value, options))
        {
            return;
        }

        var payload = value.GetPayload();
        ArgumentNullException.ThrowIfNull(payload);

        var payloadTypeInfo = options.GetTypeInfo(payload.GetType());
        var metadataTypeInfo = (JsonTypeInfo<EventMetadata>)options.GetTypeInfo(typeof(EventMetadata));

        writer.WriteStartObject();
        writer.WriteString("id", value.Id.Value);
        writer.WriteString("type", value.Type.Value);
        writer.WriteNumber("version", value.Version.Value);
        writer.WriteString("occurredAt", value.OccurredAt);

        writer.WritePropertyName("payload");
        JsonSerializer.Serialize(writer, payload, payloadTypeInfo);

        if (value.Metadata != EventMetadata.Empty)
        {
            writer.WritePropertyName("metadata");
            JsonSerializer.Serialize(writer, value.Metadata, metadataTypeInfo);
        }

        writer.WriteEndObject();
    }

    private static bool TryGetPropertyCaseInsensitive(JsonElement element, string propertyName, out JsonElement value)
    {
        if (element.TryGetProperty(propertyName, out value))
        {
            return true;
        }

        foreach (var prop in element.EnumerateObject())
        {
            if (string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
