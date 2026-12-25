// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Generated;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.NativeAotTests;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Microsoft.Extensions.DependencyInjection;

Console.WriteLine("=================================================");
Console.WriteLine(" EricksonLopez.Events NativeAOT Smoke Test Suite ");
Console.WriteLine("=================================================");

int passed = 0;
void Assert(bool condition, string testName)
{
    if (!condition)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[FAIL] {testName}");
        Console.ResetColor();
        throw new InvalidOperationException($"Assertion failed for: {testName}");
    }
    passed++;
    Console.WriteLine($"[PASS] {testName}");
}

// 1. Identifiers
var eventId = EventId.New();
Assert(!string.IsNullOrWhiteSpace(eventId.Value.ToString()), "EventId generates non-empty GUID");

var eventType = EventType.From("sample.aot-event");
Assert(eventType.Value == "sample.aot-event", "EventType value matches");

var eventVersion = EventVersion.From(1);
Assert(eventVersion.Value == 1, "EventVersion value is 1");

var correlationId = CorrelationId.New();
Assert(!correlationId.IsEmpty, "CorrelationId generates non-empty value");

var tenantId = TenantId.From("tenant-aot");
Assert(tenantId.Value == "tenant-aot", "TenantId matches");

// 2. Event Envelope
var myEvent = new SampleAotEvent(eventId, DateTimeOffset.UtcNow, "Order-999", 500m);
var metadata = new EventMetadataBuilder()
    .WithCorrelationId(correlationId)
    .WithTenantId(tenantId)
    .WithHeader("X-AOT", "Enabled")
    .Build();

var envelope = EventEnvelope.Create(myEvent, metadata: metadata);
Assert(envelope.Payload.OrderId == "Order-999", "Envelope preserves payload OrderId");
Assert(envelope.Payload.Amount == 500m, "Envelope preserves payload Amount");
Assert(envelope.Id.Value != Guid.Empty, "Envelope generated valid EventId");
Assert(envelope.Metadata.TenantId.Value == "tenant-aot", "Envelope preserves metadata TenantId");

// 3. InMemoryEventPublisher Dispatch
var inMemPub = new InMemoryEventPublisher();
SampleAotConsumer.HandledCount = 0;
var consumer = new SampleAotConsumer();
inMemPub.Subscribe(consumer);
await inMemPub.PublishAsync(myEvent);
Assert(SampleAotConsumer.HandledCount == 1, "InMemoryEventPublisher dispatches to handler under NativeAOT");

// 4. Full DI EventBus Dispatch
var services = new ServiceCollection();
services.AddEventBus(opts =>
{
    opts.ExecutionMode = EventExecutionMode.Sequential;
    opts.ThrowOnUnregisteredEvent = true;
});
services.AddEventHandler<SampleAotEvent, SampleAotConsumer>();
var sp = services.BuildServiceProvider();
var bus = sp.GetRequiredService<IEventBus>();

await bus.PublishAsync(myEvent);
Assert(SampleAotConsumer.HandledCount == 2, "EventBus dispatches via DI handler under NativeAOT");

await bus.PublishEnvelopeAsync(envelope);
Assert(SampleAotConsumer.HandledCount == 3, "EventBus dispatches envelope under NativeAOT");
Assert(SampleAotConsumer.LastObservedTenant == "tenant-aot", "Ambient EventContext flows to handler under NativeAOT");

// 5. EventEnvelope<T> Serialization & Deserialization with EventEnvelopeJsonConverterFactory
var factory = new EventEnvelopeJsonConverterFactory();
Assert(factory.CanConvert(typeof(EventEnvelope<SampleAotEvent>)), "EventEnvelopeJsonConverterFactory can convert EventEnvelope<SampleAotEvent>");
var rawConverter = factory.CreateConverter(typeof(EventEnvelope<SampleAotEvent>), new JsonSerializerOptions());
Assert(rawConverter is EventEnvelopeJsonConverter<SampleAotEvent>, "EventEnvelopeJsonConverterFactory created EventEnvelopeJsonConverter<SampleAotEvent>");

var jsonOptions = new JsonSerializerOptions();
jsonOptions.AddEventsConverters();
Assert(jsonOptions.Converters.Any(c => c is EventEnvelopeJsonConverterFactory), "AddEventsConverters registered EventEnvelopeJsonConverterFactory");

var envelopeJsonContext = new SmokeTestJsonSerializerContext(jsonOptions);
string envelopeJson = JsonSerializer.Serialize(envelope, envelopeJsonContext.EventEnvelopeSampleAotEvent);
Assert(!string.IsNullOrWhiteSpace(envelopeJson), "EventEnvelope serialized to JSON successfully");
Assert(envelopeJson.Contains("\"payload\"", StringComparison.OrdinalIgnoreCase), "Serialized JSON contains 'payload'");
Assert(envelopeJson.Contains("\"Order-999\"", StringComparison.OrdinalIgnoreCase), "Serialized JSON contains order payload data");
Assert(envelopeJson.Contains("\"tenant-aot\"", StringComparison.OrdinalIgnoreCase), "Serialized JSON contains metadata tenant id");

var deserializedEnvelope = JsonSerializer.Deserialize(envelopeJson, envelopeJsonContext.EventEnvelopeSampleAotEvent);
Assert(deserializedEnvelope is not null, "EventEnvelope deserialized successfully via AOT JsonTypeInfo");
Assert(deserializedEnvelope!.Id == envelope.Id, "Deserialized envelope ID matches original");
Assert(deserializedEnvelope.Payload.OrderId == "Order-999", "Deserialized envelope OrderId matches");
Assert(deserializedEnvelope.Payload.Amount == 500m, "Deserialized envelope Amount matches");
Assert(deserializedEnvelope.Metadata.TenantId.Value == "tenant-aot", "Deserialized envelope TenantId matches");
Assert(deserializedEnvelope.Metadata.CustomHeaders.TryGetValue("X-AOT", out var hdrVal) && hdrVal == "Enabled", "Deserialized custom headers preserved");

// 6. CloudEvent<T> Serialization & Deserialization
var sourceUri = new Uri("https://events.ericksonlopez.dev/aot-service");
var cloudEvent = envelope.ToCloudEvent(defaultSource: sourceUri);
Assert(cloudEvent.Id == envelope.Id.ToString(), "CloudEvent.Id matches envelope.Id");
Assert(cloudEvent.Type == envelope.Type.Value, "CloudEvent.Type matches envelope.Type");
Assert(cloudEvent.Data.OrderId == "Order-999", "CloudEvent.Data payload matches");
Assert(cloudEvent.CorrelationId == correlationId.Value, "CloudEvent.CorrelationId matches");
Assert(cloudEvent.TenantId == tenantId.Value, "CloudEvent.TenantId matches");

var cloudOptions = new JsonSerializerOptions().ConfigureForCloudEvents();
cloudOptions.AddEventsConverters();
var cloudJsonContext = new SmokeTestJsonSerializerContext(cloudOptions);

string cloudJson = JsonSerializer.Serialize(cloudEvent, cloudJsonContext.CloudEventSampleAotEvent);
Assert(cloudJson.Contains("\"specversion\":\"1.0\"", StringComparison.OrdinalIgnoreCase), "CloudEvent JSON contains specversion 1.0");
Assert(cloudJson.Contains("\"type\":", StringComparison.OrdinalIgnoreCase), "CloudEvent JSON contains type property");
Assert(cloudJson.Contains("\"data\":", StringComparison.OrdinalIgnoreCase), "CloudEvent JSON contains data payload property");

var deserializedCloud = JsonSerializer.Deserialize(cloudJson, cloudJsonContext.CloudEventSampleAotEvent);
Assert(deserializedCloud is not null, "CloudEvent deserialized successfully under NativeAOT");
Assert(deserializedCloud!.Id == cloudEvent.Id, "Deserialized CloudEvent ID matches");
Assert(deserializedCloud.Type == cloudEvent.Type, "Deserialized CloudEvent Type matches");
Assert(deserializedCloud.Data.OrderId == "Order-999", "Deserialized CloudEvent payload OrderId matches");
Assert(deserializedCloud.TenantId == "tenant-aot", "Deserialized CloudEvent TenantId matches");

var reconstructedEnvelope = deserializedCloud.ToEventEnvelope();
Assert(reconstructedEnvelope.Id == envelope.Id, "Reconstructed envelope ID matches original");
Assert(reconstructedEnvelope.Payload.Amount == 500m, "Reconstructed envelope Amount matches");
Assert(reconstructedEnvelope.Metadata.TenantId.Value == "tenant-aot", "Reconstructed envelope TenantId matches");

// 6b. Built-in CloudEventsJsonSerializerContext under NativeAOT (ADR-063)
using var ceDoc = JsonDocument.Parse("{\"orderId\":\"ORD-AOT-1\",\"amount\":42.5}");
var ceJsonElem = new CloudEvent<JsonElement>(
    id: eventId.ToString(),
    source: sourceUri,
    type: "sample.aot-event",
    data: ceDoc.RootElement.Clone(),
    time: DateTimeOffset.UtcNow,
    dataContentType: "application/json");
string ceCtxJson = JsonSerializer.Serialize(ceJsonElem, CloudEventsJsonSerializerContext.Default.CloudEventJsonElement);
var ceCtxDeserialized = JsonSerializer.Deserialize(ceCtxJson, CloudEventsJsonSerializerContext.Default.CloudEventJsonElement);
Assert(ceCtxDeserialized is not null && ceCtxDeserialized.Data.GetProperty("orderId").GetString() == "ORD-AOT-1",
    "CloudEventsJsonSerializerContext round-trips CloudEvent<JsonElement> under NativeAOT");

// 7. Compile-time Generator Discovery
StaticEventTypeRegistry.SetCurrent(GeneratedEventRegistry.CreateRegistry(), allowOverride: true);
var hasDescriptor = StaticEventTypeRegistry.Current.TryGetDescriptor<SampleAotEvent>(out var aotDescriptor);
Assert(hasDescriptor && aotDescriptor is not null, "GeneratedEventRegistry discovered SampleAotEvent by generic event type");
Assert(aotDescriptor is not null && aotDescriptor.EventType.Value == "sample.aot-event", "Discovered descriptor has correct EventType");
Assert(aotDescriptor is not null && aotDescriptor.Version.Value == 1, "Discovered descriptor has correct EventVersion");
Assert(aotDescriptor is not null && aotDescriptor.Source == "aot-smoke-service", "Discovered descriptor has correct EventSource");

var hasDescriptorByName = StaticEventTypeRegistry.Current.TryGetDescriptor(EventType.From("sample.aot-event"), out var aotDescriptorByName);
Assert(hasDescriptorByName && aotDescriptorByName is not null, "GeneratedEventRegistry discovered descriptor by EventType string");

var staticDesc = StaticEventTypeRegistry.GetDescriptor<SampleAotEvent>();
Assert(staticDesc.EventType.Value == "sample.aot-event", "StaticEventTypeRegistry.GetDescriptor<SampleAotEvent>() resolved from generated registry");

var genServices = new ServiceCollection();
genServices.AddEventBus(opts =>
{
    opts.ExecutionMode = EventExecutionMode.Sequential;
    opts.ThrowOnUnregisteredEvent = true;
});
genServices.AddGeneratedEventHandlers();
var genSp = genServices.BuildServiceProvider();
using var genScope = genSp.CreateScope();
var genBus = genScope.ServiceProvider.GetRequiredService<IEventBus>();

int countBeforeGenDispatch = SampleAotConsumer.HandledCount;
await genBus.PublishAsync(myEvent);
Assert(SampleAotConsumer.HandledCount == countBeforeGenDispatch + 1, "EventBus dispatches via source-generated AddGeneratedEventHandlers");

// 8. Value-Type (readonly record struct) EventEnvelope & Polymorphic IEventEnvelope under NativeAOT
var structEvent = new SampleStructAotEvent(EventId.New(), DateTimeOffset.UtcNow, "cpu.load", 87);
var structEnvelope = EventEnvelope.Create(structEvent, metadata);
Assert(factory.CanConvert(typeof(EventEnvelope<SampleStructAotEvent>)), "EventEnvelopeJsonConverterFactory supports readonly record struct event under NativeAOT");

string structEnvelopeJson = JsonSerializer.Serialize(structEnvelope, envelopeJsonContext.EventEnvelopeSampleStructAotEvent);
var deserializedStructEnvelope = JsonSerializer.Deserialize(structEnvelopeJson, envelopeJsonContext.EventEnvelopeSampleStructAotEvent);
Assert(deserializedStructEnvelope is not null && deserializedStructEnvelope.Payload.MetricName == "cpu.load" && deserializedStructEnvelope.Payload.Value == 87,
    "EventEnvelope<SampleStructAotEvent> round-trips cleanly under NativeAOT without MakeGenericType");

var polyOptions = new JsonSerializerOptions().AddEventsConverters(GeneratedEventRegistry.CreateRegistry());
var polyContext = new SmokeTestJsonSerializerContext(polyOptions);
string polymorphicJson = JsonSerializer.Serialize<IEventEnvelope>(structEnvelope, polyContext.IEventEnvelope);
var deserializedPoly = JsonSerializer.Deserialize(polymorphicJson, polyContext.IEventEnvelope);
Assert(deserializedPoly is EventEnvelope<SampleStructAotEvent> { Payload.Value: 87 },
    "Polymorphic IEventEnvelope deserializes readonly record struct event under NativeAOT");

SampleStructAotConsumer.HandledCount = 0;
await genBus.PublishAsync(structEvent);
Assert(SampleStructAotConsumer.HandledCount == 1, "EventBus dispatches readonly record struct event via source-generated handler under NativeAOT");

Console.WriteLine($"\nSUCCESS: All {passed} NativeAOT smoke tests passed with zero warnings/errors.");
return 0;

namespace EricksonLopez.Events.NativeAotTests
{
    [EventName("sample.aot-event")]
    [EventVersion(1)]
    [EventSource("aot-smoke-service")]
    public sealed record SampleAotEvent(EventId Id, DateTimeOffset OccurredAt, string OrderId, decimal Amount) : IEvent;

    [EventName("sample.aot-struct-event")]
    [EventVersion(1)]
    [EventSource("aot-smoke-service")]
    public readonly record struct SampleStructAotEvent(EventId Id, DateTimeOffset OccurredAt, string MetricName, int Value) : IEvent;

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "AOT consumer")]
    public sealed class SampleStructAotConsumer : IEventHandler<SampleStructAotEvent>
    {
        public static int HandledCount { get; set; }

        public ValueTask HandleAsync(SampleStructAotEvent eventInstance, CancellationToken cancellationToken = default)
        {
            HandledCount++;
            return ValueTask.CompletedTask;
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "AOT consumer")]
    public sealed class SampleAotConsumer : IEventHandler<SampleAotEvent>
    {
        public static int HandledCount { get; set; }
        public static string? LastObservedTenant { get; set; }

        public ValueTask HandleAsync(SampleAotEvent eventInstance, CancellationToken cancellationToken = default)
        {
            HandledCount++;
            LastObservedTenant = Context.EventContext.TenantId?.Value;
            return ValueTask.CompletedTask;
        }
    }

    [JsonSourceGenerationOptions(
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        Converters = [
            typeof(EventIdJsonConverter),
            typeof(EventTypeJsonConverter),
            typeof(EventVersionJsonConverter),
            typeof(CorrelationIdJsonConverter),
            typeof(CausationIdJsonConverter),
            typeof(TenantIdJsonConverter),
            typeof(EventMetadataJsonConverter)
        ])]
    [JsonSerializable(typeof(EventId))]
    [JsonSerializable(typeof(EventType))]
    [JsonSerializable(typeof(EventVersion))]
    [JsonSerializable(typeof(CorrelationId))]
    [JsonSerializable(typeof(CausationId))]
    [JsonSerializable(typeof(TenantId))]
    [JsonSerializable(typeof(EventMetadata))]
    [JsonSerializable(typeof(SampleAotEvent))]
    [JsonSerializable(typeof(EventEnvelope<SampleAotEvent>))]
    [JsonSerializable(typeof(CloudEvent<SampleAotEvent>))]
    [JsonSerializable(typeof(SampleStructAotEvent))]
    [JsonSerializable(typeof(EventEnvelope<SampleStructAotEvent>))]
    [JsonSerializable(typeof(IEventEnvelope))]
    internal sealed partial class SmokeTestJsonSerializerContext : JsonSerializerContext
    {
    }
}
