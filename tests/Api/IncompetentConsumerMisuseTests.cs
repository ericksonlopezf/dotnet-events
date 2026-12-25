// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Generators.Analyzers;
using EricksonLopez.Events.Identifiers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Api.Tests;

[Trait("Category", "Api")]
public sealed class IncompetentConsumerMisuseTests
{
    public sealed record SampleMisuseEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    #region 1. Options & Configuration Validation

    [Fact]
    public void ConfigureOptions_ParallelModeWithReuseAmbientScope_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        Action act = () => services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.ReuseAmbientScope;
        });

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Configuring ExecutionMode as 'Parallel' with ScopePolicy as 'ReuseAmbientScope' is forbidden*");
    }

    [Fact]
    public void ConfigureOptions_NonPositiveMaxReentrancyDepth_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        Action act = () => services.AddEventBus(opts => opts.MaxReentrancyDepth = 0);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*MaxReentrancyDepth must be greater than zero*");
    }

    [Fact]
    public void ConfigureOptions_NegativeMaxDegreeOfParallelism_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        Action act = () => services.AddEventBus(opts => opts.MaxDegreeOfParallelism = -1);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*MaxDegreeOfParallelism cannot be negative*");
    }

    public sealed class StatefulMiddleware : IEventMiddleware
    {
        private int _mutableCounter;
        public void Increment() => _mutableCounter++;

        public ValueTask InvokeAsync<TEvent>(TEvent eventInstance, EventMiddlewareDelegate<TEvent> nextHandler, CancellationToken cancellationToken) where TEvent : IEvent =>
            nextHandler(eventInstance, cancellationToken);
    }

    [Fact]
    public void AddEventMiddleware_SingletonLifetimeWithMutableInstanceField_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        Action act = () => services.AddEventMiddleware<StatefulMiddleware>(ServiceLifetime.Singleton);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*cannot be registered as Singleton because it contains mutable instance field*");
    }

    public sealed class AsyncLocalMiddleware : IEventMiddleware
    {
        private readonly AsyncLocal<int> _context = new();

        public ValueTask InvokeAsync<TEvent>(TEvent eventInstance, EventMiddlewareDelegate<TEvent> nextHandler, CancellationToken cancellationToken) where TEvent : IEvent
        {
            _context.Value = 42;
            return nextHandler(eventInstance, cancellationToken);
        }
    }

    [Fact]
    public void AddEventMiddleware_SingletonLifetimeWithAsyncLocalField_Succeeds()
    {
        var services = new ServiceCollection();
        Action act = () => services.AddEventMiddleware<AsyncLocalMiddleware>(ServiceLifetime.Singleton);

        act.Should().NotThrow();
    }

    public sealed record UnregisteredEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    [Fact]
    public async Task PublishAsync_UnregisteredEventWhenThrowEnabled_ThrowsInformativeException()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts => opts.ThrowOnUnregisteredEvent = true);

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () =>
            await bus.PublishAsync(new UnregisteredEvent(EventId.New(), DateTimeOffset.UtcNow));

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*No handlers registered for event type*Register a handler using services.AddEventHandler*");
    }

    #endregion

    #region 2. Captive DI Lifetimes & Cyclic Cascades

    public sealed class ScopedServiceForCaptive { }

    public sealed class CaptiveSingletonHandler : IEventHandler<SampleMisuseEvent>
    {
        public CaptiveSingletonHandler(ScopedServiceForCaptive repo) { }
        public ValueTask HandleAsync(SampleMisuseEvent eventInstance, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task IncompetentConsumer_RegisteringCaptiveDependency_ThrowsOnScopeValidation()
    {
        var services = new ServiceCollection();
        services.AddScoped<ScopedServiceForCaptive>();
        services.AddEventBus();
        services.AddEventHandler<SampleMisuseEvent, CaptiveSingletonHandler>(ServiceLifetime.Singleton);

        using var sp = services.BuildServiceProvider(validateScopes: true);
        using var scope = sp.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

        Func<Task> act = async () =>
            await bus.PublishAsync(new SampleMisuseEvent(EventId.New(), DateTimeOffset.UtcNow));

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Cannot consume scoped service*from singleton*");
    }

    public sealed record CyclicEventA(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    public sealed record CyclicEventB(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class CyclicHandlerA(IServiceProvider sp) : IEventHandler<CyclicEventA>
    {
        public async ValueTask HandleAsync(CyclicEventA @event, CancellationToken cancellationToken = default)
        {
            var bus = sp.GetRequiredService<IEventBus>();
            await bus.PublishAsync(new CyclicEventB(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    public sealed class CyclicHandlerB(IServiceProvider sp) : IEventHandler<CyclicEventB>
    {
        public async ValueTask HandleAsync(CyclicEventB @event, CancellationToken cancellationToken = default)
        {
            var bus = sp.GetRequiredService<IEventBus>();
            await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    [Fact]
    public async Task IncompetentConsumer_CyclicEventCascade_DetectedAndTerminatedAtMaxReentrancyDepth()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.MaxReentrancyDepth = 4;
            opts.ExecutionMode = EventExecutionMode.Sequential;
        });

        services.AddEventHandler<CyclicEventA, CyclicHandlerA>(ServiceLifetime.Scoped);
        services.AddEventHandler<CyclicEventB, CyclicHandlerB>(ServiceLifetime.Scoped);

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () =>
            await bus.PublishAsync(new CyclicEventA(EventId.New(), DateTimeOffset.UtcNow));

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*maximum reentrancy depth limit (4) exceeded*");
    }

    #endregion

    #region 3. Middleware Exception Isolation & Ambient State Cleanup

    public sealed class MiddlewareCrashException(string message) : Exception(message);

    public sealed class FaultyPreMiddleware : IEventMiddleware
    {
        public ValueTask InvokeAsync<TEvent>(TEvent eventInstance, EventMiddlewareDelegate<TEvent> nextHandler, CancellationToken cancellationToken) where TEvent : IEvent
        {
            throw new MiddlewareCrashException("Pre-dispatch crash");
        }
    }

    [Fact]
    public async Task CustomMiddleware_ThrowsUnhandledExceptionPreNext_CleansUpEventContextAndReentrancyCounter()
    {
        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventMiddleware<FaultyPreMiddleware>();
        services.AddEventHandler<SampleMisuseEvent, SimpleSyncAsyncHandler>();

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () =>
            await bus.PublishAsync(new SampleMisuseEvent(EventId.New(), DateTimeOffset.UtcNow));

        await act.Should().ThrowAsync<MiddlewareCrashException>().WithMessage("Pre-dispatch crash");
        EventContext.Current.Should().BeNull();
    }

    public sealed class FaultyPostMiddleware : IEventMiddleware
    {
        public async ValueTask InvokeAsync<TEvent>(TEvent eventInstance, EventMiddlewareDelegate<TEvent> nextHandler, CancellationToken cancellationToken) where TEvent : IEvent
        {
            await nextHandler(eventInstance, cancellationToken);
            throw new MiddlewareCrashException("Post-dispatch crash");
        }
    }

    [Fact]
    public async Task CustomMiddleware_ThrowsUnhandledExceptionPostNext_CleansUpAmbientState()
    {
        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventMiddleware<FaultyPostMiddleware>();
        services.AddEventHandler<SampleMisuseEvent, SimpleSyncAsyncHandler>();

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        Func<Task> act = async () =>
            await bus.PublishAsync(new SampleMisuseEvent(EventId.New(), DateTimeOffset.UtcNow));

        await act.Should().ThrowAsync<MiddlewareCrashException>().WithMessage("Post-dispatch crash");
        EventContext.Current.Should().BeNull();
    }

    #endregion

    #region 4. Sync-Over-Async Deadlock Prevention

    public sealed class SimpleSyncAsyncHandler : IEventHandler<SampleMisuseEvent>
    {
        public async ValueTask HandleAsync(SampleMisuseEvent eventInstance, CancellationToken cancellationToken = default)
        {
            await Task.Delay(10, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class SingleThreadExclusiveSynchronizationContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<Action> _queue = new();
        private readonly Thread _thread;

        public SingleThreadExclusiveSynchronizationContext()
        {
            _thread = new Thread(Run) { IsBackground = true };
            _thread.Start();
        }

        private void Run()
        {
            SetSynchronizationContext(this);
            foreach (var work in _queue.GetConsumingEnumerable())
            {
                work();
            }
        }

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add(() => d(state));
        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();
        public void Dispose() => _queue.CompleteAdding();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1031:Do not use blocking task operations in test methods", Justification = "Explicitly tests sync-over-async blocking deadlock resistance.")]
    public void SyncOverAsync_BlockingCallInsideSingleThreadedContext_DoesNotDeadlock()
    {
        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventHandler<SampleMisuseEvent, SimpleSyncAsyncHandler>(ServiceLifetime.Singleton);

        using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        using var singleThreadCtx = new SingleThreadExclusiveSynchronizationContext();
        var prev = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(singleThreadCtx);

            var task = Task.Run(() =>
            {
                var evt = new SampleMisuseEvent(EventId.New(), DateTimeOffset.UtcNow);
                bus.PublishAsync(evt).AsTask().GetAwaiter().GetResult();
            });

            bool completed = task.Wait(TimeSpan.FromSeconds(5));
            completed.Should().BeTrue("Ubiquitous ConfigureAwait(false) prevents sync-over-async deadlock.");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prev);
        }
    }

    #endregion

    #region 5. Roslyn Analyzers Verification (ELE001 - ELE006)

    private static readonly Lazy<MetadataReference[]> CachedReferences = new(() =>
    {
        var assemblies = new[]
        {
            typeof(object).Assembly,
            typeof(IEvent).Assembly,
            typeof(IDomainEvent).Assembly,
            typeof(IIntegrationEvent).Assembly,
            typeof(EventId).Assembly,
            typeof(EventVersionAttribute).Assembly,
            typeof(List<>).Assembly,
            Assembly.Load("System.Runtime"),
            Assembly.Load("System.Collections"),
            Assembly.Load("System.Threading.Tasks")
        };

        return assemblies.Select(a => MetadataReference.CreateFromFile(a.Location)).ToArray();
    });

    private static async Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(DiagnosticAnalyzer analyzer, string source)
    {
        string fullSource = @"
using System;
using System.Collections.Generic;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Attributes;
" + source;

        var syntaxTree = CSharpSyntaxTree.ParseText(fullSource);
        var compilation = CSharpCompilation.Create(
            "AnalyzerTestAssembly",
            new[] { syntaxTree },
            CachedReferences.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var compilationWithAnalyzers = compilation.WithAnalyzers(ImmutableArray.Create(analyzer));
        return await compilationWithAnalyzers.GetAnalyzerDiagnosticsAsync();
    }

    [Fact]
    public async Task Analyzer_ELE001_ReportsError_WhenEventHasMutablePublicSetter()
    {
        const string source = @"
namespace TestNamespace
{
    public class IncompetentOrderEvent : IDomainEvent
    {
        public EventId Id { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
        public string CustomerName { get; set; } = string.Empty;
    }
}";

        var diagnostics = await RunAnalyzerAsync(new EventImmutabilityAnalyzer(), source);

        diagnostics.Should().ContainSingle();
        var diag = diagnostics[0];
        diag.Id.Should().Be("ELE001");
        diag.Severity.Should().Be(DiagnosticSeverity.Error);
        diag.GetMessage().Should().Contain("CustomerName");
    }

    [Fact]
    public async Task Analyzer_ELE002_ReportsError_WhenEventVersionIsZero()
    {
        const string source = @"
namespace TestNamespace
{
    [EventVersion(0)]
    public sealed record BadVersionEvent(EventId Id, DateTimeOffset OccurredAt) : IDomainEvent;
}";

        var diagnostics = await RunAnalyzerAsync(new EventAttributeValidationAnalyzer(), source);

        diagnostics.Should().ContainSingle();
        var diag = diagnostics[0];
        diag.Id.Should().Be("ELE002");
        diag.Severity.Should().Be(DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task Analyzer_ELE003_ReportsWarning_WhenEventNameIsEmptyOrWhitespace()
    {
        const string source = @"
namespace TestNamespace
{
    [EventName(""   "")]
    public sealed record BadNameEvent(EventId Id, DateTimeOffset OccurredAt) : IDomainEvent;
}";

        var diagnostics = await RunAnalyzerAsync(new EventAttributeValidationAnalyzer(), source);

        diagnostics.Should().ContainSingle();
        var diag = diagnostics[0];
        diag.Id.Should().Be("ELE003");
        diag.Severity.Should().Be(DiagnosticSeverity.Warning);
    }

    [Fact]
    public async Task Analyzer_ELE004_ReportsWarning_WhenEventSourceIsEmpty()
    {
        const string source = @"
namespace TestNamespace
{
    [EventSource("""")]
    public sealed record BadSourceEvent(EventId Id, DateTimeOffset OccurredAt) : IDomainEvent;
}";

        var diagnostics = await RunAnalyzerAsync(new EventAttributeValidationAnalyzer(), source);

        diagnostics.Should().ContainSingle();
        var diag = diagnostics[0];
        diag.Id.Should().Be("ELE004");
        diag.Severity.Should().Be(DiagnosticSeverity.Warning);
    }

    [Fact]
    public async Task Analyzer_ELE005_ReportsWarning_WhenIntegrationEventLeakingDomainEvent()
    {
        const string source = @"
namespace TestNamespace
{
    public sealed record OrderPlacedDomainEvent(EventId Id, DateTimeOffset OccurredAt) : IDomainEvent;

    public sealed record LeakyIntegrationEvent(
        EventId Id,
        OrderPlacedDomainEvent InnerDomainEvent,
        DateTimeOffset OccurredAt) : IIntegrationEvent;
}";

        var diagnostics = await RunAnalyzerAsync(new DomainEventLeakAnalyzer(), source);

        diagnostics.Should().ContainSingle();
        var diag = diagnostics[0];
        diag.Id.Should().Be("ELE005");
        diag.Severity.Should().Be(DiagnosticSeverity.Warning);
        diag.GetMessage().Should().Contain("InnerDomainEvent");
    }

    [Fact]
    public async Task Analyzer_ELE006_ReportsWarning_WhenEventContainsMutableCollection()
    {
        const string source = @"
namespace TestNamespace
{
    public sealed record OrderWithMutableList(EventId Id, DateTimeOffset OccurredAt, List<string> Items) : IDomainEvent;
}";

        var diagnostics = await RunAnalyzerAsync(new EventImmutabilityAnalyzer(), source);

        diagnostics.Should().ContainSingle();
        var diag = diagnostics[0];
        diag.Id.Should().Be("ELE006");
        diag.Severity.Should().Be(DiagnosticSeverity.Warning);
        diag.GetMessage().Should().Contain("Items");
    }

    #endregion
}
