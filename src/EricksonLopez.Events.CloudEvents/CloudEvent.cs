// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EricksonLopez.Events.CloudEvents;

/// <summary>
/// Represents an immutable CNCF CloudEvents v1.0.2 specification event message.
/// </summary>
/// <typeparam name="TData">The type of the event payload data.</typeparam>
public sealed record CloudEvent<TData>
{
    private readonly string _specVersion = "1.0";

    /// <summary>
    /// Gets or initializes the CloudEvents specification version. Must equal <c>"1.0"</c>.
    /// </summary>
    /// <exception cref="JsonException">An unsupported CloudEvents <c>specversion</c> is supplied during deserialization.</exception>
    [JsonPropertyName("specversion")]
    public string SpecVersion
    {
        get => _specVersion;
        init
        {
            if (!string.Equals(value, "1.0", StringComparison.Ordinal))
            {
                throw new JsonException($"Unsupported CloudEvents specversion '{value}'. Only '1.0' is supported.");
            }

            _specVersion = "1.0";
        }
    }

    /// <summary>
    /// Gets the unique identifier for the event.
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; init; }

    /// <summary>
    /// Gets the context in which an event happened (RFC 3986 URI-reference, relative or absolute).
    /// </summary>
    [JsonPropertyName("source")]
    public Uri Source { get; init; }

    /// <summary>
    /// Gets the type of event related to the originating occurrence.
    /// </summary>
    [JsonPropertyName("type")]
    public string Type { get; init; }

    /// <summary>
    /// Gets the optional subject of the event in the context of the event producer (identified by <see cref="Source"/>).
    /// </summary>
    [JsonPropertyName("subject")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Subject { get; init; }

    /// <summary>
    /// Gets the timestamp of when the occurrence happened.
    /// </summary>
    [JsonPropertyName("time")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Time { get; init; }

    /// <summary>
    /// Gets the content type of data value.
    /// </summary>
    [JsonPropertyName("datacontenttype")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DataContentType { get; init; }

    /// <summary>
    /// Gets the URI that identifies the schema that data adheres to.
    /// </summary>
    [JsonPropertyName("dataschema")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Uri? DataSchema { get; init; }

    /// <summary>
    /// Gets the domain-specific event payload.
    /// </summary>
    [JsonPropertyName("data")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public TData Data { get; init; }

    /// <summary>
    /// Gets the optional base64-encoded binary payload per CloudEvents v1.0 JSON format (<c>data_base64</c>).
    /// </summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "System.Text.Json base64 byte[] contract for CloudEvents data_base64.")]
    [JsonPropertyName("data_base64")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public byte[]? DataBase64 { get; init; }

    /// <summary>
    /// Gets the correlation identifier extension attribute.
    /// </summary>
    [JsonPropertyName("correlationid")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CorrelationId { get; init; }

    /// <summary>
    /// Gets the causation identifier extension attribute.
    /// </summary>
    [JsonPropertyName("causationid")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CausationId { get; init; }

    /// <summary>
    /// Gets the tenant identifier extension attribute.
    /// </summary>
    [JsonPropertyName("tenantid")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TenantId { get; init; }

    /// <summary>
    /// Gets or sets any additional extension attributes.
    /// </summary>
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Required by System.Text.Json [JsonExtensionData] deserialization.")]
    [JsonExtensionData]
    public Dictionary<string, object?>? ExtensionAttributes { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="CloudEvent{TData}"/> class.
    /// </summary>
    /// <param name="id">The unique event identifier.</param>
    /// <param name="source">The originating producer source URI-reference.</param>
    /// <param name="type">The semantic event type name.</param>
    /// <param name="data">The event payload data.</param>
    /// <param name="time">The optional occurrence timestamp.</param>
    /// <param name="dataContentType">The optional data MIME content type.</param>
    /// <param name="dataSchema">The optional data schema URI.</param>
    /// <param name="correlationId">The optional correlation identifier.</param>
    /// <param name="causationId">The optional causation identifier.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> or <paramref name="type"/> is <see langword="null"/>, empty, or consists only of white-space characters.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="data"/> is <see langword="null"/>.</exception>
    [JsonConstructor]
    public CloudEvent(
        string id,
        Uri source,
        string type,
        TData data,
        DateTimeOffset? time = null,
        string? dataContentType = "application/json",
        Uri? dataSchema = null,
        string? correlationId = null,
        string? causationId = null,
        string? tenantId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentNullException.ThrowIfNull(data);

        Id = id;
        Source = source;
        Type = type;
        Data = data;
        Time = time;
        DataContentType = dataContentType;
        DataSchema = dataSchema;
        CorrelationId = correlationId;
        CausationId = causationId;
        TenantId = tenantId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CloudEvent{TData}"/> class with explicit extension attributes.
    /// </summary>
    /// <param name="id">The unique event identifier.</param>
    /// <param name="source">The originating producer source URI-reference.</param>
    /// <param name="type">The semantic event type name.</param>
    /// <param name="data">The event payload data.</param>
    /// <param name="time">The optional occurrence timestamp.</param>
    /// <param name="dataContentType">The optional data MIME content type.</param>
    /// <param name="dataSchema">The optional data schema URI.</param>
    /// <param name="correlationId">The optional correlation identifier.</param>
    /// <param name="causationId">The optional causation identifier.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    /// <param name="extensionAttributes">The optional dictionary of custom extension attributes.</param>
    /// <param name="subject">The optional CloudEvents subject attribute.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> or <paramref name="type"/> is <see langword="null"/>, empty, or consists only of white-space characters.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="data"/> is <see langword="null"/>.</exception>
    public CloudEvent(
        string id,
        Uri source,
        string type,
        TData data,
        DateTimeOffset? time,
        string? dataContentType,
        Uri? dataSchema,
        string? correlationId,
        string? causationId,
        string? tenantId,
        Dictionary<string, object?>? extensionAttributes,
        string? subject = null)
        : this(id, source, type, data, time, dataContentType, dataSchema, correlationId, causationId, tenantId)
    {
        Subject = subject;
        ExtensionAttributes = extensionAttributes;
    }

    /// <inheritdoc />
    public bool Equals(CloudEvent<TData>? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        if (!string.Equals(SpecVersion, other.SpecVersion, StringComparison.Ordinal) ||
            !string.Equals(Id, other.Id, StringComparison.Ordinal) ||
            !Equals(Source, other.Source) ||
            !string.Equals(Type, other.Type, StringComparison.Ordinal) ||
            !string.Equals(Subject, other.Subject, StringComparison.Ordinal) ||
            Time != other.Time ||
            !string.Equals(DataContentType, other.DataContentType, StringComparison.Ordinal) ||
            !Equals(DataSchema, other.DataSchema) ||
            !EqualityComparer<TData>.Default.Equals(Data, other.Data) ||
            !ByteSequenceEquals(DataBase64, other.DataBase64) ||
            !string.Equals(CorrelationId, other.CorrelationId, StringComparison.Ordinal) ||
            !string.Equals(CausationId, other.CausationId, StringComparison.Ordinal) ||
            !string.Equals(TenantId, other.TenantId, StringComparison.Ordinal))
        {
            return false;
        }

        return ExtensionDictionariesEqual(ExtensionAttributes, other.ExtensionAttributes);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(SpecVersion, StringComparer.Ordinal);
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(Source);
        hash.Add(Type, StringComparer.Ordinal);
        hash.Add(Subject, StringComparer.Ordinal);
        hash.Add(Time);
        hash.Add(DataContentType, StringComparer.Ordinal);
        hash.Add(DataSchema);
        hash.Add(Data);
        hash.Add(CorrelationId, StringComparer.Ordinal);
        hash.Add(CausationId, StringComparer.Ordinal);
        hash.Add(TenantId, StringComparer.Ordinal);

        if (DataBase64 is not null)
        {
            hash.Add(DataBase64.Length);
            for (int i = 0; i < DataBase64.Length; i++)
            {
                hash.Add(DataBase64[i]);
            }
        }

        if (ExtensionAttributes is { Count: > 0 })
        {
            int extHash = 0;
            foreach (var pair in ExtensionAttributes)
            {
                extHash = unchecked(extHash + HashCode.Combine(
                    StringComparer.OrdinalIgnoreCase.GetHashCode(pair.Key),
                    NormalizeExtensionValueString(pair.Value)?.GetHashCode(StringComparison.Ordinal) ?? 0));
            }
            hash.Add(ExtensionAttributes.Count);
            hash.Add(extHash);
        }

        return hash.ToHashCode();
    }

    private static bool ByteSequenceEquals(byte[]? left, byte[]? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        return left.AsSpan().SequenceEqual(right);
    }

    private static bool ExtensionDictionariesEqual(
        Dictionary<string, object?>? left,
        Dictionary<string, object?>? right)
    {
        int leftCount = left?.Count ?? 0;
        int rightCount = right?.Count ?? 0;
        if (leftCount != rightCount)
        {
            return false;
        }

        if (leftCount == 0)
        {
            return true;
        }

        foreach (var pair in left!)
        {
            if (!TryGetCaseInsensitive(right!, pair.Key, out var rightVal))
            {
                return false;
            }

            if (!string.Equals(
                    NormalizeExtensionValueString(pair.Value),
                    NormalizeExtensionValueString(rightVal),
                    StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryGetCaseInsensitive(
        Dictionary<string, object?> dict,
        string key,
        out object? value)
    {
        if (dict.TryGetValue(key, out value))
        {
            return true;
        }

        foreach (var pair in dict)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = pair.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    internal static string? NormalizeExtensionValueString(object? value) =>
        value switch
        {
            null => null,
            bool b => b ? "true" : "false",
            JsonElement je => je.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.String => je.GetString(),
                _ => je.GetRawText()
            },
            IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => value.ToString()
        };
}
