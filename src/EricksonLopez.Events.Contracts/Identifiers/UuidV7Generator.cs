// Copyright © Erickson Lopez. MIT License.
using System;
using System.Buffers.Binary;
using System.Threading;

namespace EricksonLopez.Events.Identifiers;

/// <summary>
/// RFC 9562 Section 5.7 &amp; Section 6.2 Method 1 zero-allocation, monotonic UUID Version 7 generator
/// backed by .NET 10 <see cref="Guid.CreateVersion7(DateTimeOffset)"/>.
/// </summary>
internal static class UuidV7Generator
{
    // Packed state: upper 52 bits = last Unix timestamp in ms; lower 12 bits = monotonic sub-ms sequence (0..4095).
    private static long s_lastState;

    public static Guid Create() => Create(DateTimeOffset.UtcNow);

    public static Guid Create(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        return Create(timeProvider.GetUtcNow());
    }

    public static Guid Create(DateTimeOffset timestamp)
    {
        // Delegate epoch validation, CSPRNG entropy, version 7 nibble, and RFC 9562 variant bits to .NET 10 BCL.
        Guid baseGuid = Guid.CreateVersion7(timestamp);
        long unixMs = timestamp.ToUnixTimeMilliseconds();

        Span<byte> rfcBytes = stackalloc byte[16];
        baseGuid.TryWriteBytes(rfcBytes, bigEndian: true, out _);

        // Enforce monotonic sub-millisecond ordering via RFC 9562 Section 6.2 12-bit rand_a counter
        ushort seq12;
        long resolvedMs;
        while (true)
        {
            long observed = Volatile.Read(ref s_lastState);
            long lastMs = observed >>> 12;
            long lastSeq = observed & 0xFFFL;

            long nextMs;
            long nextSeq;
            if (unixMs > lastMs)
            {
                nextMs = unixMs;
                // Seed lower 10 bits from BCL Guid.CreateVersion7 rand_a entropy while leaving room to increment
                nextSeq = BinaryPrimitives.ReadUInt16BigEndian(rfcBytes.Slice(6, 2)) & 0x03FF;
            }
            else
            {
                nextMs = lastMs;
                nextSeq = lastSeq + 1;
                if (nextSeq > 0xFFFL)
                {
                    // Counter overflow within 1ms (>4096 IDs/ms): advance logical millisecond by 1
                    nextMs = lastMs + 1;
                    nextSeq = 0;
                }
            }

            long candidate = (nextMs << 12) | nextSeq;
            if (Interlocked.CompareExchange(ref s_lastState, candidate, observed) == observed)
            {
                resolvedMs = nextMs;
                seq12 = (ushort)nextSeq;
                break;
            }
        }

        if (resolvedMs != unixMs)
        {
            BinaryPrimitives.WriteUInt32BigEndian(rfcBytes, (uint)(resolvedMs >>> 16));
            BinaryPrimitives.WriteUInt16BigEndian(rfcBytes.Slice(4, 2), (ushort)resolvedMs);
        }

        BinaryPrimitives.WriteUInt16BigEndian(rfcBytes.Slice(6, 2), (ushort)(0x7000 | seq12));

        return new Guid(rfcBytes, bigEndian: true);
    }

    public static void ThrowIfContainsControlCharacters(ReadOnlySpan<char> value, string paramName)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c < 0x20 || c == 0x7F)
            {
                throw new ArgumentException("Identifier must not contain ASCII control characters (such as CR, LF, TAB, or NUL).", paramName);
            }
        }
    }
}
