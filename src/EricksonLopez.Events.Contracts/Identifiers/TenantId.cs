// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace EricksonLopez.Events.Identifiers;

/// <summary>
/// Represents an event correlation and routing tenant identifier attached to an event envelope.
/// </summary>
/// <remarks>
/// <see cref="TenantId"/> is an immutable value type that trims surrounding whitespace and uses
/// case-insensitive (<see cref="StringComparison.OrdinalIgnoreCase"/>) equality and comparison.
/// A <see langword="default"/> instance behaves identically to <see cref="Empty"/>: <see cref="Value"/>
/// returns <see cref="string.Empty"/> and <see cref="IsEmpty"/> is <see langword="true"/>.
/// </remarks>
public readonly record struct TenantId :
    IComparable<TenantId>,
    IComparable,
    IEquatable<TenantId>,
    ISpanFormattable,
    IUtf8SpanFormattable,
    ISpanParsable<TenantId>
{
    /// <summary>Gets the empty <see cref="TenantId"/> instance.</summary>
    public static readonly TenantId Empty = new(string.Empty);

    private readonly string? _value;

    /// <summary>Gets the normalized string representation of the tenant id (never <see langword="null"/>).</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantId"/> struct, trimming surrounding whitespace.
    /// </summary>
    /// <param name="value">The tenant identifier string.</param>
    /// <exception cref="ArgumentException">Trimmed <paramref name="value"/> contains ASCII control characters.</exception>
    public TenantId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            _value = string.Empty;
            return;
        }

        string trimmed = value.Trim();
        UuidV7Generator.ThrowIfContainsControlCharacters(trimmed.AsSpan(), nameof(value));
        _value = trimmed;
    }

    /// <summary>Creates a <see cref="TenantId"/> from a string value.</summary>
    /// <param name="value">The tenant identifier string, or <see langword="null"/>/white-space for <see cref="Empty"/>.</param>
    /// <returns>A normalized <see cref="TenantId"/> instance, or <see cref="Empty"/> when null or white-space.</returns>
    /// <exception cref="ArgumentException">Trimmed <paramref name="value"/> contains ASCII control characters.</exception>
    public static TenantId From(string value) => new(value);

    /// <summary>Creates a <see cref="TenantId"/> from a <see cref="Guid"/>.</summary>
    /// <param name="value">The GUID value.</param>
    /// <returns>A <see cref="TenantId"/> formatted in standard hyphenated (<c>D</c>) format, or <see cref="Empty"/> if <paramref name="value"/> is <see cref="Guid.Empty"/>.</returns>
    public static TenantId From(Guid value) => value == Guid.Empty ? Empty : new(value.ToString("D"));

    /// <summary>Converts a <see cref="Guid"/> explicitly to a <see cref="TenantId"/> instance.</summary>
    /// <param name="value">The GUID value to convert.</param>
    /// <returns>A <see cref="TenantId"/> formatted from <paramref name="value"/>, or <see cref="Empty"/> if <see cref="Guid.Empty"/>.</returns>
    public static explicit operator TenantId(Guid value) => From(value);

    /// <summary>Attempts to parse the underlying value as a <see cref="Guid"/>.</summary>
    /// <param name="tenantGuid">When this method returns, contains the parsed <see cref="Guid"/> if valid; otherwise, <see cref="Guid.Empty"/>.</param>
    /// <returns><see langword="true"/> if <see cref="Value"/> is a valid GUID; otherwise, <see langword="false"/>.</returns>
    public bool TryToGuid(out Guid tenantGuid) => Guid.TryParse(Value, out tenantGuid);

    /// <summary>Gets a value indicating whether the tenant id is empty.</summary>
    public bool IsEmpty => string.IsNullOrEmpty(Value);

    /// <inheritdoc />
    public bool Equals(TenantId other) =>
        string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override int GetHashCode() =>
        IsEmpty ? 0 : string.GetHashCode(Value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Compares this instance with another <see cref="TenantId"/> using ordinal case-insensitive comparison.</summary>
    /// <param name="other">The <see cref="TenantId"/> to compare against.</param>
    /// <returns>A signed integer indicating the relative order of the two tenant identifiers, with <see cref="Empty"/> sorting first.</returns>
    public int CompareTo(TenantId other)
    {
        if (IsEmpty && other.IsEmpty) return 0;
        if (IsEmpty) return -1;
        if (other.IsEmpty) return 1;
        return string.Compare(Value, other.Value, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Compares this instance with a specified object and returns an indication of their relative values.</summary>
    /// <param name="obj">An object to compare, or <see langword="null"/>.</param>
    /// <returns>A signed integer indicating the relative order of this instance and <paramref name="obj"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="obj"/> is not <see langword="null"/> and is not a <see cref="TenantId"/>.</exception>
    public int CompareTo(object? obj)
    {
        if (obj is null) return 1;
        if (obj is TenantId other) return CompareTo(other);
        throw new ArgumentException($"Object must be of type {nameof(TenantId)}", nameof(obj));
    }

    /// <summary>Determines whether one <see cref="TenantId"/> is less than another.</summary>
    /// <param name="left">The first <see cref="TenantId"/> to compare.</param>
    /// <param name="right">The second <see cref="TenantId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> precedes <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <(TenantId left, TenantId right) => left.CompareTo(right) < 0;

    /// <summary>Determines whether one <see cref="TenantId"/> is less than or equal to another.</summary>
    /// <param name="left">The first <see cref="TenantId"/> to compare.</param>
    /// <param name="right">The second <see cref="TenantId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> precedes or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <=(TenantId left, TenantId right) => left.CompareTo(right) <= 0;

    /// <summary>Determines whether one <see cref="TenantId"/> is greater than another.</summary>
    /// <param name="left">The first <see cref="TenantId"/> to compare.</param>
    /// <param name="right">The second <see cref="TenantId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> follows <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >(TenantId left, TenantId right) => left.CompareTo(right) > 0;

    /// <summary>Determines whether one <see cref="TenantId"/> is greater than or equal to another.</summary>
    /// <param name="left">The first <see cref="TenantId"/> to compare.</param>
    /// <param name="right">The second <see cref="TenantId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> follows or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >=(TenantId left, TenantId right) => left.CompareTo(right) >= 0;

    /// <summary>Converts a <see cref="TenantId"/> implicitly to its underlying string value.</summary>
    /// <param name="id">The tenant identifier to convert.</param>
    /// <returns>The underlying normalized string value (never <see langword="null"/>).</returns>
    public static implicit operator string(TenantId id) => id.Value;

    /// <summary>Converts a string explicitly to a <see cref="TenantId"/> instance.</summary>
    /// <param name="value">The tenant identifier string.</param>
    /// <returns>A normalized <see cref="TenantId"/> instance.</returns>
    /// <exception cref="ArgumentException">Trimmed <paramref name="value"/> contains ASCII control characters.</exception>
    public static explicit operator TenantId(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => Value;

    /// <summary>Returns the string representation of this <see cref="TenantId"/>.</summary>
    /// <param name="format">Unused format specifier accepted for <see cref="IFormattable"/> compatibility.</param>
    /// <param name="formatProvider">Unused format provider accepted for <see cref="IFormattable"/> compatibility.</param>
    /// <returns>The underlying tenant identifier string.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => Value;

    /// <summary>Tries to format the tenant identifier into the provided character span.</summary>
    /// <param name="destination">The span in which to write the formatted characters.</param>
    /// <param name="charsWritten">When this method returns, contains the number of characters written to <paramref name="destination"/>.</param>
    /// <param name="format">Unused format specifier.</param>
    /// <param name="provider">Unused format provider.</param>
    /// <returns><see langword="true"/> if formatting succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
    {
        var span = Value.AsSpan();
        if (span.TryCopyTo(destination))
        {
            charsWritten = span.Length;
            return true;
        }

        charsWritten = 0;
        return false;
    }

    /// <summary>Tries to format the tenant identifier as UTF-8 into the provided byte span.</summary>
    /// <param name="utf8Destination">The span in which to write the UTF-8 encoded bytes.</param>
    /// <param name="bytesWritten">When this method returns, contains the number of bytes written to <paramref name="utf8Destination"/>.</param>
    /// <param name="format">Unused format specifier.</param>
    /// <param name="provider">Unused format provider.</param>
    /// <returns><see langword="true"/> if encoding succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
        Encoding.UTF8.TryGetBytes(Value.AsSpan(), utf8Destination, out bytesWritten);

    /// <summary>Parses a string into a <see cref="TenantId"/>.</summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="IParsable{TSelf}"/> compatibility.</param>
    /// <returns>A normalized <see cref="TenantId"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Trimmed <paramref name="s"/> contains ASCII control characters.</exception>
    public static TenantId Parse(string s, IFormatProvider? provider = null) =>
        new(s ?? throw new ArgumentNullException(nameof(s)));

    /// <summary>Attempts to parse a string into a <see cref="TenantId"/>.</summary>
    /// <param name="s">The string to parse, or <see langword="null"/>.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="TenantId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> is non-null and its trimmed content contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, out TenantId result) =>
        TryParse(s, null, out result);

    /// <summary>Attempts to parse a string into a <see cref="TenantId"/>.</summary>
    /// <param name="s">The string to parse, or <see langword="null"/>.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="IParsable{TSelf}"/> compatibility.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="TenantId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> is non-null and its trimmed content contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out TenantId result)
    {
        if (s is not null)
        {
            var trimmed = s.AsSpan().Trim();
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (trimmed[i] < 0x20 || trimmed[i] == 0x7F)
                {
                    result = Empty;
                    return false;
                }
            }

            result = trimmed.IsEmpty ? Empty : new TenantId(trimmed.ToString());
            return true;
        }

        result = Empty;
        return false;
    }

    /// <summary>Parses a character span into a <see cref="TenantId"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="ISpanParsable{TSelf}"/> compatibility.</param>
    /// <returns>A normalized <see cref="TenantId"/> instance.</returns>
    /// <exception cref="ArgumentException">Trimmed <paramref name="s"/> contains ASCII control characters.</exception>
    public static TenantId Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null) =>
        new(s.ToString());

    /// <summary>Attempts to parse a character span into a <see cref="TenantId"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="TenantId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if trimmed <paramref name="s"/> contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out TenantId result) =>
        TryParse(s, null, out result);

    /// <summary>Attempts to parse a character span into a <see cref="TenantId"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="ISpanParsable{TSelf}"/> compatibility.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="TenantId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if trimmed <paramref name="s"/> contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out TenantId result)
    {
        var trimmed = s.Trim();
        for (int i = 0; i < trimmed.Length; i++)
        {
            if (trimmed[i] < 0x20 || trimmed[i] == 0x7F)
            {
                result = Empty;
                return false;
            }
        }

        result = trimmed.IsEmpty ? Empty : new TenantId(trimmed.ToString());
        return true;
    }
}
