// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Generators.Analyzers;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Microsoft.CodeAnalysis;
using Xunit;

namespace EricksonLopez.Events.Generators.Tests;

[Trait("Category", "Unit")]
public sealed class ForensicGeneratorAndAnalyzerRegressionTests
{
    [Fact]
    public async Task EventHandlerTypeAnalyzer_ELE007_ReportsErrorOnStructAndRecordStructHandlers()
    {
        const string source = """
        using System.Threading;
        using System.Threading.Tasks;
        using EricksonLopez.Events.Contracts;
        using EricksonLopez.Events.Identifiers;

        namespace TestApp;

        public sealed record OrderCreated(EventId Id, System.DateTimeOffset OccurredAt) : IDomainEvent;

        public readonly record struct InvalidStructHandler : IEventHandler<OrderCreated>
        {
            public ValueTask HandleAsync(OrderCreated eventInstance, CancellationToken cancellationToken = default)
                => ValueTask.CompletedTask;
        }
        """;

        var diagnostics = await RoslynTestBed.RunAnalyzerAsync(new EventHandlerTypeAnalyzer(), source);
        diagnostics.Should().ContainSingle(d => d.Id == "ELE007" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task EventImmutabilityAnalyzer_ELE001AndELE006_CatchBaseSettersAndMutableCollectionInterfaces()
    {
        const string source = """
        using System;
        using System.Collections.Generic;
        using EricksonLopez.Events.Contracts;
        using EricksonLopez.Events.Identifiers;

        namespace TestApp;

        public abstract record MutableBaseEvent(EventId Id, DateTimeOffset OccurredAt) : IDomainEvent
        {
            public string MutableState { get; set; } = string.Empty;
        }

        public sealed record DerivedDomainEvent(EventId Id, DateTimeOffset OccurredAt, IList<string> Items)
            : MutableBaseEvent(Id, OccurredAt);
        """;

        var diagnostics = await RoslynTestBed.RunAnalyzerAsync(new EventImmutabilityAnalyzer(), source);
        diagnostics.Should().Contain(d => d.Id == "ELE001");
        diagnostics.Should().Contain(d => d.Id == "ELE006");
    }

    [Fact]
    public async Task DomainEventLeakAnalyzer_ELE005_CatchesGenericCollectionLeakInIntegrationEvent()
    {
        const string source = """
        using System;
        using System.Collections.Generic;
        using EricksonLopez.Events.Contracts;
        using EricksonLopez.Events.Identifiers;

        namespace TestApp;

        public sealed record InternalOrderLineAdded(EventId Id, DateTimeOffset OccurredAt) : IDomainEvent;

        public sealed record OrderExportIntegrationEvent(
            EventId Id,
            DateTimeOffset OccurredAt,
            IReadOnlyList<InternalOrderLineAdded> LeakedDomainEvents) : IIntegrationEvent;
        """;

        var diagnostics = await RoslynTestBed.RunAnalyzerAsync(new DomainEventLeakAnalyzer(), source);
        diagnostics.Should().ContainSingle(d => d.Id == "ELE005");
    }

    [Fact]
    public void EventIncrementalGenerator_ContractsOnlyCompilation_EmitsRegistryWithoutFailingOnMissingEventBus()
    {
        const string source = """
        using System;
        using EricksonLopez.Events.Attributes;
        using EricksonLopez.Events.Contracts;
        using EricksonLopez.Events.Identifiers;

        [assembly: EventSource("contracts-only-service")]

        namespace ContractsOnlyApp;

        [EventName("contracts.sample")]
        public partial record SampleContractsEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

        public partial record SampleContractsEvent
        {
            public string Tag => "v1";
        }
        """;

        // Reference ONLY Contracts + core BCL, omitting EricksonLopez.Events (L1 Bus)
        var contractsOnlyRefs = new[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(IEvent).Assembly.Location),
            MetadataReference.CreateFromFile(Assembly.Load("System.Runtime").Location),
            MetadataReference.CreateFromFile(Assembly.Load("System.Collections").Location),
        };

        var compilation = RoslynTestBed.CreateCompilation(source, "ContractsOnlyAssembly", contractsOnlyRefs);
        var result = RoslynTestBed.RunGenerator(new EventIncrementalGenerator(), compilation, out var outputCompilation, out var genDiagnostics);

        genDiagnostics.Should().BeEmpty();
        outputCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();

        var generatedTrees = result.Results.SelectMany(r => r.GeneratedSources).Select(s => s.HintName).ToArray();
        generatedTrees.Should().Contain("GeneratedEventRegistry.g.cs");
        generatedTrees.Should().NotContain("GeneratedEventServiceCollectionExtensions.g.cs");
    }

    [Fact]
    public void EventIncrementalGenerator_WithSerializationReference_EmitsStructEnvelopeAotConverterInitializer()
    {
        const string source = """
        using System;
        using EricksonLopez.Events.Attributes;
        using EricksonLopez.Events.Contracts;
        using EricksonLopez.Events.Identifiers;

        namespace AotGenApp;

        [EventName("aot.struct-metric")]
        public readonly record struct StructMetricEvent(EventId Id, DateTimeOffset OccurredAt, int Count) : IEvent;
        """;

        var refsWithStj = RoslynTestBed.GetReferences()
            .Concat(new[]
            {
                MetadataReference.CreateFromFile(typeof(EventEnvelopeJsonConverterFactory).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(System.Text.Json.JsonSerializer).Assembly.Location)
            })
            .ToArray();

        var compilation = RoslynTestBed.CreateCompilation(source, "AotGenAssembly", refsWithStj);
        var result = RoslynTestBed.RunGenerator(new EventIncrementalGenerator(), compilation, out var outputCompilation, out var genDiagnostics);

        genDiagnostics.Should().BeEmpty();
        outputCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();

        var generatedTrees = result.Results.SelectMany(r => r.GeneratedSources).ToArray();
        var initializer = generatedTrees.SingleOrDefault(s => s.HintName == "GeneratedEventEnvelopeConverterInitializer.g.cs");
        initializer.SourceText.Should().NotBeNull();
        initializer.SourceText!.ToString().Should().Contain("RegisterConverter<global::AotGenApp.StructMetricEvent>()");
    }
}
