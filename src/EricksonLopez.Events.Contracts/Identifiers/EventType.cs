// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace EricksonLopez.Events.Identifiers;

/// <summary>
/// Represents the semantic identity of an event type, independent of CLR type or namespace names.
/// </summary>
/// <remarks>
/// <see cref="EventType"/> is an immutable value type using case-insensitive (<see cref="StringComparison.OrdinalIgnoreCase"/>)
/// equality and comparison. A <see langword="default"/> instance equals <see cref="Empty"/>, where <see cref="Value"/>
/// returns <see cref="string.Empty"/> and <see cref="IsEmpty"/> is <see langword="true"/>. Use the constructor or
/// <see cref="From(string)"/> to construct validated, trimmed instances.
/// </remarks>
public readonly record struct EventType :
    IComparable<EventType>,
    IComparable,
    IEquatable<EventType>,
    ISpanFormattable,
    IUtf8SpanFormattable,
    ISpanParsable<EventType>
{
    /// <summary>Gets the uninitialized empty <see cref="EventType"/> value.</summary>
    public static readonly EventType Empty;

    private readonly string? _value;

    /// <summary>Gets the string representation of the event type (never <see langword="null"/>).</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="EventType"/> struct.
    /// </summary>
    /// <param name="value">The semantic event type name. Leading and trailing white-space characters are trimmed.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see langword="null"/>, empty, consists only of white-space characters, or contains ASCII control characters.</exception>
    public EventType(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        string trimmed = value.Trim();
        UuidV7Generator.ThrowIfContainsControlCharacters(trimmed.AsSpan(), nameof(value));
        _value = trimmed;
    }

    /// <summary>Creates a new <see cref="EventType"/> from a string value.</summary>
    /// <param name="value">The semantic event type name. Leading and trailing white-space characters are trimmed.</param>
    /// <returns>A validated <see cref="EventType"/> instance.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see langword="null"/>, empty, consists only of white-space characters, or contains ASCII control characters.</exception>
    public static EventType From(string value) => new(value);

    /// <summary>Gets a value indicating whether the event type is empty or uninitialized.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Value);

    /// <inheritdoc />
    public bool Equals(EventType other) =>
        string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override int GetHashCode() =>
        string.GetHashCode(Value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Compares this instance with another <see cref="EventType"/> using ordinal case-insensitive comparison.</summary>
    /// <param name="other">The <see cref="EventType"/> to compare against.</param>
    /// <returns>A signed integer indicating the relative case-insensitive order of the two event types.</returns>
    public int CompareTo(EventType other) =>
        string.Compare(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Compares this instance with a specified object and returns an indication of their relative values.</summary>
    /// <param name="obj">An object to compare, or <see langword="null"/>.</param>
    /// <returns>A signed integer indicating the relative order of this instance and <paramref name="obj"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="obj"/> is not <see langword="null"/> and is not an <see cref="EventType"/>.</exception>
    public int CompareTo(object? obj)
    {
        if (obj is null) return 1;
        if (obj is EventType other) return CompareTo(other);
        throw new ArgumentException($"Object must be of type {nameof(EventType)}", nameof(obj));
    }

    /// <summary>Determines whether one <see cref="EventType"/> is less than another.</summary>
    /// <param name="left">The first <see cref="EventType"/> to compare.</param>
    /// <param name="right">The second <see cref="EventType"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> precedes <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <(EventType left, EventType right) => left.CompareTo(right) < 0;

    /// <summary>Determines whether one <see cref="EventType"/> is less than or equal to another.</summary>
    /// <param name="left">The first <see cref="EventType"/> to compare.</param>
    /// <param name="right">The second <see cref="EventType"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> precedes or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <=(EventType left, EventType right) => left.CompareTo(right) <= 0;

    /// <summary>Determines whether one <see cref="EventType"/> is greater than another.</summary>
    /// <param name="left">The first <see cref="EventType"/> to compare.</param>
    /// <param name="right">The second <see cref="EventType"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> follows <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >(EventType left, EventType right) => left.CompareTo(right) > 0;

    /// <summary>Determines whether one <see cref="EventType"/> is greater than or equal to another.</summary>
    /// <param name="left">The first <see cref="EventType"/> to compare.</param>
    /// <param name="right">The second <see cref="EventType"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> follows or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >=(EventType left, EventType right) => left.CompareTo(right) >= 0;

    /// <summary>Converts an <see cref="EventType"/> implicitly to its underlying <see cref="string"/> value.</summary>
    /// <param name="type">The event type to convert.</param>
    /// <returns>The underlying string value (never <see langword="null"/>).</returns>
    public static implicit operator string(EventType type) => type.Value;

    /// <summary>Converts a <see cref="string"/> explicitly to an <see cref="EventType"/> instance.</summary>
    /// <param name="value">The semantic event type name.</param>
    /// <returns>A validated <see cref="EventType"/> instance.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see langword="null"/>, empty, consists only of white-space characters, or contains ASCII control characters.</exception>
    public static explicit operator EventType(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => Value;

    /// <summary>Returns the string representation of this <see cref="EventType"/>.</summary>
    /// <param name="format">Unused format specifier accepted for <see cref="IFormattable"/> compatibility.</param>
    /// <param name="formatProvider">Unused format provider accepted for <see cref="IFormattable"/> compatibility.</param>
    /// <returns>The underlying semantic event type string.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => Value;

    /// <summary>Tries to format the event type into the provided character span.</summary>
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

    /// <summary>Tries to format the event type as UTF-8 into the provided byte span.</summary>
    /// <param name="utf8Destination">The span in which to write the UTF-8 encoded bytes.</param>
    /// <param name="bytesWritten">When this method returns, contains the number of bytes written to <paramref name="utf8Destination"/>.</param>
    /// <param name="format">Unused format specifier.</param>
    /// <param name="provider">Unused format provider.</param>
    /// <returns><see langword="true"/> if encoding succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
        Encoding.UTF8.TryGetBytes(Value.AsSpan(), utf8Destination, out bytesWritten);

    /// <summary>Parses a string into an <see cref="EventType"/>.</summary>
    /// <param name="s">The event type string to parse.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="IParsable{TSelf}"/> compatibility.</param>
    /// <returns>A validated <see cref="EventType"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="s"/> is empty, consists only of white-space characters, or contains ASCII control characters.</exception>
    public static EventType Parse(string s, IFormatProvider? provider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(s);
        return new EventType(s);
    }

    /// <summary>Attempts to parse a string into an <see cref="EventType"/>.</summary>
    /// <param name="s">The event type string to parse, or <see langword="null"/>.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventType"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> is non-empty, not solely white-space, and contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, out EventType result) =>
        TryParse(s, null, out result);

    /// <summary>Attempts to parse a string into an <see cref="EventType"/>.</summary>
    /// <param name="s">The event type string to parse, or <see langword="null"/>.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="IParsable{TSelf}"/> compatibility.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventType"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> is non-empty, not solely white-space, and contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out EventType result)
    {
        if (!string.IsNullOrWhiteSpace(s))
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

            result = new EventType(trimmed.ToString());
            return true;
        }

        result = Empty;
        return false;
    }

    /// <summary>Parses a character span into an <see cref="EventType"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="ISpanParsable{TSelf}"/> compatibility.</param>
    /// <returns>A validated <see cref="EventType"/> instance.</returns>
    /// <exception cref="ArgumentException"><paramref name="s"/> is empty, consists only of white-space characters, or contains ASCII control characters.</exception>
    public static EventType Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null) =>
        new(s.ToString());

    /// <summary>Attempts to parse a character span into an <see cref="EventType"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventType"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> is non-empty, not solely white-space, and contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out EventType result) =>
        TryParse(s, null, out result);

    /// <summary>Attempts to parse a character span into an <see cref="EventType"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="ISpanParsable{TSelf}"/> compatibility.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventType"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> is non-empty, not solely white-space, and contains no ASCII control characters; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out EventType result)
    {
        var trimmed = s.Trim();
        if (trimmed.IsEmpty)
        {
            result = Empty;
            return false;
        }

        for (int i = 0; i < trimmed.Length; i++)
        {
            if (trimmed[i] < 0x20 || trimmed[i] == 0x7F)
            {
                result = Empty;
                return false;
            }
        }

        result = new EventType(trimmed.ToString());
        return true;
    }
}
