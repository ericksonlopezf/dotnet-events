// Copyright © Erickson Lopez. MIT License.
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 07: Demonstrates stackalloc Span formatting/parsing, TimeProvider UUIDv7 ordering, and value-type event dispatch without boxing.
/// </summary>
public sealed class Level07_HighThroughputAndZeroAllocation : ILevel
{
    public int LevelNumber => 7;
    public string Title => "High-Throughput, Zero-Allocation & Value-Type Dispatch";

    public async Task RunAsync()
    {
        // 1. Monotonic UUIDv7 generation with TimeProvider and DateTimeOffset overloads
        var fixedTime = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
        EventId seededA = EventId.New(fixedTime);
        EventId seededB = EventId.New(TimeProvider.System);
        EventId mono1 = EventId.New();
        EventId mono2 = EventId.New();

        ShowcaseAssert.True(mono1 < mono2 && mono2 > mono1, "Sub-millisecond UUIDv7 IDs are strictly monotonic.");
        ShowcaseAssert.True(mono1 <= mono2 && mono2 >= mono1, "Comparison operators <= and >= hold.");
        ShowcaseAssert.Equal(7, seededA.Value.Version, "Seeded EventId is UUIDv7.");
        ShowcaseAssert.Equal(7, seededB.Value.Version, "TimeProvider EventId is UUIDv7.");

        // 2. Zero-allocation stackalloc TryFormat (Span<char> & Span<byte>) and Span TryParse
        Span<char> charBuf = stackalloc char[36];
        Span<byte> utf8Buf = stackalloc byte[36];
        ShowcaseAssert.True(mono1.TryFormat(charBuf, out int charsWritten, default, CultureInfo.InvariantCulture) && charsWritten == 36,
            "EventId.TryFormat(Span<char>) formats 36 chars.");
        ShowcaseAssert.True(mono1.TryFormat(utf8Buf, out int bytesWritten, default, CultureInfo.InvariantCulture) && bytesWritten == 36,
            "EventId.TryFormat(Span<byte>) formats 36 UTF-8 bytes.");

        ShowcaseAssert.True(EventId.TryParse((ReadOnlySpan<char>)charBuf, out EventId spanParsed) && spanParsed == mono1,
            "EventId.TryParse(ReadOnlySpan<char>) roundtrips without string allocation.");
        ShowcaseAssert.Equal(mono1, EventId.Parse((ReadOnlySpan<char>)charBuf), "EventId.Parse(ReadOnlySpan<char>) roundtrips.");

        // 3. Implicit/explicit conversions across strongly typed identifiers
        Guid rawGuid = mono1;
        EventId backFromGuid = (EventId)rawGuid;
        ShowcaseAssert.Equal(mono1, backFromGuid, "Implicit Guid and explicit EventId conversions roundtrip.");

        CorrelationId corr = CorrelationId.New(fixedTime);
        CorrelationId corrSys = CorrelationId.New(TimeProvider.System);
        string corrStr = corr;
        ShowcaseAssert.Equal(corr, (CorrelationId)corrStr, "CorrelationId conversions roundtrip.");
        ShowcaseAssert.True(!corrSys.IsEmpty, "TimeProvider CorrelationId is valid.");

        CausationId caus = CausationId.From(mono1);
        EventType evType = EventType.From("showcase.telemetry.heartbeat");
        EventVersion evVer = EventVersion.From(2);
        TenantId tenant = TenantId.From("tenant-zero-alloc");

        Span<char> genericSpan = stackalloc char[64];
        ShowcaseAssert.True(caus.TryFormat(genericSpan, out _, default, CultureInfo.InvariantCulture), "CausationId.TryFormat");
        ShowcaseAssert.True(evType.TryFormat(genericSpan, out _, default, CultureInfo.InvariantCulture), "EventType.TryFormat");
        ShowcaseAssert.True(evVer.TryFormat(genericSpan, out _, default, CultureInfo.InvariantCulture), "EventVersion.TryFormat");
        ShowcaseAssert.True(tenant.TryFormat(genericSpan, out _, default, CultureInfo.InvariantCulture), "TenantId.TryFormat");

        // 4. Zero-boxing value-type readonly record struct event dispatch via HandlerInvoker<TEvent>
        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventHandler<TelemetryHeartbeatEvent, TelemetryHeartbeatHandler>(ServiceLifetime.Singleton);

        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

        var heartbeat = new TelemetryHeartbeatEvent(EventId.New(), "worker-node-01", 16, DateTimeOffset.UtcNow);
        await bus.PublishAsync(heartbeat, CancellationToken.None);

        var handler = scope.ServiceProvider.GetRequiredService<TelemetryHeartbeatHandler>();
        ShowcaseAssert.Equal(1, handler.ReceivedCount, "Value-type TelemetryHeartbeatEvent dispatched via typed HandlerInvoker<TEvent>.");
        Console.WriteLine($"  Monotonic UUIDv7      : {mono1} < {mono2}");
        Console.WriteLine($"  Struct Event Dispatch : TelemetryHeartbeatEvent handled={handler.ReceivedCount} (zero payload boxing)");
    }
}
