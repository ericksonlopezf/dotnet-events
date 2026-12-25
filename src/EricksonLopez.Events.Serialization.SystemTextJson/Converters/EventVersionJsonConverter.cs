// Copyright © Erickson Lopez. MIT License.
using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using EricksonLopez.Events.Identifiers;

namespace EricksonLopez.Events.Serialization.SystemTextJson.Converters;

/// <summary>
/// Provides Native AOT compatible JSON conversion for <see cref="EventVersion"/>, including dictionary property keys.
/// </summary>
public sealed class EventVersionJsonConverter : JsonConverter<EventVersion>
{
    /// <inheritdoc />
    public override EventVersion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetUInt32(out var val))
        {
            if (val == 0)
            {
                throw new JsonException($"{nameof(EventVersion)} must be greater than or equal to 1, but encountered 0.");
            }

            return new EventVersion(val);
        }

        if (reader.TokenType == JsonTokenType.String &&
            uint.TryParse(reader.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsedVal))
        {
            if (parsedVal == 0)
            {
                throw new JsonException($"{nameof(EventVersion)} must be greater than or equal to 1, but encountered '0'.");
            }

            return new EventVersion(parsedVal);
        }

        throw new JsonException($"Expected positive numeric or string integer representation for {nameof(EventVersion)}.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, EventVersion value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(value.Value);
    }

    /// <inheritdoc />
    public override EventVersion ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var raw = reader.GetString();
        if (EventVersion.TryParse(raw, out var version))
        {
            return version;
        }

        throw new JsonException($"Expected positive integer property name for {nameof(EventVersion)}, but got '{raw}'.");
    }

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, EventVersion value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WritePropertyName(value.ToString());
    }
}
