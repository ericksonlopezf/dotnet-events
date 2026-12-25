# Level 07 — High-Throughput, Zero-Allocation & Value-Type Dispatch

> **Showcase Level 07** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level07_HighThroughputAndZeroAllocation.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level07_HighThroughputAndZeroAllocation.cs)

---

## 1. Overview

Demonstrates monotonic sub-millisecond RFC 9562 UUIDv7 ordering (`EventId.New()`, `EventId.New(DateTimeOffset)`, `EventId.New(TimeProvider)`), zero-allocation `stackalloc` `TryFormat(Span<char>)` / `TryFormat(Span<byte>)` and `ReadOnlySpan<char>` parsing, comparison/conversion operators, and zero-boxing dispatch of `readonly record struct TelemetryHeartbeatEvent` via typed `HandlerInvoker<TEvent>`.

## 2. Key Patterns

```csharp
using System;
using System.Globalization;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Showcase.Support;

EventId mono1 = EventId.New();
EventId mono2 = EventId.New();
// mono1 < mono2 holds deterministically

Span<char> charBuf = stackalloc char[36];
Span<byte> utf8Buf = stackalloc byte[36];
mono1.TryFormat(charBuf, out _, default, CultureInfo.InvariantCulture);
mono1.TryFormat(utf8Buf, out _, default, CultureInfo.InvariantCulture);
EventId.TryParse((ReadOnlySpan<char>)charBuf, out EventId spanParsed);
```
