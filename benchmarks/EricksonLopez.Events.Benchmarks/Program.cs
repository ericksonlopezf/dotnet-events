// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Events.Benchmarks;

using System.Text.Json;
using System.Text.Json.Serialization;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains.InProcess.Emit;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Provides the entry point for the events benchmark suite.
/// </summary>
public static class Program
{
    /// <summary>
    /// Executes benchmark suites selected via command-line arguments.
    /// </summary>
    /// <param name="args">The command-line arguments passed to BenchmarkDotNet.</param>
    public static void Main(string[] args)
    {
        bool hasExplicitJobArg = false;
        if (args is not null)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-j", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "--job", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "-i", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "--inprocess", StringComparison.OrdinalIgnoreCase))
                {
                    hasExplicitJobArg = true;
                    break;
                }
            }
        }

        var config = ManualConfig.Create(DefaultConfig.Instance)
            .AddColumn(
                StatisticColumn.Median,
                StatisticColumn.Min,
                StatisticColumn.Max,
                StatisticColumn.P50,
                StatisticColumn.P90,
                StatisticColumn.P95,
                new PercentileColumn(99),
                new P999Column(),
                StatisticColumn.OperationsPerSecond);

        if (!hasExplicitJobArg)
        {
            config = config.AddJob(Job.ShortRun);
        }

        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, config);
    }
}

/// <summary>
/// Represents a custom BenchmarkDotNet column that calculates arbitrary execution percentiles.
/// </summary>
public sealed class PercentileColumn : IColumn
{
    private readonly int _percentile;

    /// <summary>
    /// Initializes a new instance of the <see cref="PercentileColumn"/> class.
    /// </summary>
    /// <param name="percentile">The target percentile value to compute.</param>
    public PercentileColumn(int percentile)
    {
        _percentile = percentile;
        ColumnName = $"P{percentile}";
    }

    /// <inheritdoc/>
    public string Id => ColumnName;

    /// <inheritdoc/>
    public string ColumnName { get; }

    /// <inheritdoc/>
    public bool AlwaysShow => true;

    /// <inheritdoc/>
    public ColumnCategory Category => ColumnCategory.Statistics;

    /// <inheritdoc/>
    public int PriorityInCategory => 10;

    /// <inheritdoc/>
    public bool IsNumeric => true;

    /// <inheritdoc/>
    public UnitType UnitType => UnitType.Time;

    /// <inheritdoc/>
    public string Legend => $"{_percentile}th percentile of execution time";

    /// <inheritdoc/>
    public string GetValue(BenchmarkDotNet.Reports.Summary summary, BenchmarkCase benchmarkCase)
    {
        var stats = summary[benchmarkCase]?.ResultStatistics;
        if (stats == null) return "N/A";
        double val = stats.Percentiles.Percentile(_percentile);
        return $"{val:N2} ns";
    }

    /// <inheritdoc/>
    public string GetValue(BenchmarkDotNet.Reports.Summary summary, BenchmarkCase benchmarkCase, BenchmarkDotNet.Reports.SummaryStyle style) => GetValue(summary, benchmarkCase);

    /// <inheritdoc/>
    public bool IsAvailable(BenchmarkDotNet.Reports.Summary summary) => true;

    /// <inheritdoc/>
    public bool IsDefault(BenchmarkDotNet.Reports.Summary summary, BenchmarkCase benchmarkCase) => false;
}

/// <summary>
/// Represents a custom BenchmarkDotNet column that calculates the 99.9th execution percentile.
/// </summary>
public sealed class P999Column : IColumn
{
    /// <inheritdoc/>
    public string Id => "P99.9";

    /// <inheritdoc/>
    public string ColumnName => "P99.9";

    /// <inheritdoc/>
    public bool AlwaysShow => true;

    /// <inheritdoc/>
    public ColumnCategory Category => ColumnCategory.Statistics;

    /// <inheritdoc/>
    public int PriorityInCategory => 11;

    /// <inheritdoc/>
    public bool IsNumeric => true;

    /// <inheritdoc/>
    public UnitType UnitType => UnitType.Time;

    /// <inheritdoc/>
    public string Legend => "99.9th percentile of execution time";

    /// <inheritdoc/>
    public string GetValue(BenchmarkDotNet.Reports.Summary summary, BenchmarkCase benchmarkCase)
    {
        var stats = summary[benchmarkCase]?.ResultStatistics;
        if (stats == null) return "N/A";
        var values = stats.OriginalValues;
        if (values == null || values.Count == 0) return "N/A";

        double val = ComputePercentile(values, 0.999);
        return $"{val:N2} ns";
    }

    /// <summary>
    /// Calculates the empirical percentile value from a sequence of execution measurements.
    /// </summary>
    /// <param name="values">The sequence of elapsed duration values.</param>
    /// <param name="p">The percentile rank expressed between 0 and 1.</param>
    /// <returns>The calculated percentile value.</returns>
    public static double ComputePercentile(IReadOnlyList<double> values, double p)
    {
        if (values.Count == 1) return values[0];
        var sorted = new double[values.Count];
        for (int i = 0; i < values.Count; i++) sorted[i] = values[i];
        Array.Sort(sorted);

        double r = p * (sorted.Length - 1);
        int k = (int)Math.Floor(r);
        double d = r - k;
        if (k >= sorted.Length - 1) return sorted[^1];
        if (k < 0) return sorted[0];
        return sorted[k] + d * (sorted[k + 1] - sorted[k]);
    }

    /// <inheritdoc/>
    public string GetValue(BenchmarkDotNet.Reports.Summary summary, BenchmarkCase benchmarkCase, BenchmarkDotNet.Reports.SummaryStyle style) => GetValue(summary, benchmarkCase);

    /// <inheritdoc/>
    public bool IsAvailable(BenchmarkDotNet.Reports.Summary summary) => true;

    /// <inheritdoc/>
    public bool IsDefault(BenchmarkDotNet.Reports.Summary summary, BenchmarkCase benchmarkCase) => false;
}

/// <summary>
/// Represents a sample integration event dispatched in benchmark serialization and execution workflows.
/// </summary>
/// <param name="Id">The unique event identifier.</param>
/// <param name="OrderId">The associated order identifier.</param>
/// <param name="Total">The monetary total value.</param>
/// <param name="OccurredAt">The UTC timestamp indicating when the event occurred.</param>
[EventName("benchmark.order-placed")]
[EventVersion(1)]
[EventSource("ordering.service")]
public sealed record BenchmarkOrderPlaced(
    EventId Id,
    Guid OrderId,
    decimal Total,
    DateTimeOffset OccurredAt) : IIntegrationEvent;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(EventId))]
[JsonSerializable(typeof(EventType))]
[JsonSerializable(typeof(EventVersion))]
[JsonSerializable(typeof(CorrelationId))]
[JsonSerializable(typeof(CausationId))]
[JsonSerializable(typeof(TenantId))]
[JsonSerializable(typeof(EventMetadata))]
[JsonSerializable(typeof(BenchmarkOrderPlaced))]
[JsonSerializable(typeof(EventEnvelope<BenchmarkOrderPlaced>))]
internal sealed partial class BenchmarkJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Benchmarks event creation, zero-allocation formatting, JSON envelope serialization, and in-memory publishing.
/// </summary>
[MemoryDiagnoser]
public class EventBenchmarks
{
    private BenchmarkOrderPlaced _event = null!;
    private EventEnvelope<BenchmarkOrderPlaced> _envelope = null!;
    private EventMetadata _metadata = null!;
    private JsonSerializerOptions _options = null!;
    private InMemoryEventPublisher _publisher = null!;
    private string _serializedJson = string.Empty;

    /// <summary>
    /// Initializes event envelopes, metadata builders, and JSON serialization converters for benchmarks.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        var id = EventId.New();
        var now = DateTimeOffset.UtcNow;
        _event = new BenchmarkOrderPlaced(id, Guid.NewGuid(), 199.99m, now);

        _metadata = new EventMetadataBuilder()
            .WithCorrelationId(CorrelationId.New())
            .WithCausationId(CausationId.From("CMD-101"))
            .WithTenantId(TenantId.From("tenant-us"))
            .WithSource("benchmark-service")
            .WithHeader("X-Benchmark", "True")
            .Build();

        _envelope = EventEnvelope.Create(_event, _metadata);

        _options = new JsonSerializerOptions
        {
            TypeInfoResolver = BenchmarkJsonContext.Default,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };
        _options.AddEventsConverters();

        _serializedJson = JsonSerializer.Serialize(_envelope, _options);

        _publisher = new InMemoryEventPublisher();
        _publisher.Subscribe(new NoopHandler());
    }

    /// <summary>
    /// Measures new event identifier generation latency.
    /// </summary>
    /// <returns>A new <see cref="EventId"/> instance.</returns>
    [Benchmark(Baseline = true)]
    public EventId EventId_New() => EventId.New();

    /// <summary>
    /// Measures zero-allocation formatting of the event identifier into a stack-allocated buffer.
    /// </summary>
    /// <returns><see langword="true"/> if formatting succeeded; otherwise, <see langword="false"/>.</returns>
    [Benchmark]
    public bool EventId_TryFormat_ZeroAlloc()
    {
        Span<char> buffer = stackalloc char[36];
        return _event.Id.TryFormat(buffer, out _);
    }

    /// <summary>
    /// Measures envelope instantiation wrapping event payload and metadata.
    /// </summary>
    /// <returns>A new <see cref="EventEnvelope{T}"/> instance.</returns>
    [Benchmark]
    public EventEnvelope<BenchmarkOrderPlaced> Envelope_Create() =>
        EventEnvelope.Create(_event, _metadata);

    /// <summary>
    /// Measures JSON serialization of an event envelope using source-generated contexts.
    /// </summary>
    /// <returns>The serialized JSON string.</returns>
    [Benchmark]
    public string Envelope_Serialize_Json() =>
        JsonSerializer.Serialize(_envelope, _options);

    /// <summary>
    /// Measures JSON deserialization of an event envelope from JSON text.
    /// </summary>
    /// <returns>The deserialized event envelope, or <see langword="null"/> if empty.</returns>
    [Benchmark]
    public EventEnvelope<BenchmarkOrderPlaced>? Envelope_Deserialize_Json() =>
        JsonSerializer.Deserialize<EventEnvelope<BenchmarkOrderPlaced>>(_serializedJson, _options);

    /// <summary>
    /// Measures in-memory event publishing throughput to registered subscribers.
    /// </summary>
    /// <returns>A task that represents the asynchronous publish operation.</returns>
    [Benchmark]
    public ValueTask Event_Publish_InMemory() =>
        _publisher.PublishAsync(_event);

    private sealed class NoopHandler : IEventHandler<BenchmarkOrderPlaced>
    {
        public ValueTask HandleAsync(BenchmarkOrderPlaced eventInstance, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }
}

/// <summary>
/// Benchmarks event type descriptor lookup, caching, and dictionary resolution scaling.
/// </summary>
[MemoryDiagnoser]
public class RegistryBenchmarks
{
    private EventTypeRegistry _registryN1 = null!;
    private EventTypeRegistry _registryN10 = null!;
    private EventTypeRegistry _registryN100 = null!;
    private readonly EventType _targetEventType = EventType.From("benchmark.order-placed");
    private readonly Type _targetClrType = typeof(BenchmarkOrderPlaced);

    /// <summary>
    /// Initializes event type registries with varying cardinality sizes for benchmark runs.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        var listN1 = new List<EventTypeDescriptor>
        {
            new(typeof(BenchmarkOrderPlaced), _targetEventType, EventVersion.V1, "ordering.service")
        };
        _registryN1 = new EventTypeRegistry(listN1);

        var listN10 = new List<EventTypeDescriptor>(listN1);
        for (int i = 1; i < 10; i++)
        {
            listN10.Add(new(typeof(DummyEvent), EventType.From($"dummy.event.{i}"), EventVersion.V1, "dummy.service"));
        }
        _registryN10 = new EventTypeRegistry(listN10);

        var listN100 = new List<EventTypeDescriptor>(listN1);
        for (int i = 1; i < 100; i++)
        {
            listN100.Add(new(typeof(DummyEvent), EventType.From($"dummy.event.{i}"), EventVersion.V1, "dummy.service"));
        }
        _registryN100 = new EventTypeRegistry(listN100);
    }

    /// <summary>
    /// Measures cached descriptor lookup through static generic registry caches.
    /// </summary>
    /// <returns>The cached <see cref="EventTypeDescriptor"/> instance.</returns>
    [Benchmark(Baseline = true)]
    public EventTypeDescriptor StaticRegistry_GetDescriptor_Cached() =>
        StaticEventTypeRegistry.GetDescriptor<BenchmarkOrderPlaced>();

    /// <summary>
    /// Measures descriptor lookup by CLR type against a registry containing 1 entry.
    /// </summary>
    /// <returns><see langword="true"/> if found; otherwise, <see langword="false"/>.</returns>
    [Benchmark]
    public bool Registry_TryGetDescriptor_ByType_N1() =>
        _registryN1.TryGetDescriptor(_targetClrType, out _);

    /// <summary>
    /// Measures descriptor lookup by CLR type against a registry containing 10 entries.
    /// </summary>
    /// <returns><see langword="true"/> if found; otherwise, <see langword="false"/>.</returns>
    [Benchmark]
    public bool Registry_TryGetDescriptor_ByType_N10() =>
        _registryN10.TryGetDescriptor(_targetClrType, out _);

    /// <summary>
    /// Measures descriptor lookup by CLR type against a registry containing 100 entries.
    /// </summary>
    /// <returns><see langword="true"/> if found; otherwise, <see langword="false"/>.</returns>
    [Benchmark]
    public bool Registry_TryGetDescriptor_ByType_N100() =>
        _registryN100.TryGetDescriptor(_targetClrType, out _);

    /// <summary>
    /// Measures descriptor lookup by event type name against a registry containing 100 entries.
    /// </summary>
    /// <returns><see langword="true"/> if found; otherwise, <see langword="false"/>.</returns>
    [Benchmark]
    public bool Registry_TryGetDescriptor_ByEventType_N100() =>
        _registryN100.TryGetDescriptor(_targetEventType, out _);

    private sealed record DummyEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;
}

/// <summary>
/// Benchmarks event dispatching across varying subscriber counts and sequential publishing loops.
/// </summary>
[MemoryDiagnoser]
public class DispatchScenariosBenchmarks
{
    private BenchmarkOrderPlaced _event = null!;
    private InMemoryEventPublisher _pub1 = null!;
    private InMemoryEventPublisher _pub5 = null!;
    private InMemoryEventPublisher _pub10 = null!;
    private InMemoryEventPublisher _pub50 = null!;

    /// <summary>
    /// Initializes publishers and multiple event handler subscribers.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _event = new BenchmarkOrderPlaced(EventId.New(), Guid.NewGuid(), 99.50m, DateTimeOffset.UtcNow);

        _pub1 = CreatePublisherWithHandlers(1);
        _pub5 = CreatePublisherWithHandlers(5);
        _pub10 = CreatePublisherWithHandlers(10);
        _pub50 = CreatePublisherWithHandlers(50);
    }

    private static InMemoryEventPublisher CreatePublisherWithHandlers(int count)
    {
        var pub = new InMemoryEventPublisher();
        for (int i = 0; i < count; i++)
        {
            pub.Subscribe(new FastHandler());
        }
        return pub;
    }

    /// <summary>
    /// Measures event dispatching to a single handler subscriber.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark(Baseline = true)]
    public ValueTask Publish_1Handler() => _pub1.PublishAsync(_event);

    /// <summary>
    /// Measures event dispatching to 5 registered handler subscribers.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark]
    public ValueTask Publish_5Handlers() => _pub5.PublishAsync(_event);

    /// <summary>
    /// Measures event dispatching to 10 registered handler subscribers.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark]
    public ValueTask Publish_10Handlers() => _pub10.PublishAsync(_event);

    /// <summary>
    /// Measures event dispatching to 50 registered handler subscribers.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark]
    public ValueTask Publish_50Handlers() => _pub50.PublishAsync(_event);

    /// <summary>
    /// Measures sequential dispatching of 100 events to a single handler.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark]
    public async ValueTask Publish_100Events_Sequential()
    {
        for (int i = 0; i < 100; i++)
        {
            await _pub1.PublishAsync(_event).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Measures sequential dispatching of 1000 events to a single handler.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark]
    public async ValueTask Publish_1000Events_Sequential()
    {
        for (int i = 0; i < 1000; i++)
        {
            await _pub1.PublishAsync(_event).ConfigureAwait(false);
        }
    }

    private sealed class FastHandler : IEventHandler<BenchmarkOrderPlaced>
    {
        public ValueTask HandleAsync(BenchmarkOrderPlaced eventInstance, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }
}

/// <summary>
/// Benchmarks event bus pipeline dispatching under sequential, parallel, and middleware configurations.
/// </summary>
[MemoryDiagnoser]
public class EventBusBenchmarks
{
    private BenchmarkOrderPlaced _event = null!;
    private EventBus _busSequential1 = null!;
    private EventBus _busSequential5 = null!;
    private EventBus _busParallel5 = null!;
    private EventBus _busWithMiddleware = null!;

    /// <summary>
    /// Initializes service providers, event buses, and middleware pipelines.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _event = new BenchmarkOrderPlaced(EventId.New(), Guid.NewGuid(), 99.50m, DateTimeOffset.UtcNow);

        var services = new ServiceCollection();
        services.AddSingleton<BenchmarkHandler1>();
        services.AddSingleton<BenchmarkHandler2>();
        services.AddSingleton<BenchmarkHandler3>();
        services.AddSingleton<BenchmarkHandler4>();
        services.AddSingleton<BenchmarkHandler5>();
        var sp = services.BuildServiceProvider();

        _busSequential1 = CreateBus(sp, 1, EventExecutionMode.Sequential, false);
        _busSequential5 = CreateBus(sp, 5, EventExecutionMode.Sequential, false);
        _busParallel5 = CreateBus(sp, 5, EventExecutionMode.Parallel, false);
        _busWithMiddleware = CreateBus(sp, 1, EventExecutionMode.Sequential, true);
    }

    private static EventBus CreateBus(IServiceProvider sp, int handlerCount, EventExecutionMode mode, bool withMiddleware)
    {
        var allDescriptors = new[]
        {
            new HandlerDescriptor(
                typeof(BenchmarkHandler1),
                typeof(IEventHandler<BenchmarkOrderPlaced>),
                static (inst, evt, ct) => ((BenchmarkHandler1)inst).HandleAsync((BenchmarkOrderPlaced)evt, ct),
                new HandlerInvoker<BenchmarkOrderPlaced>(static (inst, evt, ct) => ((BenchmarkHandler1)inst).HandleAsync(evt, ct))),
            new HandlerDescriptor(
                typeof(BenchmarkHandler2),
                typeof(IEventHandler<BenchmarkOrderPlaced>),
                static (inst, evt, ct) => ((BenchmarkHandler2)inst).HandleAsync((BenchmarkOrderPlaced)evt, ct),
                new HandlerInvoker<BenchmarkOrderPlaced>(static (inst, evt, ct) => ((BenchmarkHandler2)inst).HandleAsync(evt, ct))),
            new HandlerDescriptor(
                typeof(BenchmarkHandler3),
                typeof(IEventHandler<BenchmarkOrderPlaced>),
                static (inst, evt, ct) => ((BenchmarkHandler3)inst).HandleAsync((BenchmarkOrderPlaced)evt, ct),
                new HandlerInvoker<BenchmarkOrderPlaced>(static (inst, evt, ct) => ((BenchmarkHandler3)inst).HandleAsync(evt, ct))),
            new HandlerDescriptor(
                typeof(BenchmarkHandler4),
                typeof(IEventHandler<BenchmarkOrderPlaced>),
                static (inst, evt, ct) => ((BenchmarkHandler4)inst).HandleAsync((BenchmarkOrderPlaced)evt, ct),
                new HandlerInvoker<BenchmarkOrderPlaced>(static (inst, evt, ct) => ((BenchmarkHandler4)inst).HandleAsync(evt, ct))),
            new HandlerDescriptor(
                typeof(BenchmarkHandler5),
                typeof(IEventHandler<BenchmarkOrderPlaced>),
                static (inst, evt, ct) => ((BenchmarkHandler5)inst).HandleAsync((BenchmarkOrderPlaced)evt, ct),
                new HandlerInvoker<BenchmarkOrderPlaced>(static (inst, evt, ct) => ((BenchmarkHandler5)inst).HandleAsync(evt, ct)))
        };

        var registry = new HandlerRegistry();
        for (int i = 0; i < handlerCount && i < allDescriptors.Length; i++)
        {
            registry.Register(typeof(BenchmarkOrderPlaced), allDescriptors[i]);
        }

        var options = new EventBusOptions
        {
            ExecutionMode = mode,
            ThrowOnUnregisteredEvent = false
        };

        var middlewares = withMiddleware
            ? new IEventMiddleware[] { new BenchmarkMiddleware() }
            : null;

        return new EventBus(registry, sp, options, middlewares);
    }

    /// <summary>
    /// Measures sequential event bus dispatching to 1 handler.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark(Baseline = true)]
    public ValueTask EventBus_Sequential_1Handler() =>
        _busSequential1.PublishAsync(_event);

    /// <summary>
    /// Measures sequential event bus dispatching to 5 registered handlers.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark]
    public ValueTask EventBus_Sequential_5Handlers() =>
        _busSequential5.PublishAsync(_event);

    /// <summary>
    /// Measures parallel asynchronous event bus dispatching to 5 registered handlers.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark]
    public ValueTask EventBus_Parallel_5Handlers() =>
        _busParallel5.PublishAsync(_event);

    /// <summary>
    /// Measures event bus dispatching across configured middleware delegates.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Benchmark]
    public ValueTask EventBus_WithMiddleware_1Handler() =>
        _busWithMiddleware.PublishAsync(_event);

    private sealed class BenchmarkHandler1 : IEventHandler<BenchmarkOrderPlaced>
    {
        public ValueTask HandleAsync(BenchmarkOrderPlaced eventInstance, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }

    private sealed class BenchmarkHandler2 : IEventHandler<BenchmarkOrderPlaced>
    {
        public ValueTask HandleAsync(BenchmarkOrderPlaced eventInstance, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }

    private sealed class BenchmarkHandler3 : IEventHandler<BenchmarkOrderPlaced>
    {
        public ValueTask HandleAsync(BenchmarkOrderPlaced eventInstance, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }

    private sealed class BenchmarkHandler4 : IEventHandler<BenchmarkOrderPlaced>
    {
        public ValueTask HandleAsync(BenchmarkOrderPlaced eventInstance, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }

    private sealed class BenchmarkHandler5 : IEventHandler<BenchmarkOrderPlaced>
    {
        public ValueTask HandleAsync(BenchmarkOrderPlaced eventInstance, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }

    private sealed class BenchmarkMiddleware : IEventMiddleware
    {
        public ValueTask InvokeAsync<TEvent>(
            TEvent @event,
            EventMiddlewareDelegate<TEvent> next,
            CancellationToken cancellationToken = default) where TEvent : IEvent =>
            next(@event, cancellationToken);
    }
}




