// Copyright © Erickson Lopez. MIT License.
using System;
using AwesomeAssertions;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Registry;
using Xunit;

namespace EricksonLopez.Events.Performance.Tests;

[EventName("perf.test.event")]
[EventVersion(1)]
[EventSource("https://perf.events.ericksonlopez.dev")]
public sealed record PerfZeroAllocTestEvent(EventId Id, DateTimeOffset OccurredAt, string Value) : IEvent;

[Trait("Category", "Performance")]
public sealed class ZeroAllocationRegressionTests
{
    [Fact]
    public void EventId_New_ShouldAllocateZeroBytesOnHeap()
    {
        // Arrange - Warm up JIT and static initialization
        for (int i = 0; i < 50; i++)
        {
            _ = EventId.New();
        }

        // Act
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            var id = EventId.New();
            if (id.IsEmpty) throw new InvalidOperationException("Assertion guard");
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        // Assert
        long allocated = after - before;
        allocated.Should().Be(0, "EventId.New() must be a 0-byte allocation RFC 9562 UUIDv7 value type");
    }

    [Fact]
    public void EventId_TryFormat_Chars_ShouldAllocateZeroBytesOnHeap()
    {
        // Arrange
        var id = EventId.New();
        Span<char> destination = stackalloc char[36];

        for (int i = 0; i < 50; i++)
        {
            _ = id.TryFormat(destination, out _);
        }

        // Act
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            if (!id.TryFormat(destination, out int charsWritten) || charsWritten != 36)
            {
                throw new InvalidOperationException("Formatting failed");
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        // Assert
        long allocated = after - before;
        allocated.Should().Be(0, "EventId.TryFormat(Span<char>) must write in-place without heap allocations");
    }

    [Fact]
    public void EventId_TryFormat_Utf8Bytes_ShouldAllocateZeroBytesOnHeap()
    {
        // Arrange
        var id = EventId.New();
        Span<byte> destination = stackalloc byte[36];

        for (int i = 0; i < 50; i++)
        {
            _ = id.TryFormat(destination, out _);
        }

        // Act
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            if (!id.TryFormat(destination, out int bytesWritten) || bytesWritten != 36)
            {
                throw new InvalidOperationException("Formatting failed");
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        // Assert
        long allocated = after - before;
        allocated.Should().Be(0, "EventId.TryFormat(Span<byte>) must write UTF-8 in-place without heap allocations");
    }

    [Fact]
    public void StaticEventTypeRegistry_GetDescriptor_Generic_ShouldAllocateZeroBytesOnHeap()
    {
        // Arrange - Force static generic class cache initialization
        for (int i = 0; i < 50; i++)
        {
            _ = StaticEventTypeRegistry.GetDescriptor<PerfZeroAllocTestEvent>();
        }

        // Act
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            var descriptor = StaticEventTypeRegistry.GetDescriptor<PerfZeroAllocTestEvent>();
            if (descriptor == null) throw new InvalidOperationException("Descriptor not found");
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        // Assert
        long allocated = after - before;
        allocated.Should().Be(0, "StaticEventTypeRegistry.GetDescriptor<T>() must read static generic cache with zero heap allocations");
    }

    [Fact]
    public void EventTypeRegistry_TryGetDescriptor_ByType_ShouldAllocateZeroBytesOnHeap()
    {
        // Arrange
        var descriptor = StaticEventTypeRegistry.GetDescriptor<PerfZeroAllocTestEvent>();
        var registry = new EventTypeRegistry(new[] { descriptor });
        var targetType = typeof(PerfZeroAllocTestEvent);

        for (int i = 0; i < 50; i++)
        {
            _ = registry.TryGetDescriptor(targetType, out _);
        }

        // Act
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            if (!registry.TryGetDescriptor(targetType, out var resolved) || resolved == null)
            {
                throw new InvalidOperationException("Descriptor lookup failed");
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        // Assert
        long allocated = after - before;
        allocated.Should().Be(0, "EventTypeRegistry.TryGetDescriptor(Type) must query FrozenDictionary with zero allocations");
    }

    [Fact]
    public void EventTypeRegistry_TryGetDescriptor_ByEventType_ShouldAllocateZeroBytesOnHeap()
    {
        // Arrange
        var descriptor = StaticEventTypeRegistry.GetDescriptor<PerfZeroAllocTestEvent>();
        var registry = new EventTypeRegistry(new[] { descriptor });
        var eventType = descriptor.EventType;

        for (int i = 0; i < 50; i++)
        {
            _ = registry.TryGetDescriptor(eventType, out _);
        }

        // Act
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            if (!registry.TryGetDescriptor(eventType, out var resolved) || resolved == null)
            {
                throw new InvalidOperationException("Descriptor lookup failed");
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        // Assert
        long allocated = after - before;
        allocated.Should().Be(0, "EventTypeRegistry.TryGetDescriptor(EventType) must query FrozenDictionary without boxing or allocations");
    }

    [Fact]
    public void EventTypeRegistry_TryGetDescriptor_ByVersionedEventType_ShouldAllocateZeroBytesOnHeap()
    {
        // Arrange
        var descriptor = StaticEventTypeRegistry.GetDescriptor<PerfZeroAllocTestEvent>();
        var registry = new EventTypeRegistry(new[] { descriptor });
        var eventType = descriptor.EventType;
        var version = descriptor.Version;

        for (int i = 0; i < 50; i++)
        {
            _ = registry.TryGetDescriptor(eventType, version, out _);
        }

        // Act
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            if (!registry.TryGetDescriptor(eventType, version, out var resolved) || resolved == null)
            {
                throw new InvalidOperationException("Descriptor lookup failed");
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        // Assert
        long allocated = after - before;
        allocated.Should().Be(0, "EventTypeRegistry.TryGetDescriptor(EventType, EventVersion) must use value tuple without heap allocations");
    }
}
