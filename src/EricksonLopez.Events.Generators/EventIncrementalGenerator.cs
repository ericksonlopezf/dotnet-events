// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EricksonLopez.Events.Generators;

/// <summary>
/// Provides incremental source generation for discovering event types, handlers, and emitting compile-time registries.
/// </summary>
/// <remarks>
/// Emits <c>GeneratedEventRegistry</c> for compile-time event descriptors,
/// <c>GeneratedEventServiceCollectionExtensions</c> (<c>AddGeneratedEventHandlers</c>) for dependency injection
/// handler registration, and <c>GeneratedEventEnvelopeConverterInitializer</c> for Native AOT JSON converter registration
/// when <c>EricksonLopez.Events.Serialization.SystemTextJson</c> is referenced.
/// </remarks>
[Generator]
public sealed class EventIncrementalGenerator : IIncrementalGenerator
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var capabilities = context.CompilationProvider.Select(static (compilation, ct) =>
            GetCompilationCapabilities(compilation, ct));

        // 1. Discover Event Types (supports partial declarations and structs/records/classes)
        var eventTypes = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (s, _) => s is TypeDeclarationSyntax and not InterfaceDeclarationSyntax,
                transform: static (ctx, cancellationToken) => GetEventModel(ctx, cancellationToken))
            .Where(static m => m is not null);

        var collectedEvents = eventTypes.Collect().Combine(capabilities);

        context.RegisterSourceOutput(
            collectedEvents,
            static (spc, pair) => ExecuteEvents(spc, pair.Left!, pair.Right));

        // 2. Discover Reference-Type Event Handler Types (excludes struct and record struct handlers)
        var handlerTypes = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (s, _) =>
                    (s is ClassDeclarationSyntax ||
                     (s is RecordDeclarationSyntax rds && !rds.IsKind(SyntaxKind.RecordStructDeclaration))),
                transform: static (ctx, cancellationToken) => GetHandlerModel(ctx, cancellationToken))
            .Where(static m => m is not null);

        var collectedHandlers = handlerTypes.Collect()
            .Combine(eventTypes.Collect())
            .Combine(capabilities);

        context.RegisterSourceOutput(
            collectedHandlers,
            static (spc, tuple) => ExecuteHandlers(
                spc,
                tuple.Left.Left!,
                tuple.Left.Right.Any(static e => e is { IsPublic: true }),
                tuple.Right));
    }

    private static CompilationCapabilities GetCompilationCapabilities(
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        bool canEmitHandlers =
            compilation.GetTypeByMetadataName("EricksonLopez.Events.Bus.Registry.HandlerDescriptor") is not null &&
            compilation.GetTypeByMetadataName("Microsoft.Extensions.DependencyInjection.IServiceCollection") is not null;

        bool hasEnvelopeConverterFactory =
            compilation.GetTypeByMetadataName("EricksonLopez.Events.Serialization.SystemTextJson.Converters.EventEnvelopeJsonConverterFactory") is not null;

        string? assemblySource = null;
        foreach (var attr in compilation.Assembly.GetAttributes())
        {
            var attrClass = attr.AttributeClass;
            if (attrClass is null)
            {
                continue;
            }

            var attrName = attrClass.Name;
            var shortName = attrName.EndsWith("Attribute", StringComparison.Ordinal)
                ? attrName.Substring(0, attrName.Length - "Attribute".Length)
                : attrName;

            if (shortName == "EventSource")
            {
                var val = GetAttributeArgumentValue(attr, cancellationToken);
                if (!string.IsNullOrWhiteSpace(val))
                {
                    assemblySource = val;
                }
            }
        }

        return new CompilationCapabilities(canEmitHandlers, hasEnvelopeConverterFactory, assemblySource);
    }

    private static bool IsEffectivelyPublic(INamedTypeSymbol symbol)
    {
        for (INamedTypeSymbol? current = symbol; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility != Accessibility.Public || current.IsFileLocal)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAccessibleWithinAssembly(INamedTypeSymbol symbol)
    {
        for (INamedTypeSymbol? current = symbol; current is not null; current = current.ContainingType)
        {
            if (current.IsFileLocal ||
                current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }

    private static EventTypeModel? GetEventModel(GeneratorSyntaxContext ctx, CancellationToken cancellationToken)
    {
        var typeSyntax = (TypeDeclarationSyntax)ctx.Node;

        if (ctx.SemanticModel.GetDeclaredSymbol(typeSyntax, cancellationToken) is not INamedTypeSymbol symbol ||
            symbol.TypeKind == TypeKind.Interface ||
            symbol.IsAbstract ||
            symbol.IsGenericType ||
            !IsAccessibleWithinAssembly(symbol))
        {
            return null;
        }

        bool isPublic = IsEffectivelyPublic(symbol);
        bool implementsIEvent = symbol.AllInterfaces.Any(static i =>
            i.Name == "IEvent" &&
            i.ContainingNamespace.ToDisplayString() == "EricksonLopez.Events.Contracts");

        if (!isPublic && !implementsIEvent)
        {
            return null;
        }

        string? eventName = null;
        uint version = 1;
        string? source = null;

        foreach (var attr in symbol.GetAttributes())
        {
            if (attr.AttributeClass is null)
            {
                continue;
            }

            var attrName = attr.AttributeClass.Name;
            var shortName = attrName.EndsWith("Attribute", StringComparison.Ordinal)
                ? attrName.Substring(0, attrName.Length - "Attribute".Length)
                : attrName;

            switch (shortName)
            {
                case "EventName":
                    var nameVal = GetAttributeArgumentValue(attr, cancellationToken);
                    if (!string.IsNullOrEmpty(nameVal))
                    {
                        eventName = nameVal;
                    }
                    break;

                case "EventVersion":
                    var verStr = GetAttributeArgumentValue(attr, cancellationToken);
                    if (uint.TryParse(verStr, out var verVal) && verVal > 0)
                    {
                        version = verVal;
                    }
                    break;

                case "EventSource":
                    var srcVal = GetAttributeArgumentValue(attr, cancellationToken);
                    if (!string.IsNullOrEmpty(srcVal))
                    {
                        source = srcVal;
                    }
                    break;
            }
        }

        if (!implementsIEvent && eventName is null)
        {
            return null;
        }

        eventName ??= symbol.Name;
        var fullTypeName = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        return new EventTypeModel(fullTypeName, eventName, version, source, implementsIEvent, isPublic);
    }

    private static HandlerTypeModel? GetHandlerModel(GeneratorSyntaxContext ctx, CancellationToken cancellationToken)
    {
        var typeSyntax = (TypeDeclarationSyntax)ctx.Node;

        if (ctx.SemanticModel.GetDeclaredSymbol(typeSyntax, cancellationToken) is not INamedTypeSymbol symbol ||
            symbol.IsValueType ||
            symbol.IsAbstract ||
            symbol.IsGenericType ||
            !IsEffectivelyPublic(symbol))
        {
            return null;
        }

        var handledEventTypes = new List<HandledEventTypeModel>();

        foreach (var iface in symbol.AllInterfaces)
        {
            if (iface.ContainingNamespace.ToDisplayString() == "EricksonLopez.Events.Contracts" &&
                iface.TypeArguments.Length == 1)
            {
                if (iface.Name == "IEventHandler")
                {
                    var eventTypeSymbol = iface.TypeArguments[0];
                    handledEventTypes.Add(new HandledEventTypeModel(
                        eventTypeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        IsEnvelope: false));
                }
                else if (iface.Name == "IEnvelopeEventHandler")
                {
                    var eventTypeSymbol = iface.TypeArguments[0];
                    handledEventTypes.Add(new HandledEventTypeModel(
                        eventTypeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        IsEnvelope: true));
                }
            }
        }

        if (handledEventTypes.Count == 0)
        {
            return null;
        }

        var fullHandlerTypeName = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var distinctEventTypes = handledEventTypes
            .Distinct()
            .OrderBy(static e => e.FullEventTypeName, StringComparer.Ordinal)
            .ThenBy(static e => e.IsEnvelope)
            .ToArray();
        return new HandlerTypeModel(fullHandlerTypeName, new EquatableArray<HandledEventTypeModel>(distinctEventTypes));
    }

    private static string? GetAttributeArgumentValue(AttributeData attr, CancellationToken ct)
    {
        if (attr.ConstructorArguments.Length > 0)
        {
            return attr.ConstructorArguments[0].Value?.ToString();
        }

        if (attr.ApplicationSyntaxReference is { } syntaxRef &&
            syntaxRef.GetSyntax(ct) is AttributeSyntax syntax &&
            syntax.ArgumentList is { Arguments.Count: > 0 } argList &&
            argList.Arguments[0].Expression is LiteralExpressionSyntax lit &&
            !lit.IsKind(SyntaxKind.NullLiteralExpression))
        {
            return lit.Token.ValueText;
        }

        return null;
    }

    private static void ExecuteEvents(
        SourceProductionContext spc,
        ImmutableArray<EventTypeModel> events,
        CompilationCapabilities capabilities)
    {
        if (events.IsDefaultOrEmpty)
        {
            return;
        }

        var allDistinctEvents = events
            .GroupBy(static e => e.FullTypeName, StringComparer.Ordinal)
            .Select(static g => g.First())
            .OrderBy(static e => e.FullTypeName, StringComparer.Ordinal)
            .ToList();

        var distinctEvents = allDistinctEvents.Where(static e => e.IsPublic).ToList();
        if (distinctEvents.Count > 0)
        {
            var sb = new StringBuilder();
            sb.Append("// <auto-generated />\n");
            sb.Append("#nullable enable\n\n");
            sb.Append("namespace EricksonLopez.Events.Generated;\n\n");
            sb.Append("/// <summary>\n");
            sb.Append("/// Provides a compile-time generated event registry containing zero-reflection descriptors.\n");
            sb.Append("/// </summary>\n");
            sb.Append("[global::System.CodeDom.Compiler.GeneratedCode(\"EricksonLopez.Events.Generators\", \"3.0.0\")]\n");
            sb.Append("[global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]\n");
            sb.Append("public static class GeneratedEventRegistry\n");
            sb.Append("{\n");
            sb.Append("    /// <summary>\n");
            sb.Append("    /// Creates an immutable <see cref=\"global::EricksonLopez.Events.Registry.IEventTypeRegistry\"/> with all compile-time discovered event descriptors.\n");
            sb.Append("    /// </summary>\n");
            sb.Append("    /// <returns>An immutable <see cref=\"global::EricksonLopez.Events.Registry.IEventTypeRegistry\"/> containing all discovered event descriptors.</returns>\n");
            sb.Append("    public static global::EricksonLopez.Events.Registry.IEventTypeRegistry CreateRegistry()\n");
            sb.Append("    {\n");
            sb.Append($"        var descriptors = new global::System.Collections.Generic.List<global::EricksonLopez.Events.Registry.EventTypeDescriptor>({distinctEvents.Count});\n\n");

            foreach (var ev in distinctEvents)
            {
                var effectiveSource = ev.Source ?? capabilities.AssemblyEventSource;
                var sourceStr = effectiveSource is not null ? SymbolDisplay.FormatLiteral(effectiveSource, quote: true) : "null";
                var eventNameStr = SymbolDisplay.FormatLiteral(ev.EventName, quote: true);
                sb.Append("        descriptors.Add(new global::EricksonLopez.Events.Registry.EventTypeDescriptor(\n");
                sb.Append($"            typeof({ev.FullTypeName}),\n");
                sb.Append($"            new global::EricksonLopez.Events.Identifiers.EventType({eventNameStr}),\n");
                sb.Append($"            new global::EricksonLopez.Events.Identifiers.EventVersion({ev.Version}u),\n");
                sb.Append($"            {sourceStr}));\n\n");
            }

            sb.Append("        return new global::EricksonLopez.Events.Registry.EventTypeRegistry(descriptors);\n");
            sb.Append("    }\n");
            sb.Append("}\n");

            spc.AddSource("GeneratedEventRegistry.g.cs", SourceText.From(sb.ToString(), Encoding.UTF8));
        }

        if (capabilities.HasEnvelopeConverterFactory)
        {
            var serializableEvents = allDistinctEvents.Where(static e => e.ImplementsIEvent).ToList();
            if (serializableEvents.Count > 0)
            {
                var aotSb = new StringBuilder();
                aotSb.Append("// <auto-generated />\n");
                aotSb.Append("#nullable enable\n");
                aotSb.Append("#pragma warning disable CA2255\n\n");
                aotSb.Append("namespace EricksonLopez.Events.Generated;\n\n");
                aotSb.Append("[global::System.CodeDom.Compiler.GeneratedCode(\"EricksonLopez.Events.Generators\", \"3.0.0\")]\n");
                aotSb.Append("[global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]\n");
                aotSb.Append("internal static class GeneratedEventEnvelopeConverterInitializer\n");
                aotSb.Append("{\n");
                aotSb.Append("    [global::System.Runtime.CompilerServices.ModuleInitializer]\n");
                aotSb.Append("    internal static void Initialize()\n");
                aotSb.Append("    {\n");
                foreach (var ev in serializableEvents)
                {
                    aotSb.Append($"        global::EricksonLopez.Events.Serialization.SystemTextJson.Converters.EventEnvelopeJsonConverterFactory.RegisterConverter<{ev.FullTypeName}>();\n");
                }
                aotSb.Append("    }\n");
                aotSb.Append("}\n");

                spc.AddSource("GeneratedEventEnvelopeConverterInitializer.g.cs", SourceText.From(aotSb.ToString(), Encoding.UTF8));
            }
        }
    }

    private static void ExecuteHandlers(
        SourceProductionContext spc,
        ImmutableArray<HandlerTypeModel> handlers,
        bool hasGeneratedEventRegistry,
        CompilationCapabilities capabilities)
    {
        if (handlers.IsDefaultOrEmpty || !capabilities.CanEmitHandlerExtensions)
        {
            return;
        }

        var distinctHandlers = handlers
            .GroupBy(static h => h.FullHandlerTypeName, StringComparer.Ordinal)
            .Select(static g => g.First())
            .OrderBy(static h => h.FullHandlerTypeName, StringComparer.Ordinal)
            .ToList();

        var sb = new StringBuilder();
        sb.Append("// <auto-generated />\n");
        sb.Append("#nullable enable\n\n");
        sb.Append("namespace Microsoft.Extensions.DependencyInjection;\n\n");
        sb.Append("using global::Microsoft.Extensions.DependencyInjection;\n");
        sb.Append("using global::Microsoft.Extensions.DependencyInjection.Extensions;\n\n");
        sb.Append("/// <summary>\n");
        sb.Append("/// Provides compile-time generated dependency injection extension methods for discovered event handlers.\n");
        sb.Append("/// </summary>\n");
        sb.Append("[global::System.CodeDom.Compiler.GeneratedCode(\"EricksonLopez.Events.Generators\", \"3.0.0\")]\n");
        sb.Append("[global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]\n");
        sb.Append("public static class GeneratedEventServiceCollectionExtensions\n");
        sb.Append("{\n");
        sb.Append("    /// <summary>\n");
        sb.Append("    /// Registers all compile-time discovered event handlers in the service collection.\n");
        sb.Append("    /// </summary>\n");
        sb.Append("    /// <param name=\"services\">The service collection to register handlers in.</param>\n");
        sb.Append("    /// <param name=\"lifetime\">The service lifetime for registered handlers. The default value is <see cref=\"global::Microsoft.Extensions.DependencyInjection.ServiceLifetime.Scoped\"/>.</param>\n");
        sb.Append("    /// <returns>The same <paramref name=\"services\"/> instance so that multiple registration calls can be chained.</returns>\n");
        sb.Append("    /// <exception cref=\"global::System.ArgumentNullException\"><paramref name=\"services\"/> is <see langword=\"null\"/>.</exception>\n");
        sb.Append("    public static global::Microsoft.Extensions.DependencyInjection.IServiceCollection AddGeneratedEventHandlers(\n");
        sb.Append("        this global::Microsoft.Extensions.DependencyInjection.IServiceCollection services,\n");
        sb.Append("        global::Microsoft.Extensions.DependencyInjection.ServiceLifetime lifetime = global::Microsoft.Extensions.DependencyInjection.ServiceLifetime.Scoped)\n");
        sb.Append("    {\n");
        sb.Append("        global::System.ArgumentNullException.ThrowIfNull(services);\n\n");

        if (hasGeneratedEventRegistry)
        {
            sb.Append("        global::EricksonLopez.Events.Registry.StaticEventTypeRegistry.TryInitialize(\n");
            sb.Append("            global::EricksonLopez.Events.Generated.GeneratedEventRegistry.CreateRegistry());\n\n");
        }

        foreach (var handler in distinctHandlers)
        {
            sb.Append("        services.TryAdd(new global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor(\n");
            sb.Append($"            typeof({handler.FullHandlerTypeName}),\n");
            sb.Append($"            typeof({handler.FullHandlerTypeName}),\n");
            sb.Append("            lifetime));\n\n");

            foreach (var eventType in handler.HandledEventTypes)
            {
                var iface = eventType.IsEnvelope
                    ? "global::EricksonLopez.Events.Contracts.IEnvelopeEventHandler"
                    : "global::EricksonLopez.Events.Contracts.IEventHandler";
                sb.Append("        services.Add(new global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor(\n");
                sb.Append($"            typeof({iface}<{eventType.FullEventTypeName}>),\n");
                sb.Append($"            static sp => global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<{handler.FullHandlerTypeName}>(sp),\n");
                sb.Append("            lifetime));\n\n");

                if (!eventType.IsEnvelope)
                {
                    sb.Append("        services.AddSingleton(new global::EricksonLopez.Events.Bus.Extensions.HandlerRegistrationToken(\n");
                    sb.Append($"            typeof({eventType.FullEventTypeName}),\n");
                    sb.Append("            new global::EricksonLopez.Events.Bus.Registry.HandlerDescriptor(\n");
                    sb.Append($"                typeof({handler.FullHandlerTypeName}),\n");
                    sb.Append($"                typeof({iface}<{eventType.FullEventTypeName}>),\n");
                    sb.Append($"                static (inst, evt, ct) => (({iface}<{eventType.FullEventTypeName}>)inst).HandleAsync(({eventType.FullEventTypeName})evt, ct),\n");
                    sb.Append($"                new global::EricksonLopez.Events.Bus.Registry.HandlerInvoker<{eventType.FullEventTypeName}>(static (inst, evt, ct) => (({iface}<{eventType.FullEventTypeName}>)inst).HandleAsync(evt, ct)))));\n\n");
                }
                else
                {
                    sb.Append("        services.AddSingleton(new global::EricksonLopez.Events.Bus.Extensions.HandlerRegistrationToken(\n");
                    sb.Append($"            typeof({eventType.FullEventTypeName}),\n");
                    sb.Append("            new global::EricksonLopez.Events.Bus.Registry.HandlerDescriptor(\n");
                    sb.Append($"                typeof({handler.FullHandlerTypeName}),\n");
                    sb.Append($"                typeof({iface}<{eventType.FullEventTypeName}>),\n");
                    sb.Append("                static (inst, evt, ct) =>\n");
                    sb.Append("                {\n");
                    sb.Append($"                    var typedEvent = ({eventType.FullEventTypeName})evt;\n");
                    sb.Append($"                    var envelope = global::EricksonLopez.Events.Context.EventContext.Current as global::EricksonLopez.Events.Envelopes.IEventEnvelope<{eventType.FullEventTypeName}>\n");
                    sb.Append("                        ?? global::EricksonLopez.Events.Envelopes.EventEnvelope.Create(typedEvent, global::EricksonLopez.Events.Context.EventContext.Metadata);\n");
                    sb.Append($"                    return (({iface}<{eventType.FullEventTypeName}>)inst).HandleAsync(envelope, ct);\n");
                    sb.Append("                },\n");
                    sb.Append($"                new global::EricksonLopez.Events.Bus.Registry.HandlerInvoker<{eventType.FullEventTypeName}>(static (inst, evt, ct) =>\n");
                    sb.Append("                {\n");
                    sb.Append($"                    var envelope = global::EricksonLopez.Events.Context.EventContext.Current as global::EricksonLopez.Events.Envelopes.IEventEnvelope<{eventType.FullEventTypeName}>\n");
                    sb.Append("                        ?? global::EricksonLopez.Events.Envelopes.EventEnvelope.Create(evt, global::EricksonLopez.Events.Context.EventContext.Metadata);\n");
                    sb.Append($"                    return (({iface}<{eventType.FullEventTypeName}>)inst).HandleAsync(envelope, ct);\n");
                    sb.Append("                }))));\n\n");
                }
            }
        }

        sb.Append("        return services;\n");
        sb.Append("    }\n");
        sb.Append("}\n");

        spc.AddSource("GeneratedEventServiceCollectionExtensions.g.cs", SourceText.From(sb.ToString(), Encoding.UTF8));
    }

    private readonly record struct CompilationCapabilities(
        bool CanEmitHandlerExtensions,
        bool HasEnvelopeConverterFactory,
        string? AssemblyEventSource);

    private sealed record EventTypeModel(
        string FullTypeName,
        string EventName,
        uint Version,
        string? Source,
        bool ImplementsIEvent,
        bool IsPublic);

    private sealed record HandledEventTypeModel(
        string FullEventTypeName,
        bool IsEnvelope);

    private sealed record HandlerTypeModel(
        string FullHandlerTypeName,
        EquatableArray<HandledEventTypeModel> HandledEventTypes);

    internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
        where T : IEquatable<T>
    {
        private readonly T[]? _array;

        public EquatableArray(T[] array) => _array = array;

        public int Count => _array?.Length ?? 0;

        public bool Equals(EquatableArray<T> other)
        {
            if (_array is null) return other._array is null;
            if (other._array is null) return false;
            if (ReferenceEquals(_array, other._array)) return true;
            if (_array.Length != other._array.Length) return false;
            for (int i = 0; i < _array.Length; i++)
            {
                if (!_array[i].Equals(other._array[i])) return false;
            }
            return true;
        }

        public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

        public override int GetHashCode()
        {
            if (_array is null) return 0;
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < _array.Length; i++)
                {
                    hash = hash * 31 + _array[i].GetHashCode();
                }
                return hash;
            }
        }

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(_array ?? Array.Empty<T>())).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
