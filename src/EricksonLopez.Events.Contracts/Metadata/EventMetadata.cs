// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;

namespace EricksonLopez.Events.Metadata;

/// <summary>
/// Represents strongly-typed, immutable ambient metadata accompanying an event across system boundaries.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="EventMetadata"/> is deeply immutable. All mutation operations (including <see cref="WithHeader"/>
/// and C# <c>with</c> expressions) return a new immutable instance whose <see cref="CustomHeaders"/> collection
/// is never <see langword="null"/>, cannot be mutated via interface downcasting, and enforces
/// <see cref="StringComparer.OrdinalIgnoreCase"/> key semantics.
/// </para>
/// <para>
/// To construct instances fluently, use <see cref="EventMetadataBuilder"/>.
/// </para>
/// </remarks>
/// <seealso cref="EventMetadataBuilder"/>
public sealed record EventMetadata
{
    /// <summary>
    /// Gets the maximum number of custom headers permitted on a single <see cref="EventMetadata"/> instance.
    /// </summary>
    public const int MaxCustomHeaders = 8192;

    private static readonly FrozenDictionary<string, string> EmptyHeaders =
        FrozenDictionary<string, string>.Empty;

    private static readonly FrozenSet<string> DefaultHopSpecificHeaderKeys =
        new[]
        {
            "cloudevents.id",
            "cloudeventsid",
            "originalceid"
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the empty default <see cref="EventMetadata"/> instance.
    /// </summary>
    public static readonly EventMetadata Empty = new(
        CorrelationId.Empty,
        CausationId.Empty,
        TenantId.Empty,
        null,
        null,
        EmptyHeaders);

    private readonly string? _source;
    private readonly string? _contentType;
    private readonly IReadOnlyDictionary<string, string> _customHeaders = EmptyHeaders;

    /// <summary>
    /// Gets the correlation identifier tracing the end-to-end business workflow.
    /// </summary>
    public CorrelationId CorrelationId { get; init; }

    /// <summary>
    /// Gets the causation identifier representing the direct trigger of this event.
    /// </summary>
    public CausationId CausationId { get; init; }

    /// <summary>
    /// Gets the optional tenant identifier for multi-tenant isolation.
    /// </summary>
    public TenantId TenantId { get; init; }

    /// <summary>
    /// Gets the originating source or service that emitted the event.
    /// </summary>
    /// <exception cref="ArgumentException">The initialized value contains ASCII control characters.</exception>
    public string? Source
    {
        get => _source;
        init
        {
            if (!string.IsNullOrEmpty(value))
            {
                UuidV7Generator.ThrowIfContainsControlCharacters(value.AsSpan(), nameof(Source));
            }

            _source = value;
        }
    }

    /// <summary>Gets the MIME content type of the event payload (e.g., <c>application/json</c>).</summary>
    /// <exception cref="ArgumentException">The initialized value contains ASCII control characters.</exception>
    public string? ContentType
    {
        get => _contentType;
        init
        {
            if (!string.IsNullOrEmpty(value))
            {
                UuidV7Generator.ThrowIfContainsControlCharacters(value.AsSpan(), nameof(ContentType));
            }

            _contentType = value;
        }
    }

    /// <summary>Gets the case-insensitive, read-only collection of custom transport headers or extension attributes.</summary>
    /// <remarks>This collection is never <see langword="null"/>; it returns an empty immutable dictionary when no custom headers are set.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The number of headers exceeds <see cref="MaxCustomHeaders"/>.</exception>
    /// <exception cref="ArgumentException">A header key is <see langword="null"/>, empty, white-space, or contains ASCII control characters, or a header value contains a NUL (<c>'\0'</c>) character.</exception>
    public IReadOnlyDictionary<string, string> CustomHeaders
    {
        get => _customHeaders;
        init => _customHeaders = NormalizeHeaders(value);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventMetadata"/> class with the specified metadata values.
    /// </summary>
    /// <param name="correlationId">The correlation identifier tracing the workflow.</param>
    /// <param name="causationId">The causation identifier representing the direct trigger.</param>
    /// <param name="tenantId">The tenant identifier for multi-tenant isolation.</param>
    /// <param name="source">The optional originating source or service name.</param>
    /// <param name="contentType">The optional payload content type.</param>
    /// <param name="customHeaders">The optional collection of custom headers.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="customHeaders"/> contains more than <see cref="MaxCustomHeaders"/> entries.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="source"/>, <paramref name="contentType"/>, or a header entry in <paramref name="customHeaders"/> contains invalid control characters or an empty key.
    /// </exception>
    public EventMetadata(
        CorrelationId correlationId,
        CausationId causationId,
        TenantId tenantId,
        string? source = null,
        string? contentType = null,
        IReadOnlyDictionary<string, string>? customHeaders = null)
    {
        CorrelationId = correlationId;
        CausationId = causationId;
        TenantId = tenantId;
        Source = source;
        ContentType = contentType;
        CustomHeaders = customHeaders ?? EmptyHeaders;
    }

    /// <summary>
    /// Creates a new <see cref="EventMetadata"/> instance with specified values.
    /// </summary>
    /// <param name="correlationId">The optional correlation identifier.</param>
    /// <param name="causationId">The optional causation identifier.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    /// <param name="source">The optional originating source.</param>
    /// <param name="contentType">The optional payload content type.</param>
    /// <param name="customHeaders">The optional collection of custom headers.</param>
    /// <returns>A new <see cref="EventMetadata"/> instance with empty default identifiers for any omitted parameters.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="customHeaders"/> contains more than <see cref="MaxCustomHeaders"/> entries.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="source"/>, <paramref name="contentType"/>, or a header entry in <paramref name="customHeaders"/> contains invalid control characters or an empty key.
    /// </exception>
    public static EventMetadata Create(
        CorrelationId? correlationId = null,
        CausationId? causationId = null,
        TenantId? tenantId = null,
        string? source = null,
        string? contentType = null,
        IReadOnlyDictionary<string, string>? customHeaders = null) =>
        new(
            correlationId ?? CorrelationId.Empty,
            causationId ?? CausationId.Empty,
            tenantId ?? TenantId.Empty,
            source,
            contentType,
            customHeaders);

    /// <summary>
    /// Creates causal child <see cref="EventMetadata"/> derived from a parent event envelope,
    /// propagating <see cref="CorrelationId"/>, <see cref="TenantId"/>, and non-hop-specific custom headers
    /// while setting <see cref="CausationId"/> to the parent envelope's <see cref="IEventEnvelope.Id"/>.
    /// </summary>
    /// <param name="parent">The parent event envelope triggering the child event.</param>
    /// <param name="headerFilter">
    /// An optional predicate deciding which custom header keys should be propagated to the child metadata.
    /// When omitted, hop-specific transport headers (such as <c>cloudevents.id</c>, <c>cloudeventsid</c>, and <c>originalceid</c>) are excluded.
    /// </param>
    /// <returns>A new <see cref="EventMetadata"/> linked causally to <paramref name="parent"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parent"/> is <see langword="null"/>.</exception>
    public static EventMetadata CreateChildFrom(
        IEventEnvelope parent,
        Func<string, bool>? headerFilter = null)
    {
        ArgumentNullException.ThrowIfNull(parent);

        var parentMeta = parent.Metadata ?? Empty;
        var correlationId = !parentMeta.CorrelationId.IsEmpty
            ? parentMeta.CorrelationId
            : (parent.Id.IsEmpty ? CorrelationId.Empty : CorrelationId.From(parent.Id.Value));

        var causationId = !parent.Id.IsEmpty
            ? CausationId.From(parent.Id)
            : parentMeta.CausationId;

        Dictionary<string, string>? filteredHeaders = null;
        if (parentMeta.CustomHeaders.Count > 0)
        {
            foreach (var pair in parentMeta.CustomHeaders)
            {
                bool include = headerFilter is not null
                    ? headerFilter(pair.Key)
                    : !DefaultHopSpecificHeaderKeys.Contains(pair.Key);

                if (include)
                {
                    filteredHeaders ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    filteredHeaders[pair.Key] = pair.Value;
                }
            }
        }

        return new EventMetadata(
            correlationId,
            causationId,
            parentMeta.TenantId,
            source: null,
            contentType: parentMeta.ContentType,
            customHeaders: filteredHeaders is not null
                ? new CaseInsensitiveReadOnlyHeaders(filteredHeaders)
                : EmptyHeaders);
    }

    /// <summary>
    /// Returns a new <see cref="EventMetadata"/> instance with the specified header added or replaced.
    /// </summary>
    /// <param name="key">The header key.</param>
    /// <param name="value">The header value.</param>
    /// <returns>A new <see cref="EventMetadata"/> with the updated header.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is <see langword="null"/>, empty, white-space, or contains ASCII control characters, or <paramref name="value"/> contains a NUL (<c>'\0'</c>) character.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Adding the header exceeds <see cref="MaxCustomHeaders"/>.</exception>
    public EventMetadata WithHeader(string key, string value)
    {
        ValidateHeaderEntry(key, value);

        var dict = new Dictionary<string, string>(_customHeaders.Count + 1, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in _customHeaders)
        {
            dict[pair.Key] = pair.Value;
        }

        dict[key] = value ?? string.Empty;
        if (dict.Count > MaxCustomHeaders)
        {
            throw new ArgumentOutOfRangeException(
                nameof(key),
                $"CustomHeaders cannot exceed {MaxCustomHeaders} entries.");
        }

        return this with { CustomHeaders = new CaseInsensitiveReadOnlyHeaders(dict) };
    }

    /// <summary>
    /// Attempts to retrieve a custom header value by its key.
    /// </summary>
    /// <param name="key">The header key.</param>
    /// <param name="value">When this method returns, contains the retrieved header value if found; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the header was found; otherwise, <see langword="false"/>.</returns>
    public bool TryGetHeader(string key, out string? value)
    {
        if (key is not null && _customHeaders.TryGetValue(key, out var val))
        {
            value = val;
            return true;
        }

        value = null;
        return false;
    }

    /// <inheritdoc />
    public bool Equals(EventMetadata? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        if (CorrelationId != other.CorrelationId ||
            CausationId != other.CausationId ||
            TenantId != other.TenantId ||
            !string.Equals(Source, other.Source, StringComparison.Ordinal) ||
            !string.Equals(ContentType, other.ContentType, StringComparison.Ordinal))
        {
            return false;
        }

        if (_customHeaders.Count != other._customHeaders.Count)
        {
            return false;
        }

        foreach (var pair in _customHeaders)
        {
            if (!other._customHeaders.TryGetValue(pair.Key, out var otherVal) ||
                !string.Equals(pair.Value, otherVal, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(CorrelationId);
        hash.Add(CausationId);
        hash.Add(TenantId);
        hash.Add(Source, StringComparer.Ordinal);
        hash.Add(ContentType, StringComparer.Ordinal);
        hash.Add(_customHeaders.Count);
        int headersHash = 0;
        foreach (var pair in _customHeaders)
        {
            headersHash = unchecked(headersHash + HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(pair.Key),
                pair.Value != null ? StringComparer.Ordinal.GetHashCode(pair.Value) : 0));
        }
        hash.Add(headersHash);
        return hash.ToHashCode();
    }

    internal static void ValidateHeaderEntry(string key, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        UuidV7Generator.ThrowIfContainsControlCharacters(key.AsSpan(), nameof(key));
        if (!string.IsNullOrEmpty(value) && value.AsSpan().IndexOf('\0') >= 0)
        {
            throw new ArgumentException("Custom header value must not contain NUL ('\\0') control characters.", nameof(value));
        }
    }

    private static IReadOnlyDictionary<string, string> NormalizeHeaders(IReadOnlyDictionary<string, string>? headers)
    {
        if (headers is null || headers.Count == 0)
        {
            return EmptyHeaders;
        }

        if (headers.Count > MaxCustomHeaders)
        {
            throw new ArgumentOutOfRangeException(
                nameof(headers),
                $"CustomHeaders cannot exceed {MaxCustomHeaders} entries.");
        }

        if (headers is CaseInsensitiveReadOnlyHeaders trusted)
        {
            return trusted;
        }

        if (headers is FrozenDictionary<string, string> frozen &&
            frozen.Comparer.Equals(StringComparer.OrdinalIgnoreCase))
        {
            bool hasNullValue = false;
            foreach (var pair in frozen)
            {
                ValidateHeaderEntry(pair.Key, pair.Value);
                if (pair.Value is null)
                {
                    hasNullValue = true;
                }
            }

            if (!hasNullValue)
            {
                return frozen;
            }
        }

        var normalized = new Dictionary<string, string>(headers.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in headers)
        {
            ValidateHeaderEntry(pair.Key, pair.Value);
            normalized[pair.Key] = pair.Value ?? string.Empty;
        }

        return normalized.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class CaseInsensitiveReadOnlyHeaders(Dictionary<string, string> inner)
        : ReadOnlyDictionary<string, string>(inner);
}
