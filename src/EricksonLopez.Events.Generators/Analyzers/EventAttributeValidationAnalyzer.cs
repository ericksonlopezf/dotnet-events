// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Events.Generators.Analyzers;

/// <summary>
/// Provides diagnostic analysis validating event metadata attributes on event types and assemblies.
/// </summary>
/// <remarks>
/// Reports <see cref="InvalidVersionDiagnosticId"/> (<c>ELE002</c>) when <c>[EventVersion]</c> specifies zero,
/// <see cref="EmptyEventNameDiagnosticId"/> (<c>ELE003</c>) when <c>[EventName]</c> is empty or white-space, and
/// <see cref="EmptyEventSourceDiagnosticId"/> (<c>ELE004</c>) when <c>[EventSource]</c> is empty or white-space.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EventAttributeValidationAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Gets the diagnostic identifier for an invalid event version.
    /// </summary>
    public const string InvalidVersionDiagnosticId = "ELE002";

    /// <summary>
    /// Gets the diagnostic identifier for an empty event name.
    /// </summary>
    public const string EmptyEventNameDiagnosticId = "ELE003";

    /// <summary>
    /// Gets the diagnostic identifier for an empty event source.
    /// </summary>
    public const string EmptyEventSourceDiagnosticId = "ELE004";

    private const string Category = "DDD.Design";

    private static readonly DiagnosticDescriptor InvalidVersionRule = new(
        InvalidVersionDiagnosticId,
        "Invalid event version in [EventVersion]",
        "Event version on type '{0}' must be greater than or equal to 1, but got {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "EventVersion is 1-based and cannot be zero.",
        helpLinkUri: "https://github.com/ericksonlopezf/dotnet-events/blob/main/docs/analyzers.md#ele002");

    private static readonly DiagnosticDescriptor EmptyEventNameRule = new(
        EmptyEventNameDiagnosticId,
        "Empty event name in [EventName]",
        "[EventName] on type '{0}' must not be null, empty, or whitespace",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Event types must have meaningful non-empty semantic names.",
        helpLinkUri: "https://github.com/ericksonlopezf/dotnet-events/blob/main/docs/analyzers.md#ele003");

    private static readonly DiagnosticDescriptor EmptyEventSourceRule = new(
        EmptyEventSourceDiagnosticId,
        "Empty event source in [EventSource]",
        "[EventSource] on '{0}' must not be null, empty, or whitespace",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Event source attribute must contain a non-empty string or URI identifier.",
        helpLinkUri: "https://github.com/ericksonlopezf/dotnet-events/blob/main/docs/analyzers.md#ele004");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(InvalidVersionRule, EmptyEventNameRule, EmptyEventSourceRule);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
        context.RegisterCompilationAction(AnalyzeAssemblyAttributes);
    }

    private static void AnalyzeAssemblyAttributes(CompilationAnalysisContext context)
    {
        ValidateAttributes(
            context.Compilation.Assembly.GetAttributes(),
            context.Compilation.Assembly.Name,
            context.ReportDiagnostic,
            context.CancellationToken);
    }

    private static void AnalyzeNamedType(SymbolAnalysisContext context)
    {
        var namedType = (INamedTypeSymbol)context.Symbol;
        ValidateAttributes(
            namedType.GetAttributes(),
            namedType.Name,
            context.ReportDiagnostic,
            context.CancellationToken);
    }

    private static void ValidateAttributes(
        ImmutableArray<AttributeData> attributes,
        string targetName,
        Action<Diagnostic> reportDiagnostic,
        System.Threading.CancellationToken cancellationToken)
    {
        foreach (var attr in attributes)
        {
            var attrClass = attr.AttributeClass;
            if (attrClass is null || attrClass.ContainingNamespace.ToDisplayString() != "EricksonLopez.Events.Attributes")
            {
                continue;
            }

            var attrName = attrClass.Name;
            var shortName = attrName.EndsWith("Attribute", StringComparison.Ordinal)
                ? attrName.Substring(0, attrName.Length - "Attribute".Length)
                : attrName;

            var location = attr.ApplicationSyntaxReference is not null
                ? attr.ApplicationSyntaxReference.GetSyntax(cancellationToken).GetLocation()
                : Location.None;

            switch (shortName)
            {
                case "EventVersion":
                    if (attr.ConstructorArguments.Length > 0 &&
                        attr.ConstructorArguments[0].Value is uint ver &&
                        ver == 0)
                    {
                        reportDiagnostic(Diagnostic.Create(InvalidVersionRule, location, targetName, ver));
                    }
                    break;

                case "EventName":
                    if (attr.ConstructorArguments.Length > 0)
                    {
                        var val = attr.ConstructorArguments[0].Value as string;
                        if (string.IsNullOrWhiteSpace(val))
                        {
                            reportDiagnostic(Diagnostic.Create(EmptyEventNameRule, location, targetName));
                        }
                    }
                    break;

                case "EventSource":
                    if (attr.ConstructorArguments.Length > 0)
                    {
                        var val = attr.ConstructorArguments[0].Value as string;
                        if (string.IsNullOrWhiteSpace(val))
                        {
                            reportDiagnostic(Diagnostic.Create(EmptyEventSourceRule, location, targetName));
                        }
                    }
                    break;
            }
        }
    }
}
