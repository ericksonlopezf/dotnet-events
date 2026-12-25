// Copyright © Erickson Lopez. MIT License.
using System;
using System.Text.Json;
using AwesomeAssertions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson;
using Xunit;

namespace EricksonLopez.Events.Security.Tests;

[Trait("Category", "Security")]
[Trait("SubCategory", "RedTeam")]
public sealed class RedTeamPayloadAttackTests
{
    public sealed record SamplePayloadEvent(EventId Id, DateTimeOffset OccurredAt, string Data, decimal Amount) : IEvent;

    private readonly JsonSerializerOptions _options;

    public RedTeamPayloadAttackTests()
    {
        _options = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions();
    }

    [Fact]
    public void RedTeam_MalformedPayload_TruncatedJson_ThrowsJsonException()
    {
        // Arrange: Incomplete / cut-off JSON payload simulating network truncation or buffer corruption
        const string truncatedJson = """
        {
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": "sample.payload.event",
            "version": 1,
            "occurredAt": "2026-10-31T12:00:00Z",
            "payload": {
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-10-31T12:00:00Z",
                "data": "truncated-string
        """;

        // Act
        Action act = () => JsonSerializer.Deserialize<EventEnvelope<SamplePayloadEvent>>(truncatedJson, _options);

        // Assert: Must fail safely with JsonException, never throw IndexOutOfRangeException or NullReferenceException
        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void RedTeam_MalformedPayload_MissingMandatoryPayloadProperty_ThrowsJsonException()
    {
        // Arrange: Envelope with valid headers but missing required "payload" object
        const string missingPayloadJson = """
        {
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": "sample.payload.event",
            "version": 1,
            "occurredAt": "2026-10-31T12:00:00Z"
        }
        """;

        // Act
        Action act = () => JsonSerializer.Deserialize<EventEnvelope<SamplePayloadEvent>>(missingPayloadJson, _options);

        // Assert: Enforces payload presence contract
        act.Should().Throw<JsonException>()
            .WithMessage("*Missing payload property when deserializing EventEnvelope*");
    }

    [Fact]
    public void RedTeam_MalformedPayload_NegativeOrZeroVersion_ThrowsJsonException()
    {
        // Arrange: Payload attempting to supply version 0 (invalid per 1-based EventVersion invariant)
        const string zeroVersionJson = """
        {
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": "sample.payload.event",
            "version": 0,
            "occurredAt": "2026-10-31T12:00:00Z",
            "payload": {
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-10-31T12:00:00Z",
                "data": "valid",
                "amount": 100.0
            }
        }
        """;

        // Act
        Action act = () => JsonSerializer.Deserialize<EventEnvelope<SamplePayloadEvent>>(zeroVersionJson, _options);

        // Assert: Fail-closed wire validation rejects version 0 with JsonException
        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void RedTeam_OversizedHeaderValue_DoesNotCauseMemoryCorruptionOrCrash()
    {
        // Arrange: 1 megabyte header value payload
        string oversizedValue = new('A', 1024 * 1024);

        var builder = new EventMetadataBuilder()
            .WithCorrelationId("corr-attack-1")
            .WithHeader("X-Oversized-Header", oversizedValue);

        // Act
        var metadata = builder.Build();

        // Assert: Metadata successfully carries oversized string without buffer overflow or truncation
        metadata.TryGetHeader("X-Oversized-Header", out var retrievedValue).Should().BeTrue();
        retrievedValue.Should().NotBeNull();
        retrievedValue!.Length.Should().Be(1024 * 1024);
        retrievedValue.Should().Be(oversizedValue);
    }

    [Fact]
    public void RedTeam_HeaderCountFlood_HandlesThousandsOfHeadersWithoutHashDegradation()
    {
        // Arrange: 5,000 unique headers flood
        const int headerCount = 5000;
        var builder = new EventMetadataBuilder();

        for (int i = 0; i < headerCount; i++)
        {
            builder.WithHeader($"X-Flood-Header-{i}", $"Value-{i}");
        }

        // Act
        var metadata = builder.Build();

        // Assert: FrozenDictionary normalizes all 5,000 headers and maintains O(1) lookup
        metadata.CustomHeaders.Count.Should().Be(headerCount);
        metadata.TryGetHeader("x-flood-header-2500", out var val).Should().BeTrue();
        val.Should().Be("Value-2500");
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("")]
    [InlineData("X-Injected\r\nEvil: 1")]
    [InlineData("X-Null\0Key")]
    public void RedTeam_HeaderCrlfOrWhitespaceKeyInjection_ThrowsArgumentException(string maliciousKey)
    {
        // Arrange
        var builder = new EventMetadataBuilder();

        // Act
        Action act = () => builder.WithHeader(maliciousKey, "SafeValue");

        // Assert: Blank keys are rejected early by ThrowIfNullOrWhiteSpace
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RedTeam_JsonBomb_RecursionDepthLimitExceeded_ThrowsJsonException()
    {
        // Arrange: Construct recursive JSON bomb exceeding System.Text.Json default MaxDepth (64)
        const int nestingDepth = 80;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < nestingDepth; i++)
        {
            sb.Append("{\"nested\":");
        }
        sb.Append("\"bomb\"");
        for (int i = 0; i < nestingDepth; i++)
        {
            sb.Append('}');
        }
        string jsonBomb = sb.ToString();

        // Act
        Action act = () => JsonSerializer.Deserialize<JsonElement>(jsonBomb, _options);

        // Assert: Serializer rejects payload when depth exceeds MaxDepth (default 64) with JsonException
        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void RedTeam_TypeInjectionResistance_RceDiscriminator_IsIgnoredAndDeserializedSafely()
    {
        // Arrange: Attacker injects polymorphic type discriminator aiming for TypeNameHandling RCE
        const string maliciousRceJson = """
        {
            "$type": "System.Diagnostics.Process, System, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "type": "sample.payload.event",
            "version": 1,
            "occurredAt": "2026-10-31T12:00:00Z",
            "payload": {
                "$type": "System.Diagnostics.ProcessStartInfo, System",
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-10-31T12:00:00Z",
                "data": "calc.exe",
                "amount": 999.0
            }
        }
        """;

        // Act: Deserialize using System.Text.Json converters
        var envelope = JsonSerializer.Deserialize<EventEnvelope<SamplePayloadEvent>>(maliciousRceJson, _options);

        // Assert: Serializer does NOT invoke Process or ProcessStartInfo, but binds strictly to SamplePayloadEvent
        envelope.Should().NotBeNull();
        envelope!.Payload.Should().BeOfType<SamplePayloadEvent>();
        envelope.Payload.Data.Should().Be("calc.exe");
    }
}
