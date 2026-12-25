// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace EricksonLopez.Events.Identifiers;

/// <summary>
/// Represents a monotonic 1-based version for an event contract schema.
/// </summary>
/// <remarks>
/// A <see langword="default"/> instance has <see cref="IsUninitialized"/> equal to <see langword="true"/> and
/// reports <c>1</c> from <see cref="Value"/> as a safe fallback, while remaining distinct from <see cref="V1"/>
/// under <see cref="Equals(EventVersion)"/>. Use <see cref="V1"/>, the constructor, or <see cref="From(uint)"/>
/// to construct initialized versions.
/// </remarks>
public readonly record struct EventVersion :
    IComparable<EventVersion>,
    IComparable,
    IEquatable<EventVersion>,
    ISpanFormattable,
    IUtf8SpanFormattable,
    ISpanParsable<EventVersion>
{
    /// <summary>Gets the default initial version (V1).</summary>
    public static readonly EventVersion V1 = new(1);

    private readonly uint _value;

    /// <summary>Gets the unsigned integer value of the version (defaults to 1 when uninitialized).</summary>
    public uint Value => _value == 0 ? 1 : _value;

    /// <summary>Gets a value indicating whether this instance was left in its default uninitialized struct state (0).</summary>
    public bool IsUninitialized => _value == 0;

    /// <summary>
    /// Initializes a new instance of the <see cref="EventVersion"/> struct.
    /// </summary>
    /// <param name="value">The 1-based version number (must be greater than or equal to <c>1</c>).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is equal to zero.</exception>
    public EventVersion(uint value)
    {
        if (value == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Event version must be greater than or equal to 1.");
        }

        _value = value;
    }

    /// <inheritdoc />
    public bool Equals(EventVersion other) => _value == other._value;

    /// <inheritdoc />
    public override int GetHashCode() => _value.GetHashCode();

    /// <summary>Creates an <see cref="EventVersion"/> from an unsigned integer.</summary>
    /// <param name="value">The 1-based version number.</param>
    /// <returns>An initialized <see cref="EventVersion"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is equal to zero.</exception>
    public static EventVersion From(uint value) => new(value);

    /// <summary>Creates an <see cref="EventVersion"/> from a standard signed integer.</summary>
    /// <param name="value">The positive 1-based version number.</param>
    /// <returns>An initialized <see cref="EventVersion"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than or equal to zero.</exception>
    public static EventVersion From(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        return new EventVersion((uint)value);
    }

    /// <summary>Compares this instance with another <see cref="EventVersion"/> by their numeric <see cref="Value"/>.</summary>
    /// <param name="other">The <see cref="EventVersion"/> to compare against.</param>
    /// <returns>A signed integer indicating the relative numeric order of the two versions.</returns>
    public int CompareTo(EventVersion other) => Value.CompareTo(other.Value);

    /// <summary>Compares this instance with a specified object and returns an indication of their relative values.</summary>
    /// <param name="obj">An object to compare, or <see langword="null"/>.</param>
    /// <returns>A signed integer indicating the relative order of this instance and <paramref name="obj"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="obj"/> is not <see langword="null"/> and is not an <see cref="EventVersion"/>.</exception>
    public int CompareTo(object? obj)
    {
        if (obj is null) return 1;
        if (obj is EventVersion other) return CompareTo(other);
        throw new ArgumentException($"Object must be of type {nameof(EventVersion)}", nameof(obj));
    }

    /// <summary>Determines whether one <see cref="EventVersion"/> is less than another.</summary>
    /// <param name="left">The first <see cref="EventVersion"/> to compare.</param>
    /// <param name="right">The second <see cref="EventVersion"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> is lower than <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <(EventVersion left, EventVersion right) => left.Value < right.Value;

    /// <summary>Determines whether one <see cref="EventVersion"/> is less than or equal to another.</summary>
    /// <param name="left">The first <see cref="EventVersion"/> to compare.</param>
    /// <param name="right">The second <see cref="EventVersion"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> is lower than or equal to <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <=(EventVersion left, EventVersion right) => left.Value <= right.Value;

    /// <summary>Determines whether one <see cref="EventVersion"/> is greater than another.</summary>
    /// <param name="left">The first <see cref="EventVersion"/> to compare.</param>
    /// <param name="right">The second <see cref="EventVersion"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> is greater than <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >(EventVersion left, EventVersion right) => left.Value > right.Value;

    /// <summary>Determines whether one <see cref="EventVersion"/> is greater than or equal to another.</summary>
    /// <param name="left">The first <see cref="EventVersion"/> to compare.</param>
    /// <param name="right">The second <see cref="EventVersion"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> is greater than or equal to <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >=(EventVersion left, EventVersion right) => left.Value >= right.Value;

    /// <summary>Converts an <see cref="EventVersion"/> implicitly to its underlying <see cref="uint"/> value.</summary>
    /// <param name="version">The event version to convert.</param>
    /// <returns>The numeric version (<c>1</c> when uninitialized).</returns>
    public static implicit operator uint(EventVersion version) => version.Value;

    /// <summary>Converts a <see cref="uint"/> explicitly to an <see cref="EventVersion"/>.</summary>
    /// <param name="value">The 1-based version number.</param>
    /// <returns>An initialized <see cref="EventVersion"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is equal to zero.</exception>
    public static explicit operator EventVersion(uint value) => new(value);

    /// <inheritdoc />
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Formats the version number using the specified format and provider.</summary>
    /// <param name="format">A standard numeric format string, or <see langword="null"/>.</param>
    /// <param name="formatProvider">An optional format provider. Defaults to <see cref="CultureInfo.InvariantCulture"/> when <see langword="null"/>.</param>
    /// <returns>The formatted version string.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) =>
        Value.ToString(format, formatProvider ?? CultureInfo.InvariantCulture);

    /// <summary>Tries to format the version number into the provided character span.</summary>
    /// <param name="destination">The span in which to write the formatted characters.</param>
    /// <param name="charsWritten">When this method returns, contains the number of characters written to <paramref name="destination"/>.</param>
    /// <param name="format">A standard numeric format string, or empty.</param>
    /// <param name="provider">An optional format provider. Defaults to <see cref="CultureInfo.InvariantCulture"/> when <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if formatting succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
        Value.TryFormat(destination, out charsWritten, format, provider ?? CultureInfo.InvariantCulture);

    /// <summary>Tries to format the version number as UTF-8 into the provided byte span.</summary>
    /// <param name="utf8Destination">The span in which to write the UTF-8 encoded bytes.</param>
    /// <param name="bytesWritten">When this method returns, contains the number of bytes written to <paramref name="utf8Destination"/>.</param>
    /// <param name="format">A standard numeric format string, or empty.</param>
    /// <param name="provider">An optional format provider. Defaults to <see cref="CultureInfo.InvariantCulture"/> when <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if encoding succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
        Value.TryFormat(utf8Destination, out bytesWritten, format, provider ?? CultureInfo.InvariantCulture);

    /// <summary>Parses a string into an <see cref="EventVersion"/>.</summary>
    /// <param name="s">The numeric string to parse.</param>
    /// <param name="provider">An optional format provider. Defaults to <see cref="CultureInfo.InvariantCulture"/> when <see langword="null"/>.</param>
    /// <returns>An initialized <see cref="EventVersion"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="s"/> is empty or consists only of white-space characters.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Parsed version number is equal to zero.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a valid unsigned integer format.</exception>
    /// <exception cref="OverflowException"><paramref name="s"/> represents a number outside the range of <see cref="uint"/>.</exception>
    public static EventVersion Parse(string s, IFormatProvider? provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(s);
        return new EventVersion(uint.Parse(s, provider ?? CultureInfo.InvariantCulture));
    }

    /// <summary>Parses a string into an <see cref="EventVersion"/> using <see cref="CultureInfo.InvariantCulture"/>.</summary>
    /// <param name="s">The numeric string to parse.</param>
    /// <returns>An initialized <see cref="EventVersion"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="s"/> is empty or consists only of white-space characters.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Parsed version number is equal to zero.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a valid unsigned integer format.</exception>
    /// <exception cref="OverflowException"><paramref name="s"/> represents a number outside the range of <see cref="uint"/>.</exception>
    public static EventVersion Parse(string s) => Parse(s, CultureInfo.InvariantCulture);

    /// <summary>Attempts to parse a string into an <see cref="EventVersion"/> using <see cref="CultureInfo.InvariantCulture"/>.</summary>
    /// <param name="s">The numeric string to parse, or <see langword="null"/>.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventVersion"/> if parsing succeeded; otherwise, <see langword="default"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> parsed to a positive version number; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, out EventVersion result) =>
        TryParse(s, CultureInfo.InvariantCulture, out result);

    /// <summary>Attempts to parse a string into an <see cref="EventVersion"/>.</summary>
    /// <param name="s">The numeric string to parse, or <see langword="null"/>.</param>
    /// <param name="provider">An optional format provider. Defaults to <see cref="CultureInfo.InvariantCulture"/> when <see langword="null"/>.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventVersion"/> if parsing succeeded; otherwise, <see langword="default"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> parsed to a positive version number; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out EventVersion result)
    {
        if (!string.IsNullOrWhiteSpace(s) && uint.TryParse(s, provider ?? CultureInfo.InvariantCulture, out var val) && val > 0)
        {
            result = new EventVersion(val);
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>Parses a character span into an <see cref="EventVersion"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="provider">An optional format provider. Defaults to <see cref="CultureInfo.InvariantCulture"/> when <see langword="null"/>.</param>
    /// <returns>An initialized <see cref="EventVersion"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="s"/> is empty or consists only of white-space characters.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Parsed version number is equal to zero.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a valid unsigned integer format.</exception>
    /// <exception cref="OverflowException"><paramref name="s"/> represents a number outside the range of <see cref="uint"/>.</exception>
    public static EventVersion Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null)
    {
        if (s.IsWhiteSpace())
        {
            throw new ArgumentException("Version span cannot be empty or whitespace.", nameof(s));
        }

        return new EventVersion(uint.Parse(s, provider ?? CultureInfo.InvariantCulture));
    }

    /// <summary>Attempts to parse a character span into an <see cref="EventVersion"/> using <see cref="CultureInfo.InvariantCulture"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventVersion"/> if parsing succeeded; otherwise, <see langword="default"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> parsed to a positive version number; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out EventVersion result) =>
        TryParse(s, CultureInfo.InvariantCulture, out result);

    /// <summary>Attempts to parse a character span into an <see cref="EventVersion"/>.</summary>
    /// <param name="s">The character span to parse.</param>
    /// <param name="provider">An optional format provider. Defaults to <see cref="CultureInfo.InvariantCulture"/> when <see langword="null"/>.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventVersion"/> if parsing succeeded; otherwise, <see langword="default"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> parsed to a positive version number; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out EventVersion result)
    {
        if (!s.IsWhiteSpace() && uint.TryParse(s, provider ?? CultureInfo.InvariantCulture, out var val) && val > 0)
        {
            result = new EventVersion(val);
            return true;
        }

        result = default;
        return false;
    }
}
