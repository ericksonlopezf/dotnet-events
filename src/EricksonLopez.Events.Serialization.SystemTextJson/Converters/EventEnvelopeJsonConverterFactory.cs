// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;

namespace EricksonLopez.Events.Serialization.SystemTextJson.Converters;

/// <summary>
/// Provides a Native AOT compatible <see cref="JsonConverterFactory"/> for constructing
/// <see cref="EventEnvelopeJsonConverter{TEvent}"/> instances for generic <see cref="EventEnvelope{TEvent}"/> types.
/// </summary>
/// <remarks>
/// Under Native AOT, closed <see cref="EventEnvelopeJsonConverter{TEvent}"/> factories for both reference-type and
/// value-type (<c>readonly record struct</c>) events are pre-registered at compile time by <c>EricksonLopez.Events.Generators</c>
/// or manually via <see cref="RegisterConverter{TEvent}"/>. Dynamic <c>MakeGenericType</c> instantiation is strictly
/// restricted to JIT runtimes where <see cref="RuntimeFeature.IsDynamicCodeSupported"/> is <see langword="true"/>.
/// </remarks>
public sealed class EventEnvelopeJsonConverterFactory : JsonConverterFactory
{
    private static readonly ConcurrentDictionary<Type, Func<JsonConverter>> s_registeredConverters = new();
    private static readonly ConcurrentDictionary<Type, Func<JsonElement, JsonSerializerOptions, IEventEnvelope>> s_polymorphicDeserializers = new();
    private static readonly ConcurrentDictionary<Type, Action<Utf8JsonWriter, IEventEnvelope, JsonSerializerOptions>> s_polymorphicSerializers = new();

    /// <summary>
    /// Pre-registers an AOT-compiled <see cref="EventEnvelopeJsonConverter{TEvent}"/> factory and polymorphic delegates
    /// for <typeparamref name="TEvent"/> without runtime reflection or dynamic code generation.
    /// </summary>
    /// <typeparam name="TEvent">The event payload type.</typeparam>
    public static void RegisterConverter<TEvent>() where TEvent : IEvent
    {
        s_registeredConverters[typeof(EventEnvelope<TEvent>)] = static () => new EventEnvelopeJsonConverter<TEvent>();

        s_polymorphicDeserializers[typeof(TEvent)] = static (element, options) =>
        {
            var typeInfo = (JsonTypeInfo<EventEnvelope<TEvent>>)options.GetTypeInfo(typeof(EventEnvelope<TEvent>));
            return element.Deserialize(typeInfo)
                ?? throw new JsonException($"Deserialized {nameof(EventEnvelope<TEvent>)}<{typeof(TEvent).Name}> resulted in null.");
        };

        s_polymorphicSerializers[typeof(EventEnvelope<TEvent>)] = static (writer, envelope, options) =>
        {
            var typeInfo = (JsonTypeInfo<EventEnvelope<TEvent>>)options.GetTypeInfo(typeof(EventEnvelope<TEvent>));
            JsonSerializer.Serialize(writer, (EventEnvelope<TEvent>)envelope, typeInfo);
        };
    }

    internal static bool TryDeserializePolymorphic(
        Type payloadClrType,
        JsonElement element,
        JsonSerializerOptions options,
        [NotNullWhen(true)] out IEventEnvelope? envelope)
    {
        if (s_polymorphicDeserializers.TryGetValue(payloadClrType, out var deserializer))
        {
            envelope = deserializer(element, options);
            return true;
        }

        if (RuntimeFeature.IsDynamicCodeSupported)
        {
            envelope = DeserializePolymorphicDynamic(payloadClrType, element, options);
            return true;
        }

        envelope = null;
        return false;
    }

    internal static bool TrySerializePolymorphic(
        Utf8JsonWriter writer,
        IEventEnvelope envelope,
        JsonSerializerOptions options)
    {
        var envelopeType = envelope.GetType();
        if (s_polymorphicSerializers.TryGetValue(envelopeType, out var serializer))
        {
            serializer(writer, envelope, options);
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);

        if (s_registeredConverters.ContainsKey(typeToConvert))
        {
            return true;
        }

        if (!typeToConvert.IsGenericType || typeToConvert.ContainsGenericParameters)
        {
            return false;
        }

        var genericTypeDefinition = typeToConvert.GetGenericTypeDefinition();
        if (genericTypeDefinition != typeof(EventEnvelope<>))
        {
            return false;
        }

        var eventType = typeToConvert.GetGenericArguments()[0];
        return typeof(IEvent).IsAssignableFrom(eventType);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="typeToConvert"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// Dynamic code generation is disabled (for example, under Native AOT) and no converter factory was pre-registered for the event type.
    /// </exception>
    public override JsonConverter? CreateConverter(
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);
        ArgumentNullException.ThrowIfNull(options);

        if (s_registeredConverters.TryGetValue(typeToConvert, out var factory))
        {
            return factory();
        }

        var eventType = typeToConvert.GetGenericArguments()[0];
        if (!RuntimeFeature.IsDynamicCodeSupported)
        {
            throw new NotSupportedException(
                $"No AOT-compiled EventEnvelopeJsonConverter<{eventType.FullName}> is registered for '{typeToConvert.FullName}'. " +
                "Reference 'EricksonLopez.Events.Generators' for compile-time registration or call " +
                $"EventEnvelopeJsonConverterFactory.RegisterConverter<{eventType.Name}>() / options.AddEventEnvelopeConverter<{eventType.Name}>() at startup.");
        }

        return CreateDynamicConverter(eventType);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Strictly guarded by RuntimeFeature.IsDynamicCodeSupported; unreachable under Native AOT.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Strictly guarded by RuntimeFeature.IsDynamicCodeSupported; unreachable under Native AOT.")]
    private static JsonConverter? CreateDynamicConverter(Type eventType)
    {
        var converterType = typeof(EventEnvelopeJsonConverter<>).MakeGenericType(eventType);
        return (JsonConverter?)Activator.CreateInstance(converterType);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Strictly guarded by RuntimeFeature.IsDynamicCodeSupported; unreachable under Native AOT.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Strictly guarded by RuntimeFeature.IsDynamicCodeSupported; unreachable under Native AOT.")]
    private static IEventEnvelope DeserializePolymorphicDynamic(
        Type payloadClrType,
        JsonElement element,
        JsonSerializerOptions options)
    {
        var envelopeType = typeof(EventEnvelope<>).MakeGenericType(payloadClrType);
        var typeInfo = options.GetTypeInfo(envelopeType);
        return (IEventEnvelope?)element.Deserialize(typeInfo)
            ?? throw new JsonException($"Deserialized EventEnvelope<{payloadClrType.Name}> resulted in null.");
    }
}
