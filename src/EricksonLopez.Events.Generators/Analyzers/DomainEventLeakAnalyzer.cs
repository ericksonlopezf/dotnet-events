// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Events.Generators.Analyzers;

/// <summary>
/// Provides diagnostic analysis detecting domain events embedded directly or transitively in integration event contracts.
/// </summary>
/// <remarks>
/// Inspects concrete types implementing <c>IIntegrationEvent</c> and reports diagnostic <see cref="DiagnosticId"/> (<c>ELE005</c>)
/// when any property or accessible field references a type implementing <c>IDomainEvent</c> directly, as an array element,
/// or as a generic type argument.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DomainEventLeakAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Gets the diagnostic identifier for domain event leaks into integration events.
    /// </summary>
    public const string DiagnosticId = "ELE005";

    private const string Category = "DDD.Architecture";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Domain event leaked in integration event contract",
        "Integration event '{0}' contains member '{1}' referencing domain event type '{2}'. Domain events should not be embedded inside integration event public contracts.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Integration events cross bounded contexts and should use independent DTO payloads rather than internal domain event types.",
        helpLinkUri: "https://github.com/ericksonlopezf/dotnet-events/blob/main/docs/analyzers.md#ele005");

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

        if (namedType.TypeKind == TypeKind.Interface || namedType.IsAbstract)
        {
            return;
        }

        bool isIntegrationEvent = namedType.AllInterfaces.Any(static i =>
            i.Name == "IIntegrationEvent" &&
            i.ContainingNamespace.ToDisplayString() == "EricksonLopez.Events.Contracts");

        if (!isIntegrationEvent)
        {
            return;
        }

        var visitedTypes = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var reportedMembers = new HashSet<string>();

        for (INamedTypeSymbol? current = namedType;
             current is not null && current.SpecialType != SpecialType.System_Object;
             current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member.IsImplicitlyDeclared)
                {
                    continue;
                }

                ITypeSymbol? memberType = null;
                if (member is IPropertySymbol property)
                {
                    memberType = property.Type;
                }
                else if (member is IFieldSymbol field &&
                         field.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.Protected or Accessibility.ProtectedOrInternal)
                {
                    memberType = field.Type;
                }

                if (memberType is null)
                {
                    continue;
                }

                visitedTypes.Clear();
                if (TryFindLeakedDomainEvent(memberType, visitedTypes, out var leakedType) &&
                    reportedMembers.Add(member.Name))
                {
                    var location = member.Locations.FirstOrDefault(static l => l.IsInSource)
                        ?? namedType.Locations.FirstOrDefault()
                        ?? Location.None;

                    context.ReportDiagnostic(Diagnostic.Create(
                        Rule,
                        location,
                        namedType.Name,
                        member.Name,
                        leakedType!.Name));
                }
            }
        }
    }

    private static bool TryFindLeakedDomainEvent(
        ITypeSymbol type,
        HashSet<ITypeSymbol> visited,
        out INamedTypeSymbol? leakedDomainEvent)
    {
        leakedDomainEvent = null;

        if (!visited.Add(type))
        {
            return false;
        }

        if (type is IArrayTypeSymbol arrayType)
        {
            return TryFindLeakedDomainEvent(arrayType.ElementType, visited, out leakedDomainEvent);
        }

        if (type is not INamedTypeSymbol namedType)
        {
            return false;
        }

        if (IsFrameworkDomainEvent(namedType))
        {
            leakedDomainEvent = namedType;
            return true;
        }

        foreach (var typeArg in namedType.TypeArguments)
        {
            if (TryFindLeakedDomainEvent(typeArg, visited, out leakedDomainEvent))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFrameworkDomainEvent(INamedTypeSymbol type)
    {
        if (type.Name == "IDomainEvent" &&
            type.ContainingNamespace?.ToDisplayString() == "EricksonLopez.Events.Contracts")
        {
            return true;
        }

        return type.AllInterfaces.Any(static i =>
            i.Name == "IDomainEvent" &&
            i.ContainingNamespace.ToDisplayString() == "EricksonLopez.Events.Contracts");
    }
}
