// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text.Json;
using AwesomeAssertions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Xunit;

namespace EricksonLopez.Events.Serialization.Tests;

[Trait("Category", "Unit")]
public sealed class ForensicSerializationRegressionTests
{
    public sealed record OrderPlacedV1(EventId Id, DateTimeOffset OccurredAt, decimal Total) : IIntegrationEvent;

    public sealed record OrderPlacedV2(EventId Id, DateTimeOffset OccurredAt, decimal Total, string Currency) : IIntegrationEvent;

    public readonly record struct CompactMetricStructEvent(EventId Id, DateTimeOffset OccurredAt, double Reading) : IEvent;

    [Fact]
    public void PolymorphicEventEnvelopeJsonConverter_MultiVersionAndStructEnvelopes_RoundtripsCleanly()
    {
        EventEnvelopeJsonConverterFactory.RegisterConverter<OrderPlacedV1>();
        EventEnvelopeJsonConverterFactory.RegisterConverter<OrderPlacedV2>();
        EventEnvelopeJsonConverterFactory.RegisterConverter<CompactMetricStructEvent>();

        var registry = new EventTypeRegistryBuilder()
            .Register<OrderPlacedV1>("orders.placed", 1, "orders-svc")
            .Register<OrderPlacedV2>("orders.placed", 2, "orders-svc")
            .Register<CompactMetricStructEvent>("metrics.reading", 1, "telemetry-svc")
            .Build();

        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        }.AddEventsConverters(registry);

        IEventEnvelope envV1 = EventEnvelope.Create(
            new OrderPlacedV1(EventId.New(), DateTimeOffset.UtcNow, 99.50m),
            EventMetadata.Create(tenantId: TenantId.From("tenant-a")),
            EventType.From("orders.placed"),
            EventVersion.From(1));

        IEventEnvelope envV2 = EventEnvelope.Create(
            new OrderPlacedV2(EventId.New(), DateTimeOffset.UtcNow, 149.95m, "EUR"),
            EventMetadata.Create(tenantId: TenantId.From("tenant-b")),
            EventType.From("orders.placed"),
            EventVersion.From(2));

        IEventEnvelope envStruct = EventEnvelope.Create(
            new CompactMetricStructEvent(EventId.New(), DateTimeOffset.UtcNow, 42.75),
            EventMetadata.Empty,
            EventType.From("metrics.reading"),
            EventVersion.From(1));

        string jsonV1 = JsonSerializer.Serialize(envV1, options);
        string jsonV2 = JsonSerializer.Serialize(envV2, options);
        string jsonStruct = JsonSerializer.Serialize(envStruct, options);

        var desV1 = JsonSerializer.Deserialize<IEventEnvelope>(jsonV1, options);
        var desV2 = JsonSerializer.Deserialize<IEventEnvelope>(jsonV2, options);
        var desStruct = JsonSerializer.Deserialize<IEventEnvelope>(jsonStruct, options);

        desV1.Should().BeOfType<EventEnvelope<OrderPlacedV1>>()
            .Which.Payload.Total.Should().Be(99.50m);
        desV2.Should().BeOfType<EventEnvelope<OrderPlacedV2>>()
            .Which.Payload.Currency.Should().Be("EUR");
        desStruct.Should().BeOfType<EventEnvelope<CompactMetricStructEvent>>()
            .Which.Payload.Reading.Should().Be(42.75);

        // Unregistered discriminator fails closed with JsonException
        const string unknownJson = """{"id":"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b","type":"unknown.event","version":1,"occurredAt":"2026-12-07T00:00:00Z","payload":{}}""";
        Action actUnknown = () => JsonSerializer.Deserialize<IEventEnvelope>(unknownJson, options);
        actUnknown.Should().Throw<JsonException>();
    }

    [Fact]
    public void IdentifierJsonConverters_SupportDictionaryPropertyKeys_AndIdempotentAddEventsConverters()
    {
        var options = new JsonSerializerOptions()
            .AddEventsConverters()
            .AddEventsConverters();

        int countAfterTwice = options.Converters.Count;
        options.AddEventsConverters();
        options.Converters.Count.Should().Be(countAfterTwice, "AddEventsConverters must be idempotent");

        var eventId = EventId.New();
        var tenantId = TenantId.From("acme-corp");
        var version = EventVersion.From(2);

        var byEventId = new Dictionary<EventId, string> { [eventId] = "processed" };
        var byTenant = new Dictionary<TenantId, int> { [tenantId] = 7 };
        var byVersion = new Dictionary<EventVersion, string> { [version] = "v2-schema" };

        var jsonByEventId = JsonSerializer.Serialize(byEventId, options);
        var jsonByTenant = JsonSerializer.Serialize(byTenant, options);
        var jsonByVersion = JsonSerializer.Serialize(byVersion, options);

        JsonSerializer.Deserialize<Dictionary<EventId, string>>(jsonByEventId, options)![eventId].Should().Be("processed");
        JsonSerializer.Deserialize<Dictionary<TenantId, int>>(jsonByTenant, options)![tenantId].Should().Be(7);
        JsonSerializer.Deserialize<Dictionary<EventVersion, string>>(jsonByVersion, options)![version].Should().Be("v2-schema");
    }
}
