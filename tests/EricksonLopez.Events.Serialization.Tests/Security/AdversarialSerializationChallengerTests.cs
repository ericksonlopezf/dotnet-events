// Copyright © Erickson Lopez. MIT License.
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Xunit;

namespace EricksonLopez.Events.Serialization.Tests.Security;

[Trait("Category", "Security")]
[Trait("SubCategory", "EmpiricalChallenger")]
public sealed class AdversarialSerializationChallengerTests
{
    public sealed record ChallengerPayload(EventId Id, DateTimeOffset OccurredAt, string Secret, int Code) : IEvent;

    public abstract class AbstractTestEnvelope<T> : IEventEnvelope<T> where T : IEvent
    {
        public abstract EventId Id { get; }
        public abstract EventType Type { get; }
        public abstract EventVersion Version { get; }
        public abstract DateTimeOffset OccurredAt { get; }
        public abstract EventMetadata Metadata { get; }
        public abstract T Payload { get; }
        public abstract object GetPayload();
    }

    private readonly JsonSerializerOptions _defaultOptions;
    private readonly JsonSerializerOptions _factoryOnlyOptions;
    private readonly JsonSerializerOptions _directConverterOptions;

    public AdversarialSerializationChallengerTests()
    {
        _defaultOptions = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions();

        _factoryOnlyOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver()
        }.AddEventsConverters();

        _directConverterOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
        _directConverterOptions.Converters.Add(new EventEnvelopeJsonConverter<ChallengerPayload>());
        _directConverterOptions.Converters.Add(new EventMetadataJsonConverter());
        _directConverterOptions.Converters.Add(new EventIdJsonConverter());
    }

    #region 1. Property Smuggling & Desynchronization: Hostile Payloads in EventEnvelope<T>

    [Fact]
    public void Challenge_Envelope_NestedObjectInId_WithLegitimatePayload_FailsClosedWithJsonException()
    {
        const string hostileJson = """
        {
            "id": {
                "nested": 1,
                "payload": {
                    "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                    "occurredAt": "2026-10-31T00:00:00Z",
                    "secret": "SMUGGLED_PAYLOAD",
                    "code": 666
                }
            },
            "type": "challenger.event",
            "version": 1,
            "occurredAt": "2026-10-31T12:00:00Z",
            "payload": {
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-10-31T12:00:00Z",
                "secret": "LEGITIMATE_PAYLOAD",
                "code": 42
            }
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventEnvelope<ChallengerPayload>>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>("Non-string id token must fail closed with JsonException");
    }

    [Fact]
    public void Challenge_Envelope_NestedObjectInId_WithoutLegitimatePayload_SafelyThrowsJsonException()
    {
        // Hostile payload attempting to satisfy 'payload' requirement purely through smuggled property inside 'id'
        const string hostileJson = """
        {
            "id": {
                "nested": 1,
                "payload": {
                    "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                    "occurredAt": "2026-10-31T00:00:00Z",
                    "secret": "SMUGGLED_PAYLOAD",
                    "code": 666
                }
            },
            "type": "challenger.event",
            "version": 1,
            "occurredAt": "2026-10-31T12:00:00Z"
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventEnvelope<ChallengerPayload>>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Challenge_Envelope_NestedArrayInVersion_WithSmuggledPayload_FailsClosedWithJsonException()
    {
        const string hostileJson = """
        {
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": "challenger.event",
            "version": [ 1, 2, { "evil": "true", "payload": { "secret": "SMUGGLED_FROM_ARRAY", "code": 999 } } ],
            "occurredAt": "2026-10-31T12:00:00Z",
            "payload": {
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-10-31T12:00:00Z",
                "secret": "LEGITIMATE_PAYLOAD",
                "code": 42
            }
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventEnvelope<ChallengerPayload>>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>("Non-scalar version token must fail closed with JsonException");
    }

    [Fact]
    public void Challenge_Envelope_NestedArrayInVersion_WithoutLegitimatePayload_SafelyThrowsJsonException()
    {
        const string hostileJson = """
        {
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": "challenger.event",
            "version": [ 1, 2, { "evil": "true", "payload": { "secret": "SMUGGLED_FROM_ARRAY", "code": 999 } } ],
            "occurredAt": "2026-10-31T12:00:00Z"
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventEnvelope<ChallengerPayload>>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Challenge_Envelope_NonStringTokenInOccurredAt_WithRegexObject_FailsClosedWithJsonException()
    {
        const string hostileJson = """
        {
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": "challenger.event",
            "version": 1,
            "occurredAt": { "$regex": ".*", "payload": { "secret": "SMUGGLED_IN_REGEX", "code": 888 } },
            "payload": {
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-10-31T12:00:00Z",
                "secret": "LEGITIMATE_PAYLOAD",
                "code": 42
            }
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventEnvelope<ChallengerPayload>>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>("Non-string occurredAt token must fail closed with JsonException");
    }

    [Fact]
    public void Challenge_Envelope_NonStringTokenInType_WithNestedPayload_FailsClosedWithJsonException()
    {
        const string hostileJson = """
        {
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": { "injected": "malicious", "payload": { "secret": "SMUGGLED_IN_TYPE", "code": 777 } },
            "version": 1,
            "occurredAt": "2026-10-31T12:00:00Z",
            "payload": {
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-10-31T12:00:00Z",
                "secret": "LEGITIMATE_PAYLOAD",
                "code": 42
            }
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventEnvelope<ChallengerPayload>>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>("Non-string type token must fail closed with JsonException");
    }

    #endregion

    #region 2. Truncated & Incomplete JSON Inputs

    [Theory]
    [InlineData("{\"id\":")]
    [InlineData("{\"id\": { \"nested\": 1")]
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\",")]
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\", \"version\":")]
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\", \"version\": [1, 2")]
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\", \"occurredAt\": { \"$regex\":")]
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\", \"payload\":")]
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\", \"payload\": {")]
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\", \"payload\": { \"secret\": \"incomplete")]
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\", \"payload\": { \"secret\": \"val\" }")] // missing root closing brace
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\", \"metadata\": { \"correlationId\":")]
    [InlineData("{\"id\": \"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\", \"metadata\": { \"customHeaders\": {")]
    public void Challenge_Envelope_TruncatedInputs_AlwaysSafelyThrowsJsonException(string truncatedJson)
    {
        Action act = () => JsonSerializer.Deserialize<EventEnvelope<ChallengerPayload>>(truncatedJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Challenge_DirectConverter_TruncatedJsonWithValidPayload_MissingRootEndObject_Observation()
    {
        // When using raw Utf8JsonReader directly with converter.Read (outside JsonSerializer.Deserialize wrapper):
        var converter = new EventEnvelopeJsonConverter<ChallengerPayload>();
        const string truncatedMissingEndObject = """
        {
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": "challenger.event",
            "version": 1,
            "occurredAt": "2026-10-31T12:00:00Z",
            "payload": {
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-10-31T12:00:00Z",
                "secret": "LEGITIMATE_PAYLOAD",
                "code": 42
            }
        """; // Missing closing "}"

        var bytes = Encoding.UTF8.GetBytes(truncatedMissingEndObject);
        var reader = new Utf8JsonReader(bytes);
        reader.Read(); // Advance to StartObject

        // Observe whether converter throws or returns
        JsonException? capturedEx = null;
        try
        {
            converter.Read(ref reader, typeof(EventEnvelope<ChallengerPayload>), _factoryOnlyOptions);
        }
        catch (JsonException ex)
        {
            capturedEx = ex;
        }

        capturedEx.Should().NotBeNull("Even direct converter invocation safely rejects truncated JSON with JsonException!");
    }

    [Theory]
    [InlineData("{\"correlationId\":")]
    [InlineData("{\"correlationId\": { \"nested\": 1")]
    [InlineData("{\"correlationId\": \"corr-1\",")]
    [InlineData("{\"causationId\": [1, 2")]
    [InlineData("{\"tenantId\":")]
    [InlineData("{\"customHeaders\":")]
    [InlineData("{\"customHeaders\": {")]
    [InlineData("{\"customHeaders\": { \"key\":")]
    [InlineData("{\"customHeaders\": { \"key\": \"val\"")] // missing closing braces
    public void Challenge_Metadata_TruncatedInputs_AlwaysSafelyThrowsJsonException(string truncatedJson)
    {
        Action act = () => JsonSerializer.Deserialize<EventMetadata>(truncatedJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>();
    }

    #endregion

    #region 3. Property Smuggling & Desynchronization: EventMetadata Hostile Tokens

    [Fact]
    public void Challenge_Metadata_NestedObjectInCorrelationId_WithSmuggledHeaders_FailsClosedWithJsonException()
    {
        const string hostileJson = """
        {
            "correlationId": {
                "injected": true,
                "customHeaders": {
                    "hackedHeader": "hackedValue"
                }
            },
            "causationId": "cause-real",
            "tenantId": "tenant-real",
            "customHeaders": {
                "realHeader": "realValue"
            }
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventMetadata>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>("Non-string correlationId must fail closed with JsonException");
    }

    [Fact]
    public void Challenge_Metadata_NestedArrayInCausationId_FailsClosedWithJsonException()
    {
        const string hostileJson = """
        {
            "correlationId": "corr-real",
            "causationId": [ { "evil": true } ],
            "tenantId": "tenant-real"
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventMetadata>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>("Array in causationId must fail closed with JsonException");
    }

    [Fact]
    public void Challenge_Metadata_NumericTenantId_FailsClosedWithJsonException()
    {
        const string hostileJson = """
        {
            "tenantId": 99999
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventMetadata>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>("Numeric tenantId must fail closed with JsonException");
    }

    [Theory]
    [InlineData("{\"customHeaders\": { \"attackObj\": { \"deep\": 1 } } }")]
    [InlineData("{\"customHeaders\": { \"attackArr\": [ 1, 2 ] } }")]
    [InlineData("{\"customHeaders\": { \"attackNum\": 12345 } }")]
    [InlineData("{\"customHeaders\": { \"attackBool\": true } }")]
    public void Challenge_Metadata_NonStringValuesInsideCustomHeaders_ThrowsJsonException(string hostileJson)
    {
        Action act = () => JsonSerializer.Deserialize<EventMetadata>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>()
            .WithMessage("*CustomHeader value for key*must be a string*");
    }

    [Fact]
    public void Challenge_Metadata_ArrayForCustomHeaders_FailsClosedWithJsonException()
    {
        const string hostileJson = """
        {
            "correlationId": "corr-1",
            "customHeaders": [ "array-instead-of-object" ]
        }
        """;

        Action act = () => JsonSerializer.Deserialize<EventMetadata>(hostileJson, _factoryOnlyOptions);

        act.Should().Throw<JsonException>("Non-object customHeaders must fail closed with JsonException");
    }

    #endregion

    #region 4. Incompatible Interface Conversion & Factory Robustness

    [Fact]
    public void Challenge_Factory_CanConvert_ReturnsFalseForGenericInterface()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        factory.CanConvert(typeof(IEventEnvelope<ChallengerPayload>)).Should().BeFalse(
            "EventEnvelopeJsonConverterFactory must not bind to IEventEnvelope<T> interface.");
    }

    [Fact]
    public void Challenge_Factory_CanConvert_ReturnsFalseForNonGenericInterface()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        factory.CanConvert(typeof(IEventEnvelope)).Should().BeFalse(
            "EventEnvelopeJsonConverterFactory must not bind to non-generic IEventEnvelope.");
    }

    [Fact]
    public void Challenge_Factory_CanConvert_ReturnsFalseForAbstractEnvelope()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        factory.CanConvert(typeof(AbstractTestEnvelope<ChallengerPayload>)).Should().BeFalse(
            "EventEnvelopeJsonConverterFactory must not bind to abstract envelope classes.");
    }

    [Fact]
    public void Challenge_Factory_OpenGenericType_CreateConverter_ThrowsArgumentException()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        // Note: For open generic typeof(EventEnvelope<>), CanConvert must return false because
        // open generic types cannot be converted directly by the serializer factory.
        bool canConvert = factory.CanConvert(typeof(EventEnvelope<>));
        canConvert.Should().BeFalse("EventEnvelopeJsonConverterFactory must reject open generic types containing generic parameters.");

        Action act = () => factory.CreateConverter(typeof(EventEnvelope<>), _factoryOnlyOptions);
        act.Should().Throw<ArgumentException>()
            .WithMessage("*ContainsGenericParameters*");
    }

    [Fact]
    public void Challenge_Factory_CanConvert_ReturnsFalseForNonIEventPayload()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        factory.CanConvert(typeof(System.Collections.Generic.List<string>)).Should().BeFalse(
            "EventEnvelopeJsonConverterFactory must reject non-EventEnvelope generic types.");
        factory.CanConvert(typeof(System.Collections.Generic.Dictionary<string, object>)).Should().BeFalse();
    }

    [Fact]
    public void Challenge_Factory_CanConvert_ReturnsTrueOnlyForConcreteEventEnvelopeOfIEvent()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        factory.CanConvert(typeof(EventEnvelope<ChallengerPayload>)).Should().BeTrue(
            "EventEnvelopeJsonConverterFactory must convert concrete EventEnvelope<T> where T : IEvent.");
    }

    [Fact]
    public void Challenge_Factory_CreateConverter_ConstructsValidTypedConverter()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        var converter = factory.CreateConverter(typeof(EventEnvelope<ChallengerPayload>), _factoryOnlyOptions);

        converter.Should().NotBeNull();
        converter.Should().BeOfType<EventEnvelopeJsonConverter<ChallengerPayload>>();
    }

    [Fact]
    public void Challenge_Factory_CreateConverter_NullArguments_ThrowsArgumentNullException()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        Action actNullType = () => factory.CreateConverter(null!, _factoryOnlyOptions);
        actNullType.Should().Throw<ArgumentNullException>().WithParameterName("typeToConvert");

        Action actNullOptions = () => factory.CreateConverter(typeof(EventEnvelope<ChallengerPayload>), null!);
        actNullOptions.Should().Throw<ArgumentNullException>().WithParameterName("options");
    }

    [Fact]
    public void Challenge_Factory_CreateConverter_OnNonGenericType_ThrowsInvalidOperationOrArgumentException()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        // If caller bypasses CanConvert and forces CreateConverter on non-generic type:
        Action actNonGeneric = () => factory.CreateConverter(typeof(string), _factoryOnlyOptions);
        actNonGeneric.Should().Throw<Exception>();
    }

    [Fact]
    public void Challenge_JsonSerializer_WithFactory_DeserializingInterface_DoesNotThrowIncompatibleConverterException()
    {
        // When using factory, attempting to deserialize IEventEnvelope<T> should NOT throw
        // "System.InvalidOperationException: The converter 'EventEnvelopeJsonConverter`1' is not compatible with the type 'IEventEnvelope`1'."
        // Instead, System.Text.Json handles it cleanly (either NotSupportedException or JsonException because interface cannot be instantiated)
        const string validJson = """
        {
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": "challenger.event",
            "version": 1,
            "occurredAt": "2026-10-31T12:00:00Z",
            "payload": {
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-10-31T12:00:00Z",
                "secret": "OK",
                "code": 1
            }
        }
        """;

        Action act = () => JsonSerializer.Deserialize<IEventEnvelope<ChallengerPayload>>(validJson, _factoryOnlyOptions);

        // STJ throws NotSupportedException when no converter can deserialize an interface type
        var ex = act.Should().Throw<NotSupportedException>().Which;
        ex.Message.Should().NotContain("The converter 'EventEnvelopeJsonConverter",
            "Must never attempt to bind concrete EventEnvelope converter to interface");
    }

    #endregion
}
