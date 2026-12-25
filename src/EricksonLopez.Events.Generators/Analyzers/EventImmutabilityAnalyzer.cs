// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Events.Generators.Analyzers;

/// <summary>
/// Provides diagnostic analysis enforcing immutability on types implementing event contracts.
/// </summary>
/// <remarks>
/// Inspects concrete types implementing <c>IEvent</c> and reports <see cref="DiagnosticId"/> (<c>ELE001</c>) for
/// externally accessible non-init property setters or mutable fields, and <see cref="MutableCollectionDiagnosticId"/>
/// (<c>ELE006</c>) for properties typed as mutable collection types.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EventImmutabilityAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Gets the diagnostic identifier for mutable event properties and fields.
    /// </summary>
    public const string DiagnosticId = "ELE001";

    /// <summary>
    /// Gets the diagnostic identifier for mutable collection properties in event types.
    /// </summary>
    public const string MutableCollectionDiagnosticId = "ELE006";

    private const string Category = "DDD.Design";

    private static readonly LocalizableString Title = "Event types must be immutable";
    private static readonly LocalizableString MessageFormat = "Type '{0}' implements '{1}' but has mutable member '{2}'. Events must be immutable records or have get/init-only properties and readonly fields.";
    private static readonly LocalizableString Description = "Domain events and integration events represent facts that have happened in the past and must be immutable.";

    private static readonly LocalizableString MutableCollectionTitle = "Event properties should use immutable collection types";
    private static readonly LocalizableString MutableCollectionMessageFormat = "Property '{0}' in event '{1}' has mutable collection type '{2}'. Event properties should use immutable collections (e.g., IReadOnlyList<T>, ImmutableArray<T>) to prevent payload tampering across handlers.";
    private static readonly LocalizableString MutableCollectionDescription = "Events are shared in-memory across handlers by reference. Mutable collection types allow handlers to mutate the payload, violating deep immutability.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://github.com/ericksonlopezf/dotnet-events/blob/main/docs/analyzers.md#ele001");

    private static readonly DiagnosticDescriptor MutableCollectionRule = new(
        MutableCollectionDiagnosticId,
        MutableCollectionTitle,
        MutableCollectionMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: MutableCollectionDescription,
        helpLinkUri: "https://github.com/ericksonlopezf/dotnet-events/blob/main/docs/analyzers.md#ele006");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(Rule, MutableCollectionRule);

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

        var eventInterface = namedType.AllInterfaces.FirstOrDefault(static i =>
            i.Name == "IEvent" &&
            i.ContainingNamespace.ToDisplayString() == "EricksonLopez.Events.Contracts");

        if (eventInterface is null)
        {
            return;
        }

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

                if (member is IPropertySymbol property)
                {
                    if (!IsExternallyAccessible(property.DeclaredAccessibility))
                    {
                        continue;
                    }

                    if (property.SetMethod is not null &&
                        !property.SetMethod.IsInitOnly &&
                        IsExternallyAccessible(property.SetMethod.DeclaredAccessibility) &&
                        reportedMembers.Add($"ELE001:{property.Name}"))
                    {
                        var location = GetSourceLocation(property, namedType);
                        context.ReportDiagnostic(Diagnostic.Create(
                            Rule,
                            location,
                            namedType.Name,
                            eventInterface.Name,
                            property.Name));
                    }

                    if (IsMutableCollection(property.Type) &&
                        reportedMembers.Add($"ELE006:{property.Name}"))
                    {
                        var location = GetSourceLocation(property, namedType);
                        context.ReportDiagnostic(Diagnostic.Create(
                            MutableCollectionRule,
                            location,
                            property.Name,
                            namedType.Name,
                            property.Type.ToDisplayString()));
                    }
                }
                else if (member is IFieldSymbol { IsReadOnly: false, IsConst: false } field &&
                         IsExternallyAccessible(field.DeclaredAccessibility) &&
                         reportedMembers.Add($"ELE001:{field.Name}"))
                {
                    var location = GetSourceLocation(field, namedType);
                    context.ReportDiagnostic(Diagnostic.Create(
                        Rule,
                        location,
                        namedType.Name,
                        eventInterface.Name,
                        field.Name));
                }
            }
        }
    }

    private static bool IsExternallyAccessible(Accessibility accessibility) =>
        accessibility is Accessibility.Public
            or Accessibility.Internal
            or Accessibility.Protected
            or Accessibility.ProtectedOrInternal;

    private static Location GetSourceLocation(ISymbol member, INamedTypeSymbol fallbackType)
    {
        foreach (var loc in member.Locations)
        {
            if (loc.IsInSource)
            {
                return loc;
            }
        }

        return fallbackType.Locations.FirstOrDefault() ?? Location.None;
    }

    private static bool IsMutableCollection(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol)
        {
            return true;
        }

        if (type is not INamedTypeSymbol namedType)
        {
            return false;
        }

        var ns = namedType.ContainingNamespace?.ToDisplayString();
        if (ns is "System.Collections.Generic" or "System.Collections.ObjectModel")
        {
            return namedType.Name is "List" or "Dictionary" or "HashSet" or "Collection"
                or "Queue" or "Stack" or "SortedSet" or "SortedDictionary" or "SortedList" or "LinkedList"
                or "IList" or "IDictionary" or "ICollection" or "ISet" or "ObservableCollection";
        }

        if (ns == "System.Collections.Concurrent")
        {
            return namedType.Name is "ConcurrentDictionary" or "ConcurrentQueue"
                or "ConcurrentStack" or "ConcurrentBag";
        }

        if (ns == "System.Collections")
        {
            return namedType.Name is "ArrayList" or "Hashtable" or "IList" or "IDictionary";
        }

        return false;
    }
}
