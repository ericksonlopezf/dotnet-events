// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Diagnostics;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.OpenTelemetry;
using EricksonLopez.Events.Showcase.Support;
using EricksonLopez.Events.Testing;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 09: Demonstrates all official satellite packages — CloudEvents v1.0.2, OpenTelemetry W3C propagation, and Testing DSL.
/// </summary>
public sealed class Level09_EcosystemAdapters : ILevel
{
    public int LevelNumber => 9;
    public string Title => "Official Satellite Packages & Ecosystem Adapters";

    public async Task RunAsync()
    {
        var orderEvt = new OrderPlacedIntegrationEvent(
            EventId.New(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            540.00m,
            "USD",
            ImmutableArray.Create("SKU-CLOUD-01"),
            DateTimeOffset.UtcNow);

        EventMetadata metadata = new EventMetadataBuilder()
            .WithCorrelationId(CorrelationId.New())
            .WithCausationId(CausationId.From("CMD-EXPORT-CE"))
            .WithTenantId(TenantId.From("tenant-cloudevents"))
            .WithSource("https://orders.showcase.internal")
            .WithHeader("X-Trace-Region", "eu-central-1")
            .Build();

        EventEnvelope<OrderPlacedIntegrationEvent> envelope = EventEnvelope.Create(orderEvt, metadata);

        // 1. EricksonLopez.Events.CloudEvents (string + Uri ToCloudEvent overloads, subject, AOT CloudEventsJsonSerializerContext)
        CloudEvent<OrderPlacedIntegrationEvent> ceFromStringSource = envelope.ToCloudEvent(
            defaultSource: "https://fallback.showcase.internal",
            schemaBaseUri: new Uri("https://schemas.showcase.internal/"),
            subject: $"orders/{orderEvt.OrderId}");

        CloudEvent<OrderPlacedIntegrationEvent> ceFromUriSource = envelope.ToCloudEvent(
            defaultSource: new Uri("urn:showcase:orders"),
            schemaBaseUri: new Uri("https://schemas.showcase.internal/"),
            subject: $"orders/{orderEvt.OrderId}");

        ShowcaseAssert.Equal("1.0", ceFromStringSource.SpecVersion, "CloudEvent SpecVersion is 1.0.");
        ShowcaseAssert.Equal(ceFromStringSource.Id, ceFromUriSource.Id, "Both ToCloudEvent overloads match.");

        EventEnvelope<OrderPlacedIntegrationEvent> roundtrippedEnvelope = ceFromUriSource.ToEventEnvelope();
        ShowcaseAssert.Equal(envelope.Id, roundtrippedEnvelope.Id, "ToEventEnvelope preserves EventId.");

        // Both CloudEvent<TData> constructors + AOT CloudEventsJsonSerializerContext
        var directCe = new CloudEvent<string>(
            id: "ext-non-uuid-42",
            source: new Uri("https://gateway.showcase.internal"),
            type: "showcase.raw.message",
            data: "{\"status\":\"ok\"}",
            time: DateTimeOffset.UtcNow,
            dataContentType: "application/json",
            dataSchema: null,
            correlationId: metadata.CorrelationId.Value,
            causationId: metadata.CausationId.Value,
            tenantId: metadata.TenantId.Value,
            extensionAttributes: new Dictionary<string, object?> { ["region"] = "eu1" },
            subject: "gateway/ping");

        JsonSerializerOptions ceJsonOptions = new JsonSerializerOptions().AddCloudEventsJsonContext();
        string ceJson = JsonSerializer.Serialize(directCe, CloudEventsJsonSerializerContext.Default.CloudEventString);
        CloudEvent<string>? deserializedCe = JsonSerializer.Deserialize(ceJson, CloudEventsJsonSerializerContext.Default.CloudEventString);
        ShowcaseAssert.True(deserializedCe is not null && deserializedCe.Subject == "gateway/ping",
            "CloudEventsJsonSerializerContext roundtrips CloudEvent<string> without reflection.");

        // Fluent ConfigureForCloudEvents() with explicit AOT CloudEventsJsonSerializerContext attachment and idempotent registration
        JsonSerializerOptions configuredOptions = new JsonSerializerOptions().ConfigureForCloudEvents();
        configuredOptions.TypeInfoResolverChain.Add(CloudEventsJsonSerializerContext.Default);
        int converterCountAfterFirstCall = configuredOptions.Converters.Count;
        configuredOptions.ConfigureForCloudEvents();

        ShowcaseAssert.True(
            ceJsonOptions.PropertyNamingPolicy == JsonNamingPolicy.CamelCase &&
            configuredOptions.PropertyNamingPolicy == JsonNamingPolicy.CamelCase &&
            configuredOptions.PropertyNameCaseInsensitive &&
            converterCountAfterFirstCall > 0 &&
            configuredOptions.Converters.Count == converterCountAfterFirstCall &&
            configuredOptions.TypeInfoResolverChain.Contains(CloudEventsJsonSerializerContext.Default),
            "ConfigureForCloudEvents configures camelCase, case-insensitivity, and idempotent event converters.");

        string configuredCeJson = JsonSerializer.Serialize(directCe, CloudEventsJsonSerializerContext.Default.CloudEventString);
        CloudEvent<string>? roundtrippedConfiguredCe = JsonSerializer.Deserialize(
            configuredCeJson,
            CloudEventsJsonSerializerContext.Default.CloudEventString);
        ShowcaseAssert.True(
            roundtrippedConfiguredCe is not null &&
            roundtrippedConfiguredCe.Id == directCe.Id &&
            roundtrippedConfiguredCe.Subject == directCe.Subject,
            "ConfigureForCloudEvents + CloudEventsJsonSerializerContext preserves Id and Subject on round-trip.");

        // 2. EricksonLopez.Events.OpenTelemetry (TracerProvider, MeterProvider, W3C TraceContextPropagationMiddleware, Propagator)
        using TracerProvider tracerProvider = Sdk.CreateTracerProviderBuilder()
            .SetSampler(new AlwaysOnSampler())
            .AddEventsInstrumentation()
            .AddProcessor(new NoOpActivityProcessor())
            .Build();
        using MeterProvider meterProvider = Sdk.CreateMeterProviderBuilder()
            .AddEventsInstrumentation()
            .Build();

        using var rootActivity = new Activity("Showcase.OrderRequest")
            .SetIdFormat(ActivityIdFormat.W3C)
            .AddBaggage("tenant.tier", "enterprise")
            .Start();

        EventMetadata injectedMeta = EventTraceContextPropagator.Inject(metadata, rootActivity);
        EventEnvelope<OrderPlacedIntegrationEvent> injectedEnvelope = EventTraceContextPropagator.Inject(envelope, rootActivity);
        EventTracePropagationContext extracted = EventTraceContextPropagator.Extract(injectedEnvelope.Metadata);

        ShowcaseAssert.True(injectedMeta.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out _),
            "EventTraceContextPropagator.Inject(EventMetadata) writes W3C traceparent.");
        ShowcaseAssert.True(extracted.HasActivityContext, "EventTraceContextPropagator.Extract parses W3C ActivityContext.");

        // DI AddEventsTracePropagation registers TraceContextPropagationMiddleware
        var otelServices = new ServiceCollection();
        otelServices.AddEventBus();
        otelServices.AddEventsTracePropagation();
        otelServices.AddEventHandler<OrderPlacedIntegrationEvent, OrderEmailNotificationHandler>();

        using ServiceProvider otelProvider = otelServices.BuildServiceProvider();
        using IServiceScope otelScope = otelProvider.CreateScope();
        var otelBus = otelScope.ServiceProvider.GetRequiredService<IEventBus>();
        await otelBus.PublishAsync(orderEvt, CancellationToken.None);

        var capturedHandler = otelScope.ServiceProvider.GetRequiredService<OrderEmailNotificationHandler>();
        ShowcaseAssert.True(
            capturedHandler.CapturedMetadata is not null &&
            capturedHandler.CapturedMetadata.TryGetHeader(EventTraceContextPropagator.TraceParentHeaderName, out _),
            "TraceContextPropagationMiddleware injected W3C traceparent into ambient EventContext.");

        using (Activity? diagActivity = EventsDiagnostics.StartPublishActivity(orderEvt, injectedMeta))
        {
            EventsDiagnostics.RecordEventPublished(nameof(OrderPlacedIntegrationEvent));
            EventsDiagnostics.RecordEventHandled(nameof(OrderPlacedIntegrationEvent), 0.75, true);
            ShowcaseAssert.True(diagActivity is not null, "EventsDiagnostics emits Activity when TracerProvider is active.");
        }

        // 3. EricksonLopez.Events.Testing (FakeEventPublisher, TestEventHandler<T>, EventTestBuilder)
        var fakePublisher = new FakeEventPublisher();
        await fakePublisher.PublishAsync(orderEvt, CancellationToken.None);
        await ((IEventPublisher)fakePublisher).PublishEnvelopeAsync(envelope, CancellationToken.None);

        fakePublisher
            .ShouldHavePublished<OrderPlacedIntegrationEvent>()
            .ShouldHavePublished<OrderPlacedIntegrationEvent>(e => e.TotalAmount == 540.00m)
            .ShouldNotHavePublished<OrderShippedIntegrationEvent>()
            .ShouldNotHavePublished<OrderPlacedIntegrationEvent>(e => e.TotalAmount < 0m)
            .ShouldHavePublishedCount<OrderPlacedIntegrationEvent>(2);

        ShowcaseAssert.Equal(2, fakePublisher.PublishedEnvelopes.Count, "FakeEventPublisher records envelopes.");
        ShowcaseAssert.Equal(2, fakePublisher.GetEvents<OrderPlacedIntegrationEvent>(e => e.Currency == "USD").Count,
            "FakeEventPublisher.GetEvents(predicate) filters.");

        fakePublisher.Reset();
        await fakePublisher.PublishAsync(orderEvt, CancellationToken.None);
        ShowcaseAssert.Equal(orderEvt.Id, fakePublisher.GetSingleEvent<OrderPlacedIntegrationEvent>().Id, "GetSingleEvent succeeds.");

        fakePublisher.SimulateFailure(new TimeoutException("Simulated broker timeout"), failureCount: 1);
        bool simulatedFailureCaught = false;
        try
        {
            await fakePublisher.PublishAsync(orderEvt, CancellationToken.None);
        }
        catch (TimeoutException)
        {
            simulatedFailureCaught = true;
        }
        ShowcaseAssert.True(simulatedFailureCaught, "FakeEventPublisher.SimulateFailure threw expected exception.");

        var spyHandler = new TestEventHandler<OrderPlacedIntegrationEvent>()
            .WithDelay(TimeSpan.FromMilliseconds(1))
            .WithCallback(_ => { })
            .WithCallback((_, _) => ValueTask.CompletedTask);
        await spyHandler.HandleAsync(orderEvt, CancellationToken.None);
        ShowcaseAssert.True(spyHandler.WasInvoked && spyHandler.InvocationCount == 1 && spyHandler.ExecutionTimestamps.Count == 1,
            "TestEventHandler tracks invocations and timestamps.");
        spyHandler.Reset();

        var failingSpy = new TestEventHandler<OrderPlacedIntegrationEvent>().WithException(new InvalidOperationException("Spy boom"));
        bool spyThrew = false;
        try
        {
            await failingSpy.HandleAsync(orderEvt, CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            spyThrew = true;
        }
        ShowcaseAssert.True(spyThrew, "TestEventHandler.WithException throws configured exception.");

        EventEnvelope<OrderPlacedIntegrationEvent> syntheticEnvelope = EventTestBuilder.For(orderEvt)
            .WithId(EventId.New())
            .WithType("showcase.orders.synthetic")
            .WithVersion(3)
            .WithOccurredAt(DateTimeOffset.UtcNow)
            .WithCorrelationId("test-corr")
            .WithCausationId("test-caus")
            .WithTenantId("test-tenant")
            .WithSource("test-suite")
            .WithContentType("application/json")
            .WithHeader("X-Test-Case", "Level09")
            .Build();
        ShowcaseAssert.Equal(EventVersion.From(3), syntheticEnvelope.Version, "EventTestBuilder sets version.");

        Console.WriteLine("  CloudEvents v1.0.2    : Roundtrip + AOT CloudEventsJsonSerializerContext verified");
        Console.WriteLine("  OpenTelemetry W3C     : TracerProvider + MeterProvider + TraceContextPropagationMiddleware verified");
        Console.WriteLine("  Testing DSL           : FakeEventPublisher + TestEventHandler + EventTestBuilder verified");
    }

    private sealed class NoOpActivityProcessor : BaseProcessor<Activity>
    {
    }
}
