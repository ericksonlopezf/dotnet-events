// Copyright © Erickson Lopez. MIT License.
using System;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Diagnostics;
using global::OpenTelemetry.Metrics;
using global::OpenTelemetry.Trace;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.OpenTelemetry;

/// <summary>
/// Provides extension methods for registering event instrumentation and W3C Trace Context propagation with OpenTelemetry.
/// </summary>
public static class EventsOpenTelemetryExtensions
{
    /// <summary>
    /// Adds event distributed tracing instrumentation to the tracer provider.
    /// </summary>
    /// <param name="builder">The <see cref="TracerProviderBuilder"/> to configure.</param>
    /// <returns>The configured <see cref="TracerProviderBuilder"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static TracerProviderBuilder AddEventsInstrumentation(this TracerProviderBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddSource(EventsDiagnostics.SourceName)
                      .AddSource(Bus.Diagnostics.EventBusDiagnostics.SourceName);
    }

    /// <summary>
    /// Adds event metrics instrumentation to the meter provider.
    /// </summary>
    /// <param name="builder">The <see cref="MeterProviderBuilder"/> to configure.</param>
    /// <returns>The configured <see cref="MeterProviderBuilder"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static MeterProviderBuilder AddEventsInstrumentation(this MeterProviderBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddMeter(EventsDiagnostics.SourceName)
                      .AddMeter(Bus.Diagnostics.EventBusDiagnostics.SourceName);
    }

    /// <summary>
    /// Registers <see cref="TraceContextPropagationMiddleware"/> into the <see cref="IServiceCollection"/>
    /// so active W3C <c>traceparent</c>, <c>tracestate</c>, and <c>baggage</c> headers are automatically injected
    /// into ambient event metadata during <c>IEventBus</c> publication.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/> to configure.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddEventsTracePropagation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddEventMiddleware<TraceContextPropagationMiddleware>(ServiceLifetime.Singleton);
    }
}
