// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;

namespace EricksonLopez.Events.CloudEvents;

/// <summary>
/// Provides extension methods for converting between <see cref="EventEnvelope{TEvent}"/> and <see cref="CloudEvent{TData}"/>.
/// </summary>
public static class CloudEventExtensions
{
    /// <summary>
    /// Gets the CNCF-compliant (<c>^[a-z0-9]{1,20}$</c>) metadata header key used to preserve a non-UUID CloudEvents <c>id</c>.
    /// </summary>
    public const string OriginalCloudEventIdHeader = "originalceid";

    /// <summary>
    /// Gets the maximum length of a CNCF CloudEvents v1.0.2 extension attribute name.
    /// </summary>
    public const int MaxExtensionAttributeNameLength = 20;

    private static readonly FrozenSet<string> ReservedCloudEventAttributes =
        new[]
        {
            "specversion",
            "id",
            "source",
            "type",
            "datacontenttype",
            "dataschema",
            "subject",
            "time",
            "data",
            "data_base64"
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Converts a strongly-typed <see cref="EventEnvelope{TEvent}"/> into a <see cref="CloudEvent{TEvent}"/> using a string fallback source URI-reference.
    /// </summary>
    /// <typeparam name="TEvent">The type of the event payload.</typeparam>
    /// <param name="envelope">The event envelope instance to convert.</param>
    /// <param name="defaultSource">The fallback producer source URI-reference string.</param>
    /// <param name="schemaBaseUri">The optional base URI for constructing the <c>dataschema</c> URI.</param>
    /// <param name="subject">The optional CloudEvents <c>subject</c> attribute.</param>
    /// <returns>A new <see cref="CloudEvent{TEvent}"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="envelope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="defaultSource"/> is <see langword="null"/>, empty, white-space, or not a valid RFC 3986 URI-reference.</exception>
    /// <exception cref="InvalidOperationException">A custom header key cannot be normalized to a valid CNCF extension attribute name or collides with another attribute.</exception>
    public static CloudEvent<TEvent> ToCloudEvent<TEvent>(
        this EventEnvelope<TEvent> envelope,
        string defaultSource,
        Uri? schemaBaseUri = null,
        string? subject = null)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultSource);

        if (!Uri.TryCreate(defaultSource, UriKind.RelativeOrAbsolute, out var parsedDefault))
        {
            throw new ArgumentException($"'{defaultSource}' is not a valid RFC 3986 URI-reference.", nameof(defaultSource));
        }

        return envelope.ToCloudEvent(parsedDefault, schemaBaseUri, subject);
    }

    /// <summary>
    /// Converts a strongly-typed <see cref="EventEnvelope{TEvent}"/> into a <see cref="CloudEvent{TEvent}"/>.
    /// </summary>
    /// <typeparam name="TEvent">The type of the event payload.</typeparam>
    /// <param name="envelope">The event envelope instance to convert.</param>
    /// <param name="defaultSource">The fallback producer source URI used when metadata does not contain a valid source.</param>
    /// <param name="schemaBaseUri">The optional base URI for constructing the dataschema URI.</param>
    /// <param name="subject">The optional CloudEvents <c>subject</c> attribute.</param>
    /// <returns>A new <see cref="CloudEvent{TEvent}"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="envelope"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A custom header key cannot be normalized to a valid CNCF extension attribute name or collides with another attribute.</exception>
    public static CloudEvent<TEvent> ToCloudEvent<TEvent>(
        this EventEnvelope<TEvent> envelope,
        Uri? defaultSource = null,
        Uri? schemaBaseUri = null,
        string? subject = null)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(envelope);

        Uri sourceUri;
        if (!string.IsNullOrWhiteSpace(envelope.Metadata.Source) &&
            Uri.TryCreate(envelope.Metadata.Source, UriKind.RelativeOrAbsolute, out var parsedSource))
        {
            sourceUri = parsedSource;
        }
        else
        {
            sourceUri = defaultSource ?? new Uri($"urn:events:{envelope.Type.Value.ToLowerInvariant()}");
        }

        Uri? dataSchema = null;
        if (schemaBaseUri is not null)
        {
            dataSchema = new Uri(schemaBaseUri, $"schemas/{envelope.Type.Value}/v{envelope.Version.Value}");
        }

        Dictionary<string, object?>? extensionAttributes = null;
        if (envelope.Metadata.CustomHeaders.Count > 0)
        {
            extensionAttributes = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var (key, value) in envelope.Metadata.CustomHeaders)
            {
                string normalizedKey = NormalizeExtensionAttributeName(key);
                if (ReservedCloudEventAttributes.Contains(normalizedKey))
                {
                    throw new InvalidOperationException(
                        $"Custom header '{key}' normalizes to reserved CloudEvents v1.0 attribute '{normalizedKey}'.");
                }

                if (extensionAttributes.TryGetValue(normalizedKey, out var existingValue) && !Equals(existingValue, value))
                {
                    throw new InvalidOperationException(
                        $"CloudEvent extension attribute key collision: Header '{key}' normalizes to '{normalizedKey}', which is already assigned with a different value.");
                }

                extensionAttributes[normalizedKey] = value;
            }
        }

        return new CloudEvent<TEvent>(
            id: envelope.Id.ToString(),
            source: sourceUri,
            type: envelope.Type.Value,
            data: envelope.Payload,
            time: envelope.OccurredAt.ToUniversalTime(),
            dataContentType: envelope.Metadata.ContentType ?? "application/json",
            dataSchema: dataSchema,
            correlationId: envelope.Metadata.CorrelationId.IsEmpty ? null : envelope.Metadata.CorrelationId.Value,
            causationId: envelope.Metadata.CausationId.IsEmpty ? null : envelope.Metadata.CausationId.Value,
            tenantId: envelope.Metadata.TenantId.IsEmpty ? null : envelope.Metadata.TenantId.Value,
            extensionAttributes: extensionAttributes,
            subject: subject);
    }

    /// <summary>
    /// Converts a <see cref="CloudEvent{TEvent}"/> into a strongly-typed <see cref="EventEnvelope{TEvent}"/>.
    /// </summary>
    /// <typeparam name="TEvent">The type of the event payload.</typeparam>
    /// <param name="cloudEvent">The cloud event instance to convert.</param>
    /// <returns>A new <see cref="EventEnvelope{TEvent}"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cloudEvent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A mapped CloudEvents attribute or extension header contains ASCII control characters.</exception>
    public static EventEnvelope<TEvent> ToEventEnvelope<TEvent>(this CloudEvent<TEvent> cloudEvent)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(cloudEvent);

        var metadataBuilder = new EventMetadataBuilder()
            .WithSource(cloudEvent.Source.ToString())
            .WithContentType(cloudEvent.DataContentType ?? "application/json");

        EventId eventId;
        if (EventId.TryParse(cloudEvent.Id, null, out var parsedId))
        {
            eventId = parsedId;
        }
        else
        {
            eventId = cloudEvent.Data.Id;
            metadataBuilder.WithHeader(OriginalCloudEventIdHeader, cloudEvent.Id);
        }

        if (!string.IsNullOrWhiteSpace(cloudEvent.Subject))
        {
            metadataBuilder.WithHeader("ce-subject", cloudEvent.Subject);
        }

        var eventType = EventType.From(cloudEvent.Type);

        if (!string.IsNullOrWhiteSpace(cloudEvent.CorrelationId))
        {
            metadataBuilder.WithCorrelationId(CorrelationId.From(cloudEvent.CorrelationId));
        }

        if (!string.IsNullOrWhiteSpace(cloudEvent.CausationId))
        {
            metadataBuilder.WithCausationId(CausationId.From(cloudEvent.CausationId));
        }

        if (!string.IsNullOrWhiteSpace(cloudEvent.TenantId))
        {
            metadataBuilder.WithTenantId(TenantId.From(cloudEvent.TenantId));
        }

        if (cloudEvent.ExtensionAttributes is not null)
        {
            foreach (var (key, value) in cloudEvent.ExtensionAttributes)
            {
                var formatted = CloudEvent<TEvent>.NormalizeExtensionValueString(value);
                if (formatted is not null)
                {
                    metadataBuilder.WithHeader(key, formatted);
                }
            }
        }

        var metadata = metadataBuilder.Build();

        EventVersion version = EventVersion.V1;
        if (cloudEvent.DataSchema is not null)
        {
            var schemaStr = cloudEvent.DataSchema.OriginalString;
            int queryOrFragIndex = schemaStr.IndexOfAny(['?', '#']);
            ReadOnlySpan<char> pathSpan = queryOrFragIndex >= 0
                ? schemaStr.AsSpan(0, queryOrFragIndex)
                : schemaStr.AsSpan();
            pathSpan = pathSpan.TrimEnd('/');

            int vIndex = pathSpan.LastIndexOf("/v".AsSpan(), StringComparison.OrdinalIgnoreCase);
            if (vIndex >= 0 &&
                uint.TryParse(pathSpan.Slice(vIndex + 2), NumberStyles.None, CultureInfo.InvariantCulture, out var parsedVer) &&
                parsedVer > 0)
            {
                version = EventVersion.From(parsedVer);
            }
        }

        return new EventEnvelope<TEvent>(
            id: eventId,
            type: eventType,
            version: version,
            occurredAt: cloudEvent.Time ?? cloudEvent.Data.OccurredAt,
            payload: cloudEvent.Data,
            metadata: metadata);
    }

    internal static string NormalizeExtensionAttributeName(string headerKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(headerKey);

        var sb = new StringBuilder(headerKey.Length);
        for (int i = 0; i < headerKey.Length; i++)
        {
            char c = headerKey[i];
            if (c is >= 'a' and <= 'z')
            {
                sb.Append(c);
            }
            else if (c is >= 'A' and <= 'Z')
            {
                sb.Append((char)(c + ('a' - 'A')));
            }
            else if (c is >= '0' and <= '9')
            {
                sb.Append(c);
            }
            else if (c is '-' or '_' or '.')
            {
                continue;
            }
            else
            {
                throw new InvalidOperationException(
                    $"Custom header '{headerKey}' contains invalid character '{c}' that cannot be mapped to a CNCF CloudEvents v1.0.2 extension attribute name ('^[a-z0-9]{{1,20}}$').");
            }
        }

        if (sb.Length == 0 || sb.Length > MaxExtensionAttributeNameLength)
        {
            throw new InvalidOperationException(
                $"Custom header '{headerKey}' normalizes to '{sb}' (length {sb.Length}), violating the CNCF CloudEvents v1.0.2 extension attribute length constraint (1..{MaxExtensionAttributeNameLength} lowercase alphanumeric characters).");
        }

        return sb.ToString();
    }
}
