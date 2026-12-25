// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Generators.Analyzers;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Generators.Tests;

[Trait("Category", "Unit")]
public sealed class GeneratorsMutationGapTests
{
    [Fact]
    public async Task DomainEventLeakAnalyzer_FieldsArraysCyclesAndNonFrameworkInterfaces_AreAnalyzedAccurately()
    {
        var source = @"
using System;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace FakeContracts
{
    public interface IDomainEvent { }
    public sealed class FakeDomain : IDomainEvent { }
}

namespace TestNamespace
{
    public sealed record RealDomain(EventId Id, DateTimeOffset OccurredAt) : IDomainEvent;

    public sealed class SelfCycleNode
    {
        public SelfCycleNode? Next { get; init; }
    }

    public sealed class GenericIntegration<T> : IIntegrationEvent
    {
        public EventId Id { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
        public T? GenericProp { get; init; }
        public Dictionary<string, string>? RepeatedTypeArgProp { get; init; }
        public FakeContracts.IDomainEvent? FakeInterfaceDirectProp { get; init; }
    }

    public sealed class MixedVisibilityIntegrationEvent : IIntegrationEvent
    {
        public EventId Id { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
        internal RealDomain? InternalLeakedField = null;
        protected RealDomain? ProtectedLeakedField = null;
        private RealDomain? PrivateAllowedField = null;
        public EricksonLopez.Events.Contracts.IDomainEvent? DirectInterfaceProp { get; init; }
        public FakeContracts.FakeDomain? NonFrameworkFakeProp { get; init; }
        public ValueTuple<SelfCycleNode, RealDomain[]>? GraphProp { get; init; }
        public string? UsePrivate => PrivateAllowedField?.ToString();
    }
}";

        var diagnostics = await RoslynTestBed.RunAnalyzerAsync(new DomainEventLeakAnalyzer(), source);

        diagnostics.Should().HaveCount(4);
        var messages = diagnostics.Select(d => d.GetMessage()).ToArray();
        messages.Should().Contain(m => m.Contains("MixedVisibilityIntegrationEvent") && m.Contains("InternalLeakedField") && m.Contains("RealDomain"));
        messages.Should().Contain(m => m.Contains("MixedVisibilityIntegrationEvent") && m.Contains("ProtectedLeakedField") && m.Contains("RealDomain"));
        messages.Should().Contain(m => m.Contains("MixedVisibilityIntegrationEvent") && m.Contains("DirectInterfaceProp") && m.Contains("IDomainEvent"));
        messages.Should().Contain(m => m.Contains("MixedVisibilityIntegrationEvent") && m.Contains("GraphProp") && m.Contains("RealDomain"));
        diagnostics.Should().OnlyContain(d => d.Location.IsInSource);
        var internalLeakLine = diagnostics.Single(d => d.GetMessage().Contains("InternalLeakedField")).Location.GetLineSpan().StartLinePosition.Line;
        var protectedLeakLine = diagnostics.Single(d => d.GetMessage().Contains("ProtectedLeakedField")).Location.GetLineSpan().StartLinePosition.Line;
        internalLeakLine.Should().NotBe(protectedLeakLine);
    }

    [Fact]
    public async Task EventHandlerTypeAnalyzer_EnvelopeHandlersAndUnrelatedStructs_AreAnalyzedCorrectly()
    {
        var source = @"
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;

namespace OtherNs
{
    public interface IEventHandler<T> { }
}

namespace TestNamespace
{
    public sealed record OrderEv(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public struct BadEnvelopeHandler : IEnvelopeEventHandler<OrderEv>
    {
        public ValueTask HandleAsync(IEventEnvelope<OrderEv> envelope, CancellationToken ct = default) => ValueTask.CompletedTask;
    }

    public sealed class ValidClassHandler : IEventHandler<OrderEv>
    {
        public ValueTask HandleAsync(OrderEv e, CancellationToken ct = default) => ValueTask.CompletedTask;
    }

    public struct UnrelatedOtherNsHandler : OtherNs.IEventHandler<OrderEv>, IDisposable
    {
        public void Dispose() { }
    }
}";

        var diagnostics = await RoslynTestBed.RunAnalyzerAsync(new EventHandlerTypeAnalyzer(), source);

        var diag = diagnostics.Should().ContainSingle().Subject;
        diag.Id.Should().Be("ELE007");
        diag.Location.IsInSource.Should().BeTrue();
        diag.GetMessage().Should().Contain("BadEnvelopeHandler");
    }

    [Fact]
    public async Task EventImmutabilityAnalyzer_AllMutableCollectionsVisibilityAndAbstractTypes_AreReportedAccurately()
    {
        var source = @"
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace TestNamespace
{
    public interface ICustomContract : IEvent
    {
        int MutableIfaceProp { get; set; }
    }

    public abstract class AbstractBaseEvent : IEvent
    {
        public EventId Id { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
        public int MutableAbstractProp { get; set; }
    }

    public sealed class GenericCollectionEvent<T> : IEvent
    {
        public EventId Id { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
        public T? Item { get; init; }
    }

    public sealed class CompleteCollectionEvent : IEvent
    {
        public EventId Id { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
        internal string InternalMutableProp { get; set; } = string.Empty;
        public int MutableField = 1;
        public int MutableField2 = 2;
        public List<int> BothMutablePropAndColl { get; set; } = new();
        private string PrivateMutableProp { get; set; } = string.Empty;
        public string? ReadPrivate => PrivateMutableProp;

        public int[] Arr { get; init; } = Array.Empty<int>();
        public List<int> GenList { get; init; } = new();
        public Dictionary<string, int> GenDict { get; init; } = new();
        public HashSet<int> GenHashSet { get; init; } = new();
        public Collection<int> GenColl { get; init; } = new();
        public Queue<int> GenQueue { get; init; } = new();
        public SortedSet<int> GenSortedSet { get; init; } = new();
        public SortedList<string, int> GenSortedList { get; init; } = new();
        public IList<int> GenIList { get; init; } = new List<int>();
        public IDictionary<string, int> GenIDict { get; init; } = new Dictionary<string, int>();
        public ICollection<int> GenIColl { get; init; } = new List<int>();
        public ISet<int> GenISet { get; init; } = new HashSet<int>();
        public ConcurrentDictionary<string, int> CDict { get; init; } = new();
        public ConcurrentQueue<int> CQueue { get; init; } = new();
        public ConcurrentStack<int> CStack { get; init; } = new();
        public ConcurrentBag<int> CBag { get; init; } = new();
        public ArrayList LegacyList { get; init; } = new();
        public Hashtable LegacyHash { get; init; } = new();
        public IList NonGenericIList { get; init; } = new ArrayList();
        public IDictionary NonGenericIDict { get; init; } = new Hashtable();
        public ObservableCollection<int> Obs { get; init; } = new();
        public SortedDictionary<string, int> SDict { get; init; } = new();
        public LinkedList<int> LList { get; init; } = new();
        public Stack<int> GenStack { get; init; } = new();
        public IReadOnlyList<int> SafeReadOnly { get; init; } = Array.Empty<int>();
    }
}";

        var extraRefs = RoslynTestBed.CreateCompilation(source)
            .AddReferences(
                MetadataReference.CreateFromFile(typeof(ConcurrentDictionary<,>).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(ObservableCollection<>).Assembly.Location));
        var diagnostics = await extraRefs.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new EventImmutabilityAnalyzer())).GetAnalyzerDiagnosticsAsync();

        var ele001 = diagnostics.Where(d => d.Id == EventImmutabilityAnalyzer.DiagnosticId).ToArray();
        ele001.Should().HaveCount(4);
        ele001.Select(d => d.GetMessage()).Should().Contain(m => m.Contains("InternalMutableProp") && m.Contains("CompleteCollectionEvent") && m.Contains("IEvent"));
        ele001.Select(d => d.GetMessage()).Should().Contain(m => m.Contains("MutableField") && !m.Contains("MutableField2"));
        ele001.Select(d => d.GetMessage()).Should().Contain(m => m.Contains("MutableField2"));
        ele001.Select(d => d.GetMessage()).Should().Contain(m => m.Contains("BothMutablePropAndColl"));
        ele001.Should().OnlyContain(d => d.Location.IsInSource);
        var propLine = ele001.Single(d => d.GetMessage().Contains("InternalMutableProp")).Location.GetLineSpan().StartLinePosition.Line;
        var fieldLine = ele001.Single(d => d.GetMessage().Contains("MutableField2")).Location.GetLineSpan().StartLinePosition.Line;
        propLine.Should().NotBe(fieldLine);

        var ele006 = diagnostics.Where(d => d.Id == EventImmutabilityAnalyzer.MutableCollectionDiagnosticId).ToArray();
        var props = ele006.Select(d => d.GetMessage()).ToArray();
        props.Should().HaveCount(25);
        props.Should().Contain(m => m.Contains("GenList"));
        props.Should().Contain(m => m.Contains("GenDict"));
        props.Should().Contain(m => m.Contains("GenHashSet"));
        props.Should().Contain(m => m.Contains("GenColl"));
        props.Should().Contain(m => m.Contains("GenQueue"));
        props.Should().Contain(m => m.Contains("GenSortedSet"));
        props.Should().Contain(m => m.Contains("GenSortedList"));
        props.Should().Contain(m => m.Contains("GenIList"));
        props.Should().Contain(m => m.Contains("GenIDict"));
        props.Should().Contain(m => m.Contains("GenIColl"));
        props.Should().Contain(m => m.Contains("GenISet"));
        props.Should().NotContain(m => m.Contains("SafeReadOnly"));
        ele006.Should().OnlyContain(d => d.Location.IsInSource);
    }

    [Fact]
    public async Task EventAttributeValidationAnalyzer_ReportsExactSourceLocationsForTypeAndAssemblyAttributes()
    {
        var source = @"
using System;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

[assembly: EventSource(""   "")]

namespace TestNamespace
{
    [EventName("""")]
    [EventVersion(0)]
    public sealed record InvalidMetaEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;
}";

        var diagnostics = await RoslynTestBed.RunAnalyzerAsync(new EventAttributeValidationAnalyzer(), source);

        diagnostics.Should().HaveCount(3);
        diagnostics.Should().OnlyContain(d => d.Location.IsInSource);
        diagnostics.Select(d => d.Id).Should().Contain(ExpectedAttrIds);
    }

    private static readonly string[] ExpectedAttrIds = ["ELE002", "ELE003", "ELE004"];

    [Fact]
    public void EventIncrementalGenerator_CompilesAndExecutesGeneratedRegistryAndEnvelopeHandlers()
    {
        var source = @"
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;

[assembly: EventSource(""https://assembly.example.com"")]
[assembly: TestNamespace.Tag]

namespace TestNamespace
{
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class Tag : Attribute { }
    [EventName(""zebra.created"")]
    [EventVersion(2)]
    [EventSource(""https://explicit.example.com"")]
    public sealed record ZebraEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    [EventName(""alpha.created"")]
    [EventVersion(1)]
    public sealed record AlphaEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    [EventName(""alpha.created"")]
    [EventVersion(3)]
    public sealed record AlphaEventV3(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class NotAnEvent : IDisposable
    {
        public void Dispose() { }
    }

    file sealed record FileLocalIgnoredEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class OuterHost
    {
        private sealed record PrivateNestedEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    }

    public sealed record RecordClassHandler : IEventHandler<AlphaEvent>
    {
        public ValueTask HandleAsync(AlphaEvent ev, CancellationToken ct = default) => ValueTask.CompletedTask;
    }

    public sealed class DualSameEventHandler :
        IEventHandler<AlphaEvent>,
        IEnvelopeEventHandler<AlphaEvent>
    {
        public ValueTask HandleAsync(AlphaEvent ev, CancellationToken ct = default) => ValueTask.CompletedTask;
        public ValueTask HandleAsync(IEventEnvelope<AlphaEvent> env, CancellationToken ct = default) => ValueTask.CompletedTask;
    }

    public sealed class AlphaHandlerB : IEventHandler<AlphaEvent>
    {
        public ValueTask HandleAsync(AlphaEvent ev, CancellationToken ct = default) => ValueTask.CompletedTask;
    }

    public sealed class AlphaHandlerA : IEventHandler<AlphaEvent>
    {
        public ValueTask HandleAsync(AlphaEvent ev, CancellationToken ct = default) => ValueTask.CompletedTask;
    }

    public sealed class MultiInterfaceHandler :
        IEventHandler<AlphaEvent>,
        IEnvelopeEventHandler<ZebraEvent>
    {
        public ValueTask HandleAsync(AlphaEvent ev, CancellationToken ct = default) => ValueTask.CompletedTask;
        public ValueTask HandleAsync(IEventEnvelope<ZebraEvent> env, CancellationToken ct = default) => ValueTask.CompletedTask;
    }
}";

        var refs = RoslynTestBed.GetReferences()
            .Concat(
            [
                MetadataReference.CreateFromFile(typeof(IServiceCollection).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(ServiceCollection).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(EventEnvelopeJsonConverterFactory).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(System.Text.Json.JsonSerializer).Assembly.Location)
            ])
            .ToArray();
        var compilation = RoslynTestBed.CreateCompilation(source, "GapGenTestAssembly", refs);
        var generator = new EventIncrementalGenerator().AsSourceGenerator();
        var driver = CSharpGeneratorDriver.Create(generator).RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var genDiags);

        genDiags.Should().BeEmpty();
        var generatedTrees = driver.GetRunResult().GeneratedTrees;
        var registrySource = generatedTrees.Single(t => t.FilePath.EndsWith("GeneratedEventRegistry.g.cs", StringComparison.Ordinal)).GetText().ToString();
        var handlerSource = generatedTrees.Single(t => t.FilePath.EndsWith("GeneratedEventServiceCollectionExtensions.g.cs", StringComparison.Ordinal)).GetText().ToString();

        // Verify deterministic ordering (alpha v1, alpha v3, zebra v2), source override vs assembly fallback, and envelope handler emission
        int idxAlpha1 = registrySource.IndexOf("typeof(global::TestNamespace.AlphaEvent)", StringComparison.Ordinal);
        int idxAlpha3 = registrySource.IndexOf("typeof(global::TestNamespace.AlphaEventV3)", StringComparison.Ordinal);
        int idxZebra = registrySource.IndexOf("typeof(global::TestNamespace.ZebraEvent)", StringComparison.Ordinal);
        idxAlpha1.Should().BeGreaterThanOrEqualTo(0);
        idxAlpha3.Should().BeGreaterThan(idxAlpha1);
        idxZebra.Should().BeGreaterThan(idxAlpha3);

        registrySource.Should().NotContain("NotAnEvent");
        registrySource.Should().NotContain("FileLocalIgnoredEvent");
        registrySource.Should().NotContain("PrivateNestedEvent");
        registrySource.Should().Contain("\"https://explicit.example.com\"");
        registrySource.Should().Contain("\"https://assembly.example.com\"");
        handlerSource.Should().Contain("RecordClassHandler");
        handlerSource.Should().Contain("global::EricksonLopez.Events.Contracts.IEventHandler<global::TestNamespace.AlphaEvent>");
        handlerSource.Should().Contain("global::EricksonLopez.Events.Contracts.IEnvelopeEventHandler<global::TestNamespace.ZebraEvent>");

        int dualStart = handlerSource.IndexOf("DualSameEventHandler", StringComparison.Ordinal);
        int dualSync = handlerSource.IndexOf("IEventHandler<global::TestNamespace.AlphaEvent>", dualStart, StringComparison.Ordinal);
        int dualEnv = handlerSource.IndexOf("IEnvelopeEventHandler<global::TestNamespace.AlphaEvent>", dualStart, StringComparison.Ordinal);
        dualSync.Should().BeGreaterThan(dualStart);
        dualEnv.Should().BeGreaterThan(dualSync);

        int hIdxA = handlerSource.IndexOf("AlphaHandlerA", StringComparison.Ordinal);
        int hIdxB = handlerSource.IndexOf("AlphaHandlerB", StringComparison.Ordinal);
        int hIdxZ = handlerSource.IndexOf("IEnvelopeEventHandler<global::TestNamespace.ZebraEvent>", StringComparison.Ordinal);
        hIdxA.Should().BeGreaterThanOrEqualTo(0);
        hIdxB.Should().BeGreaterThan(hIdxA);
        hIdxZ.Should().BeGreaterThan(hIdxB);

        int multiStart = handlerSource.IndexOf("MultiInterfaceHandler", StringComparison.Ordinal);
        int multiAlpha = handlerSource.IndexOf("IEventHandler<global::TestNamespace.AlphaEvent>", multiStart, StringComparison.Ordinal);
        int multiZebra = handlerSource.IndexOf("IEnvelopeEventHandler<global::TestNamespace.ZebraEvent>", multiStart, StringComparison.Ordinal);
        multiAlpha.Should().BeGreaterThan(multiStart);
        multiZebra.Should().BeGreaterThan(multiAlpha);

        var modInitSource = generatedTrees.Single(t => t.FilePath.EndsWith("GeneratedEventEnvelopeConverterInitializer.g.cs", StringComparison.Ordinal)).GetText().ToString();
        modInitSource.Should().StartWith("// <auto-generated />\n#nullable enable\n#pragma warning disable CA2255\n\nnamespace EricksonLopez.Events.Generated;\n\n[global::System.CodeDom.Compiler.GeneratedCode(\"EricksonLopez.Events.Generators\", \"3.0.0\")]\n[global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]\ninternal static class GeneratedEventEnvelopeConverterInitializer");
        modInitSource.Should().Contain("ModuleInitializer");
        modInitSource.Should().Contain("RegisterConverter<global::TestNamespace.AlphaEvent>()");
        modInitSource.Should().Contain("RegisterConverter<global::TestNamespace.ZebraEvent>()");

        // Compile to real assembly and execute GeneratedEventRegistry.CreateRegistry & generated handler registration
        using var ms = new System.IO.MemoryStream();
        var emitResult = outputCompilation.Emit(ms);
        emitResult.Success.Should().BeTrue();

        var asm = Assembly.Load(ms.ToArray());
        var regType = asm.GetType("EricksonLopez.Events.Generated.GeneratedEventRegistry")!;
        var builtRegistry = (IEventTypeRegistry)regType.GetMethod("CreateRegistry")!.Invoke(null, null)!;
        builtRegistry.TryGetDescriptor(EventType.From("alpha.created"), EventVersion.V1, out _).Should().BeTrue();
        builtRegistry.TryGetDescriptor(EventType.From("zebra.created"), EventVersion.From(2), out var zDesc).Should().BeTrue();
        zDesc!.Source.Should().Be("https://explicit.example.com");

        var services = new ServiceCollection();
        var addMethod = asm.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Single(m => m.GetParameters().Length >= 1 && m.GetParameters()[0].ParameterType == typeof(IServiceCollection));
        var invokeArgs = addMethod.GetParameters()
            .Select((p, idx) => idx == 0 ? (object?)services : (p.HasDefaultValue ? p.DefaultValue : null))
            .ToArray();
        addMethod.Invoke(null, invokeArgs);
        services.Should().Contain(sd => sd.ImplementationType != null && sd.ImplementationType.Name == "MultiInterfaceHandler");
    }

    [Fact]
    public void EventIncrementalGenerator_WithoutBusAssemblyAndBlankAssemblySource_EmitsRegistryOnlyWithoutHandlers()
    {
        var source = @"
using System;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

[assembly: EventSource(""   "")]

namespace TestNamespace
{
    public sealed record PlainEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;
}";

        var refs = RoslynTestBed.CreateCompilation(source).References
            .Where(r => r.Display is null ||
                        (!r.Display.Contains("EricksonLopez.Events.dll", StringComparison.OrdinalIgnoreCase) &&
                         !r.Display.Contains("Microsoft.Extensions.DependencyInjection", StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        var compilation = CSharpCompilation.Create(
            "NoBusAssembly",
            [CSharpSyntaxTree.ParseText(source)],
            refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var driver = CSharpGeneratorDriver.Create(new EventIncrementalGenerator().AsSourceGenerator())
            .RunGenerators(compilation);

        var runResult = driver.GetRunResult();
        runResult.GeneratedTrees.Should().ContainSingle(t => t.FilePath.Contains("GeneratedEventRegistry"));
        runResult.GeneratedTrees.Should().NotContain(t => t.FilePath.Contains("GeneratedEventHandlers"));
        var regText = runResult.GeneratedTrees[0].GetText().ToString();
        regText.Should().Contain("new global::EricksonLopez.Events.Identifiers.EventVersion(1u),\n            null));");
    }

    [Fact]
    public void EventIncrementalGenerator_WithBusButNoDI_InternalOnly_PocoOnly_AndEquatableArrayIncrementalCaching_AreCovered()
    {
        // 1. Bus present + handler present, IServiceCollection absent -> must NOT emit service collection extensions (kills && vs ||)
        var singleEventSrc = @"
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

[assembly: EricksonLopez.Events.Attributes.EventSource(""https://svc.example.com"")]

namespace TestNamespace
{
    public sealed record OnlyEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    public sealed class OnlyHandler : IEventHandler<OnlyEvent>
    {
        public ValueTask HandleAsync(OnlyEvent e, CancellationToken ct = default) => ValueTask.CompletedTask;
    }
}";
        var busOnlyRefs = RoslynTestBed.CreateCompilation(singleEventSrc).References
            .Where(r => r.Display is null || !r.Display.Contains("DependencyInjection", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var busOnlyComp = RoslynTestBed.CreateCompilation(singleEventSrc, "BusOnlyNoDiAssembly", busOnlyRefs);
        var busOnlyRun = CSharpGeneratorDriver.Create(new EventIncrementalGenerator().AsSourceGenerator())
            .RunGenerators(busOnlyComp)
            .GetRunResult();
        busOnlyRun.GeneratedTrees.Should().NotContain(t => t.FilePath.EndsWith("GeneratedEventServiceCollectionExtensions.g.cs", StringComparison.Ordinal));

        // 2. Internal-only event with STJ ref -> must NOT emit GeneratedEventRegistry (distinctEvents.Count == 0), DOES emit converter initializer
        var stjRefs = RoslynTestBed.GetReferences()
            .Concat(
            [
                MetadataReference.CreateFromFile(typeof(IServiceCollection).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(ServiceCollection).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(EventEnvelopeJsonConverterFactory).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(System.Text.Json.JsonSerializer).Assembly.Location)
            ])
            .ToArray();
        var internalOnlyComp = RoslynTestBed.CreateCompilation(
            @"using System;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
namespace TestNamespace { internal sealed record InternalOnlyEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent; }",
            "InternalOnlyAssembly",
            stjRefs);
        var internalOnlyRun = CSharpGeneratorDriver.Create(new EventIncrementalGenerator().AsSourceGenerator())
            .RunGenerators(internalOnlyComp)
            .GetRunResult();
        internalOnlyRun.GeneratedTrees.Should().NotContain(t => t.FilePath.EndsWith("GeneratedEventRegistry.g.cs", StringComparison.Ordinal));
        internalOnlyRun.GeneratedTrees.Should().Contain(t => t.FilePath.EndsWith("GeneratedEventEnvelopeConverterInitializer.g.cs", StringComparison.Ordinal));

        // 3. Public + Internal events with handler -> Any(IsPublic) == true even when All(IsPublic) == false
        var mixedAccessRun = CSharpGeneratorDriver.Create(new EventIncrementalGenerator().AsSourceGenerator())
            .RunGenerators(RoslynTestBed.CreateCompilation(
                @"using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
namespace TestNamespace {
    public sealed record PubEv(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    internal sealed record IntEv(EventId Id, DateTimeOffset OccurredAt) : IEvent;
    public sealed class PubHandler : IEventHandler<PubEv> { public ValueTask HandleAsync(PubEv e, CancellationToken ct = default) => ValueTask.CompletedTask; }
}",
                "MixedAccessAssembly",
                stjRefs))
            .GetRunResult();
        var mixedExt = mixedAccessRun.GeneratedTrees.Single(t => t.FilePath.EndsWith("GeneratedEventServiceCollectionExtensions.g.cs", StringComparison.Ordinal)).GetText().ToString();
        mixedExt.Should().Contain("GeneratedEventRegistry.CreateRegistry()");

        // 4. [EventName] non-IEvent POCO only with STJ ref -> DOES emit registry, must NOT emit converter initializer (serializableEvents.Count == 0)
        var pocoOnlyRun = CSharpGeneratorDriver.Create(new EventIncrementalGenerator().AsSourceGenerator())
            .RunGenerators(RoslynTestBed.CreateCompilation(
                @"using EricksonLopez.Events.Attributes;
namespace TestNamespace { [EventName(""poco.only"")] public sealed class PocoOnly { } }",
                "PocoOnlyAssembly",
                stjRefs))
            .GetRunResult();
        pocoOnlyRun.GeneratedTrees.Should().Contain(t => t.FilePath.EndsWith("GeneratedEventRegistry.g.cs", StringComparison.Ordinal));
        pocoOnlyRun.GeneratedTrees.Should().NotContain(t => t.FilePath.EndsWith("GeneratedEventEnvelopeConverterInitializer.g.cs", StringComparison.Ordinal));

        // 5. Zero events with assembly attribute -> must NOT emit anything
        var emptyComp = RoslynTestBed.CreateCompilation(
            "[assembly: EricksonLopez.Events.Attributes.EventSource(\"https://svc.example.com\")] public sealed class EmptyHost {}",
            "EmptyWithStjAssembly",
            stjRefs);
        var emptyRun = CSharpGeneratorDriver.Create(new EventIncrementalGenerator().AsSourceGenerator())
            .RunGenerators(emptyComp)
            .GetRunResult();
        emptyRun.GeneratedTrees.Should().BeEmpty();

        // 6. Incremental caching & EquatableArray equality/hashCode across handlers with multiple handled interfaces
        var srcV1 = @"
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace TestNamespace
{
    [EventName(""inc.first"")]
    public sealed record FirstIncEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    [EventName(""inc.second"")]
    public sealed record SecondIncEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class MultiIncHandler : IEventHandler<FirstIncEvent>, IEventHandler<SecondIncEvent>
    {
        public ValueTask HandleAsync(FirstIncEvent e, CancellationToken ct = default) => ValueTask.CompletedTask;
        public ValueTask HandleAsync(SecondIncEvent e, CancellationToken ct = default) => ValueTask.CompletedTask;
    }
}";
        var srcV2ModifiedEvent = srcV1.Replace("inc.first", "inc.renamed", StringComparison.Ordinal);
        var srcV3HandlerChanged = srcV1.Replace("IEventHandler<FirstIncEvent>, IEventHandler<SecondIncEvent>", "IEventHandler<FirstIncEvent>", StringComparison.Ordinal);

        var tree1 = CSharpSyntaxTree.ParseText(srcV1);
        var comp1 = RoslynTestBed.CreateCompilation(srcV1, "IncGenAssembly", stjRefs).RemoveAllSyntaxTrees().AddSyntaxTrees(tree1);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new EventIncrementalGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        driver = driver.RunGenerators(comp1);
        var comp1Unrelated = comp1.AddSyntaxTrees(CSharpSyntaxTree.ParseText("namespace Other { public sealed class UnrelatedHelper { public int X => 1; } }"));
        driver = driver.RunGenerators(comp1Unrelated);
        var cachedResult = driver.GetRunResult().Results.Single();
        cachedResult.TrackedOutputSteps.Values.SelectMany(s => s).SelectMany(s => s.Outputs)
            .Should().Contain(o => o.Reason == IncrementalStepRunReason.Cached);

        var comp2 = comp1.ReplaceSyntaxTree(tree1, CSharpSyntaxTree.ParseText(srcV2ModifiedEvent));
        driver = driver.RunGenerators(comp2);
        driver.GetRunResult().GeneratedTrees.Single(t => t.FilePath.EndsWith("GeneratedEventRegistry.g.cs", StringComparison.Ordinal))
            .GetText().ToString().Should().Contain("inc.renamed");

        var comp3 = comp2.ReplaceSyntaxTree(comp2.SyntaxTrees.Single(), CSharpSyntaxTree.ParseText(srcV3HandlerChanged));
        driver = driver.RunGenerators(comp3);
        driver.GetRunResult().GeneratedTrees.Single(t => t.FilePath.EndsWith("GeneratedEventServiceCollectionExtensions.g.cs", StringComparison.Ordinal))
            .GetText().ToString().Should().NotContain("IEventHandler<global::TestNamespace.SecondIncEvent>");
    }

    [Fact]
    public void EquatableArray_EqualityCountAndHashCode_PreserveValueSemantics()
    {
        var defaultArr = default(EventIncrementalGenerator.EquatableArray<string>);
        var defaultArr2 = default(EventIncrementalGenerator.EquatableArray<string>);
        var emptyArr = new EventIncrementalGenerator.EquatableArray<string>([]);
        var oneArr = new EventIncrementalGenerator.EquatableArray<string>(["a"]);
        var twoArrA = new EventIncrementalGenerator.EquatableArray<string>(["a", "b"]);
        var twoArrACopy = new EventIncrementalGenerator.EquatableArray<string>(["a", "b"]);
        var twoArrB = new EventIncrementalGenerator.EquatableArray<string>(["a", "c"]);

        defaultArr.Count.Should().Be(0);
        emptyArr.Count.Should().Be(0);
        twoArrA.Count.Should().Be(2);

        defaultArr.Equals(defaultArr2).Should().BeTrue();
        defaultArr.Equals(oneArr).Should().BeFalse();
        oneArr.Equals(defaultArr).Should().BeFalse();
        oneArr.Equals(twoArrA).Should().BeFalse();
        twoArrA.Equals(twoArrA).Should().BeTrue();
        twoArrA.Equals(twoArrACopy).Should().BeTrue();
        twoArrA.Equals(twoArrB).Should().BeFalse();
        twoArrA.Equals((object)twoArrACopy).Should().BeTrue();
        twoArrA.Equals("not-an-array").Should().BeFalse();

        defaultArr.GetHashCode().Should().Be(0);
        twoArrA.GetHashCode().Should().Be(twoArrACopy.GetHashCode());
        twoArrA.GetHashCode().Should().NotBe(twoArrB.GetHashCode());
        twoArrA.GetHashCode().Should().NotBe(oneArr.GetHashCode());

        var intArr19 = new EventIncrementalGenerator.EquatableArray<int>([1, 9]);
        var intArr29 = new EventIncrementalGenerator.EquatableArray<int>([2, 9]);
        intArr19.GetHashCode().Should().NotBe(intArr29.GetHashCode());
        new EventIncrementalGenerator.EquatableArray<int>([1, 2]).GetHashCode()
            .Should().Be(unchecked(((17 * 31 + 1) * 31) + 2));
    }

    [Fact]
    public void SupportedDiagnostics_AcrossAllEventAnalyzers_ExposeExpectedMetadataAndFormats()
    {
        DiagnosticAnalyzer[] analyzers =
        [
            new DomainEventLeakAnalyzer(),
            new EventAttributeValidationAnalyzer(),
            new EventHandlerTypeAnalyzer(),
            new EventImmutabilityAnalyzer()
        ];

        var descriptors = analyzers.SelectMany(static a => a.SupportedDiagnostics).ToArray();
        descriptors.Should().HaveCount(7);

        foreach (var descriptor in descriptors)
        {
            descriptor.Id.Should().StartWith("ELE00");
            descriptor.Title.ToString().Should().NotBeNullOrWhiteSpace();
            descriptor.Description.ToString().Should().NotBeNullOrWhiteSpace();
            descriptor.MessageFormat.ToString().Should().Contain("{0}");
            descriptor.Category.Should().StartWith("DDD.");
            descriptor.IsEnabledByDefault.Should().BeTrue();
            descriptor.HelpLinkUri.Should().StartWith("https://github.com/ericksonlopezf/dotnet-events/blob/main/docs/analyzers.md#ele00");
        }

        foreach (var analyzer in analyzers)
        {
            var spyContext = new SpyAnalysisContext();
            analyzer.Initialize(spyContext);
            spyContext.ConfigureGeneratedCodeCalled.Should().BeTrue();
            spyContext.ConfiguredFlags.Should().Be(GeneratedCodeAnalysisFlags.None);
            spyContext.ConcurrentExecutionEnabled.Should().BeTrue();
        }
    }

    private sealed class SpyAnalysisContext : AnalysisContext
    {
        public bool ConfigureGeneratedCodeCalled { get; private set; }
        public GeneratedCodeAnalysisFlags ConfiguredFlags { get; private set; } = GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics;
        public bool ConcurrentExecutionEnabled { get; private set; }

        public override void ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags analysisMode)
        {
            ConfigureGeneratedCodeCalled = true;
            ConfiguredFlags = analysisMode;
        }

        public override void EnableConcurrentExecution() => ConcurrentExecutionEnabled = true;

        public override void RegisterCompilationAction(Action<CompilationAnalysisContext> action) { }
        public override void RegisterCompilationStartAction(Action<CompilationStartAnalysisContext> action) { }
        public override void RegisterSemanticModelAction(Action<SemanticModelAnalysisContext> action) { }
        public override void RegisterSymbolAction(Action<SymbolAnalysisContext> action, ImmutableArray<SymbolKind> symbolKinds) { }
        public override void RegisterSymbolStartAction(Action<SymbolStartAnalysisContext> action, SymbolKind symbolKind) { }
        public override void RegisterSyntaxNodeAction<TLanguageKindEnum>(Action<SyntaxNodeAnalysisContext> action, ImmutableArray<TLanguageKindEnum> syntaxKinds) { }
        public override void RegisterSyntaxTreeAction(Action<SyntaxTreeAnalysisContext> action) { }
        public override void RegisterCodeBlockAction(Action<CodeBlockAnalysisContext> action) { }
        public override void RegisterCodeBlockStartAction<TLanguageKindEnum>(Action<CodeBlockStartAnalysisContext<TLanguageKindEnum>> action) { }
        public override void RegisterOperationAction(Action<OperationAnalysisContext> action, ImmutableArray<OperationKind> operationKinds) { }
        public override void RegisterOperationBlockAction(Action<OperationBlockAnalysisContext> action) { }
        public override void RegisterOperationBlockStartAction(Action<OperationBlockStartAnalysisContext> action) { }
    }
}
