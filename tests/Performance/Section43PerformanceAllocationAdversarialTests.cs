// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Registry;
using Xunit;

namespace EricksonLopez.Events.Performance.Tests;

[EventName("perf.adversarial.event")]
[EventVersion(1)]
[EventSource("https://perf.adversarial.ericksonlopez.dev")]
public sealed record PerfAdversarialEvent(EventId Id, DateTimeOffset OccurredAt, string Data) : IEvent;

[Trait("Category", "Performance")]
public sealed class Section43PerformanceAllocationAdversarialTests
{
    private const int HighIterationCount = 10_000;
    private const int ConcurrencyDegree = 8;

    [Fact]
    public void MeasurementTool_SensitivityOracle_DetectsAllocationsAccurately()
    {
        // Challenge: Prove GC.GetAllocatedBytesForCurrentThread() is not a false-negative dummy.
        // If an allocation occurs, it MUST be detected.
        long before = GC.GetAllocatedBytesForCurrentThread();
        byte[] probe = new byte[1024];
        long after = GC.GetAllocatedBytesForCurrentThread();

        long delta = after - before;
        delta.Should().BeGreaterThanOrEqualTo(1024, "Allocation detector must accurately capture heap allocations");
        probe.Length.Should().Be(1024);
    }

    [Fact]
    public void EventId_New_HighIterations_AllocatesZeroBytesOnHeap()
    {
        // Warm up JIT and any static initializers
        for (int i = 0; i < 100; i++)
        {
            _ = EventId.New();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < HighIterationCount; i++)
        {
            var id = EventId.New();
            if (id.IsEmpty) throw new InvalidOperationException("Guard failed");
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        long allocated = after - before;
        allocated.Should().Be(0, $"EventId.New() across {HighIterationCount} iterations must allocate exactly 0 heap bytes");
    }

    [Fact]
    public void EventId_TryFormat_Chars_HighIterations_AllocatesZeroBytesOnHeap()
    {
        var id = EventId.New();
        Span<char> buffer = stackalloc char[36];

        // Warm up
        for (int i = 0; i < 100; i++)
        {
            _ = id.TryFormat(buffer, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < HighIterationCount; i++)
        {
            if (!id.TryFormat(buffer, out int written) || written != 36)
            {
                throw new InvalidOperationException("Format failed");
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        long allocated = after - before;
        allocated.Should().Be(0, $"EventId.TryFormat(Span<char>) across {HighIterationCount} iterations must allocate exactly 0 heap bytes");
    }

    [Fact]
    public void EventId_TryFormat_Utf8Bytes_HighIterations_AllocatesZeroBytesOnHeap()
    {
        var id = EventId.New();
        Span<byte> buffer = stackalloc byte[36];

        // Warm up
        for (int i = 0; i < 100; i++)
        {
            _ = id.TryFormat(buffer, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < HighIterationCount; i++)
        {
            if (!id.TryFormat(buffer, out int written) || written != 36)
            {
                throw new InvalidOperationException("Format failed");
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        long allocated = after - before;
        allocated.Should().Be(0, $"EventId.TryFormat(Span<byte>) across {HighIterationCount} iterations must allocate exactly 0 heap bytes");
    }

    [Fact]
    public void StaticEventTypeRegistry_GetDescriptor_HighIterations_AllocatesZeroBytesOnHeap()
    {
        // Warm up
        for (int i = 0; i < 100; i++)
        {
            _ = StaticEventTypeRegistry.GetDescriptor<PerfAdversarialEvent>();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < HighIterationCount; i++)
        {
            var desc = StaticEventTypeRegistry.GetDescriptor<PerfAdversarialEvent>();
            if (desc == null) throw new InvalidOperationException("Descriptor lookup failed");
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        long allocated = after - before;
        allocated.Should().Be(0, $"StaticEventTypeRegistry.GetDescriptor<T>() across {HighIterationCount} iterations must allocate 0 heap bytes");
    }

    [Fact]
    public void EventTypeRegistry_AllLookups_HighIterations_AllocatesZeroBytesOnHeap()
    {
        var desc = StaticEventTypeRegistry.GetDescriptor<PerfAdversarialEvent>();
        var registry = new EventTypeRegistry(new[] { desc });
        var targetType = typeof(PerfAdversarialEvent);
        var eventType = desc.EventType;
        var version = desc.Version;

        // Warm up
        for (int i = 0; i < 100; i++)
        {
            _ = registry.TryGetDescriptor(targetType, out _);
            _ = registry.TryGetDescriptor(eventType, out _);
            _ = registry.TryGetDescriptor(eventType, version, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < HighIterationCount; i++)
        {
            if (!registry.TryGetDescriptor(targetType, out _) ||
                !registry.TryGetDescriptor(eventType, out _) ||
                !registry.TryGetDescriptor(eventType, version, out _))
            {
                throw new InvalidOperationException("Lookup failed");
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        long allocated = after - before;
        allocated.Should().Be(0, $"EventTypeRegistry lookups across {HighIterationCount} iterations must allocate 0 heap bytes");
    }

    [Fact]
    public void ConcurrentExecution_MultiThreaded_EventId_New_AllocatesZeroBytesAcrossAllThreads()
    {
        var threadAllocations = new ConcurrentBag<(int ThreadId, long AllocatedBytes)>();
        var barrier = new Barrier(ConcurrencyDegree);

        var threads = new Thread[ConcurrencyDegree];
        for (int t = 0; t < ConcurrencyDegree; t++)
        {
            threads[t] = new Thread(() =>
            {
                // Thread-local warmup
                for (int i = 0; i < 100; i++)
                {
                    _ = EventId.New();
                }

                barrier.SignalAndWait();

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < HighIterationCount; i++)
                {
                    var id = EventId.New();
                    if (id.IsEmpty) throw new InvalidOperationException("Empty id");
                }
                long after = GC.GetAllocatedBytesForCurrentThread();

                threadAllocations.Add((Environment.CurrentManagedThreadId, after - before));
            });
            threads[t].IsBackground = true;
            threads[t].Start();
        }

        foreach (var th in threads)
        {
            th.Join(TimeSpan.FromSeconds(10));
        }

        threadAllocations.Count.Should().Be(ConcurrencyDegree);
        foreach (var entry in threadAllocations)
        {
            entry.AllocatedBytes.Should().Be(0, $"Thread {entry.ThreadId} calling EventId.New() concurrently must allocate 0 bytes");
        }
    }

    [Fact]
    public void ConcurrentExecution_MultiThreaded_TryFormat_AllocatesZeroBytesAcrossAllThreads()
    {
        var threadAllocations = new ConcurrentBag<(int ThreadId, long AllocatedBytes)>();
        var barrier = new Barrier(ConcurrencyDegree);
        var id = EventId.New();

        var threads = new Thread[ConcurrencyDegree];
        for (int t = 0; t < ConcurrencyDegree; t++)
        {
            threads[t] = new Thread(() =>
            {
                Span<char> charBuf = stackalloc char[36];
                Span<byte> byteBuf = stackalloc byte[36];

                // Warmup
                for (int i = 0; i < 100; i++)
                {
                    _ = id.TryFormat(charBuf, out _);
                    _ = id.TryFormat(byteBuf, out _);
                }

                barrier.SignalAndWait();

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < HighIterationCount; i++)
                {
                    if (!id.TryFormat(charBuf, out int w1) || w1 != 36 ||
                        !id.TryFormat(byteBuf, out int w2) || w2 != 36)
                    {
                        throw new InvalidOperationException("Format error");
                    }
                }
                long after = GC.GetAllocatedBytesForCurrentThread();

                threadAllocations.Add((Environment.CurrentManagedThreadId, after - before));
            });
            threads[t].IsBackground = true;
            threads[t].Start();
        }

        foreach (var th in threads)
        {
            th.Join(TimeSpan.FromSeconds(10));
        }

        threadAllocations.Count.Should().Be(ConcurrencyDegree);
        foreach (var entry in threadAllocations)
        {
            entry.AllocatedBytes.Should().Be(0, $"Thread {entry.ThreadId} calling TryFormat concurrently must allocate 0 bytes");
        }
    }

    [Fact]
    public void ConcurrentExecution_MultiThreaded_StaticEventTypeRegistry_AllocatesZeroBytesAcrossAllThreads()
    {
        var threadAllocations = new ConcurrentBag<(int ThreadId, long AllocatedBytes)>();
        var barrier = new Barrier(ConcurrencyDegree);

        var threads = new Thread[ConcurrencyDegree];
        for (int t = 0; t < ConcurrencyDegree; t++)
        {
            threads[t] = new Thread(() =>
            {
                // Warmup
                for (int i = 0; i < 100; i++)
                {
                    _ = StaticEventTypeRegistry.GetDescriptor<PerfAdversarialEvent>();
                }

                barrier.SignalAndWait();

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < HighIterationCount; i++)
                {
                    var desc = StaticEventTypeRegistry.GetDescriptor<PerfAdversarialEvent>();
                    if (desc == null) throw new InvalidOperationException("Descriptor null");
                }
                long after = GC.GetAllocatedBytesForCurrentThread();

                threadAllocations.Add((Environment.CurrentManagedThreadId, after - before));
            });
            threads[t].IsBackground = true;
            threads[t].Start();
        }

        foreach (var th in threads)
        {
            th.Join(TimeSpan.FromSeconds(10));
        }

        threadAllocations.Count.Should().Be(ConcurrencyDegree);
        foreach (var entry in threadAllocations)
        {
            entry.AllocatedBytes.Should().Be(0, $"Thread {entry.ThreadId} querying StaticEventTypeRegistry concurrently must allocate 0 bytes");
        }
    }

    [Fact]
    public void GC_GetAllocatedBytesForCurrentThread_Reliability_AcrossRepeatedRuns()
    {
        // Challenge: Repeated test runs must yield consistent zero-byte delta
        for (int run = 1; run <= 10; run++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 5_000; i++)
            {
                var id = EventId.New();
                if (id.IsEmpty) throw new InvalidOperationException("Empty id");
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            long allocated = after - before;
            allocated.Should().Be(0, $"Run {run} of GC allocation invariant check must reliably report 0 bytes");
        }
    }
}
