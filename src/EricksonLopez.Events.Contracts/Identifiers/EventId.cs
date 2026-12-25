// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;

namespace EricksonLopez.Events.Identifiers;

/// <summary>
/// Represents a strongly typed, monotonically time-ordered RFC 9562 UUID Version 7 identifier for an event.
/// </summary>
/// <remarks>
/// A <see langword="default"/> instance equals <see cref="Empty"/> (<see cref="Guid.Empty"/>) with
/// <see cref="IsEmpty"/> equal to <see langword="true"/>. Use <see cref="New()"/> to generate thread-safe,
/// monotonically ordered event identifiers.
/// </remarks>
public readonly record struct EventId :
    IComparable<EventId>,
    IComparable,
    IEquatable<EventId>,
    ISpanFormattable,
    IUtf8SpanFormattable,
    ISpanParsable<EventId>
{
    /// <summary>
    /// Gets the empty <see cref="EventId"/> instance.
    /// </summary>
    public static readonly EventId Empty = new(Guid.Empty);

    /// <summary>
    /// Gets the underlying <see cref="Guid"/> value.
    /// </summary>
    public Guid Value { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventId"/> struct with a specific <see cref="Guid"/>.
    /// </summary>
    /// <param name="value">The underlying unique identifier value.</param>
    public EventId(Guid value)
    {
        Value = value;
    }

    /// <summary>
    /// Creates a new <see cref="EventId"/> using monotonic RFC 9562 UUID Version 7.
    /// </summary>
    /// <returns>A new <see cref="EventId"/> instance.</returns>
    public static EventId New() => new(UuidV7Generator.Create());

    /// <summary>
    /// Creates a new <see cref="EventId"/> using RFC 9562 UUID Version 7 seeded from the specified timestamp.
    /// </summary>
    /// <param name="timestamp">The timestamp to encode in the 48-bit UUIDv7 prefix.</param>
    /// <returns>A new <see cref="EventId"/> instance.</returns>
    public static EventId New(DateTimeOffset timestamp) => new(UuidV7Generator.Create(timestamp));

    /// <summary>
    /// Creates a new <see cref="EventId"/> using RFC 9562 UUID Version 7 seeded from the specified <see cref="TimeProvider"/>.
    /// </summary>
    /// <param name="timeProvider">The clock provider supplying the current UTC timestamp.</param>
    /// <returns>A new <see cref="EventId"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="timeProvider"/> is <see langword="null"/>.</exception>
    public static EventId New(TimeProvider timeProvider) => new(UuidV7Generator.Create(timeProvider));

    /// <summary>
    /// Creates an <see cref="EventId"/> from an existing <see cref="Guid"/>.
    /// </summary>
    /// <param name="value">The GUID value.</param>
    /// <returns>A new <see cref="EventId"/> instance.</returns>
    public static EventId From(Guid value) => new(value);

    /// <summary>
    /// Gets a value indicating whether this instance is empty.
    /// </summary>
    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Compares this instance with another <see cref="EventId"/>.</summary>
    /// <param name="other">The <see cref="EventId"/> to compare against.</param>
    /// <returns>A signed integer indicating the relative order of the two identifiers.</returns>
    public int CompareTo(EventId other) => Value.CompareTo(other.Value);

    /// <summary>Compares this instance with a specified object and returns an indication of their relative values.</summary>
    /// <param name="obj">An object to compare, or <see langword="null"/>.</param>
    /// <returns>A signed integer indicating the relative order of this instance and <paramref name="obj"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="obj"/> is not <see langword="null"/> and is not an <see cref="EventId"/>.</exception>
    public int CompareTo(object? obj)
    {
        if (obj is null) return 1;
        if (obj is EventId other) return CompareTo(other);
        throw new ArgumentException($"Object must be of type {nameof(EventId)}", nameof(obj));
    }

    /// <summary>Determines whether one <see cref="EventId"/> is less than another.</summary>
    /// <param name="left">The first <see cref="EventId"/> to compare.</param>
    /// <param name="right">The second <see cref="EventId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> precedes <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <(EventId left, EventId right) => left.CompareTo(right) < 0;

    /// <summary>Determines whether one <see cref="EventId"/> is less than or equal to another.</summary>
    /// <param name="left">The first <see cref="EventId"/> to compare.</param>
    /// <param name="right">The second <see cref="EventId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> precedes or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator <=(EventId left, EventId right) => left.CompareTo(right) <= 0;

    /// <summary>Determines whether one <see cref="EventId"/> is greater than another.</summary>
    /// <param name="left">The first <see cref="EventId"/> to compare.</param>
    /// <param name="right">The second <see cref="EventId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> follows <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >(EventId left, EventId right) => left.CompareTo(right) > 0;

    /// <summary>Determines whether one <see cref="EventId"/> is greater than or equal to another.</summary>
    /// <param name="left">The first <see cref="EventId"/> to compare.</param>
    /// <param name="right">The second <see cref="EventId"/> to compare.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> follows or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator >=(EventId left, EventId right) => left.CompareTo(right) >= 0;

    /// <summary>Converts an <see cref="EventId"/> implicitly to its underlying <see cref="Guid"/>.</summary>
    /// <param name="id">The event identifier to convert.</param>
    /// <returns>The underlying <see cref="Guid"/> value.</returns>
    public static implicit operator Guid(EventId id) => id.Value;

    /// <summary>Converts a <see cref="Guid"/> explicitly to an <see cref="EventId"/>.</summary>
    /// <param name="identifier">The <see cref="Guid"/> value to wrap.</param>
    /// <returns>An <see cref="EventId"/> wrapping <paramref name="identifier"/>.</returns>
    public static explicit operator EventId(Guid identifier) => new(identifier);

    /// <inheritdoc />
    public override string ToString() => Value.ToString();

    /// <summary>Formats the underlying <see cref="Guid"/> value according to the specified format and provider.</summary>
    /// <param name="format">A standard GUID format specifier, or <see langword="null"/> for the default (<c>"D"</c>) format.</param>
    /// <param name="formatProvider">An optional format provider.</param>
    /// <returns>The formatted GUID string.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) =>
        Value.ToString(format, formatProvider);

    /// <summary>Tries to format the underlying <see cref="Guid"/> into the provided character span.</summary>
    /// <param name="destination">The span in which to write the formatted characters.</param>
    /// <param name="charsWritten">When this method returns, contains the number of characters written to <paramref name="destination"/>.</param>
    /// <param name="format">A standard GUID format specifier, or empty for the default (<c>"D"</c>) format.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="ISpanFormattable"/> compatibility.</param>
    /// <returns><see langword="true"/> if formatting succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format = default,
        IFormatProvider? provider = null) =>
        Value.TryFormat(destination, out charsWritten, format);

    /// <summary>Tries to format the underlying <see cref="Guid"/> as UTF-8 into the provided byte span.</summary>
    /// <param name="utf8Destination">The span in which to write the UTF-8 encoded bytes.</param>
    /// <param name="bytesWritten">When this method returns, contains the number of bytes written to <paramref name="utf8Destination"/>.</param>
    /// <param name="format">A standard GUID format specifier, or empty for the default (<c>"D"</c>) format.</param>
    /// <param name="provider">Unused format provider accepted for <see cref="IUtf8SpanFormattable"/> compatibility.</param>
    /// <returns><see langword="true"/> if encoding succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(
        Span<byte> utf8Destination,
        out int bytesWritten,
        ReadOnlySpan<char> format = default,
        IFormatProvider? provider = null) =>
        Value.TryFormat(utf8Destination, out bytesWritten, format);

    /// <summary>Parses a GUID string into an <see cref="EventId"/>.</summary>
    /// <param name="s">The GUID string to parse.</param>
    /// <param name="provider">An optional format provider passed to <see cref="Guid.Parse(string, IFormatProvider?)"/>.</param>
    /// <returns>A parsed <see cref="EventId"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a recognized GUID format.</exception>
    public static EventId Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new EventId(Guid.Parse(s, provider));
    }

    /// <summary>Parses a GUID string into an <see cref="EventId"/>.</summary>
    /// <param name="s">The GUID string to parse.</param>
    /// <returns>A parsed <see cref="EventId"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a recognized GUID format.</exception>
    public static EventId Parse(string s) => Parse(s, null);

    /// <summary>Attempts to parse a GUID string into an <see cref="EventId"/>.</summary>
    /// <param name="s">The GUID string to parse, or <see langword="null"/>.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> was successfully parsed; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, out EventId result) =>
        TryParse(s, null, out result);

    /// <summary>Attempts to parse a GUID string into an <see cref="EventId"/>.</summary>
    /// <param name="s">The GUID string to parse, or <see langword="null"/>.</param>
    /// <param name="provider">An optional format provider.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> was successfully parsed; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out EventId result)
    {
        if (s is not null && Guid.TryParse(s, provider, out var guid))
        {
            result = new EventId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    /// <summary>Parses a GUID character span into an <see cref="EventId"/>.</summary>
    /// <param name="s">The character span containing a GUID.</param>
    /// <param name="provider">An optional format provider passed to <see cref="Guid.Parse(ReadOnlySpan{char}, IFormatProvider?)"/>.</param>
    /// <returns>A parsed <see cref="EventId"/> instance.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a recognized GUID format.</exception>
    public static EventId Parse(ReadOnlySpan<char> s, IFormatProvider? provider) =>
        new(Guid.Parse(s, provider));

    /// <summary>Parses a GUID character span into an <see cref="EventId"/>.</summary>
    /// <param name="s">The character span containing a GUID.</param>
    /// <returns>A parsed <see cref="EventId"/> instance.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a recognized GUID format.</exception>
    public static EventId Parse(ReadOnlySpan<char> s) => Parse(s, null);

    /// <summary>Attempts to parse a GUID character span into an <see cref="EventId"/>.</summary>
    /// <param name="s">The character span containing a GUID.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> was successfully parsed; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out EventId result) =>
        TryParse(s, null, out result);

    /// <summary>Attempts to parse a GUID character span into an <see cref="EventId"/>.</summary>
    /// <param name="s">The character span containing a GUID.</param>
    /// <param name="provider">An optional format provider.</param>
    /// <param name="result">When this method returns, contains the parsed <see cref="EventId"/> if parsing succeeded; otherwise, <see cref="Empty"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> was successfully parsed; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out EventId result)
    {
        if (Guid.TryParse(s, provider, out var guid))
        {
            result = new EventId(guid);
            return true;
        }

        result = Empty;
        return false;
    }
}
