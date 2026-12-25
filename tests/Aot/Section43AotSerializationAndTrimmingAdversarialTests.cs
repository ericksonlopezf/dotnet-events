// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Generated;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Aot.Tests;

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
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class AdversarialAotTestJsonContext : JsonSerializerContext
{
}

[Trait("Category", "Aot")]
public sealed class Section43AotSerializationAndTrimmingAdversarialTests
{
    private readonly JsonSerializerOptions _ceOptions;
    private readonly JsonSerializerOptions _envOptions;
    private readonly AdversarialAotTestJsonContext _ceContext;
    private readonly AdversarialAotTestJsonContext _envContext;

    public Section43AotSerializationAndTrimmingAdversarialTests()
    {
        _ceOptions = new JsonSerializerOptions().ConfigureForCloudEvents();
        _ceOptions.AddEventsConverters();
        _ceContext = new AdversarialAotTestJsonContext(_ceOptions);

        _envOptions = new JsonSerializerOptions();
        _envOptions.AddEventsConverters();
        _envContext = new AdversarialAotTestJsonContext(_envOptions);
    }

    [Fact]
    public void CloudEvent_Serialization_WithNullExtensionAttributes_RoundTripsSuccessfully()
    {
        // Arrange
        var evt = new AotCustomerRegisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "cust-null-ext", "null@example.com");
        var cloudEvent = new CloudEvent<AotCustomerRegisteredEvent>(
            id: evt.Id.ToString(),
            source: new Uri("https://customers.ericksonlopez.dev"),
            type: "aot.customer.registered",
            data: evt,
            time: evt.OccurredAt)
        {
            ExtensionAttributes = null
        };

        // Act
        string json = JsonSerializer.Serialize(cloudEvent, _ceContext.CloudEventAotCustomerRegisteredEvent);
        var deserialized = JsonSerializer.Deserialize(json, _ceContext.CloudEventAotCustomerRegisteredEvent);

        // Assert
        json.Should().NotBeNullOrWhiteSpace();
        deserialized.Should().NotBeNull();
        deserialized!.Id.Should().Be(cloudEvent.Id);
        deserialized.Data.CustomerId.Should().Be("cust-null-ext");
        deserialized.Data.Email.Should().Be("null@example.com");

        // Convert to EventEnvelope
        var envelope = deserialized.ToEventEnvelope();
        envelope.Payload.CustomerId.Should().Be("cust-null-ext");
        envelope.Metadata.CustomHeaders.Should().BeEmpty("Null extension attributes must result in empty custom headers");
    }

    [Fact]
    public void CloudEvent_Serialization_WithEmptyExtensionAttributes_RoundTripsSuccessfully()
    {
        // Arrange
        var evt = new AotCustomerRegisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "cust-empty-ext", "empty@example.com");
        var cloudEvent = new CloudEvent<AotCustomerRegisteredEvent>(
            id: evt.Id.ToString(),
            source: new Uri("https://customers.ericksonlopez.dev"),
            type: "aot.customer.registered",
            data: evt,
            time: evt.OccurredAt)
        {
            ExtensionAttributes = new Dictionary<string, object?>()
        };

        // Act
        string json = JsonSerializer.Serialize(cloudEvent, _ceContext.CloudEventAotCustomerRegisteredEvent);
        var deserialized = JsonSerializer.Deserialize(json, _ceContext.CloudEventAotCustomerRegisteredEvent);

        // Assert
        deserialized.Should().NotBeNull();
        deserialized!.Data.CustomerId.Should().Be("cust-empty-ext");

        var envelope = deserialized.ToEventEnvelope();
        envelope.Metadata.CustomHeaders.Should().BeEmpty();
    }

    [Fact]
    public void CloudEvent_Serialization_WithDiverseExtensionAttributeDataTypes_RoundTripsFidelity()
    {
        // Arrange
        var evt = new AotCustomerRegisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "cust-ext-types", "types@example.com");
        var extensions = new Dictionary<string, object?>
        {
            ["intval"] = 42,
            ["negativeint"] = -999,
            ["doubleval"] = 3.14159,
            ["booltrue"] = true,
            ["boolfalse"] = false,
            ["specialunicode"] = "Café & ñoño — 日本語",
            ["specialpunctuation"] = "!@#$%^&*()_+=-`~[]\\{}|;':\",./<>?",
            ["newlines"] = "Line1\r\nLine2\nLine3",
            ["emoji"] = "🚀✨⚡🔥",
            ["nullattribute"] = null
        };

        var cloudEvent = new CloudEvent<AotCustomerRegisteredEvent>(
            id: evt.Id.ToString(),
            source: new Uri("https://customers.ericksonlopez.dev"),
            type: "aot.customer.registered",
            data: evt,
            time: evt.OccurredAt)
        {
            ExtensionAttributes = extensions
        };

        // Act
        string json = JsonSerializer.Serialize(cloudEvent, _ceContext.CloudEventAotCustomerRegisteredEvent);
        var deserialized = JsonSerializer.Deserialize(json, _ceContext.CloudEventAotCustomerRegisteredEvent);

        // Assert
        deserialized.Should().NotBeNull();
        deserialized!.ExtensionAttributes.Should().NotBeNull();

        // Verify JSON string contains elements
        json.Should().Contain("\"intval\":42");
        json.Should().Contain("\"negativeint\":-999");
        json.Should().Contain("\"booltrue\":true");
        json.Should().Contain("\"boolfalse\":false");

        // Verify deserialized extension attributes
        var ext = deserialized.ExtensionAttributes!;
        ext.Should().ContainKey("intval");
        ext.Should().ContainKey("booltrue");
        ext.Should().ContainKey("boolfalse");
        ext.Should().ContainKey("specialunicode");
        ext.Should().ContainKey("emoji");

        // Convert to EventEnvelope and verify metadata preservation
        var envelope = deserialized.ToEventEnvelope();
        envelope.Metadata.CustomHeaders.Should().ContainKey("intval");
        envelope.Metadata.CustomHeaders["intval"].Should().Be("42");
        envelope.Metadata.CustomHeaders["booltrue"].Should().Be("true");
        envelope.Metadata.CustomHeaders["boolfalse"].Should().Be("false");
        envelope.Metadata.CustomHeaders["emoji"].Should().Be("🚀✨⚡🔥");
        envelope.Metadata.CustomHeaders["specialunicode"].Should().Be("Café & ñoño — 日本語");
        envelope.Metadata.CustomHeaders.Should().NotContainKey("nullattribute", "Null attributes must not be added to custom headers");
    }

    [Fact]
    public void CloudEvent_Deserialization_WithComplexNestedJsonExtensions_PreservesJsonStructure()
    {
        // Challenge: Incoming raw JSON with nested JSON objects and arrays in extension attributes
        string rawJson = $$"""
        {
          "specversion": "1.0",
          "id": "{{Guid.NewGuid()}}",
          "source": "https://customers.ericksonlopez.dev",
          "type": "aot.customer.registered",
          "time": "2026-10-31T12:00:00Z",
          "data": {
            "id": "{{Guid.NewGuid()}}",
            "occurredAt": "2026-10-31T12:00:00Z",
            "customerId": "cust-complex-json",
            "email": "complex@example.com"
          },
          "nestedobject": {
            "cluster": "prod-us-east-1",
            "replica": 3,
            "active": true
          },
          "nestedarray": [ 10, 20, 30 ]
        }
        """;

        // Act
        var deserialized = JsonSerializer.Deserialize<CloudEvent<AotCustomerRegisteredEvent>>(rawJson, _ceContext.CloudEventAotCustomerRegisteredEvent);

        // Assert
        deserialized.Should().NotBeNull();
        deserialized!.Data.CustomerId.Should().Be("cust-complex-json");
        deserialized.ExtensionAttributes.Should().NotBeNull();
        deserialized.ExtensionAttributes!.Should().ContainKey("nestedobject");
        deserialized.ExtensionAttributes!.Should().ContainKey("nestedarray");

        // Check that nested JSON elements are preserved
        var nestedObj = (JsonElement)deserialized.ExtensionAttributes["nestedobject"]!;
        nestedObj.ValueKind.Should().Be(JsonValueKind.Object);
        nestedObj.GetProperty("cluster").GetString().Should().Be("prod-us-east-1");
        nestedObj.GetProperty("replica").GetInt32().Should().Be(3);
        nestedObj.GetProperty("active").GetBoolean().Should().BeTrue();

        var nestedArr = (JsonElement)deserialized.ExtensionAttributes["nestedarray"]!;
        nestedArr.ValueKind.Should().Be(JsonValueKind.Array);
        nestedArr.GetArrayLength().Should().Be(3);

        // Convert to EventEnvelope
        var envelope = deserialized.ToEventEnvelope();
        envelope.Metadata.CustomHeaders.Should().ContainKey("nestedobject");
        envelope.Metadata.CustomHeaders.Should().ContainKey("nestedarray");
    }

    [Fact]
    public void EventEnvelope_SourceGeneratedSerialization_RoundTripsDiverseMetadataTypes()
    {
        var evt = new AotCustomerRegisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "cust-metadata-test", "meta@example.com");
        var metadata = new EventMetadataBuilder()
            .WithCorrelationId(CorrelationId.New())
            .WithCausationId(CausationId.From("CAUSE-404"))
            .WithTenantId(TenantId.From("tenant-omega"))
            .WithSource("https://services.ericksonlopez.dev/crm")
            .WithContentType("application/json; charset=utf-8")
            .WithHeader("X-Special-Chars", "日本語 / ñoño / 🚀")
            .WithHeader("X-Number-String", "1234567890")
            .WithHeader("X-Bool-String", "True")
            .Build();

        var envelope = EventEnvelope.Create(evt, metadata);

        // Act
        string json = JsonSerializer.Serialize(envelope, _envContext.EventEnvelopeAotCustomerRegisteredEvent);
        var deserialized = JsonSerializer.Deserialize(json, _envContext.EventEnvelopeAotCustomerRegisteredEvent);

        // Assert
        deserialized.Should().NotBeNull();
        deserialized!.Id.Should().Be(envelope.Id);
        deserialized.OccurredAt.Should().Be(envelope.OccurredAt);
        deserialized.Payload.CustomerId.Should().Be("cust-metadata-test");
        deserialized.Metadata.CorrelationId.Should().Be(metadata.CorrelationId);
        deserialized.Metadata.CausationId.Should().Be(metadata.CausationId);
        deserialized.Metadata.TenantId.Should().Be(metadata.TenantId);
        deserialized.Metadata.Source.Should().Be("https://services.ericksonlopez.dev/crm");
        deserialized.Metadata.CustomHeaders["X-Special-Chars"].Should().Be("日本語 / ñoño / 🚀");
        deserialized.Metadata.CustomHeaders["X-Number-String"].Should().Be("1234567890");
        deserialized.Metadata.CustomHeaders["X-Bool-String"].Should().Be("True");
    }

    [Fact]
    public void TrimmingSafety_AllRegistrationExtensionMethods_EnforceDynamicallyAccessedMembersAttribute()
    {
        // Challenge: Validate trim-safety contracts across all DI registration extensions
        var extensionsType = typeof(EventBusServiceCollectionExtensions);

        // Method 1: AddEventHandler<TEvent, THandler>
        var addEventHandler = extensionsType.GetMethod(nameof(EventBusServiceCollectionExtensions.AddEventHandler), BindingFlags.Public | BindingFlags.Static);
        addEventHandler.Should().NotBeNull();
        var handlerParam1 = addEventHandler!.GetGenericArguments()[1];
        var attr1 = handlerParam1.GetCustomAttribute<DynamicallyAccessedMembersAttribute>();
        attr1.Should().NotBeNull();
        attr1!.MemberTypes.Should().HaveFlag(DynamicallyAccessedMemberTypes.PublicConstructors);

        // Method 2: AddEnvelopeEventHandler<TEvent, THandler>
        var addEnvelopeHandler = extensionsType.GetMethod(nameof(EventBusServiceCollectionExtensions.AddEnvelopeEventHandler), BindingFlags.Public | BindingFlags.Static);
        addEnvelopeHandler.Should().NotBeNull();
        var handlerParam2 = addEnvelopeHandler!.GetGenericArguments()[1];
        var attr2 = handlerParam2.GetCustomAttribute<DynamicallyAccessedMembersAttribute>();
        attr2.Should().NotBeNull();
        attr2!.MemberTypes.Should().HaveFlag(DynamicallyAccessedMemberTypes.PublicConstructors);

        // Method 3: AddEventMiddleware<TMiddleware>
        var addMiddleware = extensionsType.GetMethod(nameof(EventBusServiceCollectionExtensions.AddEventMiddleware), BindingFlags.Public | BindingFlags.Static);
        addMiddleware.Should().NotBeNull();
        var middlewareParam = addMiddleware!.GetGenericArguments()[0];
        var attr3 = middlewareParam.GetCustomAttribute<DynamicallyAccessedMembersAttribute>();
        attr3.Should().NotBeNull();
        attr3!.MemberTypes.Should().HaveFlag(DynamicallyAccessedMemberTypes.PublicConstructors);
    }

    [Fact]
    public void TrimmingSafety_GeneratedEventServiceCollectionExtensions_ExecutesHandlersDirectlyWithoutReflection()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddGeneratedEventHandlers(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();

        // Act
        var handler = sp.GetService<AotTrimTestHandler>();
        handler.Should().NotBeNull();

        // Handler tokens should exist in DI without reflection
        var tokens = sp.GetServices<HandlerRegistrationToken>();
        tokens.Should().NotBeEmpty();
    }

    [Fact]
    public void TrimmingSafety_EventEnvelopeJsonConverterFactory_RejectsUnsafeTypes()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        // Must reject open generic
        factory.CanConvert(typeof(EventEnvelope<>)).Should().BeFalse("Open generic EventEnvelope<> must be rejected to prevent AOT crash");

        // Must reject non-envelope types
        factory.CanConvert(typeof(string)).Should().BeFalse();
        factory.CanConvert(typeof(int)).Should().BeFalse();
        factory.CanConvert(typeof(List<string>)).Should().BeFalse();
        factory.CanConvert(typeof(AotCustomerRegisteredEvent)).Should().BeFalse();

        // Must accept closed generic EventEnvelope<T>
        factory.CanConvert(typeof(EventEnvelope<AotCustomerRegisteredEvent>)).Should().BeTrue();
    }
}
