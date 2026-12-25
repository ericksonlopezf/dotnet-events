// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Diagnostics;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Execution;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Diagnostics;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Exceptions;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using EventId = EricksonLopez.Events.Identifiers.EventId;

namespace EricksonLopez.Events.UnitTests;

[Collection("DiagnosticsSequential")]
[Trait("Category", "Unit")]
public sealed class CoreMutationGapTests
{
    public interface IPolyBaseEvent : IEvent;
    public sealed record ConcreteCoreEvent(EventId Id, DateTimeOffset OccurredAt, string Data = "ok") : IPolyBaseEvent;
    public sealed record SecondaryCoreEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    public readonly record struct StructCoreEvent(EventId Id, DateTimeOffset OccurredAt, int Value) : IEvent;

    private sealed class RecordingExecutionTracker : IEventExecutionTracker
    {
        private readonly HashSet<(EventId, Type)> _completed = new();
        public int MarkCount { get; private set; }

        public bool IsCompleted(EventId eventId, Type handlerType) => _completed.Contains((eventId, handlerType));

        public void MarkCompleted(EventId eventId, Type handlerType)
        {
            MarkCount++;
            _completed.Add((eventId, handlerType));
        }
    }

    private sealed class TrackingSyncContext : SynchronizationContext
    {
        public int PostCount { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            PostCount++;
            base.Post(d, state);
        }
    }

    private static async Task<int> RunWithTrackingSyncAsync(TrackingSyncContext sync, Func<Task> action)
    {
        var prev = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(sync);
            await action().ConfigureAwait(false);
            return sync.PostCount;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prev);
        }
    }

    private sealed class SpyLogger<T> : ILogger<T>
    {
        public List<string> Warnings { get; } = new();
        public List<string> Errors { get; } = new();
        public List<string> EventNames { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var msg = formatter(state, exception);
            EventNames.Add(eventId.Name ?? string.Empty);
            if (logLevel == LogLevel.Warning) Warnings.Add(msg);
            if (logLevel == LogLevel.Error) Errors.Add(msg);
        }
    }

    private sealed class AsyncDisposableHandler : IEventHandler<ConcreteCoreEvent>, IAsyncDisposable, IDisposable
    {
        public int AsyncDisposed { get; private set; }
        public int SyncDisposed { get; private set; }
        public int Handled { get; private set; }

        public async ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
            Handled++;
        }

        public ValueTask DisposeAsync()
        {
            AsyncDisposed++;
            return ValueTask.CompletedTask;
        }

        public void Dispose() => SyncDisposed++;
    }

    private sealed class SyncDisposableHandler : IEventHandler<ConcreteCoreEvent>, IDisposable
    {
        public int SyncDisposed { get; private set; }
        public int Handled { get; private set; }

        public ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            Handled++;
            return ValueTask.CompletedTask;
        }

        public void Dispose() => SyncDisposed++;
    }

    private sealed class FailingCoreHandler(Exception toThrow, int delayMs = 0) : IEventHandler<ConcreteCoreEvent>
    {
        public async ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            if (delayMs > 0)
            {
                await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
            }

            throw toThrow;
        }
    }

    private sealed class SlowCancellableHandler : IEventHandler<ConcreteCoreEvent>
    {
        public bool WasCancelled { get; private set; }

        public async ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            try
            {
                await Task.Delay(5000, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                WasCancelled = true;
                throw;
            }
        }
    }

    private sealed class AsyncDisposableServiceProvider : IServiceProvider, IServiceScopeFactory, IServiceScope, IAsyncDisposable
    {
        private readonly Dictionary<Type, Func<object?>> _factories = new();
        public int AsyncScopeDisposed { get; private set; }
        public int SyncScopeDisposed { get; private set; }

        public void Register(Type t, Func<object?> factory) => _factories[t] = factory;
        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IServiceScopeFactory)) return this;
            return _factories.TryGetValue(serviceType, out var f) ? f() : null;
        }

        public IServiceScope CreateScope() => this;
        public IServiceProvider ServiceProvider => this;

        public ValueTask DisposeAsync()
        {
            AsyncScopeDisposed++;
            return ValueTask.CompletedTask;
        }

        public void Dispose() => SyncScopeDisposed++;
    }

    private sealed class BareServiceProvider : IServiceProvider
    {
        private readonly Dictionary<Type, object?> _services = new();
        public void Add(Type t, object? inst) => _services[t] = inst;
        public object? GetService(Type serviceType) => _services.TryGetValue(serviceType, out var s) ? s : null;
    }

    private sealed class CustomScopedTrackerEnvelopeHandler(List<string> log) : IEnvelopeEventHandler<ConcreteCoreEvent>
    {
        public ValueTask HandleAsync(IEventEnvelope<ConcreteCoreEvent> envelope, CancellationToken cancellationToken = default)
        {
            log.Add($"env:{envelope.Payload.Data}");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class PassThroughMiddleware : IEventMiddleware
    {
        public int Invocations { get; private set; }
        public async ValueTask InvokeAsync<TEvent>(TEvent eventInstance, EventMiddlewareDelegate<TEvent> nextHandler, CancellationToken cancellationToken)
            where TEvent : IEvent
        {
            Invocations++;
            await nextHandler(eventInstance, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class MutableFieldMiddleware : IEventMiddleware
    {
        public int MutableCounter;
        public ValueTask InvokeAsync<TEvent>(TEvent eventInstance, EventMiddlewareDelegate<TEvent> nextHandler, CancellationToken cancellationToken)
            where TEvent : IEvent
        {
            MutableCounter++;
            return nextHandler(eventInstance, cancellationToken);
        }
    }

    private sealed class UnsafeArrayMiddleware : IEventMiddleware { public readonly int[] Buf = []; public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeSbMiddleware : IEventMiddleware { public readonly StringBuilder Sb = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeListMiddleware : IEventMiddleware { public readonly List<int> Items = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeDictMiddleware : IEventMiddleware { public readonly Dictionary<string, int> Items = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeHashMiddleware : IEventMiddleware { public readonly HashSet<int> Items = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeQueueMiddleware : IEventMiddleware { public readonly Queue<int> Items = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeStackMiddleware : IEventMiddleware { public readonly Stack<int> Items = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeLinkedMiddleware : IEventMiddleware { public readonly LinkedList<int> Items = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeSortedDictMiddleware : IEventMiddleware { public readonly SortedDictionary<string, int> Items = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeSortedListMiddleware : IEventMiddleware { public readonly SortedList<string, int> Items = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeSortedSetMiddleware : IEventMiddleware { public readonly SortedSet<int> Items = new(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeIListMiddleware : IEventMiddleware { public readonly IList<int> Items = new List<int>(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeIDictMiddleware : IEventMiddleware { public readonly IDictionary<string, int> Items = new Dictionary<string, int>(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeICollMiddleware : IEventMiddleware { public readonly ICollection<int> Items = new List<int>(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }
    private sealed class UnsafeISetMiddleware : IEventMiddleware { public readonly ISet<int> Items = new HashSet<int>(); public ValueTask InvokeAsync<TEvent>(TEvent e, EventMiddlewareDelegate<TEvent> n, CancellationToken ct) where TEvent : IEvent => n(e, ct); }

    private sealed class PolyAndConcreteHandler(List<string> log) : IEventHandler<IPolyBaseEvent>, IEventHandler<ConcreteCoreEvent>
    {
        public ValueTask HandleAsync(IPolyBaseEvent eventInstance, CancellationToken cancellationToken = default)
        {
            log.Add("base");
            return ValueTask.CompletedTask;
        }

        public ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            log.Add("concrete");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class BaseOnlyHandler(List<string> log) : IEventHandler<IPolyBaseEvent>
    {
        public ValueTask HandleAsync(IPolyBaseEvent eventInstance, CancellationToken cancellationToken = default)
        {
            log.Add("base-only");
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task EventBusOptions_CausationMiddleware_And_PublisherExtensions_ValidateContracts()
    {
        Action badCascade = () => new EventBusOptions { MaxTotalCascadeDispatches = 0 }.Validate();
        badCascade.Should().ThrowExactly<InvalidOperationException>().Which.Message.Should().Contain("MaxTotalCascadeDispatches");

        Action badParallelScope = () => new EventBusOptions
        {
            ExecutionMode = EventExecutionMode.Parallel,
            ScopePolicy = HandlerScopePolicy.ReuseAmbientScope
        }.Validate();
        badParallelScope.Should().ThrowExactly<InvalidOperationException>()
            .Which.Message.Should().Contain("Parallel").And.Contain("ReuseAmbientScope").And.Contain("CreatePerHandler");

        Action nullOptsMiddleware = () => _ = new CausationDepthLimitMiddleware((EventBusOptions)null!);
        nullOptsMiddleware.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("options");

        Action zeroOptsMiddleware = () => _ = new CausationDepthLimitMiddleware(new EventBusOptions { MaxReentrancyDepth = 0 });
        zeroOptsMiddleware.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.Message.Should().Contain("MaxReentrancyDepth");

        var depthMiddleware = new CausationDepthLimitMiddleware(maxDepth: 2);
        var ev = new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow);
        var env = EventEnvelope.Create(ev, EventMetadata.Empty);
        string? observedDepth1 = null;
        string? observedDepth2 = null;

        using (EventContext.SetCurrent(env))
        {
            await depthMiddleware.InvokeAsync(ev, async (e1, ct1) =>
            {
                EventContext.Metadata!.TryGetHeader(CausationDepthLimitMiddleware.CausationDepthHeaderName, out observedDepth1).Should().BeTrue();
                await depthMiddleware.InvokeAsync(e1, (e2, ct2) =>
                {
                    EventContext.Metadata!.TryGetHeader(CausationDepthLimitMiddleware.CausationDepthHeaderName, out observedDepth2).Should().BeTrue();
                    Func<Task> exceedAct = () => depthMiddleware.InvokeAsync(e2, static (_, _) => ValueTask.CompletedTask, ct2).AsTask();
                    return new ValueTask(exceedAct.Should().ThrowExactlyAsync<InvalidOperationException>()
                        .Where(ex => ex.Message.Contains("Causation depth limit (2)") && ex.Message.Contains("Current depth: 2")));
                }, ct1);
            }, CancellationToken.None);

            // Context & depth cleanly restored after middleware returns
            EventContext.Current.Should().BeSameAs(env);
        }

        observedDepth1.Should().Be("1");
        observedDepth2.Should().Be("2");

        // ConfigureAwait(false) check on CausationDepthLimitMiddleware
        var sync = new TrackingSyncContext();
        int posts = await RunWithTrackingSyncAsync(sync, () =>
            depthMiddleware.InvokeAsync(ev, static (_, ct) => new ValueTask(Task.Delay(5, ct)), CancellationToken.None).AsTask());
        posts.Should().Be(0);

        // EventPublisherExtensions null checks
        var nullPubAct1 = async () => await ((IEventPublisher)null!).PublishAsync(env);
        (await nullPubAct1.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("publisher");
        var nullPubAct2 = async () => await ((IEventPublisher)null!).PublishAsync((IEventEnvelope<ConcreteCoreEvent>)env);
        (await nullPubAct2.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("publisher");

        var pub = new InMemoryEventPublisher();
        var nullEnvAct1 = async () => await pub.PublishAsync((EventEnvelope<ConcreteCoreEvent>)null!);
        (await nullEnvAct1.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");
        var nullEnvAct2 = async () => await pub.PublishAsync((IEventEnvelope<ConcreteCoreEvent>)null!);
        (await nullEnvAct2.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");
    }

    [Fact]
    public void Diagnostics_ListenersSamplingRemoteLinksAndIndividualMeters_CoverAllBranches()
    {
        Activity.Current = null;

        // 1. No listeners -> returns null
        EventBusDiagnostics.StartPublishActivity(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow)).Should().BeNull();
        EventsDiagnostics.StartPublishActivity(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow)).Should().BeNull();

        // 2. PropagationData only (IsAllDataRequested == false) -> does NOT set tags
        using (var propOnlyListener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == EventBusDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.PropagationData
        })
        {
            ActivitySource.AddActivityListener(propOnlyListener);
            using var propAct = EventBusDiagnostics.StartPublishActivity(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow));
            propAct.Should().NotBeNull();
            propAct!.IsAllDataRequested.Should().BeFalse();
            propAct.TagObjects.Should().BeEmpty();
        }

        // 3. Full listener: remote context with null Activity.Current, different Activity.Current (link), same Activity.Current (no link), default struct
        using var fullListener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == EventBusDiagnostics.SourceName || s.Name == EventsDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(fullListener);

        var remoteTrace = ActivityTraceId.CreateRandom();
        var remoteSpan = ActivitySpanId.CreateRandom();
        var remoteMeta = new EventMetadataBuilder()
            .WithHeader("traceparent", $"00-{remoteTrace.ToHexString()}-{remoteSpan.ToHexString()}-01")
            .WithHeader("tracestate", "v=1")
            .Build();
        var remoteEnv = EventEnvelope.Create(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow), remoteMeta);

        using (EventContext.SetCurrent(remoteEnv))
        {
            using var busChild = EventBusDiagnostics.StartPublishActivity(remoteEnv.Payload);
            busChild!.ParentId.Should().Contain(remoteTrace.ToHexString());

            using var parentAct = new Activity("local-parent").SetIdFormat(ActivityIdFormat.W3C).Start();
            using var busLinked = EventBusDiagnostics.StartPublishActivity(remoteEnv.Payload);
            busLinked!.Links.Should().ContainSingle(l => l.Context.TraceId == remoteTrace && l.Context.SpanId == remoteSpan);

            using var defaultStructAct = EventBusDiagnostics.StartPublishActivity(default(StructCoreEvent));
            defaultStructAct!.GetTagItem("event.id").Should().BeNull();
        }

        // Same remote context as Activity.Current -> no duplicate link
        using (var activeParent = new Activity("same-parent").SetIdFormat(ActivityIdFormat.W3C).Start())
        {
            var sameMeta = new EventMetadataBuilder().WithHeader("traceparent", activeParent.Id!).Build();
            var sameEnv = EventEnvelope.Create(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow), sameMeta);
            using (EventContext.SetCurrent(sameEnv))
            {
                using var busNoLink = EventBusDiagnostics.StartPublishActivity(sameEnv.Payload);
                busNoLink!.Links.Should().BeEmpty();
            }

            // EventsDiagnostics remote context ignored when Activity.Current != null
            using var edActive = EventsDiagnostics.StartPublishActivity(sameEnv.Payload, remoteMeta);
            edActive!.TraceId.Should().Be(activeParent.TraceId);
        }

        // EventsDiagnostics remote context used when Activity.Current == null
        Activity.Current = null;
        using (var edRemote = EventsDiagnostics.StartPublishActivity(remoteEnv.Payload, remoteMeta))
        {
            edRemote!.TraceId.Should().Be(remoteTrace);
        }

        // 4. Individual MeterListeners for EventBusDiagnostics (all 4 instruments individually) & EventsDiagnostics (2 instruments)
        EventBusDiagnostics.RecordPublish("NoListener", 1.0, 1, true);
        EventsDiagnostics.RecordEventHandled("NoListener", 1.0, true);

        foreach (var targetInstrument in new[]
        {
            "eventbus.events.published",
            "eventbus.dispatch.duration",
            "eventbus.events.failed",
            "eventbus.handlers.executed"
        })
        {
            int count = 0;
            using var ml = new MeterListener();
            ml.InstrumentPublished = (inst, listener) =>
            {
                if (inst.Meter.Name == EventBusDiagnostics.SourceName && inst.Name == targetInstrument)
                    listener.EnableMeasurementEvents(inst);
            };
            ml.SetMeasurementEventCallback<long>((_, _, _, _) => count++);
            ml.SetMeasurementEventCallback<double>((_, _, _, _) => count++);
            ml.Start();
            EventBusDiagnostics.RecordPublish("SingleInst", 2.5, 1, success: false);
            count.Should().BeGreaterThan(0);
        }

        foreach (var edInst in new[] { "events.handled.count", "events.handling.duration" })
        {
            int count = 0;
            using var ml = new MeterListener();
            ml.InstrumentPublished = (inst, listener) =>
            {
                if (inst.Meter.Name == EventsDiagnostics.SourceName && inst.Name == edInst)
                    listener.EnableMeasurementEvents(inst);
            };
            ml.SetMeasurementEventCallback<long>((_, _, _, _) => count++);
            ml.SetMeasurementEventCallback<double>((_, _, _, _) => count++);
            ml.Start();
            EventsDiagnostics.RecordEventHandled("SingleInst", 3.5, success: true);
            count.Should().BeGreaterThan(0);
        }
    }

    [Fact]
    public async Task ServiceCollectionExtensions_DecoratorsMutableValidationAndEnvelopeResolution_AreEnforced()
    {
        // 1. Validate singleton middleware mutable field & every non-thread-safe collection check
        var mutServices = new ServiceCollection();
        Action mutFieldAct = () => mutServices.AddEventMiddleware<MutableFieldMiddleware>(ServiceLifetime.Singleton);
        mutFieldAct.Should().ThrowExactly<InvalidOperationException>()
            .Which.Message.Should().Contain("MutableCounter").And.Contain("MutableFieldMiddleware").And.Contain("ServiceLifetime.Transient");

        Action[] unsafeCollectionActs =
        [
            () => new ServiceCollection().AddEventMiddleware<UnsafeArrayMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeSbMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeListMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeDictMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeHashMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeQueueMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeStackMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeLinkedMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeSortedDictMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeSortedListMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeSortedSetMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeIListMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeIDictMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeICollMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeISetMiddleware>(ServiceLifetime.Singleton)
        ];
        foreach (var act in unsafeCollectionActs)
        {
            act.Should().ThrowExactly<InvalidOperationException>().Which.Message.Should().Contain("cannot be registered as Singleton");
        }

        // 2. Decorator registrations (ImplementationType, ImplementationInstance, ImplementationFactory) & ResolveOrCreateEnvelope
        var log = new List<string>();
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddEventBus(opts => { opts.ExecutionMode = EventExecutionMode.Sequential; opts.ScopePolicy = HandlerScopePolicy.ReuseAmbientScope; });
        services.AddEventHandler<ConcreteCoreEvent, SyncDisposableHandler>();
        services.AddEnvelopeEventHandler<ConcreteCoreEvent, CustomScopedTrackerEnvelopeHandler>();
        services.AddSingleton<IEventHandler<ConcreteCoreEvent>>(new BaseOnlyHandler(log) as IEventHandler<ConcreteCoreEvent> ?? null!);
        services.AddTransient<IEventHandler<ConcreteCoreEvent>, AsyncDisposableHandler>();
        services.AddTransient<IEventHandler<ConcreteCoreEvent>>(_ => new SyncDisposableHandler());

        // Also register via direct null service guard checks
        Action nullAddEnv = () => ((IServiceCollection)null!).AddEnvelopeEventHandler<ConcreteCoreEvent, CustomScopedTrackerEnvelopeHandler>();
        nullAddEnv.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("services");

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();
        var ev = new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow, "dec");
        await bus.PublishAsync(ev);
        log.Should().Contain("env:dec");

        // ResolveOrCreateEnvelope when ambient EventContext.Current is a DIFFERENT event type
        var registry = sp.GetRequiredService<IHandlerRegistry>();
        var envDesc = registry.GetHandlers(typeof(ConcreteCoreEvent)).Single(d => d.ServiceType == typeof(IEnvelopeEventHandler<ConcreteCoreEvent>));
        var otherEnv = EventEnvelope.Create(new SecondaryCoreEvent(EventId.New(), DateTimeOffset.UtcNow));
        using (EventContext.SetCurrent(otherEnv))
        {
            await envDesc.Invoker(new CustomScopedTrackerEnvelopeHandler(log), ev, CancellationToken.None);
        }
        log.Count(x => x == "env:dec").Should().Be(2);

        // No-middleware container factory path
        var bareDi = new ServiceCollection();
        bareDi.AddEventBus();
        bareDi.AddEventHandler<SecondaryCoreEvent, SyncDummySecondaryHandler>();
        using var bareSp = bareDi.BuildServiceProvider();
        await bareSp.GetRequiredService<IEventBus>().PublishAsync(new SecondaryCoreEvent(EventId.New(), DateTimeOffset.UtcNow));
    }

    private sealed class SyncDummySecondaryHandler : IEventHandler<SecondaryCoreEvent>
    {
        public ValueTask HandleAsync(SecondaryCoreEvent eventInstance, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ParallelAndSequentialStrategies_And_HandlerRegistry_CoverAllBranches()
    {
        var log = new List<string>();
        var registry = new HandlerRegistry();
        var concreteDesc = new HandlerDescriptor(
            typeof(PolyAndConcreteHandler),
            typeof(IEventHandler<ConcreteCoreEvent>),
            static (inst, e, ct) => ((IEventHandler<ConcreteCoreEvent>)inst).HandleAsync((ConcreteCoreEvent)e, ct));
        var baseDescSameHandler = new HandlerDescriptor(
            typeof(PolyAndConcreteHandler),
            typeof(IEventHandler<ConcreteCoreEvent>),
            static (inst, e, ct) => ((IEventHandler<ConcreteCoreEvent>)inst).HandleAsync((ConcreteCoreEvent)e, ct));
        var baseInterfaceDiffService = new HandlerDescriptor(
            typeof(PolyAndConcreteHandler),
            typeof(IEventHandler<IPolyBaseEvent>),
            static (inst, e, ct) => ((IEventHandler<IPolyBaseEvent>)inst).HandleAsync((IPolyBaseEvent)e, ct));

        registry.Register(typeof(ConcreteCoreEvent), concreteDesc);
        registry.Register(typeof(IPolyBaseEvent), baseDescSameHandler);
        registry.Register(typeof(IPolyBaseEvent), baseInterfaceDiffService);

        // Combined includes exact + distinct interface service types, deduplicating identical (HandlerType, ServiceType)
        var resolvedHandlers = registry.GetHandlers(typeof(ConcreteCoreEvent));
        resolvedHandlers.Should().HaveCount(2);

        // Unrelated event has 0 handlers -> EmptyHandlers
        registry.GetHandlers(typeof(SecondaryCoreEvent)).Should().BeEmpty();

        // HandlerResolutionHelper: decorated index loop + ServiceEnumerableResolver + assignable subtype + null fallback
        var customSp = new BareServiceProvider();
        var polyInst = new PolyAndConcreteHandler(log);
        var customDesc = new HandlerDescriptor(typeof(IPolyBaseEvent), typeof(IEventHandler<IPolyBaseEvent>), static (_, _, _) => ValueTask.CompletedTask)
        {
            DecoratedServiceIndex = 1,
            ServiceEnumerableResolver = _ => [new BaseOnlyHandler(log), polyInst]
        };
        ReferenceEquals(HandlerResolutionHelper.ResolveHandler<ConcreteCoreEvent>(customSp, customDesc), polyInst).Should().BeTrue();

        // Parallel 1-handler: invalid scope policy, completed skip, async scope disposal, sync handler disposal, AggregateAndContinue wrapping, missing logger warning
        var parallel = ParallelExecutionStrategy.Instance;
        var ev = new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow);
        Action badPolicyAct = () => parallel.ExecuteAsync([], ev, customSp, new EventBusOptions { ScopePolicy = HandlerScopePolicy.ReuseAmbientScope }, CancellationToken.None).AsTask().GetAwaiter().GetResult();
        badPolicyAct.Should().ThrowExactly<InvalidOperationException>().Which.Message.Should().Contain("Parallel").And.Contain("CreatePerHandler");

        var tracker = new RecordingExecutionTracker();
        tracker.MarkCompleted(ev.Id, typeof(AsyncDisposableHandler));
        using (EventContext.SetExecutionTracker(tracker))
        {
            await parallel.ExecuteAsync([new HandlerDescriptor(typeof(AsyncDisposableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) => ValueTask.CompletedTask)], ev, customSp, new EventBusOptions(), CancellationToken.None);
        }

        // Single handler with IAsyncDisposable scope & AllowDirectActivation IAsyncDisposable handler
        var asyncScopeSp = new AsyncDisposableServiceProvider();
        var asyncSingleDesc = new HandlerDescriptor(
            typeof(AsyncDisposableHandler),
            typeof(IEventHandler<ConcreteCoreEvent>),
            static (i, e, ct) => ((AsyncDisposableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct))
        {
            AllowDirectActivation = true
        };
        await parallel.ExecuteAsync([asyncSingleDesc], ev, asyncScopeSp, new EventBusOptions(), CancellationToken.None);
        asyncScopeSp.AsyncScopeDisposed.Should().Be(1);

        // Single handler AggregateAndContinue wraps single exception in EventDispatchException
        var failSp = new BareServiceProvider();
        failSp.Add(typeof(FailingCoreHandler), new FailingCoreHandler(new InvalidOperationException("single-fail")));
        var singleFailDesc = new HandlerDescriptor(typeof(FailingCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((FailingCoreHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        Func<Task> singleAggAct = () => parallel.ExecuteAsync([singleFailDesc], ev, failSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue }, CancellationToken.None).AsTask();
        (await singleAggAct.Should().ThrowExactlyAsync<EventDispatchException>()).Which.InnerExceptions.Should().ContainSingle();

        // Multi-handler Parallel: MaxDegreeOfParallelism = 1, FailFast primary failure + linkedCts cancelling slow handler, missing handler warning, AsyncDisposable scope
        var multiAsyncSp = new AsyncDisposableServiceProvider();
        var spyLogger = new SpyLogger<ParallelExecutionStrategy>();
        multiAsyncSp.Register(typeof(ILogger<ParallelExecutionStrategy>), () => spyLogger);
        var slowHandler = new SlowCancellableHandler();
        multiAsyncSp.Register(typeof(FailingCoreHandler), () => new FailingCoreHandler(new InvalidOperationException("fast-boom")));
        multiAsyncSp.Register(typeof(SlowCancellableHandler), () => slowHandler);
        var dFast = new HandlerDescriptor(typeof(FailingCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((FailingCoreHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        var dSlow = new HandlerDescriptor(typeof(SlowCancellableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((SlowCancellableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        var dMissing = new HandlerDescriptor(typeof(SyncDisposableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) => ValueTask.CompletedTask);

        Func<Task> failFastAct = () => parallel.ExecuteAsync([dMissing, dFast, dSlow], ev, multiAsyncSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.FailFast, MaxDegreeOfParallelism = 1 }, CancellationToken.None).AsTask();
        await failFastAct.Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage("fast-boom");
        spyLogger.Warnings.Should().ContainSingle();
        multiAsyncSp.AsyncScopeDisposed.Should().BeGreaterThanOrEqualTo(2);

        // Multi-handler Parallel with scopeFactory == null + AggregateAndContinue + pre-completed skip + MarkHandlerCompleted
        var tracker2 = new RecordingExecutionTracker();
        tracker2.MarkCompleted(ev.Id, typeof(SyncDisposableHandler));
        var noScopeSp = new BareServiceProvider();
        noScopeSp.Add(typeof(AsyncDisposableHandler), new AsyncDisposableHandler());
        noScopeSp.Add(typeof(FailingCoreHandler), new FailingCoreHandler(new InvalidOperationException("agg-1")));
        var dAsyncHandler = new HandlerDescriptor(typeof(AsyncDisposableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((AsyncDisposableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        using (EventContext.SetExecutionTracker(tracker2))
        {
            Func<Task> multiAggAct = () => parallel.ExecuteAsync([dMissing, dAsyncHandler, dFast], ev, noScopeSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue, MaxDegreeOfParallelism = 0 }, CancellationToken.None).AsTask();
            await multiAggAct.Should().ThrowExactlyAsync<EventDispatchException>();
        }
        tracker2.MarkCount.Should().Be(2);

        // Multi-handler external cancellation when all throw OperationCanceledException vs mixed exception
        using var allCancelCts = new CancellationTokenSource();
        var allCancelSp = new BareServiceProvider();
        allCancelSp.Add(typeof(SlowCancellableHandler), new SlowCancellableHandler());
        var dSlow1 = new HandlerDescriptor(typeof(SlowCancellableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((SlowCancellableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        var dSlow2 = new HandlerDescriptor(typeof(SlowCancellableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((SlowCancellableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        var allCancelTask = parallel.ExecuteAsync([dSlow1, dSlow2], ev, allCancelSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue }, allCancelCts.Token).AsTask();
        await Task.Delay(5);
        await allCancelCts.CancelAsync();
        Func<Task> allCancelAct = () => allCancelTask;
        await allCancelAct.Should().ThrowExactlyAsync<OperationCanceledException>();

        using var extCts = new CancellationTokenSource();
        var cancelSp = new BareServiceProvider();
        cancelSp.Add(typeof(SlowCancellableHandler), new SlowCancellableHandler());
        cancelSp.Add(typeof(FailingCoreHandler), new FailingCoreHandler(new InvalidOperationException("non-oce")));
        var dFailNoCt = new HandlerDescriptor(typeof(FailingCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static async (_, _, _) => { await Task.Delay(30, CancellationToken.None).ConfigureAwait(false); throw new InvalidOperationException("non-oce"); });
        var mixedCancelTask = parallel.ExecuteAsync([dSlow, dFailNoCt], ev, cancelSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue }, extCts.Token).AsTask();
        await Task.Delay(5);
        await extCts.CancelAsync();
        Func<Task> mixedCancelAct = () => mixedCancelTask;
        await mixedCancelAct.Should().ThrowAsync<EventDispatchException>();

        // SequentialExecutionStrategy: null check, fallback cache only when > 1 handler & no scope, pre-completed skip, async scope disposal, AsyncDisposable handler
        var seq = SequentialExecutionStrategy.Instance;
        Func<Task> seqNullHandlers = () => seq.ExecuteAsync<ConcreteCoreEvent>(null!, ev, noScopeSp, new EventBusOptions(), CancellationToken.None).AsTask();
        (await seqNullHandlers.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("handlers");

        var seqScopeSp = new AsyncDisposableServiceProvider();
        var seqEv = new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow, "seq");
        var tracker3 = new RecordingExecutionTracker();
        tracker3.MarkCompleted(seqEv.Id, typeof(SyncDisposableHandler));
        seqScopeSp.Register(typeof(AsyncDisposableHandler), () => new AsyncDisposableHandler());
        var dDirectAsync = new HandlerDescriptor(typeof(AsyncDisposableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((AsyncDisposableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct)) { AllowDirectActivation = true };
        using (EventContext.SetExecutionTracker(tracker3))
        {
            await seq.ExecuteAsync([dDirectAsync, dMissing], seqEv, seqScopeSp, new EventBusOptions { ScopePolicy = HandlerScopePolicy.CreatePerHandler }, CancellationToken.None);
        }
        seqScopeSp.AsyncScopeDisposed.Should().Be(1);
    }

    [Fact]
    public async Task EventBus_And_InMemoryEventPublisher_CascadeLimitsRedactionAndEdgePaths_AreCovered()
    {
        // 1. EventBus: MaxTotalCascadeDispatches boundary, TagRedactor null fallback to "[redacted]", ThrowOnUnregisteredEvent message, CreateFromContainer(null)
        var reg = new HandlerRegistry();
        var spyBusLogger = new SpyLogger<EventBus>();
        var sp = new BareServiceProvider();
        sp.Add(typeof(FailingCoreHandler), new FailingCoreHandler(new AggregateException(new InvalidOperationException("inner-1"), new InvalidOperationException("inner-2"))));
        reg.Register(typeof(ConcreteCoreEvent), new HandlerDescriptor(typeof(FailingCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((FailingCoreHandler)i).HandleAsync((ConcreteCoreEvent)e, ct)));

        var strictOpts = new EventBusOptions { MaxTotalCascadeDispatches = 1, ThrowOnUnregisteredEvent = true };
        var containerBus = EventBus.CreateFromContainer(reg, sp, strictOpts, null, spyBusLogger);

        Func<Task> unregAct = () => containerBus.PublishAsync(new SecondaryCoreEvent(EventId.New(), DateTimeOffset.UtcNow)).AsTask();
        (await unregAct.Should().ThrowExactlyAsync<EventTypeNotFoundException>()).Which.Message
            .Should().Contain("AddEventHandler").And.Contain("AddGeneratedEventHandlers").And.Contain("ThrowOnUnregisteredEvent = false");

        var originalRedactor = EventBusDiagnostics.TagRedactor;
        try
        {
            EventBusDiagnostics.TagRedactor = static (k, _) => k == "exception.message" ? null : "ok";
            Func<Task> aggFailAct = () => containerBus.PublishAsync(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow)).AsTask();
            await aggFailAct.Should().ThrowAsync<AggregateException>();
            spyBusLogger.Errors.Should().HaveCount(2);
            spyBusLogger.Errors[^1].Should().Contain("[redacted]");
        }
        finally
        {
            EventBusDiagnostics.TagRedactor = originalRedactor;
        }

        // Exact MaxTotalCascadeDispatches boundary (1 succeeds, 2nd nested exceeds limit 1)
        var outerTracker = new RecordingExecutionTracker();
        var busWithNested = new EventBus(new HandlerRegistry(), sp, new EventBusOptions { MaxTotalCascadeDispatches = 1, ThrowOnUnregisteredEvent = false });
        using (EventContext.SetExecutionTracker(outerTracker))
        {
            await busWithNested.PublishAsync(new SecondaryCoreEvent(EventId.New(), DateTimeOffset.UtcNow));
        }

        // 2. InMemoryEventPublisher: MaxReentrancyDepth <= 0, unsubscribe absent, pre-completed skip, EventContext cleared fallback, ConfigureAwait(false), depth restore on error
        var mem = new InMemoryEventPublisher();
        Action zeroDepthAct = () => mem.MaxReentrancyDepth = 0;
        zeroDepthAct.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("value");

        var log = new List<string>();
        var h1 = new AsyncDisposableHandler();
        var hEnv = new CustomScopedTrackerEnvelopeHandler(log);
        mem.Unsubscribe<ConcreteCoreEvent>(h1); // absent event type
        mem.Unsubscribe<ConcreteCoreEvent>(hEnv); // absent event type
        mem.Subscribe<ConcreteCoreEvent>(h1);
        mem.Subscribe<ConcreteCoreEvent>(hEnv);

        var ev = new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow, "mem");
        var memTracker = new RecordingExecutionTracker();
        memTracker.MarkCompleted(ev.Id, typeof(AsyncDisposableHandler));

        var sync = new TrackingSyncContext();
        int posts = await RunWithTrackingSyncAsync(sync, async () =>
        {
            using (EventContext.SetExecutionTracker(memTracker))
            {
                await mem.PublishAsync(ev).ConfigureAwait(false);
            }
        });
        posts.Should().Be(0);
        h1.Handled.Should().Be(0); // skipped because pre-completed
        log.Should().ContainSingle().Which.Should().Be("env:mem");
        memTracker.MarkCount.Should().Be(2);

        // Handler throwing exception must restore _reentrancyDepth in finally
        mem.Subscribe(new FailingCoreHandler(new InvalidOperationException("mem-fail")));
        mem.MaxReentrancyDepth = 1;
        Func<Task> memFailAct = () => mem.PublishAsync(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow)).AsTask();
        await memFailAct.Should().ThrowExactlyAsync<InvalidOperationException>();
        // Publishing again works (reentrancy depth restored to 0)
        mem.Unsubscribe(hEnv);
        mem.Unsubscribe(h1);
        await mem.PublishAsync(new SecondaryCoreEvent(EventId.New(), DateTimeOffset.UtcNow));
    }

    private sealed class YieldingAsyncDisposableHandler : IEventHandler<ConcreteCoreEvent>, IAsyncDisposable
    {
        public static int AsyncDisposeCount;
        public static int HandledCount;

        public async ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
            Interlocked.Increment(ref HandledCount);
        }

        public async ValueTask DisposeAsync()
        {
            await Task.Yield();
            Interlocked.Increment(ref AsyncDisposeCount);
        }
    }

    private sealed class YieldingSyncDisposableHandler : IEventHandler<ConcreteCoreEvent>, IDisposable
    {
        public static int SyncDisposeCount;
        public static int HandledCount;

        public async ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
            Interlocked.Increment(ref HandledCount);
        }

        public void Dispose() => Interlocked.Increment(ref SyncDisposeCount);
    }

    private sealed class YieldingEnvelopeHandler(List<IEventEnvelope<ConcreteCoreEvent>> received) : IEnvelopeEventHandler<ConcreteCoreEvent>
    {
        public async ValueTask HandleAsync(IEventEnvelope<ConcreteCoreEvent> envelope, CancellationToken cancellationToken = default)
        {
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
            received.Add(envelope);
        }
    }

    private sealed class ThrowingEnvelopeHandler(Exception ex) : IEnvelopeEventHandler<ConcreteCoreEvent>
    {
        public ValueTask HandleAsync(IEventEnvelope<ConcreteCoreEvent> envelope, CancellationToken cancellationToken = default) =>
            ValueTask.FromException(ex);
    }

    private sealed class ConcurrencyTrackingHandler(Barrier? barrier, CountdownEvent? activeCounter) : IEventHandler<ConcreteCoreEvent>
    {
        private int _concurrent;
        public int MaxObservedConcurrency { get; private set; }

        public async ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            int cur = Interlocked.Increment(ref _concurrent);
            if (cur > MaxObservedConcurrency)
            {
                MaxObservedConcurrency = cur;
            }

            if (activeCounter is not null)
            {
                activeCounter.Signal();
                activeCounter.Wait(TimeSpan.FromSeconds(2), cancellationToken);
            }
            else if (barrier is not null)
            {
                barrier.SignalAndWait(TimeSpan.FromSeconds(2), cancellationToken);
            }
            else
            {
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
            }

            Interlocked.Decrement(ref _concurrent);
        }
    }

    private sealed class DerivedCoreHandler : IEventHandler<ConcreteCoreEvent>
    {
        public int Calls { get; private set; }
        public ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            Calls++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class InterfaceDecoratorHandler(IEventHandler<ConcreteCoreEvent> inner) : IEventHandler<ConcreteCoreEvent>
    {
        public ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default) =>
            inner.HandleAsync(eventInstance, cancellationToken);
    }

    private sealed class NullPayloadEnvelope(EventId id) : IEventEnvelope<ConcreteCoreEvent>
    {
        public EventId Id => id;
        public EventType Type => EventType.From("test");
        public EventVersion Version => new(1);
        public DateTimeOffset OccurredAt => DateTimeOffset.UtcNow;
        public EventMetadata Metadata => EventMetadata.Empty;
        public ConcreteCoreEvent Payload => null!;
        public object GetPayload() => null!;
    }

    private sealed class SyncDisposableServiceProvider : IServiceProvider, IServiceScopeFactory, IServiceScope, IDisposable
    {
        private readonly Dictionary<Type, Func<object?>> _factories = new();
        public int ScopeCreatedCount { get; private set; }
        public int SyncScopeDisposedCount { get; private set; }

        public void Register(Type serviceType, Func<object?> factory) => _factories[serviceType] = factory;
        public IServiceScope CreateScope()
        {
            ScopeCreatedCount++;
            return this;
        }
        public IServiceProvider ServiceProvider => this;
        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IServiceScopeFactory)) return this;
            return _factories.TryGetValue(serviceType, out var f) ? f() : null;
        }
        public void Dispose() => SyncScopeDisposedCount++;
    }

    [Fact]
    public async Task AdditionalMutationGapCoverage_DiagnosticsDiExecutionAndMemory_KillsRemainingMutants()
    {
        // 1. EventBusOptions, CausationDepthLimitMiddleware, EventPublisherExtensions
        var badBusOpts = new EventBusOptions { MaxTotalCascadeDispatches = 0 };
        Action badOptsAct = () => badBusOpts.Validate();
        badOptsAct.Should().ThrowExactly<InvalidOperationException>().Which.Message.Should().Contain("MaxTotalCascadeDispatches");

        Action badDepthAct = () => _ = new CausationDepthLimitMiddleware(0);
        badDepthAct.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.Message.Should().Contain("Max depth must be greater than zero");

        var depthMw = new CausationDepthLimitMiddleware(1);
        var origEnv = EventEnvelope.Create(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow, "depth"));
        using (EventContext.SetCurrent(origEnv))
        {
            await depthMw.InvokeAsync(origEnv.Payload, static (_, _) => ValueTask.CompletedTask, CancellationToken.None);
            ReferenceEquals(EventContext.Current, origEnv).Should().BeTrue();

            Func<Task> exceedAct = async () =>
            {
                await depthMw.InvokeAsync(origEnv.Payload, async (e, ct) =>
                {
                    await depthMw.InvokeAsync(e, static (_, _) => ValueTask.CompletedTask, ct);
                }, CancellationToken.None);
            };
            (await exceedAct.Should().ThrowExactlyAsync<InvalidOperationException>()).Which.Message
                .Should().Contain("Causation depth limit").And.Contain("Increase CausationDepthLimitMiddleware.MaxDepth");
        }

        Func<Task> nullEnvExt = () => new InMemoryEventPublisher().PublishAsync((EventEnvelope<ConcreteCoreEvent>)null!).AsTask();
        (await nullEnvExt.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");
        Func<Task> nullIEnvExt = () => new InMemoryEventPublisher().PublishAsync((IEventEnvelope<ConcreteCoreEvent>)null!).AsTask();
        (await nullIEnvExt.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");

        // 2. EventBusDiagnostics & EventsDiagnostics (no listeners -> null; tracestate; null metadata; EventId tag; CorrelationId tag; TagRedactor)
        EventBusDiagnostics.StartPublishActivity(origEnv.Payload).Should().BeNull();
        EventsDiagnostics.StartPublishActivity(origEnv.Payload).Should().BeNull();
        EventBusDiagnostics.TryExtractRemoteContext(null, out var nullRemoteCtx).Should().BeFalse();
        nullRemoteCtx.Should().Be(default(ActivityContext));

        var startedBusNames = new List<string>();
        var startedEdTags = new Dictionary<string, object?>();
        using var busOnlyListener = new ActivityListener
        {
            ShouldListenTo = s => s.Name is EventBusDiagnostics.SourceName or EventsDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = a =>
            {
                startedBusNames.Add(a.OperationName);
                foreach (var kv in a.TagObjects) startedEdTags[kv.Key] = kv.Value;
            }
        };
        ActivitySource.AddActivityListener(busOnlyListener);

        var traceId = ActivityTraceId.CreateRandom();
        var spanId = ActivitySpanId.CreateRandom();
        var remoteMeta = new EventMetadataBuilder()
            .WithHeader("traceparent", $"00-{traceId.ToHexString()}-{spanId.ToHexString()}-01")
            .WithHeader("tracestate", "vendor=abc")
            .WithTenantId(TenantId.From("t1"))
            .WithCorrelationId(CorrelationId.From("corr-99"))
            .WithCausationId(CausationId.From("caus-77"))
            .Build();
        var remoteEnv = EventEnvelope.Create(origEnv.Payload, remoteMeta);
        var originalRedactor = EventBusDiagnostics.TagRedactor;
        try
        {
            EventBusDiagnostics.TagRedactor = static (k, v) => k == "tenant.id" ? "[masked]" : v;
            Activity.Current = null;
            using (EventContext.SetCurrent(remoteEnv))
            {
                using var act1 = EventBusDiagnostics.StartPublishActivity(origEnv.Payload);
                act1!.OperationName.Should().Be("EventBus.Publish");
                act1.TraceStateString.Should().Be("vendor=abc");
                act1.GetTagItem("event.id").Should().Be(origEnv.Payload.Id.ToString());
                act1.GetTagItem("tenant.id").Should().Be("[masked]");
            }

            using (var parent = new Activity("p").SetIdFormat(ActivityIdFormat.W3C).Start())
            using (EventContext.SetCurrent(remoteEnv))
            {
                using var act2 = EventBusDiagnostics.StartPublishActivity(origEnv.Payload);
                act2!.OperationName.Should().Be("EventBus.Publish");
            }
        }
        finally
        {
            EventBusDiagnostics.TagRedactor = originalRedactor;
        }

        Activity.Current = null;
        using (var edAct = EventsDiagnostics.StartPublishActivity(origEnv.Payload, remoteMeta))
        {
            edAct!.GetTagItem("messaging.correlation_id").Should().Be("corr-99");
            edAct.GetTagItem("messaging.causation_id").Should().Be("caus-77");
        }
        startedBusNames.Should().Contain("EventBus.Publish");

        // 3. Direct-activation disposal (Sync & Async handlers + Sync scope) & Async ConfigureAwait(false) across Parallel (case 1 & multi) and Sequential
        YieldingAsyncDisposableHandler.AsyncDisposeCount = 0;
        YieldingAsyncDisposableHandler.HandledCount = 0;
        YieldingSyncDisposableHandler.SyncDisposeCount = 0;
        YieldingSyncDisposableHandler.HandledCount = 0;

        var ev = new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow, "exec");
        var dDirectAsync = new HandlerDescriptor(
            typeof(YieldingAsyncDisposableHandler),
            typeof(IEventHandler<ConcreteCoreEvent>),
            static (i, e, ct) => ((YieldingAsyncDisposableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct))
        { AllowDirectActivation = true };
        var dDirectSync = new HandlerDescriptor(
            typeof(YieldingSyncDisposableHandler),
            typeof(IEventHandler<ConcreteCoreEvent>),
            static (i, e, ct) => ((YieldingSyncDisposableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct))
        { AllowDirectActivation = true };

        var syncScopeSp = new SyncDisposableServiceProvider();
        var par = ParallelExecutionStrategy.Instance;
        var seq = SequentialExecutionStrategy.Instance;
        var isolatedOpts = new EventBusOptions { ScopePolicy = HandlerScopePolicy.CreatePerHandler, ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue };

        var syncCtx = new TrackingSyncContext();
        int totalPosts = await RunWithTrackingSyncAsync(syncCtx, async () =>
        {
            // Parallel case 1 with SyncDisposable scope & direct AsyncDisposable + SyncDisposable handlers
            var t1 = new RecordingExecutionTracker();
            using (EventContext.SetExecutionTracker(t1))
            {
                await par.ExecuteAsync([dDirectAsync], ev, syncScopeSp, isolatedOpts, CancellationToken.None).ConfigureAwait(false);
                t1.IsCompleted(ev.Id, typeof(YieldingAsyncDisposableHandler)).Should().BeTrue();
                // Re-running with pre-completed single handler skips
                await par.ExecuteAsync([dDirectAsync], ev, syncScopeSp, isolatedOpts, CancellationToken.None).ConfigureAwait(false);
            }

            var t2 = new RecordingExecutionTracker();
            using (EventContext.SetExecutionTracker(t2))
            {
                await par.ExecuteAsync([dDirectSync], ev, syncScopeSp, isolatedOpts, CancellationToken.None).ConfigureAwait(false);
                t2.IsCompleted(ev.Id, typeof(YieldingSyncDisposableHandler)).Should().BeTrue();
            }

            // Parallel multi with SyncScope + direct async & sync handlers (covers ExecuteSingleHandlerAsync ownsCreatedInstance Sync & Async dispose + Sync scope dispose)
            await par.ExecuteAsync([dDirectAsync, dDirectSync], ev, syncScopeSp, isolatedOpts, CancellationToken.None).ConfigureAwait(false);

            // Sequential with SyncScope + direct async & sync handlers (covers Sequential ownsCreatedInstance Sync & Async dispose + Sync scope dispose)
            await seq.ExecuteAsync([dDirectAsync, dDirectSync], ev, syncScopeSp, isolatedOpts, CancellationToken.None).ConfigureAwait(false);
        });
        totalPosts.Should().Be(0);
        YieldingAsyncDisposableHandler.HandledCount.Should().Be(3);
        YieldingAsyncDisposableHandler.AsyncDisposeCount.Should().Be(3);
        YieldingSyncDisposableHandler.HandledCount.Should().Be(3);
        YieldingSyncDisposableHandler.SyncDisposeCount.Should().Be(3);
        syncScopeSp.SyncScopeDisposedCount.Should().Be(6);

        // MaxDegreeOfParallelism = 1 enforces serial (concurrency == 1) vs = 0 runs truly parallel (Barrier(2) succeeds)
        var max1H1 = new ConcurrencyTrackingHandler(null, null);
        var max1Sp = new BareServiceProvider();
        max1Sp.Add(typeof(ConcurrencyTrackingHandler), max1H1);
        var dMax1 = new HandlerDescriptor(typeof(ConcurrencyTrackingHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((ConcurrencyTrackingHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        await par.ExecuteAsync([dMax1, dMax1], ev, max1Sp, new EventBusOptions { MaxDegreeOfParallelism = 1, ScopePolicy = HandlerScopePolicy.Auto }, CancellationToken.None);
        max1H1.MaxObservedConcurrency.Should().Be(1);

        int enumCallCount = 0;
        // Use HandlerResolutionHelper via Enumerable fallback & fallbackCache reuse
        var dBase1 = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((IEventHandler<ConcreteCoreEvent>)i).HandleAsync((ConcreteCoreEvent)e, ct));
        var derivedInst = new DerivedCoreHandler();
        var enumOnlySp = new SyncDisposableServiceProvider();
        enumOnlySp.Register(typeof(IEnumerable<IEventHandler<ConcreteCoreEvent>>), () =>
        {
            enumCallCount++;
            return new IEventHandler<ConcreteCoreEvent>[] { derivedInst };
        });
        // Re-check fallbackCache populated on first descriptor and reused on second (sequential scopeFactory == null & count == 2)
        await seq.ExecuteAsync([dBase1, dBase1], ev, enumOnlySp, new EventBusOptions { ScopePolicy = HandlerScopePolicy.ReuseAmbientScope }, CancellationToken.None);
        derivedInst.Calls.Should().Be(2);
        enumCallCount.Should().Be(1);

        // Assignable base handler resolution (descriptor HandlerType is object/interface implemented by DerivedCoreHandler)
        var dAssign = new HandlerDescriptor(typeof(IEventHandler<ConcreteCoreEvent>), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((IEventHandler<ConcreteCoreEvent>)i).HandleAsync((ConcreteCoreEvent)e, ct));
        await seq.ExecuteAsync([dAssign], ev, enumOnlySp, new EventBusOptions { ScopePolicy = HandlerScopePolicy.ReuseAmbientScope }, CancellationToken.None);
        derivedInst.Calls.Should().Be(3);

        // Parallel MaxDegreeOfParallelism = 0 runs concurrently (Barrier(2) unblocks without timeout)
        using var barrier = new Barrier(2);
        using var barrierCts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var parH1 = new ConcurrencyTrackingHandler(barrier, null);
        var parBarrierSp = new BareServiceProvider();
        var dPar1 = new HandlerDescriptor(typeof(ConcurrencyTrackingHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((ConcurrencyTrackingHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        parBarrierSp.Add(typeof(ConcurrencyTrackingHandler), parH1);
        await par.ExecuteAsync([dPar1, dPar1], ev, parBarrierSp, new EventBusOptions { MaxDegreeOfParallelism = 0, ScopePolicy = HandlerScopePolicy.Auto }, barrierCts.Token);

        // Parallel FailFast unwraps single-element AggregateException in FailFastState & keeps PrimaryFailure of first failing handler
        var slowCancellable = new SlowCancellableHandler();
        var dAggThrow = new HandlerDescriptor(typeof(FailingCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) =>
            throw new AggregateException(new InvalidOperationException("single-agg-unwrapped")));
        var dSlowCancel = new HandlerDescriptor(typeof(SlowCancellableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) =>
            ((SlowCancellableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        var ffSp = new BareServiceProvider();
        ffSp.Add(typeof(FailingCoreHandler), new FailingCoreHandler(new InvalidOperationException("unused")));
        ffSp.Add(typeof(SlowCancellableHandler), slowCancellable);
        Func<Task> ffAggAct = () => par.ExecuteAsync([dAggThrow, dSlowCancel], ev, ffSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.FailFast }, CancellationToken.None).AsTask();
        (await ffAggAct.Should().ThrowExactlyAsync<InvalidOperationException>()).Which.Message.Should().Be("single-agg-unwrapped");
        slowCancellable.WasCancelled.Should().BeTrue();

        // 4. HandlerRegistry polymorphic deduplication (same HandlerType, different ServiceTypes), null checks, unrelated non-empty miss
        var reg = new HandlerRegistry();
        Action regNullGet = () => reg.GetHandlers(null!);
        Action regNullHas = () => reg.HasHandlers(null!);
        regNullGet.Should().ThrowExactly<ArgumentNullException>();
        regNullHas.Should().ThrowExactly<ArgumentNullException>();
        reg.GetHandlers(typeof(ConcreteCoreEvent)).Should().BeEmpty();

        reg.Register(typeof(SecondaryCoreEvent), new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<SecondaryCoreEvent>), static (_, _, _) => ValueTask.CompletedTask));
        reg.GetHandlers(typeof(ConcreteCoreEvent)).Should().BeEmpty();

        var dExact = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) => ValueTask.CompletedTask);
        var dBaseEnv = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEnvelopeEventHandler<IPolyBaseEvent>), static (_, _, _) => ValueTask.CompletedTask);
        var dBaseDup = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) => ValueTask.CompletedTask);
        reg.Register(typeof(ConcreteCoreEvent), dExact);
        reg.Register(typeof(IPolyBaseEvent), dBaseEnv);
        reg.Register(typeof(IPolyBaseEvent), dBaseDup);
        // Same HandlerType with different ServiceType IS kept (2), exact duplicate (HandlerType+ServiceType) IS skipped!
        reg.GetHandlers(typeof(ConcreteCoreEvent)).Should().HaveCount(2);

        // 5. DI ServiceCollectionExtensions (concrete pre-reg, ImplType decorator, ImplInstance decorator, MiddlewareRegistrationProbe, ResolveOrCreateEnvelope reuse, singleton safety exact messages)
        foreach (var badMwAction in new Action[]
        {
            () => new ServiceCollection().AddEventMiddleware<MutableFieldMiddleware>(ServiceLifetime.Singleton),
            () => new ServiceCollection().AddEventMiddleware<UnsafeArrayMiddleware>(ServiceLifetime.Singleton)
        })
        {
            var ex = badMwAction.Should().ThrowExactly<InvalidOperationException>().Which;
            if (ex.Message.Contains("mutable instance field", StringComparison.Ordinal))
            {
                ex.Message.Should().Contain("shared across all concurrent event dispatches")
                    .And.Contain("or make the field readonly/AsyncLocal<T>.");
            }
            else
            {
                ex.Message.Should().Contain("non-thread-safe mutable collection")
                    .And.Contain("Use ConcurrentDictionary, ImmutableCollections");
            }
        }

        // Invalid EventBusOptions inside AddEventBus throws immediately
        Action badAddEventBus = () => new ServiceCollection().AddEventBus(o => { o.ExecutionMode = EventExecutionMode.Parallel; o.ScopePolicy = HandlerScopePolicy.ReuseAmbientScope; });
        badAddEventBus.Should().ThrowExactly<InvalidOperationException>();

        // Pre-registered concrete handler disables AllowDirectActivation; ImplType non-handler acts as decorator; no-middleware path uses Array.Empty
        var di1 = new ServiceCollection();
        di1.AddScoped<DerivedCoreHandler>();
        di1.AddEventBus();
        di1.AddEventHandler<ConcreteCoreEvent, DerivedCoreHandler>();
        di1.AddScoped<IEventHandler<ConcreteCoreEvent>>(sp => new InterfaceDecoratorHandler(new DerivedCoreHandler()));
        using (var sp1 = di1.BuildServiceProvider())
        {
            var reg1 = sp1.GetRequiredService<IHandlerRegistry>();
            var desc1 = reg1.GetHandlers(typeof(ConcreteCoreEvent)).Single();
            desc1.AllowDirectActivation.Should().BeFalse();
            desc1.DecoratedServiceIndex.Should().Be(0);
            var bus1 = sp1.GetRequiredService<IEventBus>();
            await bus1.PublishAsync(ev);
        }

        // ImplementationType & ImplementationInstance decorators + AddEnvelopeEventHandler ResolveOrCreateEnvelope when matching envelope is current
        var di2 = new ServiceCollection();
        var capturedEnvs = new List<IEventEnvelope<ConcreteCoreEvent>>();
        di2.AddSingleton(capturedEnvs);
        di2.AddEventBus();
        di2.AddSingleton<IEventHandler<ConcreteCoreEvent>>(new DerivedCoreHandler()); // ImplInstance NOT in knownHandlers
        di2.AddScoped<IEventHandler<ConcreteCoreEvent>, InterfaceDecoratorHandler>(); // ImplType NOT in knownHandlers
        di2.AddEnvelopeEventHandler<ConcreteCoreEvent, YieldingEnvelopeHandler>();
        using (var sp2 = di2.BuildServiceProvider())
        {
            sp2.GetServices<IEnvelopeEventHandler<ConcreteCoreEvent>>().Should().ContainSingle();
            var matchingOuter = EventEnvelope.Create(ev, EventMetadata.Empty);
            var bus2 = sp2.GetRequiredService<IEventBus>();
            var envHandlerDesc = sp2.GetRequiredService<IHandlerRegistry>().GetHandlers(typeof(ConcreteCoreEvent))
                .Single(d => d.ServiceType == typeof(IEnvelopeEventHandler<ConcreteCoreEvent>));
            using (EventContext.SetCurrent(matchingOuter))
            {
                await envHandlerDesc.Invoker(new YieldingEnvelopeHandler(capturedEnvs), ev, CancellationToken.None);
            }
            ReferenceEquals(capturedEnvs.Single(), matchingOuter).Should().BeTrue();
        }

        // EventBus: constructor validates options; middlewareFactory invocation; null guards; AggregateException "; " log; outer ExecutionTracker skip & completion
        Action badBusCtor = () => _ = new EventBus(new HandlerRegistry(), new BareServiceProvider(), new EventBusOptions { MaxReentrancyDepth = 0 });
        badBusCtor.Should().ThrowExactly<InvalidOperationException>();

        int mwFactoryCalls = 0;
        var spyLog = new SpyLogger<EventBus>();
        var busReg = new HandlerRegistry();
        var busSp = new BareServiceProvider();
        var asyncH = new YieldingAsyncDisposableHandler();
        busSp.Add(typeof(YieldingAsyncDisposableHandler), asyncH);
        busReg.Register(typeof(ConcreteCoreEvent), new HandlerDescriptor(typeof(YieldingAsyncDisposableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((YieldingAsyncDisposableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct)));

        var containerBus = EventBus.CreateFromContainer(busReg, busSp, new EventBusOptions(), () => { mwFactoryCalls++; return []; }, spyLog);
        Func<Task> nullPubBus = () => containerBus.PublishAsync((ConcreteCoreEvent)null!).AsTask();
        (await nullPubBus.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("eventInstance");
        Func<Task> nullEnvBus = () => containerBus.PublishEnvelopeAsync<ConcreteCoreEvent>(null!).AsTask();
        (await nullEnvBus.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");
        Func<Task> nullPayloadBus = () => containerBus.PublishEnvelopeAsync(new NullPayloadEnvelope(EventId.New())).AsTask();
        (await nullPayloadBus.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");

        var busTracker = new RecordingExecutionTracker();
        int busSyncPosts = await RunWithTrackingSyncAsync(syncCtx, async () =>
        {
            using (EventContext.SetExecutionTracker(busTracker))
            {
                await containerBus.PublishAsync(ev).ConfigureAwait(false);
                // Re-publish same ev -> outer tracker IsCompleted skips handler!
                await containerBus.PublishAsync(ev).ConfigureAwait(false);
            }
        });
        busSyncPosts.Should().Be(0);
        mwFactoryCalls.Should().Be(1);
        busTracker.MarkCount.Should().Be(1);

        var aggFailReg = new HandlerRegistry();
        var aggFailSp = new BareServiceProvider();
        aggFailSp.Add(typeof(FailingCoreHandler), new FailingCoreHandler(new AggregateException(new InvalidOperationException("first-m"), new InvalidOperationException("second-m"))));
        aggFailReg.Register(typeof(ConcreteCoreEvent), new HandlerDescriptor(typeof(FailingCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((FailingCoreHandler)i).HandleAsync((ConcreteCoreEvent)e, ct)));
        var errBus = new EventBus(aggFailReg, aggFailSp, new EventBusOptions(), null, spyLog);
        Func<Task> errBusAct = () => errBus.PublishAsync(ev).AsTask();
        await errBusAct.Should().ThrowAsync<AggregateException>();
        spyLog.Errors.Should().ContainSingle().Which.Should().Contain("first-m; second-m");

        // 6. InMemoryEventPublisher remaining mutants (null guards, message text, EnvelopeHandler metrics & ConfigureAwait & MarkCompleted, failure metrics)
        var mem = new InMemoryEventPublisher();
        Action zeroDepthMsg = () => mem.MaxReentrancyDepth = 0;
        zeroDepthMsg.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.Message.Should().Contain("MaxReentrancyDepth must be greater than zero.");
        Action nullUnsubEnv = () => mem.Unsubscribe<ConcreteCoreEvent>((IEnvelopeEventHandler<ConcreteCoreEvent>)null!);
        nullUnsubEnv.Should().ThrowExactly<ArgumentNullException>();
        Func<Task> memNullEnv = () => mem.PublishEnvelopeAsync<ConcreteCoreEvent>(null!).AsTask();
        (await memNullEnv.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");
        Func<Task> memNullPayload = () => mem.PublishEnvelopeAsync(new NullPayloadEnvelope(EventId.New())).AsTask();
        (await memNullPayload.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");

        var recordedStatuses = new List<bool>();
        using var edMeterListener = new MeterListener();
        edMeterListener.InstrumentPublished = (inst, listener) =>
        {
            if (inst.Meter.Name == EventsDiagnostics.SourceName) listener.EnableMeasurementEvents(inst);
        };
        edMeterListener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            foreach (var kv in tags)
            {
                if (kv.Key == "event.success" && kv.Value is bool b) recordedStatuses.Add(b);
            }
        });
        edMeterListener.Start();

        var memEnvs = new List<IEventEnvelope<ConcreteCoreEvent>>();
        var memEnvHandler = new YieldingEnvelopeHandler(memEnvs);
        mem.Subscribe<ConcreteCoreEvent>(memEnvHandler);
        var memTracker2 = new RecordingExecutionTracker();
        int memPosts = await RunWithTrackingSyncAsync(syncCtx, async () =>
        {
            using (EventContext.SetExecutionTracker(memTracker2))
            {
                await mem.PublishAsync(ev).ConfigureAwait(false);
            }
        });
        memPosts.Should().Be(0);
        memTracker2.IsCompleted(ev.Id, typeof(YieldingEnvelopeHandler)).Should().BeTrue();
        mem.Unsubscribe(memEnvHandler);

        mem.Subscribe<ConcreteCoreEvent>(new ThrowingEnvelopeHandler(new InvalidOperationException("env-boom")));
        Func<Task> memEnvFail = () => mem.PublishAsync(ev).AsTask();
        await memEnvFail.Should().ThrowExactlyAsync<InvalidOperationException>();
        recordedStatuses.Should().Contain(true).And.Contain(false);
    }

    private sealed class AsyncLocalOnlyMiddleware : IEventMiddleware
    {
        private AsyncLocal<int>? _depth;

        public ValueTask InvokeAsync<TEvent>(TEvent eventInstance, EventMiddlewareDelegate<TEvent> nextHandler, CancellationToken cancellationToken)
            where TEvent : IEvent
        {
            _depth ??= new AsyncLocal<int>();
            _depth.Value++;
            return nextHandler(eventInstance, cancellationToken);
        }
    }

    private sealed class SpyNoThrowPublisher : IEventPublisher
    {
        public int PublishEnvelopeCalls { get; private set; }
        public ValueTask PublishAsync<TEvent>(TEvent eventInstance, CancellationToken cancellationToken = default) where TEvent : IEvent =>
            ValueTask.CompletedTask;
        public ValueTask PublishEnvelopeAsync<TEvent>(IEventEnvelope<TEvent> envelope, CancellationToken cancellationToken = default) where TEvent : IEvent
        {
            PublishEnvelopeCalls++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ScopedCounterHandler : IEventHandler<ConcreteCoreEvent>
    {
        public Guid InstanceId { get; } = Guid.NewGuid();
        public ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }

    [Fact]
    public async Task FinalMutationGapSweep_KillsRemainingCoreMutants()
    {
        var ev = new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow, "sweep");
        var par = ParallelExecutionStrategy.Instance;
        var seq = SequentialExecutionStrategy.Instance;

        // 1. Separate single-await RunWithTrackingSyncAsync calls so SynchronizationContext.Current stays non-null for every awaited strategy/bus/publisher!
        YieldingAsyncDisposableHandler.AsyncDisposeCount = 0;
        YieldingSyncDisposableHandler.SyncDisposeCount = 0;
        var syncScopeSp = new SyncDisposableServiceProvider();
        var asyncScopeSp = new AsyncDisposableServiceProvider();
        var dDirectAsync = new HandlerDescriptor(typeof(YieldingAsyncDisposableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((YieldingAsyncDisposableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct)) { AllowDirectActivation = true };
        var dDirectSync = new HandlerDescriptor(typeof(YieldingSyncDisposableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((YieldingSyncDisposableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct)) { AllowDirectActivation = true };
        var isolatedOpts = new EventBusOptions { ScopePolicy = HandlerScopePolicy.CreatePerHandler, ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue };

        var s1 = new TrackingSyncContext();
        (await RunWithTrackingSyncAsync(s1, () => par.ExecuteAsync([dDirectAsync], ev, asyncScopeSp, isolatedOpts, CancellationToken.None).AsTask())).Should().Be(0);
        var s2 = new TrackingSyncContext();
        (await RunWithTrackingSyncAsync(s2, () => par.ExecuteAsync([dDirectAsync, dDirectSync], ev, asyncScopeSp, isolatedOpts, CancellationToken.None).AsTask())).Should().Be(0);
        var s3 = new TrackingSyncContext();
        (await RunWithTrackingSyncAsync(s3, () => seq.ExecuteAsync([dDirectAsync, dDirectSync], ev, asyncScopeSp, isolatedOpts, CancellationToken.None).AsTask())).Should().Be(0);
        var s4 = new TrackingSyncContext();
        var busH = new YieldingAsyncDisposableHandler();
        var busSp = new BareServiceProvider();
        busSp.Add(typeof(YieldingAsyncDisposableHandler), busH);
        var busReg = new HandlerRegistry();
        busReg.Register(typeof(ConcreteCoreEvent), new HandlerDescriptor(typeof(YieldingAsyncDisposableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((YieldingAsyncDisposableHandler)i).HandleAsync((ConcreteCoreEvent)e, ct)));
        var plainBus = new EventBus(busReg, busSp, new EventBusOptions());
        (await RunWithTrackingSyncAsync(s4, () => plainBus.PublishAsync(ev).AsTask())).Should().Be(0);

        // Throttle WaitAsync ConfigureAwait(false) when throttler contends (MaxDegreeOfParallelism = 1, yielding handlers)
        var s5 = new TrackingSyncContext();
        (await RunWithTrackingSyncAsync(s5, () => par.ExecuteAsync([dDirectAsync, dDirectSync], ev, syncScopeSp, new EventBusOptions { ScopePolicy = HandlerScopePolicy.CreatePerHandler, MaxDegreeOfParallelism = 1 }, CancellationToken.None).AsTask())).Should().Be(0);

        // 2. ownsCreatedInstance MUST be false when DI owns the handler (Parallel single, Parallel multi, Sequential)
        YieldingSyncDisposableHandler.SyncDisposeCount = 0;
        YieldingAsyncDisposableHandler.AsyncDisposeCount = 0;
        var ownedByDiSp = new SyncDisposableServiceProvider();
        var diSyncH = new YieldingSyncDisposableHandler();
        var diAsyncH = new YieldingAsyncDisposableHandler();
        ownedByDiSp.Register(typeof(YieldingSyncDisposableHandler), () => diSyncH);
        ownedByDiSp.Register(typeof(YieldingAsyncDisposableHandler), () => diAsyncH);
        await par.ExecuteAsync([dDirectSync], ev, ownedByDiSp, isolatedOpts, CancellationToken.None);
        await par.ExecuteAsync([dDirectSync, dDirectAsync], ev, ownedByDiSp, isolatedOpts, CancellationToken.None);
        await seq.ExecuteAsync([dDirectSync, dDirectAsync], ev, ownedByDiSp, isolatedOpts, CancellationToken.None);
        YieldingSyncDisposableHandler.SyncDisposeCount.Should().Be(0);
        YieldingAsyncDisposableHandler.AsyncDisposeCount.Should().Be(0);

        // 3. Parallel multi pre-completed skip on REAL registered handler; FailFast PrimaryFailure where 2nd task throws FIRST!
        var trackerSkip = new RecordingExecutionTracker();
        trackerSkip.MarkCompleted(ev.Id, typeof(DerivedCoreHandler));
        var realHandler = new DerivedCoreHandler();
        var skipSp = new BareServiceProvider();
        skipSp.Add(typeof(DerivedCoreHandler), realHandler);
        var dReal = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((DerivedCoreHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        var dReal2 = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) => ValueTask.CompletedTask);
        using (EventContext.SetExecutionTracker(trackerSkip))
        {
            await par.ExecuteAsync([dReal, dReal2], ev, skipSp, new EventBusOptions { ScopePolicy = HandlerScopePolicy.Auto }, CancellationToken.None);
        }
        realHandler.Calls.Should().Be(0);

        var dSlowFail = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static async (_, _, _) =>
        {
            await Task.Delay(30, CancellationToken.None).ConfigureAwait(false);
            throw new InvalidOperationException("second-slow");
        });
        var dFastPrimary = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) =>
            throw new InvalidOperationException("first-fast"));
        Func<Task> ffOrderAct = () => par.ExecuteAsync([dSlowFail, dFastPrimary], ev, skipSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.FailFast, ScopePolicy = HandlerScopePolicy.Auto }, CancellationToken.None).AsTask();
        (await ffOrderAct.Should().ThrowExactlyAsync<InvalidOperationException>()).Which.Message.Should().Be("first-fast");

        // 4. Parallel mixed OCE vs non-OCE faulted tasks (All vs Any check: new OperationCanceledException() faults task so exceptions contains OCE + IOE)
        using var mixCts = new CancellationTokenSource();
        var dFaultOce = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static async (_, _, _) =>
        {
            await Task.Delay(10, CancellationToken.None).ConfigureAwait(false);
            throw new OperationCanceledException("fault-oce");
        });
        var dFaultIoe = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static async (_, _, _) =>
        {
            await Task.Delay(25, CancellationToken.None).ConfigureAwait(false);
            throw new InvalidOperationException("non-oce");
        });
        var mixTask = par.ExecuteAsync([dFaultOce, dFaultIoe], ev, skipSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue, ScopePolicy = HandlerScopePolicy.Auto }, mixCts.Token).AsTask();
        await mixCts.CancelAsync();
        Func<Task> mixAct = () => mixTask;
        await mixAct.Should().ThrowExactlyAsync<EventDispatchException>();

        // Parallel scopeFactory == null + AllowDirectActivation = true must NOT direct-activate (isIsolatedScope: false) -> resolves via Enumerable fallback
        var parIsoFalseSp = new BareServiceProvider();
        var parEnumHandler = new DerivedCoreHandler();
        parIsoFalseSp.Add(typeof(IEnumerable<IEventHandler<ConcreteCoreEvent>>), new IEventHandler<ConcreteCoreEvent>[] { parEnumHandler });
        var dDirectFallback = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((IEventHandler<ConcreteCoreEvent>)i).HandleAsync((ConcreteCoreEvent)e, ct)) { AllowDirectActivation = true };
        await par.ExecuteAsync([dDirectFallback, dDirectFallback], ev, parIsoFalseSp, new EventBusOptions { ScopePolicy = HandlerScopePolicy.Auto }, CancellationToken.None);
        parEnumHandler.Calls.Should().Be(2);

        // 5. Sequential: pre-cancelled empty handlers; OperationCanceledException inside AggregateAndContinue throws OCE; CreatePerHandler does NOT share fallbackCache across scopes
        using var canceledCts = new CancellationTokenSource();
        await canceledCts.CancelAsync();
        Func<Task> seqEmptyCanceled = () => seq.ExecuteAsync<ConcreteCoreEvent>([], ev, skipSp, new EventBusOptions(), canceledCts.Token).AsTask();
        await seqEmptyCanceled.Should().ThrowExactlyAsync<OperationCanceledException>();

        var dCancelStep = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static async (_, _, ct) =>
        {
            await Task.Delay(50, ct).ConfigureAwait(false);
        });
        Func<Task> seqOceAgg = () => seq.ExecuteAsync([dCancelStep], ev, skipSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue }, canceledCts.Token).AsTask();
        await seqOceAgg.Should().ThrowExactlyAsync<OperationCanceledException>();

        var seenIds = new List<Guid>();
        var isolatedSvc = new ServiceCollection();
        isolatedSvc.AddScoped<IEventHandler<ConcreteCoreEvent>, ScopedCounterHandler>();
        using var isolatedSp = isolatedSvc.BuildServiceProvider();
        var dScoped = new HandlerDescriptor(typeof(ScopedCounterHandler), typeof(IEventHandler<ConcreteCoreEvent>), (i, _, _) =>
        {
            seenIds.Add(((ScopedCounterHandler)i).InstanceId);
            return ValueTask.CompletedTask;
        });
        await seq.ExecuteAsync([dScoped, dScoped], ev, isolatedSp, isolatedOpts, CancellationToken.None);
        seenIds.Should().HaveCount(2);
        seenIds[0].Should().NotBe(seenIds[1]);

        // 6. HandlerRegistry & EventBusOptions & EventPublisherExtensions & EventBusDiagnostics
        var reg2 = new HandlerRegistry();
        reg2.Register(typeof(ConcreteCoreEvent), new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) => ValueTask.CompletedTask));
        reg2.Register(typeof(IPolyBaseEvent), new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEnvelopeEventHandler<IPolyBaseEvent>), static (_, _, _) => ValueTask.CompletedTask));
        reg2.GetHandlers(typeof(ConcreteCoreEvent)).Should().Contain(d => d.ServiceType == typeof(IEnvelopeEventHandler<IPolyBaseEvent>));

        var badParOpts = new EventBusOptions { ExecutionMode = EventExecutionMode.Parallel, ScopePolicy = HandlerScopePolicy.ReuseAmbientScope };
        Action badParAct = () => badParOpts.Validate();
        badParAct.Should().ThrowExactly<InvalidOperationException>().Which.Message.Should().Contain("risk corrupting non-thread-safe dependencies");

        var spyPub = new SpyNoThrowPublisher();
        Func<Task> spyExt1 = () => ((IEventPublisher)spyPub).PublishAsync((EventEnvelope<ConcreteCoreEvent>)null!).AsTask();
        (await spyExt1.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");
        Func<Task> spyExt2 = () => ((IEventPublisher)spyPub).PublishAsync((IEventEnvelope<ConcreteCoreEvent>)null!).AsTask();
        (await spyExt2.Should().ThrowExactlyAsync<ArgumentNullException>()).Which.ParamName.Should().Be("envelope");
        spyPub.PublishEnvelopeCalls.Should().Be(0);

        // EventBusDiagnostics: Redactor returning null omits tag (activity tag null)
        var origRedactor = EventBusDiagnostics.TagRedactor;
        try
        {
            using var diagListener = new ActivityListener
            {
                ShouldListenTo = s => s.Name == EventBusDiagnostics.SourceName,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
            };
            ActivitySource.AddActivityListener(diagListener);
            EventBusDiagnostics.TagRedactor = static (k, v) => k == "tenant.id" ? null : v;
            var metaTenant = new EventMetadataBuilder().WithTenantId(TenantId.From("secret")).Build();
            using (EventContext.SetCurrent(EventEnvelope.Create(ev, metaTenant)))
            {
                using var a = EventBusDiagnostics.StartPublishActivity(ev);
                a!.GetTagItem("tenant.id").Should().BeNull();
            }
        }
        finally
        {
            EventBusDiagnostics.TagRedactor = origRedactor;
        }

        // 7. DI EventBusServiceCollectionExtensions complete matrix
        new ServiceCollection().AddEventMiddleware<AsyncLocalOnlyMiddleware>(ServiceLifetime.Singleton);

        // No decorator + No middleware
        var diClean = new ServiceCollection();
        diClean.AddEventBus();
        diClean.AddEventHandler<ConcreteCoreEvent, DerivedCoreHandler>();
        using (var spClean = diClean.BuildServiceProvider())
        {
            var probeType = diClean.Single(sd => sd.ServiceType.Name.Contains("MiddlewareRegistrationProbe", StringComparison.Ordinal)).ServiceType;
            probeType.GetProperty("HasMiddlewares")!.GetValue(spClean.GetRequiredService(probeType)).Should().Be(false);
            spClean.GetRequiredService<IHandlerRegistry>().GetHandlers(typeof(ConcreteCoreEvent)).Single().DecoratedServiceIndex.Should().Be(-1);
        }

        // Direct ServiceCollection without concrete DerivedCoreHandler -> AllowDirectActivation = true & ServiceEnumerableResolver invoked
        var diDirectToken = new ServiceCollection();
        diDirectToken.AddEventBus();
        diDirectToken.AddScoped<IEventHandler<ConcreteCoreEvent>, DerivedCoreHandler>();
        var rawDesc = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((IEventHandler<ConcreteCoreEvent>)i).HandleAsync((ConcreteCoreEvent)e, ct))
        {
            ServiceEnumerableResolver = static sp => sp.GetServices<IEventHandler<ConcreteCoreEvent>>()
        };
        diDirectToken.AddSingleton(new HandlerRegistrationToken(typeof(ConcreteCoreEvent), rawDesc));
        using (var spDirectToken = diDirectToken.BuildServiceProvider())
        {
            var d = spDirectToken.GetRequiredService<IHandlerRegistry>().GetHandlers(typeof(ConcreteCoreEvent)).Single();
            d.AllowDirectActivation.Should().BeTrue();
        }

        // 2 Handlers + ImplType decorator ONLY (no factory/instance) -> ordinal 0, ordinal 1, and extra token >= count
        var diImplTypeOnly = new ServiceCollection();
        diImplTypeOnly.AddEventBus();
        diImplTypeOnly.AddEventMiddleware<AsyncLocalOnlyMiddleware>();
        diImplTypeOnly.AddEventHandler<ConcreteCoreEvent, DerivedCoreHandler>();
        diImplTypeOnly.AddEventHandler<ConcreteCoreEvent, YieldingSyncDisposableHandler>();
        diImplTypeOnly.AddScoped<IEventHandler<ConcreteCoreEvent>, InterfaceDecoratorHandler>(); // ImplType decorator ONLY
        using (var spImplType = diImplTypeOnly.BuildServiceProvider())
        {
            var probeType = diImplTypeOnly.Single(sd => sd.ServiceType.Name.Contains("MiddlewareRegistrationProbe", StringComparison.Ordinal)).ServiceType;
            probeType.GetProperty("HasMiddlewares")!.GetValue(spImplType.GetRequiredService(probeType)).Should().Be(true);
            var list = spImplType.GetRequiredService<IHandlerRegistry>().GetHandlers(typeof(ConcreteCoreEvent));
            list[0].DecoratedServiceIndex.Should().Be(0);
            list[1].DecoratedServiceIndex.Should().Be(1);
        }

        // ImplInstance decorator ONLY
        var diImplInstOnly = new ServiceCollection();
        diImplInstOnly.AddEventBus();
        diImplInstOnly.AddEventHandler<ConcreteCoreEvent, DerivedCoreHandler>();
        diImplInstOnly.AddSingleton<IEventHandler<ConcreteCoreEvent>>(new InterfaceDecoratorHandler(new DerivedCoreHandler()));
        using (var spImplInst = diImplInstOnly.BuildServiceProvider())
        {
            spImplInst.GetRequiredService<IHandlerRegistry>().GetHandlers(typeof(ConcreteCoreEvent)).Single().DecoratedServiceIndex.Should().Be(0);
        }

        // Known ImplementationType registered as IEventHandler directly (no foreign decorator!) -> DecoratedServiceIndex MUST be -1
        var diKnownOnly = new ServiceCollection();
        diKnownOnly.AddEventBus();
        diKnownOnly.AddEventHandler<ConcreteCoreEvent, DerivedCoreHandler>();
        diKnownOnly.AddScoped<IEventHandler<ConcreteCoreEvent>, DerivedCoreHandler>();
        using (var spKnown = diKnownOnly.BuildServiceProvider())
        {
            spKnown.GetRequiredService<IHandlerRegistry>().GetHandlers(typeof(ConcreteCoreEvent)).Single().DecoratedServiceIndex.Should().Be(-1);
        }

        // Extra token beyond interfaceDescriptors.Count -> DecoratedServiceIndex must stay -1 (kills currentOrdinal <= interfaceDescriptors.Count)
        var diBoundary = new ServiceCollection();
        diBoundary.AddEventBus();
        diBoundary.AddScoped<IEventHandler<ConcreteCoreEvent>, InterfaceDecoratorHandler>();
        var bDesc0 = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) => ValueTask.CompletedTask);
        var bDesc1 = new HandlerDescriptor(typeof(YieldingSyncDisposableHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (_, _, _) => ValueTask.CompletedTask);
        diBoundary.AddSingleton(new HandlerRegistrationToken(typeof(ConcreteCoreEvent), bDesc0));
        diBoundary.AddSingleton(new HandlerRegistrationToken(typeof(ConcreteCoreEvent), bDesc1));
        using (var spBound = diBoundary.BuildServiceProvider())
        {
            var boundList = spBound.GetRequiredService<IHandlerRegistry>().GetHandlers(typeof(ConcreteCoreEvent));
            boundList[0].DecoratedServiceIndex.Should().Be(0);
            boundList[1].DecoratedServiceIndex.Should().Be(-1);
        }

        // ServiceEnumerableResolver inside AddEventHandler & AddEnvelopeEventHandler when concrete type descriptor is removed and interface factory exists
        var diEnumRes = new ServiceCollection();
        var envLogs = new List<IEventEnvelope<ConcreteCoreEvent>>();
        diEnumRes.AddSingleton(envLogs);
        diEnumRes.AddEventBus();
        diEnumRes.AddEventHandler<ConcreteCoreEvent, DerivedCoreHandler>();
        diEnumRes.AddEnvelopeEventHandler<ConcreteCoreEvent, YieldingEnvelopeHandler>();
        var toRemove = diEnumRes.Where(sd =>
            sd.ServiceType == typeof(DerivedCoreHandler) ||
            sd.ServiceType == typeof(YieldingEnvelopeHandler) ||
            sd.ServiceType == typeof(IEventHandler<ConcreteCoreEvent>) ||
            sd.ServiceType == typeof(IEnvelopeEventHandler<ConcreteCoreEvent>)).ToList();
        foreach (var rem in toRemove) diEnumRes.Remove(rem);
        diEnumRes.AddScoped<IEventHandler<ConcreteCoreEvent>>(_ => new DerivedCoreHandler());
        diEnumRes.AddScoped<IEnvelopeEventHandler<ConcreteCoreEvent>>(sp => new YieldingEnvelopeHandler(sp.GetRequiredService<List<IEventEnvelope<ConcreteCoreEvent>>>()));
        using (var spEnumRes = diEnumRes.BuildServiceProvider())
        {
            var regEnum = spEnumRes.GetRequiredService<IHandlerRegistry>().GetHandlers(typeof(ConcreteCoreEvent));
            regEnum[0].ServiceEnumerableResolver.Should().NotBeNull();
            regEnum[1].ServiceEnumerableResolver.Should().NotBeNull();
            regEnum[0].ServiceEnumerableResolver!(spEnumRes).Should().NotBeEmpty();
            regEnum[1].ServiceEnumerableResolver!(spEnumRes).Should().NotBeEmpty();
            var busEnum = spEnumRes.GetRequiredService<IEventBus>();
            await busEnum.PublishAsync(ev);
            envLogs.Should().ContainSingle();
        }

        // 8. InMemoryEventPublisher: Unsubscribe(IEnvelopeEventHandler) stops invocation & IEventHandler MarkHandlerCompleted
        var mem = new InMemoryEventPublisher();
        var memEnvs = new List<IEventEnvelope<ConcreteCoreEvent>>();
        var memEnvH = new YieldingEnvelopeHandler(memEnvs);
        var memStdH = new DerivedCoreHandler();
        mem.Subscribe<ConcreteCoreEvent>(memEnvH);
        mem.Subscribe<ConcreteCoreEvent>(memStdH);
        var memTracker = new RecordingExecutionTracker();
        using (EventContext.SetExecutionTracker(memTracker))
        {
            await mem.PublishAsync(ev);
        }
        memEnvs.Should().ContainSingle();
        memTracker.IsCompleted(ev.Id, typeof(DerivedCoreHandler)).Should().BeTrue();
        mem.Unsubscribe(memEnvH);
        await mem.PublishAsync(ev);
        memEnvs.Should().ContainSingle();

        // 9. Exact remaining precision kills:
        // 9a. EventBus pipeline ConfigureAwait(false) when middlewares.Count > 0
        var sMw = new TrackingSyncContext();
        var mwBus = new EventBus(busReg, busSp, new EventBusOptions(), new IEventMiddleware[] { new PassThroughMiddleware() });
        (await RunWithTrackingSyncAsync(sMw, () => mwBus.PublishAsync(ev).AsTask())).Should().Be(0);

        // 9b. Parallel & Sequential DisposeAsync ConfigureAwait(false) with synchronous HandleAsync (keeps SyncCtx alive into finally)
        var yieldScopeSp = new YieldingAsyncScopeProvider();
        var dSyncHandleAsyncDispose = new HandlerDescriptor(
            typeof(SyncHandleYieldingDisposeHandler),
            typeof(IEventHandler<ConcreteCoreEvent>),
            static (i, e, ct) => ((SyncHandleYieldingDisposeHandler)i).HandleAsync((ConcreteCoreEvent)e, ct))
        { AllowDirectActivation = true };

        var sPar1 = new TrackingSyncContext();
        (await RunWithTrackingSyncAsync(sPar1, () => par.ExecuteAsync([dSyncHandleAsyncDispose], ev, yieldScopeSp, isolatedOpts, CancellationToken.None).AsTask())).Should().Be(0);
        var sParMulti = new TrackingSyncContext();
        (await RunWithTrackingSyncAsync(sParMulti, () => par.ExecuteAsync([dSyncHandleAsyncDispose, dSyncHandleAsyncDispose], ev, yieldScopeSp, isolatedOpts, CancellationToken.None).AsTask())).Should().Be(0);
        var sSeqMulti = new TrackingSyncContext();
        (await RunWithTrackingSyncAsync(sSeqMulti, () => seq.ExecuteAsync([dSyncHandleAsyncDispose, dSyncHandleAsyncDispose], ev, yieldScopeSp, isolatedOpts, CancellationToken.None).AsTask())).Should().Be(0);

        // 9c. Parallel MaxDegreeOfParallelism = 2 caps 3 yielding handlers to <= 2 concurrent
        var dop2Handler = new DelayConcurrencyHandler();
        var dop2Sp = new BareServiceProvider();
        dop2Sp.Add(typeof(DelayConcurrencyHandler), dop2Handler);
        var dDop2 = new HandlerDescriptor(typeof(DelayConcurrencyHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((DelayConcurrencyHandler)i).HandleAsync((ConcreteCoreEvent)e, ct));
        await par.ExecuteAsync([dDop2, dDop2, dDop2], ev, dop2Sp, new EventBusOptions { MaxDegreeOfParallelism = 2, ScopePolicy = HandlerScopePolicy.Auto }, CancellationToken.None);
        dop2Handler.MaxObserved.Should().BeLessThanOrEqualTo(2);
        dop2Handler.TotalCalls.Should().Be(3);

        // 9d. Parallel multi MarkHandlerCompleted verified via tracker
        var multiMarkTracker = new RecordingExecutionTracker();
        using (EventContext.SetExecutionTracker(multiMarkTracker))
        {
            await par.ExecuteAsync([dSyncHandleAsyncDispose, dSyncHandleAsyncDispose], ev, yieldScopeSp, isolatedOpts, CancellationToken.None);
        }
        multiMarkTracker.IsCompleted(ev.Id, typeof(SyncHandleYieldingDisposeHandler)).Should().BeTrue();

        // 9e. Sequential OperationCanceledException thrown DURING handler await inside AggregateAndContinue
        using var runtimeCancelCts = new CancellationTokenSource(15);
        var dDelayedCancel = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static async (_, _, ct) =>
        {
            await Task.Delay(500, ct).ConfigureAwait(false);
        });
        Func<Task> runtimeSeqCancel = () => seq.ExecuteAsync([dDelayedCancel], ev, skipSp, new EventBusOptions { ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue }, runtimeCancelCts.Token).AsTask();
        await runtimeSeqCancel.Should().ThrowAsync<OperationCanceledException>();

        // 9f. HandlerResolutionHelper EnumerateServices order: [otherHandler, firstDerived, secondDerived]
        var firstDerived = new DerivedCoreHandler();
        var secondDerived = new DerivedCoreHandler();
        var otherDerived = new InterfaceDecoratorHandler(firstDerived);
        var orderSp = new BareServiceProvider();
        orderSp.Add(typeof(IEnumerable<IEventHandler<ConcreteCoreEvent>>), new IEventHandler<ConcreteCoreEvent>[] { otherDerived, firstDerived, secondDerived });
        var dOrderTarget = new HandlerDescriptor(typeof(DerivedCoreHandler), typeof(IEventHandler<ConcreteCoreEvent>), static (i, e, ct) => ((IEventHandler<ConcreteCoreEvent>)i).HandleAsync((ConcreteCoreEvent)e, ct));
        await seq.ExecuteAsync([dOrderTarget], ev, orderSp, new EventBusOptions(), CancellationToken.None);
        firstDerived.Calls.Should().Be(1);
        secondDerived.Calls.Should().Be(0);
    }

    [Fact]
    public async Task EventBus_ConstructorValidation_NullMiddlewareFactory_And_HandlerRegistryCacheInvalidation_AreEnforced()
    {
        var registry = new HandlerRegistry();
        using var sp = new ServiceCollection().BuildServiceProvider();

        Action invalidCtor = () => _ = new EventBus(registry, sp, new EventBusOptions { MaxReentrancyDepth = 0 });
        invalidCtor.Should().ThrowExactly<InvalidOperationException>()
            .Which.Message.Should().Contain("MaxReentrancyDepth");

        var d1 = new HandlerDescriptor(
            typeof(SyncDisposableHandler),
            typeof(IEventHandler<ConcreteCoreEvent>),
            static (i, e, ct) => ((IEventHandler<ConcreteCoreEvent>)i).HandleAsync((ConcreteCoreEvent)e, ct));
        var d2 = new HandlerDescriptor(
            typeof(AsyncDisposableHandler),
            typeof(IEventHandler<ConcreteCoreEvent>),
            static (i, e, ct) => ((IEventHandler<ConcreteCoreEvent>)i).HandleAsync((ConcreteCoreEvent)e, ct));

        registry.Register(typeof(ConcreteCoreEvent), d1);
        registry.GetHandlers(typeof(ConcreteCoreEvent)).Should().ContainSingle();
        registry.Register(typeof(ConcreteCoreEvent), d1);
        registry.GetHandlers(typeof(ConcreteCoreEvent)).Should().ContainSingle();
        registry.Register(typeof(ConcreteCoreEvent), d2);
        registry.GetHandlers(typeof(ConcreteCoreEvent)).Should().HaveCount(2);

        var polyOnlyRegistry = new HandlerRegistry();
        var baseDesc = new HandlerDescriptor(
            typeof(BaseOnlyHandler),
            typeof(IEventHandler<IPolyBaseEvent>),
            static (i, e, ct) => ((IEventHandler<IPolyBaseEvent>)i).HandleAsync((IPolyBaseEvent)e, ct));
        polyOnlyRegistry.Register(typeof(IPolyBaseEvent), baseDesc);
        polyOnlyRegistry.GetHandlers(typeof(ConcreteCoreEvent)).Should().ContainSingle();
        polyOnlyRegistry.GetHandlers(typeof(SecondaryCoreEvent)).Should().BeEmpty();

        var log = new List<string>();
        var servicesNoMw = new ServiceCollection();
        servicesNoMw.AddSingleton(log);
        servicesNoMw.AddEventBus();
        servicesNoMw.AddEventHandler<IPolyBaseEvent, BaseOnlyHandler>();
        await using var providerNoMw = servicesNoMw.BuildServiceProvider();
        await using var scope = providerNoMw.CreateAsyncScope();
        var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();
        await bus.PublishAsync(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow), CancellationToken.None);
        log.Should().ContainSingle().Which.Should().Be("base-only");

        var nullFactoryBus = EventBus.CreateFromContainer(
            polyOnlyRegistry,
            scope.ServiceProvider,
            new EventBusOptions(),
            middlewareFactory: null,
            logger: null);
        await nullFactoryBus.PublishAsync(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow), CancellationToken.None);
        log.Should().HaveCount(2);

        // 1. HandlerRegistry.HasHandlers(null) direct guard before GetHandlers
        Action nullHasHandlers = () => new HandlerRegistry().HasHandlers(null!);
        var nullHasEx = nullHasHandlers.Should().ThrowExactly<ArgumentNullException>().Which;
        nullHasEx.ParamName.Should().Be("eventType");
        nullHasEx.StackTrace.Should().NotContain(nameof(HandlerRegistry.GetHandlers));

        // 2. Logger EventId.Name contracts across EventBus ("EventDispatchError"), SequentialExecutionStrategy & ParallelExecutionStrategy ("UnresolvedEventHandler")
        var failReg = new HandlerRegistry();
        failReg.Register(
            typeof(ConcreteCoreEvent),
            new HandlerDescriptor(
                typeof(FailingCoreHandler),
                typeof(IEventHandler<ConcreteCoreEvent>),
                static (i, e, ct) => ((IEventHandler<ConcreteCoreEvent>)i).HandleAsync((ConcreteCoreEvent)e, ct)));
        var errLogger = new SpyLogger<EventBus>();
        var failSp = new BareServiceProvider();
        failSp.Add(typeof(IEventHandler<ConcreteCoreEvent>), new FailingCoreHandler(new InvalidOperationException("boom")));
        var errBus = new EventBus(failReg, failSp, new EventBusOptions(), logger: errLogger);
        Func<Task> actFail = async () => await errBus.PublishAsync(new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow));
        await actFail.Should().ThrowExactlyAsync<InvalidOperationException>();
        errLogger.EventNames.Should().Contain("EventDispatchError");

        var missingDesc = new HandlerDescriptor(
            typeof(SyncDisposableHandler),
            typeof(IEventHandler<ConcreteCoreEvent>),
            static (i, e, ct) => ((IEventHandler<ConcreteCoreEvent>)i).HandleAsync((ConcreteCoreEvent)e, ct));
        var seqWarnLogger = new SpyLogger<SequentialExecutionStrategy>();
        var seqSp = new BareServiceProvider();
        seqSp.Add(typeof(ILogger<SequentialExecutionStrategy>), seqWarnLogger);
        await SequentialExecutionStrategy.Instance.ExecuteAsync(
            [missingDesc],
            new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow),
            seqSp,
            new EventBusOptions(),
            CancellationToken.None);
        seqWarnLogger.EventNames.Should().Contain("UnresolvedEventHandler");

        var parWarnLogger = new SpyLogger<ParallelExecutionStrategy>();
        var parSp = new BareServiceProvider();
        parSp.Add(typeof(ILogger<ParallelExecutionStrategy>), parWarnLogger);
        await ParallelExecutionStrategy.Instance.ExecuteAsync(
            [missingDesc],
            new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow),
            parSp,
            new EventBusOptions { ExecutionMode = EventExecutionMode.Parallel, ScopePolicy = HandlerScopePolicy.CreatePerHandler },
            CancellationToken.None);
        parWarnLogger.EventNames.Should().Contain("UnresolvedEventHandler");

        // 3. CausationDepthLimitMiddleware restores ambient EventContext after InvokeAsync (depthScope?.Dispose())
        var depthMw = new CausationDepthLimitMiddleware(maxDepth: 3);
        var baseEv = new ConcreteCoreEvent(EventId.New(), DateTimeOffset.UtcNow);
        var outerEnv = EventEnvelope.Create(baseEv, EventMetadata.Empty);
        using (EventContext.SetCurrent(outerEnv))
        {
            await depthMw.InvokeAsync(baseEv, (_, _) => ValueTask.CompletedTask, CancellationToken.None);
            EventContext.Current.Should().BeSameAs(outerEnv);
            EventContext.Metadata!.TryGetHeader(CausationDepthLimitMiddleware.CausationDepthHeaderName, out _).Should().BeFalse();
        }

        // 4. EventBusDiagnostics.StartPublishActivity suppresses self ActivityLink when Activity.Current.Context == remoteContext
        using var listener = new ActivityListener
        {
            ShouldListenTo = static s => s.Name == EventBusDiagnostics.SourceName || s.Name == "TestParent",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        using var testSource = new ActivitySource("TestParent");
        using (var parentAct = testSource.StartActivity("ParentOp", ActivityKind.Internal))
        {
            parentAct.Should().NotBeNull();
            var sameTraceMeta = new EventMetadataBuilder().WithHeader("traceparent", parentAct!.Id!).Build();
            var sameTraceEnv = EventEnvelope.Create(baseEv, sameTraceMeta);
            using (EventContext.SetCurrent(sameTraceEnv))
            {
                using var pubAct = EventBusDiagnostics.StartPublishActivity(baseEv);
                pubAct.Should().NotBeNull();
                pubAct!.Links.Should().BeEmpty();
            }
        }

        // 5. InMemoryEventPublisher observes updated EventContext.Current envelope mutated synchronously by prior handler
        var inMem = new InMemoryEventPublisher();
        string? observedEnrichedHeader = null;
        inMem.Subscribe(new ContextEnrichingSyncHandler());
        inMem.Subscribe(new CustomHeaderObservingEnvelopeHandler(v => observedEnrichedHeader = v));
        await inMem.PublishAsync(baseEv);
        observedEnrichedHeader.Should().Be("enriched-val");
    }

    private sealed class ContextEnrichingSyncHandler : IEventHandler<ConcreteCoreEvent>
    {
        public ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            var meta = new EventMetadataBuilder().WithHeader("x-enriched", "enriched-val").Build();
            _ = EventContext.SetCurrent(EventEnvelope.Create(eventInstance, meta));
            return ValueTask.CompletedTask;
        }
    }

    private sealed class CustomHeaderObservingEnvelopeHandler(Action<string?> onObserved) : IEnvelopeEventHandler<ConcreteCoreEvent>
    {
        public ValueTask HandleAsync(IEventEnvelope<ConcreteCoreEvent> envelope, CancellationToken cancellationToken = default)
        {
            envelope.Metadata.TryGetHeader("x-enriched", out var val);
            onObserved(val);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class SyncHandleYieldingDisposeHandler : IEventHandler<ConcreteCoreEvent>, IAsyncDisposable
    {
        public ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public async ValueTask DisposeAsync() => await Task.Delay(2, CancellationToken.None).ConfigureAwait(false);
    }

    private sealed class YieldingAsyncScopeProvider : IServiceProvider, IServiceScopeFactory, IServiceScope, IAsyncDisposable
    {
        public IServiceScope CreateScope() => this;
        public IServiceProvider ServiceProvider => this;
        public object? GetService(Type serviceType) => serviceType == typeof(IServiceScopeFactory) ? this : null;
        public async ValueTask DisposeAsync() => await Task.Delay(2, CancellationToken.None).ConfigureAwait(false);
        public void Dispose() { }
    }

    private sealed class DelayConcurrencyHandler : IEventHandler<ConcreteCoreEvent>
    {
        private int _active;
        private int _max;
        private int _total;
        public int MaxObserved => _max;
        public int TotalCalls => _total;

        public async ValueTask HandleAsync(ConcreteCoreEvent eventInstance, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            Interlocked.Increment(ref _total);
            int cur = Interlocked.Increment(ref _active);
            int snapshot;
            while (cur > (snapshot = Volatile.Read(ref _max)))
            {
                Interlocked.CompareExchange(ref _max, cur, snapshot);
            }

            await Task.Delay(20, cancellationToken).ConfigureAwait(false);
            Interlocked.Decrement(ref _active);
        }
    }
}
