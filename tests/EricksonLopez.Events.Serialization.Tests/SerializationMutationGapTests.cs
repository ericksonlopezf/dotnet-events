// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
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
public sealed class SerializationMutationGapTests
{
    private readonly JsonSerializerOptions _options;

    public SerializationMutationGapTests()
    {
        _options = new JsonSerializerOptions
        {
            TypeInfoResolver = TestJsonContext.Default,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };
        _options.AddEventsConverters();
    }

    [Fact]
    public void EventVersionJsonConverter_Write_Direct_DefaultValueZero_SerializesAsOne()
    {
        using var ms = new MemoryStream();
        using var writer = new Utf8JsonWriter(ms);
        var converter = new EventVersionJsonConverter();
        converter.Write(writer, default, _options);
        writer.Flush();

        var output = Encoding.UTF8.GetString(ms.ToArray());
        output.Should().Be("1");
    }

    [Fact]
    public void EventMetadataJsonConverter_NestedObjectUnderTenantId_RejectsFailClosedWithJsonException()
    {
        var json = """
        {
            "source": "real-source",
            "tenantId": { "source": "fake-source" },
            "contentType": { "source": "another-fake-source" }
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventMetadata>(json, _options);
        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void EventMetadataJsonConverter_NonStringProperties_RejectFailClosedWithJsonException()
    {
        var json = """
        {
            "correlationId": "corr-1",
            "tenantId": 99999,
            "source": { "complex": "source" },
            "contentType": [ "text/plain" ]
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventMetadata>(json, _options);
        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void EventMetadataJsonConverter_StreamingPartialBuffer_ThrowsExpectedJsonException()
    {
        var bytes = Encoding.UTF8.GetBytes("{\"correlationId\":");
        var readerState = new JsonReaderState(new JsonReaderOptions { AllowTrailingCommas = true });
        var reader = new Utf8JsonReader(bytes, isFinalBlock: false, state: readerState);
        reader.Read(); // Advance to StartObject

        var converter = new EventMetadataJsonConverter();
        var thrown = false;
        try
        {
            converter.Read(ref reader, typeof(EventMetadata), _options);
        }
        catch (JsonException ex)
        {
            thrown = true;
            ex.Message.Should().Contain("Unexpected end of JSON data reading value for property 'correlationId'");
        }
        thrown.Should().BeTrue();
    }

    [Fact]
    public void EventMetadataJsonConverter_CustomHeaders_StreamingPartialBuffer_ThrowsExpectedJsonException()
    {
        var bytes = Encoding.UTF8.GetBytes("{\"customHeaders\":{\"k1\":");
        var readerState = new JsonReaderState(new JsonReaderOptions { AllowTrailingCommas = true });
        var reader = new Utf8JsonReader(bytes, isFinalBlock: false, state: readerState);
        reader.Read(); // Advance to StartObject

        var converter = new EventMetadataJsonConverter();
        var thrown = false;
        try
        {
            converter.Read(ref reader, typeof(EventMetadata), _options);
        }
        catch (JsonException ex)
        {
            thrown = true;
            ex.Message.Should().Contain("Unexpected end of JSON data reading value for header 'k1'");
        }
        thrown.Should().BeTrue();
    }

    [Fact]
    public void EventEnvelopeJsonConverter_StreamingPartialBuffer_ThrowsExpectedJsonException()
    {
        var bytes = Encoding.UTF8.GetBytes("{\"id\":");
        var readerState = new JsonReaderState(new JsonReaderOptions { AllowTrailingCommas = true });
        var reader = new Utf8JsonReader(bytes, isFinalBlock: false, state: readerState);
        reader.Read(); // Advance to StartObject

        var converter = new EventEnvelopeJsonConverter<CustomerRegisteredEvent>();
        var thrown = false;
        try
        {
            converter.Read(ref reader, typeof(EventEnvelope<CustomerRegisteredEvent>), _options);
        }
        catch (JsonException ex)
        {
            thrown = true;
            ex.Message.Should().Contain("Unexpected end of JSON data reading value for property 'id'");
        }
        thrown.Should().BeTrue();
    }

    public sealed record DynamicUnregisteredEvent(EventId Id, DateTimeOffset OccurredAt, string Note) : IIntegrationEvent;

    [Fact]
    public void IdentifierJsonConverters_DictionaryPropertyNamesAndInvalidInputs_AreValidated()
    {
        var opts = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions();

        // CorrelationId
        Action badCorr = () => JsonSerializer.Deserialize<CorrelationId>("\"bad\\u0001id\"", opts);
        badCorr.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Invalid CorrelationId value");
        var corrDict = new Dictionary<CorrelationId, string> { [CorrelationId.From("corr-a")] = "v1" };
        var corrJson = JsonSerializer.Serialize(corrDict, opts);
        JsonSerializer.Deserialize<Dictionary<CorrelationId, string>>(corrJson, opts).Should().ContainKey(CorrelationId.From("corr-a"));
        Action badCorrProp = () => JsonSerializer.Deserialize<Dictionary<CorrelationId, string>>("{\"bad\\u0001k\":\"v\"}", opts);
        badCorrProp.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Invalid CorrelationId property name");

        // CausationId
        Action badCaus = () => JsonSerializer.Deserialize<CausationId>("\"bad\\u0001id\"", opts);
        badCaus.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Invalid CausationId value");
        var causDict = new Dictionary<CausationId, string> { [CausationId.From("caus-a")] = "v1" };
        var causJson = JsonSerializer.Serialize(causDict, opts);
        JsonSerializer.Deserialize<Dictionary<CausationId, string>>(causJson, opts).Should().ContainKey(CausationId.From("caus-a"));
        Action badCausProp = () => JsonSerializer.Deserialize<Dictionary<CausationId, string>>("{\"bad\\u0001k\":\"v\"}", opts);
        badCausProp.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Invalid CausationId property name");

        // TenantId
        Action badTenant = () => JsonSerializer.Deserialize<TenantId>("\"bad\\u0001id\"", opts);
        badTenant.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Invalid TenantId value");
        var tenantDict = new Dictionary<TenantId, string> { [TenantId.From("tenant-a")] = "v1" };
        var tenantJson = JsonSerializer.Serialize(tenantDict, opts);
        JsonSerializer.Deserialize<Dictionary<TenantId, string>>(tenantJson, opts).Should().ContainKey(TenantId.From("tenant-a"));
        Action badTenantProp = () => JsonSerializer.Deserialize<Dictionary<TenantId, string>>("{\"bad\\u0001k\":\"v\"}", opts);
        badTenantProp.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Invalid TenantId property name");
        Action nullWriterTenantProp = () => new TenantIdJsonConverter().WriteAsPropertyName(null!, TenantId.From("t"), opts);
        nullWriterTenantProp.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("writer");

        // EventType
        Action badType = () => JsonSerializer.Deserialize<EventType>("\"bad\\u0001type\"", opts);
        badType.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Invalid EventType value");
        var typeDict = new Dictionary<EventType, string> { [EventType.From("order.created")] = "v1" };
        var typeJson = JsonSerializer.Serialize(typeDict, opts);
        JsonSerializer.Deserialize<Dictionary<EventType, string>>(typeJson, opts).Should().ContainKey(EventType.From("order.created"));
        Action badTypeProp = () => JsonSerializer.Deserialize<Dictionary<EventType, string>>("{\"\":\"v\"}", opts);
        badTypeProp.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Expected non-empty EventType property name");

        // EventId
        Action badIdProp = () => JsonSerializer.Deserialize<Dictionary<EventId, string>>("{\"not-a-guid\":\"v\"}", opts);
        badIdProp.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("not-a-guid");
        Action nullWriterIdProp = () => new EventIdJsonConverter().WriteAsPropertyName(null!, EventId.New(), opts);
        nullWriterIdProp.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("writer");

        // EventVersion
        Action zeroNumVer = () => JsonSerializer.Deserialize<EventVersion>("0", opts);
        zeroNumVer.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("0");
        Action zeroStrVer = () => JsonSerializer.Deserialize<EventVersion>("\"0\"", opts);
        zeroStrVer.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'0'");
        Action boolVer = () => JsonSerializer.Deserialize<EventVersion>("true", opts);
        boolVer.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("EventVersion");
        Action badVerProp = () => JsonSerializer.Deserialize<Dictionary<EventVersion, string>>("{\"0\":\"v\"}", opts);
        badVerProp.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'0'");
        Action nullWriterVerProp = () => new EventVersionJsonConverter().WriteAsPropertyName(null!, EventVersion.V1, opts);
        nullWriterVerProp.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("writer");
    }

    [Fact]
    public void EventMetadataJsonConverter_HeaderLimitsAndInvalidTokens_ThrowExpectedExceptions()
    {
        Action zeroLimit = () => _ = new EventMetadataJsonConverter(0);
        zeroLimit.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("maxCustomHeaders");

        Action overLimit = () => _ = new EventMetadataJsonConverter(EventMetadata.MaxCustomHeaders + 1);
        overLimit.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("maxCustomHeaders");

        _ = new EventMetadataJsonConverter(EventMetadata.MaxCustomHeaders);

        var cappedOpts = new JsonSerializerOptions();
        cappedOpts.Converters.Add(new EventMetadataJsonConverter(2));

        // Duplicate case-insensitive header keys only count once toward limit
        var withinCap = JsonSerializer.Deserialize<EventMetadata>("{\"customHeaders\":{\"a\":\"1\",\"A\":\"2\",\"b\":\"3\"}}", cappedOpts);
        withinCap!.CustomHeaders.Should().HaveCount(2);

        Action exceedsCap = () => JsonSerializer.Deserialize<EventMetadata>("{\"customHeaders\":{\"a\":\"1\",\"b\":\"2\",\"c\":\"3\"}}", cappedOpts);
        exceedsCap.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("(2)");

        Action notObject = () => JsonSerializer.Deserialize<EventMetadata>("[]", _options);
        notObject.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("StartObject");

        Action invalidCorr = () => JsonSerializer.Deserialize<EventMetadata>("{\"correlationId\":\"bad\\u0001id\"}", _options);
        invalidCorr.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("correlationId");

        Action invalidCaus = () => JsonSerializer.Deserialize<EventMetadata>("{\"causationId\":\"bad\\u0001id\"}", _options);
        invalidCaus.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("causationId");

        Action invalidTen = () => JsonSerializer.Deserialize<EventMetadata>("{\"tenantId\":\"bad\\u0001id\"}", _options);
        invalidTen.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("tenantId");

        Action headersNull = () => _ = JsonSerializer.Deserialize<EventMetadata>("{\"customHeaders\":null}", _options);
        headersNull.Should().NotThrow();

        Action headersNonObj = () => JsonSerializer.Deserialize<EventMetadata>("{\"customHeaders\":123}", _options);
        headersNonObj.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("customHeaders");

        Action whitespaceHeaderKey = () => JsonSerializer.Deserialize<EventMetadata>("{\"customHeaders\":{\"   \":\"v\"}}", _options);
        whitespaceHeaderKey.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("empty or whitespace");

        Action nonStringHeaderVal = () => JsonSerializer.Deserialize<EventMetadata>("{\"customHeaders\":{\"k\":123}}", _options);
        nonStringHeaderVal.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'k'");

        var nullHeaderValMeta = JsonSerializer.Deserialize<EventMetadata>("{\"customHeaders\":{\"k\":null}}", _options);
        nullHeaderValMeta!.CustomHeaders["k"].Should().BeEmpty();
    }

    [Fact]
    public void EventEnvelopeJsonConverter_AndFactory_InvalidTokensAndDynamicPaths_WorkAsExpected()
    {
        var opts = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions();

        Action nonObj = () => JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>("[]", _options);
        nonObj.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("StartObject");

        Action badId = () => JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>("{\"id\":\"bad\"}", _options);
        badId.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'id'");

        Action badTypeVal = () => JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>("{\"type\":\"   \"}", _options);
        badTypeVal.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Invalid 'type'");

        Action nonStrType = () => JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>("{\"type\":123}", _options);
        nonStrType.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'type'");

        Action zeroVer = () => JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>("{\"version\":0}", _options);
        zeroVer.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("greater than or equal to 1");

        Action zeroStrVer = () => JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>("{\"version\":\"0\"}", _options);
        zeroStrVer.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'0'");

        Action boolVer = () => JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>("{\"version\":true}", _options);
        boolVer.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'version'");

        Action badDate = () => JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>("{\"occurredAt\":\"not-date\"}", _options);
        badDate.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'occurredAt'");

        Action badMeta = () => JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>("{\"metadata\":123}", _options);
        badMeta.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'metadata'");

        var payloadId = EventId.New();
        var fallbackEnv = JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>(
            $"{{\"id\":null,\"type\":null,\"version\":null,\"occurredAt\":null,\"metadata\":null,\"payload\":{{\"id\":\"{payloadId}\",\"customerName\":\"A\",\"email\":\"a@b.c\",\"occurredAt\":\"2026-01-01T00:00:00Z\"}}}}",
            _options);
        fallbackEnv!.Id.Should().Be(payloadId);

        // Factory validation & dynamic converter path for unregistered event
        var factory = new EventEnvelopeJsonConverterFactory();
        Action nullCanConvert = () => factory.CanConvert(null!);
        nullCanConvert.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("typeToConvert");
        Action nullCreate1 = () => factory.CreateConverter(null!, opts);
        nullCreate1.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("typeToConvert");
        Action nullCreate2 = () => factory.CreateConverter(typeof(EventEnvelope<CustomerRegisteredEvent>), null!);
        nullCreate2.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("options");

        var dynEnv = EventEnvelope.Create(new DynamicUnregisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "hi"), EventMetadata.Empty);
        var dynJson = JsonSerializer.Serialize(dynEnv, opts);
        var dynBack = JsonSerializer.Deserialize<EventEnvelope<DynamicUnregisteredEvent>>(dynJson, opts);
        dynBack!.Payload.Note.Should().Be("hi");
    }

    [Fact]
    public void PolymorphicEventEnvelopeJsonConverter_ReadWriteEdgeCasesAndExtensions_AreCovered()
    {
        var registry = new EventTypeRegistryBuilder()
            .Register<CustomerRegisteredEvent>("customer.registered", 2)
            .Register<DynamicUnregisteredEvent>("dynamic.unregistered", 1)
            .Build();

        var opts = new JsonSerializerOptions().AddEventsConverters(registry);
        // Re-registering with a second registry exercises replacement loop
        var optsReplaced = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };
        optsReplaced.AddEventsConverters(new EventTypeRegistryBuilder().Build());
        optsReplaced.AddEventsConverters(registry);

        Action nullAddEnvelope = () => ((JsonSerializerOptions)null!).AddEventEnvelopeConverter<CustomerRegisteredEvent>();
        nullAddEnvelope.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("options");
        optsReplaced.AddEventEnvelopeConverter<CustomerRegisteredEvent>();

        var polyConverter = new PolymorphicEventEnvelopeJsonConverter(registry);
        using var ms = new MemoryStream();
        using var writer = new Utf8JsonWriter(ms);

        Action nullWriter = () => polyConverter.Write(null!, EventEnvelope.Create(new DynamicUnregisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "n")), optsReplaced);
        nullWriter.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("writer");
        Action nullVal = () => polyConverter.Write(writer, null!, optsReplaced);
        nullVal.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("value");
        Action nullOpts = () => polyConverter.Write(writer, EventEnvelope.Create(new DynamicUnregisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "n")), null!);
        nullOpts.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("options");

        Action nullReadOpts = () =>
        {
            var r = new Utf8JsonReader("{}"u8);
            r.Read();
            polyConverter.Read(ref r, typeof(IEventEnvelope), null!);
        };
        nullReadOpts.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("options");

        Action notObj = () => JsonSerializer.Deserialize<IEventEnvelope>("[]", optsReplaced);
        notObj.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("StartObject");

        Action missingType = () => JsonSerializer.Deserialize<IEventEnvelope>("{}", optsReplaced);
        missingType.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'type'");

        Action emptyType = () => JsonSerializer.Deserialize<IEventEnvelope>("{\"type\":\"   \"}", optsReplaced);
        emptyType.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Invalid 'type'");

        Action zeroVerNum = () => JsonSerializer.Deserialize<IEventEnvelope>("{\"type\":\"customer.registered\",\"version\":0}", optsReplaced);
        zeroVerNum.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain(">= 1");

        Action badVerStr = () => JsonSerializer.Deserialize<IEventEnvelope>("{\"type\":\"customer.registered\",\"version\":\"0\"}", optsReplaced);
        badVerStr.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'0'");

        Action badVerBool = () => JsonSerializer.Deserialize<IEventEnvelope>("{\"type\":\"customer.registered\",\"version\":true}", optsReplaced);
        badVerBool.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("positive integer");

        Action unknownLatest = () => JsonSerializer.Deserialize<IEventEnvelope>("{\"type\":\"unknown.evt\",\"version\":null}", optsReplaced);
        unknownLatest.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("latest");

        Action unknownVersioned = () => JsonSerializer.Deserialize<IEventEnvelope>("{\"type\":\"customer.registered\",\"version\":99}", optsReplaced);
        unknownVersioned.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("99");

        // Case-insensitive TYPE and string version lookup + Write/Read roundtrip
        var cust = new CustomerRegisteredEvent(EventId.New(), "Ada", "ada@ex.com", DateTimeOffset.UtcNow);
        var custEnv = new EventEnvelope<CustomerRegisteredEvent>(
            cust.Id, EventType.From("customer.registered"), EventVersion.From(2), cust.OccurredAt, cust,
            new EventMetadataBuilder().WithCorrelationId("c-1").Build());
        var serializedIface = JsonSerializer.Serialize<IEventEnvelope>(custEnv, optsReplaced);
        var deserializedIface = JsonSerializer.Deserialize<IEventEnvelope>(serializedIface, optsReplaced);
        deserializedIface!.Id.Should().Be(cust.Id);

        var strVerJson = $"{{\"TYPE\":\"customer.registered\",\"VERSION\":\"2\",\"id\":\"{cust.Id}\",\"occurredAt\":\"2026-01-01T00:00:00Z\",\"payload\":{{\"id\":\"{cust.Id}\",\"customerName\":\"Ada\",\"email\":\"ada@ex.com\",\"occurredAt\":\"2026-01-01T00:00:00Z\"}}}}";
        var deserializedStrVer = JsonSerializer.Deserialize<IEventEnvelope>(strVerJson, optsReplaced);
        deserializedStrVer!.Version.Value.Should().Be(2u);

        // Dynamic polymorphic Write & Read for unregistered CLR type
        var dynEv = new DynamicUnregisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "poly");
        var dynEnv = new EventEnvelope<DynamicUnregisteredEvent>(
            dynEv.Id,
            EventType.From("dynamic.unregistered"),
            EventVersion.V1,
            dynEv.OccurredAt,
            dynEv,
            EventMetadata.Empty);
        var dynPolyJson = JsonSerializer.Serialize<IEventEnvelope>(dynEnv, optsReplaced);
        var dynPolyBack = JsonSerializer.Deserialize<IEventEnvelope>(dynPolyJson, optsReplaced);
        ((DynamicUnregisteredEvent)dynPolyBack!.GetPayload()).Note.Should().Be("poly");
    }

    public sealed record IsolatedConverterEvent(EventId Id, DateTimeOffset OccurredAt, int Num) : IEvent;

    [Fact]
    public void Converters_NullGuardsDuplicateNullOverwritesAndMetadataErrors_KillRemainingMutants()
    {
        var opts = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions();

        // 1. WriteAsPropertyName null writer guards + error message assertions
        Action nullCausProp = () => new CausationIdJsonConverter().WriteAsPropertyName(null!, CausationId.From("ca"), opts);
        nullCausProp.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("writer");

        Action nullCorrProp = () => new CorrelationIdJsonConverter().WriteAsPropertyName(null!, CorrelationId.From("co"), opts);
        nullCorrProp.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("writer");

        Action nullTypeProp = () => new EventTypeJsonConverter().WriteAsPropertyName(null!, EventType.From("t"), opts);
        nullTypeProp.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("writer");

        Action badIdPropMsg = () => JsonSerializer.Deserialize<Dictionary<EventId, string>>("{\"xyz\":\"v\"}", opts);
        badIdPropMsg.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Expected valid UUID property name");

        Action verZeroMsg = () => JsonSerializer.Deserialize<EventVersion>("0", opts);
        verZeroMsg.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("greater than or equal to 1");

        Action verBadTypeMsg = () => JsonSerializer.Deserialize<EventVersion>("false", opts);
        verBadTypeMsg.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Expected positive numeric");

        // 2. EventEnvelopeJsonConverter duplicate JSON property overwritten with null
        var firstId = EventId.New();
        var secondId = EventId.New();
        var overwriteNullJson =
            $"{{\"id\":\"{firstId}\",\"id\":null," +
            $"\"type\":\"explicit.type\",\"type\":null," +
            $"\"version\":4,\"version\":null," +
            $"\"occurredAt\":\"2020-01-01T00:00:00Z\",\"occurredAt\":null," +
            $"\"metadata\":{{\"source\":\"s1\"}},\"metadata\":null," +
            $"\"payload\":{{\"id\":\"{secondId}\",\"customerName\":\"Bob\",\"email\":\"b@ex.com\",\"occurredAt\":\"2026-02-02T00:00:00Z\"}}}}";
        var overwrittenEnv = JsonSerializer.Deserialize<EventEnvelope<CustomerRegisteredEvent>>(overwriteNullJson, _options);
        overwrittenEnv!.Id.Should().Be(secondId);
        overwrittenEnv.Type.Value.Should().Be(nameof(CustomerRegisteredEvent));
        overwrittenEnv.Version.Should().Be(EventVersion.V1);
        overwrittenEnv.OccurredAt.Should().Be(new DateTimeOffset(2026, 2, 2, 0, 0, 0, TimeSpan.Zero));
        overwrittenEnv.Metadata.Should().Be(EventMetadata.Empty);

        // 3. EventMetadataJsonConverter null fields, non-string errors, and merged customHeaders blocks
        Action overCapMsg = () => _ = new EventMetadataJsonConverter(EventMetadata.MaxCustomHeaders + 1);
        overCapMsg.Should().ThrowExactly<ArgumentOutOfRangeException>().Which.Message.Should().Contain("maxCustomHeaders must be between");

        var nullFieldsMeta = JsonSerializer.Deserialize<EventMetadata>(
            "{\"correlationId\":null,\"causationId\":null,\"tenantId\":null,\"source\":null,\"contentType\":null}",
            _options);
        nullFieldsMeta!.CorrelationId.Should().Be(CorrelationId.Empty);
        nullFieldsMeta.CausationId.Should().Be(CausationId.Empty);
        nullFieldsMeta.TenantId.Should().Be(TenantId.Empty);

        Action nonStrCorr = () => JsonSerializer.Deserialize<EventMetadata>("{\"correlationId\":123}", _options);
        nonStrCorr.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("correlationId");
        Action nonStrCaus = () => JsonSerializer.Deserialize<EventMetadata>("{\"causationId\":123}", _options);
        nonStrCaus.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("causationId");
        Action nonStrTen = () => JsonSerializer.Deserialize<EventMetadata>("{\"tenantId\":123}", _options);
        nonStrTen.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("tenantId");
        Action nonStrSrc = () => JsonSerializer.Deserialize<EventMetadata>("{\"source\":123}", _options);
        nonStrSrc.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("source");
        Action nonStrCt = () => JsonSerializer.Deserialize<EventMetadata>("{\"contentType\":123}", _options);
        nonStrCt.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("contentType");

        var mergedHeadersMeta = JsonSerializer.Deserialize<EventMetadata>(
            "{\"customHeaders\":{\"h1\":\"v1\"},\"customHeaders\":{\"h2\":\"v2\"}}",
            _options);
        mergedHeadersMeta!.CustomHeaders.Should().HaveCount(2);
        mergedHeadersMeta.CustomHeaders["h1"].Should().Be("v1");
        mergedHeadersMeta.CustomHeaders["h2"].Should().Be("v2");

        // 4. PolymorphicEventEnvelopeJsonConverter: explicit vs latest, non-string type, missing version
        var multiVerReg = new EventTypeRegistryBuilder()
            .Register<CustomerRegisteredEvent>("customer.registered", 1)
            .Register<DynamicUnregisteredEvent>("customer.registered", 2)
            .Build();
        var multiOpts = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };
        multiOpts.Converters.Add(new PolymorphicEventEnvelopeJsonConverter());
        multiOpts.AddEventsConverters(multiVerReg);
        multiOpts.Converters.Should().ContainSingle(c => c is PolymorphicEventEnvelopeJsonConverter);

        Action nonStrPolyType = () => JsonSerializer.Deserialize<IEventEnvelope>("{\"type\":123}", multiOpts);
        nonStrPolyType.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("'type'");

        var cid = EventId.New();
        var noVersionJson = $"{{\"other\":1,\"type\":\"customer.registered\",\"id\":\"{cid}\",\"occurredAt\":\"2026-01-01T00:00:00Z\",\"payload\":{{\"id\":\"{cid}\",\"occurredAt\":\"2026-01-01T00:00:00Z\",\"note\":\"latest-v2\"}}}}";
        var resolvedLatest = JsonSerializer.Deserialize<IEventEnvelope>(noVersionJson, multiOpts);
        resolvedLatest!.GetPayload().Should().BeOfType<DynamicUnregisteredEvent>()
            .Which.Note.Should().Be("latest-v2");

        var v1Json = $"{{\"type\":\"customer.registered\",\"version\":1,\"id\":\"{cid}\",\"occurredAt\":\"2026-01-01T00:00:00Z\",\"payload\":{{\"id\":\"{cid}\",\"customerName\":\"V1\",\"email\":\"v1@ex.com\",\"occurredAt\":\"2026-01-01T00:00:00Z\"}}}}";
        var resolvedV1 = JsonSerializer.Deserialize<IEventEnvelope>(v1Json, multiOpts);
        resolvedV1!.Version.Value.Should().Be(1u);
        ((CustomerRegisteredEvent)resolvedV1.GetPayload()).CustomerName.Should().Be("V1");

        // 5. AddEventsConverters(null) & AddEventEnvelopeConverter<T>
        var defaultPolyOpts = new JsonSerializerOptions().AddEventsConverters();
        defaultPolyOpts.Converters.Should().Contain(c => c is PolymorphicEventEnvelopeJsonConverter);
        defaultPolyOpts.AddEventEnvelopeConverter<IsolatedConverterEvent>();
        defaultPolyOpts.Converters.Should().Contain(c => c is EventEnvelopeJsonConverter<IsolatedConverterEvent>);
        var isoEv = new IsolatedConverterEvent(EventId.New(), DateTimeOffset.UtcNow, 77);
        var isoEnv = new EventEnvelope<IsolatedConverterEvent>(isoEv.Id, EventType.From("iso.evt"), EventVersion.V1, isoEv.OccurredAt, isoEv);
        var isoReg = new EventTypeRegistryBuilder().Register<IsolatedConverterEvent>("iso.evt", 1).Build();
        var isoOpts = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        }.AddEventsConverters(isoReg).AddEventEnvelopeConverter<IsolatedConverterEvent>();
        var isoPolyJson = JsonSerializer.Serialize<IEventEnvelope>(isoEnv, isoOpts);
        var isoPolyBack = JsonSerializer.Deserialize<IEventEnvelope>(isoPolyJson, isoOpts);
        ((IsolatedConverterEvent)isoPolyBack!.GetPayload()).Num.Should().Be(77);

        // 6. Comment token triggers non-PropertyName guard in EventEnvelopeJsonConverter & EventMetadataJsonConverter
        var commentBytes = Encoding.UTF8.GetBytes("{ /* comment */ }");
        var commentState = new JsonReaderState(new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow });
        Action envComment = () =>
        {
            var r = new Utf8JsonReader(commentBytes, isFinalBlock: true, commentState);
            r.Read();
            new EventEnvelopeJsonConverter<CustomerRegisteredEvent>().Read(ref r, typeof(EventEnvelope<CustomerRegisteredEvent>), _options);
        };
        envComment.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Expected PropertyName token");

        Action metaComment = () =>
        {
            var r = new Utf8JsonReader(commentBytes, isFinalBlock: true, commentState);
            r.Read();
            new EventMetadataJsonConverter().Read(ref r, typeof(EventMetadata), _options);
        };
        metaComment.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Expected PropertyName token");

        var headerCommentBytes = Encoding.UTF8.GetBytes("{\"customHeaders\":{ /* comment */ }}");
        Action headerComment = () =>
        {
            var r = new Utf8JsonReader(headerCommentBytes, isFinalBlock: true, commentState);
            r.Read();
            new EventMetadataJsonConverter().Read(ref r, typeof(EventMetadata), _options);
        };
        headerComment.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("Expected PropertyName token in customHeaders");

        // 7. Polymorphic Write fallback covers unregistered envelope both with Empty and non-Empty metadata
        var dynEv2 = new DynamicUnregisteredEvent(EventId.New(), DateTimeOffset.UtcNow, "poly-fallback");
        var dynEnvNoMeta = new EventEnvelope<DynamicUnregisteredEvent>(
            dynEv2.Id,
            EventType.From("dynamic.unregistered"),
            EventVersion.V1,
            dynEv2.OccurredAt,
            dynEv2,
            EventMetadata.Empty);
        var dynMetaEnv = dynEnvNoMeta with { Metadata = new EventMetadataBuilder().WithTenantId("t-poly").Build() };
        var dynOpts = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions(
            new EventTypeRegistryBuilder().Register<DynamicUnregisteredEvent>("dynamic.unregistered", 1).Build());

        var dynPolyMetaJson = JsonSerializer.Serialize<IEventEnvelope>(dynMetaEnv, dynOpts);
        dynPolyMetaJson.Should().Contain("\"metadata\"").And.Contain("t-poly");
        var dynPolyNoMetaJson = JsonSerializer.Serialize<IEventEnvelope>(dynEnvNoMeta, dynOpts);
        dynPolyNoMetaJson.Should().NotContain("\"metadata\"");
        dynPolyNoMetaJson.Should().Contain("\"id\"").And.Contain("\"type\"").And.Contain("\"version\"").And.Contain("\"occurredAt\"").And.Contain("\"payload\"");
    }
}
