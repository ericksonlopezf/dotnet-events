// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;

namespace EricksonLopez.Events.Serialization.SystemTextJson.Converters;

/// <summary>
/// Provides Native AOT compatible JSON conversion for <see cref="EventMetadata"/>.
/// </summary>
public sealed class EventMetadataJsonConverter : JsonConverter<EventMetadata>
{
    /// <summary>
    /// Gets the default maximum number of custom headers accepted from untrusted JSON wire payloads.
    /// </summary>
    public const int DefaultMaxCustomHeaders = 256;

    private readonly int _maxCustomHeaders;

    /// <summary>
    /// Initializes a new instance of the <see cref="EventMetadataJsonConverter"/> class with the default wire header limit.
    /// </summary>
    public EventMetadataJsonConverter()
        : this(DefaultMaxCustomHeaders)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventMetadataJsonConverter"/> class with an explicit wire header limit.
    /// </summary>
    /// <param name="maxCustomHeaders">The maximum number of custom headers permitted when deserializing JSON.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCustomHeaders"/> is less than or equal to zero or exceeds <see cref="EventMetadata.MaxCustomHeaders"/>.</exception>
    public EventMetadataJsonConverter(int maxCustomHeaders)
    {
        if (maxCustomHeaders <= 0 || maxCustomHeaders > EventMetadata.MaxCustomHeaders)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCustomHeaders),
                $"maxCustomHeaders must be between 1 and {EventMetadata.MaxCustomHeaders}.");
        }

        _maxCustomHeaders = maxCustomHeaders;
    }

    /// <inheritdoc />
    public override EventMetadata Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException($"Expected StartObject token when deserializing {nameof(EventMetadata)}.");
        }

        var correlationId = CorrelationId.Empty;
        var causationId = CausationId.Empty;
        var tenantId = TenantId.Empty;
        string? source = null;
        string? contentType = null;
        Dictionary<string, string>? customHeaders = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                break;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException($"Expected PropertyName token when deserializing {nameof(EventMetadata)}, but encountered '{reader.TokenType}'.");
            }

            var propName = reader.GetString();
            if (!reader.Read())
            {
                throw new JsonException($"Unexpected end of JSON data reading value for property '{propName}'.");
            }

            if (string.Equals(propName, "correlationId", StringComparison.OrdinalIgnoreCase))
            {
                var raw = ReadNullableStringOrThrow(ref reader, "correlationId");
                correlationId = CreateIdentifierOrThrow(() => new CorrelationId(raw!), "correlationId");
            }
            else if (string.Equals(propName, "causationId", StringComparison.OrdinalIgnoreCase))
            {
                var raw = ReadNullableStringOrThrow(ref reader, "causationId");
                causationId = CreateIdentifierOrThrow(() => new CausationId(raw!), "causationId");
            }
            else if (string.Equals(propName, "tenantId", StringComparison.OrdinalIgnoreCase))
            {
                var raw = ReadNullableStringOrThrow(ref reader, "tenantId");
                tenantId = CreateIdentifierOrThrow(() => new TenantId(raw!), "tenantId");
            }
            else if (string.Equals(propName, "source", StringComparison.OrdinalIgnoreCase))
            {
                source = ReadNullableStringOrThrow(ref reader, "source");
            }
            else if (string.Equals(propName, "contentType", StringComparison.OrdinalIgnoreCase))
            {
                contentType = ReadNullableStringOrThrow(ref reader, "contentType");
            }
            else if (string.Equals(propName, "customHeaders", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(propName, "headers", StringComparison.OrdinalIgnoreCase))
            {
                if (reader.TokenType == JsonTokenType.Null)
                {
                    continue;
                }

                if (reader.TokenType != JsonTokenType.StartObject)
                {
                    throw new JsonException($"Property '{propName}' in {nameof(EventMetadata)} must be a JSON object or null, but encountered '{reader.TokenType}'.");
                }

                customHeaders ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndObject)
                    {
                        break;
                    }

                    if (reader.TokenType != JsonTokenType.PropertyName)
                    {
                        throw new JsonException($"Expected PropertyName token in customHeaders, but encountered '{reader.TokenType}'.");
                    }

                    var headerKey = reader.GetString()!;
                    if (!reader.Read())
                    {
                        throw new JsonException($"Unexpected end of JSON data reading value for header '{headerKey}'.");
                    }

                    if (reader.TokenType != JsonTokenType.String && reader.TokenType != JsonTokenType.Null)
                    {
                        throw new JsonException($"CustomHeader value for key '{headerKey}' must be a string, but encountered '{reader.TokenType}'.");
                    }

                    if (string.IsNullOrWhiteSpace(headerKey))
                    {
                        throw new JsonException("CustomHeader key cannot be empty or whitespace.");
                    }

                    if (!customHeaders.ContainsKey(headerKey) && customHeaders.Count >= _maxCustomHeaders)
                    {
                        throw new JsonException($"CustomHeaders count exceeds maximum allowed wire limit ({_maxCustomHeaders}).");
                    }

                    var headerVal = reader.GetString() ?? string.Empty;
                    customHeaders[headerKey] = headerVal;
                }
            }
            else
            {
                reader.Skip();
            }
        }

        try
        {
            return new EventMetadata(
                correlationId,
                causationId,
                tenantId,
                source,
                contentType,
                customHeaders);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException($"Invalid {nameof(EventMetadata)} content: {ex.Message}", ex);
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, EventMetadata value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        writer.WriteStartObject();

        if (!value.CorrelationId.IsEmpty)
        {
            writer.WriteString("correlationId", value.CorrelationId.Value);
        }

        if (!value.CausationId.IsEmpty)
        {
            writer.WriteString("causationId", value.CausationId.Value);
        }

        if (!value.TenantId.IsEmpty)
        {
            writer.WriteString("tenantId", value.TenantId.Value);
        }

        if (!string.IsNullOrEmpty(value.Source))
        {
            writer.WriteString("source", value.Source);
        }

        if (!string.IsNullOrEmpty(value.ContentType))
        {
            writer.WriteString("contentType", value.ContentType);
        }

        if (value.CustomHeaders.Count > 0)
        {
            writer.WriteStartObject("customHeaders");
            foreach (var kvp in value.CustomHeaders)
            {
                writer.WriteString(kvp.Key, kvp.Value);
            }
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static string? ReadNullableStringOrThrow(ref Utf8JsonReader reader, string propertyName)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }

        throw new JsonException(
            $"Property '{propertyName}' in {nameof(EventMetadata)} must be a string or null, but encountered '{reader.TokenType}'.");
    }

    private static T CreateIdentifierOrThrow<T>(Func<T> factory, string propertyName)
    {
        try
        {
            return factory();
        }
        catch (ArgumentException ex)
        {
            throw new JsonException($"Invalid value for property '{propertyName}': {ex.Message}", ex);
        }
    }
}
