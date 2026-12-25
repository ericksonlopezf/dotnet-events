// Copyright © Erickson Lopez. MIT License.
using System;
using System.Text.Json;
using EricksonLopez.Events.Serialization.SystemTextJson;

namespace EricksonLopez.Events.CloudEvents.Serialization;

/// <summary>
/// Provides extension methods for configuring <see cref="JsonSerializerOptions"/> with CloudEvents v1.0.2 settings and event converters.
/// </summary>
public static class CloudEventsJsonSerializerOptionsExtensions
{
    /// <summary>
    /// Configures <see cref="JsonSerializerOptions"/> with CloudEvents v1.0.2 standard settings and idempotently registers
    /// all <c>EricksonLopez.Events</c> identifier, metadata, and envelope converters.
    /// </summary>
    /// <param name="options">The <see cref="JsonSerializerOptions"/> to configure.</param>
    /// <returns>The configured <see cref="JsonSerializerOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static JsonSerializerOptions ConfigureForCloudEvents(this JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.PropertyNameCaseInsensitive = true;
        options.AddEventsConverters();

        return options;
    }

    /// <summary>
    /// Configures <see cref="JsonSerializerOptions"/> for CloudEvents v1.0.2 and idempotently registers
    /// <see cref="CloudEventsJsonSerializerContext.Default"/> in <see cref="JsonSerializerOptions.TypeInfoResolverChain"/>
    /// for zero-reflection Native AOT serialization of <see cref="CloudEvent{TData}"/> payloads using
    /// <see cref="System.Text.Json.JsonElement"/>, <see cref="string"/>, or <see cref="byte"/> arrays.
    /// </summary>
    /// <param name="options">The <see cref="JsonSerializerOptions"/> to configure.</param>
    /// <returns>The configured <see cref="JsonSerializerOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static JsonSerializerOptions AddCloudEventsJsonContext(this JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.ConfigureForCloudEvents();

        if (!options.TypeInfoResolverChain.Contains(CloudEventsJsonSerializerContext.Default))
        {
            options.TypeInfoResolverChain.Add(CloudEventsJsonSerializerContext.Default);
        }

        return options;
    }
}
