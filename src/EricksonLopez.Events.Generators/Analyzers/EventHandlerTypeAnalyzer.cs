// Copyright © Erickson Lopez. MIT License.
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Events.Generators.Analyzers;

/// <summary>
/// Provides diagnostic analysis rejecting value-type event handlers (<c>struct</c> and <c>record struct</c>).
/// </summary>
/// <remarks>
/// Reports diagnostic <see cref="DiagnosticId"/> (<c>ELE007</c>) whenever a <see langword="struct"/> or
/// <c>record struct</c> implements <c>IEventHandler&lt;TEvent&gt;</c> or <c>IEnvelopeEventHandler&lt;TEvent&gt;</c>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EventHandlerTypeAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Gets the diagnostic identifier for value-type event handlers.
    /// </summary>
    public const string DiagnosticId = "ELE007";

    private const string Category = "DDD.Design";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Event handlers must be reference types",
        "Event handler '{0}' is a value type ('struct' or 'record struct'). Event handlers must be classes or record classes for dependency injection and lifetime management.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Microsoft.Extensions.DependencyInjection requires service implementation types to be reference types.",
        helpLinkUri: "https://github.com/ericksonlopezf/dotnet-events/blob/main/docs/analyzers.md#ele007");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
    }

    private static void AnalyzeNamedType(SymbolAnalysisContext context)
    {
        var namedType = (INamedTypeSymbol)context.Symbol;
        if (!namedType.IsValueType)
        {
            return;
        }

        bool isEventHandler = namedType.AllInterfaces.Any(static i =>
            (i.Name == "IEventHandler" || i.Name == "IEnvelopeEventHandler") &&
            i.TypeArguments.Length == 1 &&
            i.ContainingNamespace.ToDisplayString() == "EricksonLopez.Events.Contracts");

        if (!isEventHandler)
        {
            return;
        }

        var location = namedType.Locations.FirstOrDefault() ?? Location.None;
        context.ReportDiagnostic(Diagnostic.Create(Rule, location, namedType.Name));
    }
}
