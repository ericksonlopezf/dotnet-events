// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Xunit;

namespace EricksonLopez.Events.Aot.Tests;

[EventName("aot.customer.registered")]
[EventVersion(1)]
[EventSource("https://customers.ericksonlopez.dev")]
public sealed record AotCustomerRegisteredEvent(
    EventId Id,
    DateTimeOffset OccurredAt,
    string CustomerId,
    string Email) : IEvent;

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
[JsonSerializable(typeof(AotCustomerRegisteredEvent))]
[JsonSerializable(typeof(EventEnvelope<AotCustomerRegisteredEvent>))]
[JsonSerializable(typeof(CloudEvent<AotCustomerRegisteredEvent>))]
[JsonSerializable(typeof(Dictionary<string, object?>))]
internal sealed partial class AotTestJsonContext : JsonSerializerContext
{
}

[Trait("Category", "Aot")]
public sealed class AotSerializationContractTests
{
    [Fact]
    public void EventEnvelope_SourceGeneratedSerialization_RoundTripsWithoutReflection()
    {
        // Arrange
        var evt = new AotCustomerRegisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "cust-100", "aot@example.com");
        var metadata = new EventMetadataBuilder()
            .WithCorrelationId(CorrelationId.New())
            .WithTenantId(TenantId.From("tenant-aot"))
            .WithHeader("X-Aot-Contract", "Verified")
            .Build();

        var envelope = EventEnvelope.Create(evt, metadata);
        var options = new JsonSerializerOptions();
        options.AddEventsConverters();
        var context = new AotTestJsonContext(options);

        // Act
        string json = JsonSerializer.Serialize(envelope, context.EventEnvelopeAotCustomerRegisteredEvent);
        var deserialized = JsonSerializer.Deserialize(json, context.EventEnvelopeAotCustomerRegisteredEvent);

        // Assert
        json.Should().Contain("\"payload\"");
        json.Should().Contain("\"cust-100\"");
        json.Should().Contain("\"tenant-aot\"");

        deserialized.Should().NotBeNull();
        deserialized!.Id.Should().Be(envelope.Id);
        deserialized.Payload.CustomerId.Should().Be("cust-100");
        deserialized.Payload.Email.Should().Be("aot@example.com");
        deserialized.Metadata.TenantId.Value.Should().Be("tenant-aot");
        deserialized.Metadata.CustomHeaders["X-Aot-Contract"].Should().Be("Verified");
    }

    [Fact]
    public void CloudEvent_SourceGeneratedSerialization_PreservesExtensionAttributesWithoutReflection()
    {
        // Arrange
        var evt = new AotCustomerRegisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "cust-200", "ce@example.com");
        var metadata = new EventMetadataBuilder()
            .WithCorrelationId(CorrelationId.New())
            .WithTenantId(TenantId.From("tenant-ce"))
            .WithHeader("region", "us-east-1")
            .Build();

        var envelope = EventEnvelope.Create(evt, metadata);
        var cloudEvent = envelope.ToCloudEvent(new Uri("https://customers.ericksonlopez.dev"));

        var options = new JsonSerializerOptions().ConfigureForCloudEvents();
        options.AddEventsConverters();
        var context = new AotTestJsonContext(options);

        // Act
        string json = JsonSerializer.Serialize(cloudEvent, context.CloudEventAotCustomerRegisteredEvent);
        var deserialized = JsonSerializer.Deserialize(json, context.CloudEventAotCustomerRegisteredEvent);

        // Assert
        json.Should().Contain("\"specversion\":\"1.0\"");
        json.Should().Contain("\"data\":");
        json.Should().Contain("\"tenantid\":\"tenant-ce\"");
        json.Should().Contain("\"region\":\"us-east-1\"");

        deserialized.Should().NotBeNull();
        deserialized!.Id.Should().Be(cloudEvent.Id);
        deserialized.Data.CustomerId.Should().Be("cust-200");
        deserialized.TenantId.Should().Be("tenant-ce");
        deserialized.ExtensionAttributes.Should().NotBeNull();
        deserialized.ExtensionAttributes!["region"]!.ToString().Should().Be("us-east-1");

        // Reconvert back to EventEnvelope
        var reconstructed = deserialized.ToEventEnvelope();
        reconstructed.Id.Should().Be(envelope.Id);
        reconstructed.Payload.CustomerId.Should().Be("cust-200");
        reconstructed.Metadata.TenantId.Value.Should().Be("tenant-ce");
    }

    [Fact]
    public void EventEnvelopeJsonConverterFactory_CanConvert_EnforcesAotSafetyContracts()
    {
        // Arrange
        var factory = new EventEnvelopeJsonConverterFactory();

        // Act & Assert
        factory.CanConvert(typeof(EventEnvelope<AotCustomerRegisteredEvent>)).Should().BeTrue();
        factory.CanConvert(typeof(EventEnvelope<>)).Should().BeFalse("Open-generic types must be rejected to prevent AOT crashes");
        factory.CanConvert(typeof(string)).Should().BeFalse();
        factory.CanConvert(typeof(AotCustomerRegisteredEvent)).Should().BeFalse();

        var converter = factory.CreateConverter(typeof(EventEnvelope<AotCustomerRegisteredEvent>), new JsonSerializerOptions());
        converter.Should().BeOfType<EventEnvelopeJsonConverter<AotCustomerRegisteredEvent>>();
    }
}
