// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace EricksonLopez.Events.Identifiers;

/// <summary>
/// Represents a distributed event correlation identifier that traces a business workflow across asynchronous event streams.
/// </summary>
/// <remarks>
/// <see cref="CorrelationId"/> is an immutable value type using ordinal, case-sensitive comparison.
/// A <see langword="default"/> instance behaves identically to <see cref="Empty"/>: <see cref="Value"/>
/// returns <see cref="string.Empty"/> and <see cref="IsEmpty"/> is <see langword="true"/>.
/// </remarks>
public readonly record struct CorrelationId :
    IComparable<CorrelationId>,
    IComparable,
    IEquatable<CorrelationId>,
    ISpanFormattable,
    IUtf8SpanFormattable,
    ISpanParsable<CorrelationId>
{
    /// <summary>Gets the empty <see cref="CorrelationId"/> instance.</summary>
    public static readonly CorrelationId Empty = new(string.Empty);

    private readonly string? _value;

    /// <summary>Gets the string representation of the correlation id (never <see langword="null"/>).</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="CorrelationId"/> struct.
    /// </summary>
    /// <param name="value">The correlation identifier string.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> contains ASCII control characters.</exception>
    public CorrelationId(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            _value = string.Empty;
            return;
        }

        UuidV7Generator.ThrowIfContainsControlCharacters(value.AsSpan(), nameof(value));
        _value = value;
    }

    /// <summary>Generates a new unique <see cref="CorrelationId"/> using RFC 9562 UUID Version 7.</summary>
    /// <returns>A newly generated, monotonically ordered <see cref="CorrelationId"/>.</returns>
    public static CorrelationId New() => new(UuidV7Generator.Create().ToString("D"));

    /// <summary>Generates a new unique <see cref="CorrelationId"/> using RFC 9562 UUID Version 7 for the specified timestamp.</summary>
    /// <param name="timestamp">The timestamp to encode in the 48-bit UUIDv7 prefix.</param>
    /// <returns>A newly generated <see cref="CorrelationId"/> seeded from <paramref name="timestamp"/>.</returns>
    public static CorrelationId New(DateTimeOffset timestamp) => new(UuidV7Generator.Create(timestamp).ToString("D"));

    /// <summary>Generates a new unique <see cref="CorrelationId"/> using RFC 9562 UUID Version 7 from the specified <see cref="TimeProvider"/>.</summary>
    /// <param name="timeProvider">The clock provider supplying the current UTC timestamp.</param>
    /// <returns>A newly generated <see cref="CorrelationId"/> seeded from <paramref name="timeProvider"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="timeProvider"/> is <see langword="null"/>.</exception>
    public static CorrelationId New(TimeProvider timeProvider) => new(UuidV7Generator.Create(timeProvider).ToString("D"));

    /// <summary>Creates a <see cref="CorrelationId"/> from a string value.</summary>
    /// <param name="value">The correlation identifier string, or <see langword="null"/>/empty for <see cref="Empty"/>.</param>
    /// <returns>A <see cref="CorrelationId"/> wrapping <paramref name="value"/>, or <see cref="Empty"/> when null or empty.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> contains ASCII control characters.</exception>
    public static CorrelationId From(string value) => new(value);

    /// <summary>Creates a <see cref="CorrelationId"/> from a GUID.</summary>
    /// <param name="value">The GUID value.</param>
    /// <returns>A <see cref="CorrelationId"/> formatted in standard hyphenated (<c>D</c>) format.</returns>
    public static CorrelationId From(Guid value) => new(value.ToString("D"));

    /// <summary>Gets a value indicating whether the correlation id is empty.</summary>
    public bool IsEmpty => string.IsNullOrEmpty(Value);

    /// <inheritdoc />
    public bool Equals(CorrelationId other) =>
        string.Equals(Value, other.Value, StringComparison.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() =>
        StringComparer.Ordinal.GetHashCode(Value);

    /// <summary>Compares this instance with another <see cref="CorrelationId"/> using ordinal string comparison.</summary>
    /// <param name="other">The <see cref="CorrelationId"/> to compare against.</param>
    /// <returns>A signed integer indicating the relative ordinal order of the two identifiers.</returns>
    public int CompareTo(CorrelationId other) =>
        string.Compare(Value, other.Value, StringComparison.Ordinal);

    /// <summary>Compares this instance with a specified object and returns an indication of their relative values.</summary>
    /// <param name="obj">An object to compare, or <see langword="null"/>.</param>
    /// <returns>A signed integer indicating the relative order of this instance and <paramref name="obj"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="obj"/> is not <see langword="null"/> and is not a <see cref="CorrelationId"/>.</exception>
    public int CompareTo(object? obj)
    {
        if (obj is null) return 1;
        if (obj is CorrelationId other) return CompareTo(other);
        throw new ArgumentException($"Object must be of type {nameof(CorrelationId)}", nameof(obj));
    }

    /// <summary>Determines whether one <see cref="CorrelationId"/> is less than another.</summary>
    /// <param name="left">The first <see cref="CorrelationId"/> to compare.</param>
    /// <param name="right">The second <see cref="CorrelationId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> precedes <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <(CorrelationId left, CorrelationId right) => left.CompareTo(right) < 0;

    /// <summary>Determines whether one <see cref="CorrelationId"/> is less than or equal to another.</summary>
    /// <param name="left">The first <see cref="CorrelationId"/> to compare.</param>
    /// <param name="right">The second <see cref="CorrelationId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> precedes or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <=(CorrelationId left, CorrelationId right) => left.CompareTo(right) <= 0;

    /// <summary>Determines whether one <see cref="CorrelationId"/> is greater than another.</summary>
    /// <param name="left">The first <see cref="CorrelationId"/> to compare.</param>
    /// <param name="right">The second <see cref="CorrelationId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> follows <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >(CorrelationId left, CorrelationId right) => left.CompareTo(right) > 0;

    /// <summary>Determines whether one <see cref="CorrelationId"/> is greater than or equal to another.</summary>
    /// <param name="left">The first <see cref="CorrelationId"/> to compare.</param>
    /// <param name="right">The second <see cref="CorrelationId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> follows or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >=(CorrelationId left, CorrelationId right) => left.CompareTo(right) >= 0;

    /// <summary>Converts a <see cref="CorrelationId"/> implicitly to its underlying string value.</summary>
    /// <param name="id">The correlation identifier to convert.</param>
    /// <returns>The underlying string value (never <see langword="null"/>).</returns>
    public static implicit operator string(CorrelationId id) => id.Value;

    /// <summary>Converts a string explicitly to a <see cref="CorrelationId"/> instance.</summary>
    /// <param name="value">The correlation identifier string.</param>
    /// <returns>A <see cref="CorrelationId"/> wrapping <paramref name="value"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> contains ASCII control characters.</exception>
    public static explicit operator CorrelationId(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => Value;

    /// <summary>Returns the string representation of this <see cref="CorrelationId"/>.</summary>
    /// <param name="format">Unused format specifier accepted for <see cref="IFormattable"/> compatibility.</param>
    /// <param name="formatProvider">Unused format provider accepted for <see cref="IFormattable"/> compatibility.</param>
    /// <returns>The underlying correlation identifier string.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => Value;

    /// <summary>Tries to format the correlation identifier into the provided character span.</summary>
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

    /// <summary>Tries to format the correlation identifier as UTF-8 into the provided byte span.</summary>
    /// <param name="utf8Destination">The span in which to write the UTF-8 encoded bytes.</param>
    /// <param name="bytesWritten">When this method returns, contains the number of bytes written to <paramref name="utf8Destination"/>.</param>
    /// <param name="format">Unused format specifier.</param>
    /// <param name="provider">Unused format provider.</param>
    /// <returns><see langword="true"/> if encoding succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
        Encoding.UTF8.TryGetBytes(Value.AsSpan(), utf8Destination, out bytesWritten);

    /// <summary>Parses a string into a <see cref="CorrelationId"/>.</summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="IParsable{TSelf}"/> compatibility.</param>
    /// <returns>A parsed <see cref="CorrelationId"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="s"/> contains ASCII control characters.</exception>
    public static CorrelationId Parse(string s, IFormatProvider? provider) =>
        new(s ?? throw new ArgumentNullException(nameof(s)));

    /// <summary>Parses a string into a <see cref="CorrelationId"/>.</summary>
    /// <param name="s">The string to parse.</param>
    /// <returns>A parsed <see cref="CorrelationId"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="s"/> contains ASCII control characters.</exception>
    public static CorrelationId Parse(string s) => Parse(s, null);

    /// <summary>Attempts to parse a string into a <see cref="CorrelationId"/>.</summary>
    /// <param name="s">The string to parse, or <see langword="null"/>.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="CorrelationId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> is non-null and contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, out CorrelationId result) =>
        TryParse(s, null, out result);

    /// <summary>Attempts to parse a string into a <see cref="CorrelationId"/>.</summary>
    /// <param name="s">The string to parse, or <see langword="null"/>.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="IParsable{TSelf}"/> compatibility.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="CorrelationId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> is non-null and contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out CorrelationId result)
    {
        if (s is not null)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] < 0x20 || s[i] == 0x7F)
                {
                    result = Empty;
                    return false;
                }
            }

            result = new CorrelationId(s);
            return true;
        }

        result = Empty;
        return false;
    }

    /// <summary>Parses a character span into a <see cref="CorrelationId"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="ISpanParsable{TSelf}"/> compatibility.</param>
    /// <returns>A parsed <see cref="CorrelationId"/> instance.</returns>
    /// <exception cref="ArgumentException"><paramref name="s"/> contains ASCII control characters.</exception>
    public static CorrelationId Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null) =>
        new(s.ToString());

    /// <summary>Attempts to parse a character span into a <see cref="CorrelationId"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="CorrelationId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out CorrelationId result) =>
        TryParse(s, null, out result);

    /// <summary>Attempts to parse a character span into a <see cref="CorrelationId"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="ISpanParsable{TSelf}"/> compatibility.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="CorrelationId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out CorrelationId result)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] < 0x20 || s[i] == 0x7F)
            {
                result = Empty;
                return false;
            }
        }

        result = new CorrelationId(s.ToString());
        return true;
    }
}
