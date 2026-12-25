// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;

namespace EricksonLopez.Events.Serialization.SystemTextJson;

/// <summary>
/// Provides extension methods for configuring <see cref="JsonSerializerOptions"/> with event serialization converters.
/// </summary>
public static class EventsJsonSerializerOptionsExtensions
{
    /// <summary>
    /// Idempotently adds Native AOT compatible event serialization converters (including polymorphic <c>IEventEnvelope</c> support)
    /// to the options instance.
    /// </summary>
    /// <param name="options">The <see cref="JsonSerializerOptions"/> instance to configure.</param>
    /// <param name="registry">
    /// An optional <see cref="IEventTypeRegistry"/> used for polymorphic <c>IEventEnvelope</c> deserialization.
    /// When <see langword="null"/>, <see cref="StaticEventTypeRegistry.Current"/> is used dynamically.
    /// </param>
    /// <returns>The configured <see cref="JsonSerializerOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static JsonSerializerOptions AddEventsConverters(
        this JsonSerializerOptions options,
        IEventTypeRegistry? registry = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        AddIfMissing(options.Converters, static () => new EventIdJsonConverter());
        AddIfMissing(options.Converters, static () => new EventTypeJsonConverter());
        AddIfMissing(options.Converters, static () => new EventVersionJsonConverter());
        AddIfMissing(options.Converters, static () => new CorrelationIdJsonConverter());
        AddIfMissing(options.Converters, static () => new CausationIdJsonConverter());
        AddIfMissing(options.Converters, static () => new TenantIdJsonConverter());
        AddIfMissing(options.Converters, static () => new EventMetadataJsonConverter());
        AddIfMissing(options.Converters, static () => new EventEnvelopeJsonConverterFactory());

        if (registry is not null)
        {
            for (int i = options.Converters.Count - 1; i >= 0; i--)
            {
                if (options.Converters[i] is PolymorphicEventEnvelopeJsonConverter)
                {
                    options.Converters.RemoveAt(i);
                }
            }
            options.Converters.Add(new PolymorphicEventEnvelopeJsonConverter(registry));
        }
        else
        {
            AddIfMissing(options.Converters, static () => new PolymorphicEventEnvelopeJsonConverter());
        }

        return options;
    }

    /// <summary>
    /// Pre-registers an AOT-compiled <see cref="EventEnvelopeJsonConverter{TEvent}"/> for <typeparamref name="TEvent"/>
    /// (including <c>readonly record struct</c> and <c>internal</c> events) and adds it to <paramref name="options"/>.
    /// </summary>
    /// <typeparam name="TEvent">The event payload type.</typeparam>
    /// <param name="options">The <see cref="JsonSerializerOptions"/> instance to configure.</param>
    /// <returns>The configured <see cref="JsonSerializerOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static JsonSerializerOptions AddEventEnvelopeConverter<TEvent>(this JsonSerializerOptions options)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(options);

        EventEnvelopeJsonConverterFactory.RegisterConverter<TEvent>();
        AddIfMissing(options.Converters, static () => new EventEnvelopeJsonConverter<TEvent>());
        return options;
    }

    /// <summary>
    /// Creates a new <see cref="JsonSerializerOptions"/> instance configured with default event serialization converters.
    /// </summary>
    /// <param name="registry">An optional <see cref="IEventTypeRegistry"/> for polymorphic <c>IEventEnvelope</c> resolution.</param>
    /// <returns>A new <see cref="JsonSerializerOptions"/> instance configured for event serialization.</returns>
    public static JsonSerializerOptions CreateDefaultOptions(IEventTypeRegistry? registry = null)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        return options.AddEventsConverters(registry);
    }

    private static void AddIfMissing<TConverter>(IList<JsonConverter> converters, Func<TConverter> factory)
        where TConverter : JsonConverter
    {
        for (int i = 0; i < converters.Count; i++)
        {
            if (converters[i] is TConverter)
            {
                return;
            }
        }

        converters.Add(factory());
    }
}
