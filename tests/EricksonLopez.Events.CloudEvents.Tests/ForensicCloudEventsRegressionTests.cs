// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text.Json;
using AwesomeAssertions;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using Xunit;

namespace EricksonLopez.Events.CloudEvents.Tests;

[Trait("Category", "Unit")]
public sealed class ForensicCloudEventsRegressionTests
{
    public sealed record InvoiceIssuedEvent(EventId Id, DateTimeOffset OccurredAt, string InvoiceNumber) : IIntegrationEvent;

    [Fact]
    public void ConfigureForCloudEvents_IsSelfContained_AndValidatesSpecVersionSubjectDataBase64AndStructuralEquality()
    {
        // Standalone ConfigureForCloudEvents without calling AddEventsConverters manually
        var options = new JsonSerializerOptions().ConfigureForCloudEvents();

        var id = EventId.New();
        var now = DateTimeOffset.UtcNow;
        var payload = new InvoiceIssuedEvent(id, now, "INV-2026-001");

        var ce1 = new CloudEvent<InvoiceIssuedEvent>(
            id: id.ToString(),
            source: new Uri("/billing/invoices", UriKind.Relative),
            type: "billing.invoice-issued",
            data: payload,
            time: now)
        {
            Subject = "invoices/INV-2026-001",
            DataBase64 = new byte[] { 1, 2, 3 },
            ExtensionAttributes = new Dictionary<string, object?> { ["partitionkey"] = "p-01", ["sampled"] = true }
        };

        var ce2 = new CloudEvent<InvoiceIssuedEvent>(
            id: id.ToString(),
            source: new Uri("/billing/invoices", UriKind.Relative),
            type: "billing.invoice-issued",
            data: payload,
            time: now)
        {
            Subject = "invoices/INV-2026-001",
            DataBase64 = new byte[] { 1, 2, 3 },
            ExtensionAttributes = new Dictionary<string, object?> { ["sampled"] = true, ["partitionkey"] = "p-01" }
        };

        (ce1 == ce2).Should().BeTrue("CloudEvent<T> equality must compare ExtensionAttributes and DataBase64 structurally rather than by reference");
        ce1.GetHashCode().Should().Be(ce2.GetHashCode());

        string json = JsonSerializer.Serialize(ce1, options);
        json.Should().Contain("\"subject\":\"invoices/INV-2026-001\"");
        json.Should().Contain("\"data_base64\":\"AQID\"");

        var roundtripped = JsonSerializer.Deserialize<CloudEvent<InvoiceIssuedEvent>>(json, options);
        roundtripped.Should().NotBeNull();
        roundtripped!.Subject.Should().Be("invoices/INV-2026-001");
        roundtripped.DataBase64.Should().Equal(1, 2, 3);
        roundtripped.Data.Id.Should().Be(id);

        // Relative URI overload, strict 20-char CNCF fail-closed enforcement, and boolean lowercase extension mapping
        var envelopeWithOverlongKey = EventEnvelope.Create(payload, new EventMetadataBuilder().WithHeader("X-Long-Extension-Key-Exceeding-Twenty-Chars", "invalid").Build());
        Action actOverlong = () => envelopeWithOverlongKey.ToCloudEvent(defaultSource: "/billing/relative");
        actOverlong.Should().Throw<InvalidOperationException>().WithMessage("*1..20 lowercase alphanumeric*");

        var envelope = EventEnvelope.Create(payload, new EventMetadataBuilder().WithHeader("traceflag", "ok").Build());
        var mapped = envelope.ToCloudEvent(defaultSource: "/billing/relative", subject: "invoices/INV-2026-001");
        mapped.Source.ToString().Should().Be("/billing/relative");
        mapped.Subject.Should().Be("invoices/INV-2026-001");
        mapped.ExtensionAttributes.Should().ContainKey("traceflag");

        var reconstructed = roundtripped.ToEventEnvelope();
        reconstructed.Metadata.CustomHeaders["sampled"].Should().Be("true", "Boolean CloudEvents extension attributes must format as lowercase 'true'/'false'");
    }

    [Theory]
    [InlineData("2.0")]
    [InlineData("0.3")]
    [InlineData("")]
    public void CloudEvent_InvalidSpecVersion_FailsClosedWithJsonException(string invalidSpecVersion)
    {
        var options = new JsonSerializerOptions().ConfigureForCloudEvents();
        string json = $$"""
        {
            "specversion": "{{invalidSpecVersion}}",
            "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            "source": "/billing",
            "type": "billing.invoice-issued",
            "data": {
                "id": "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
                "occurredAt": "2026-12-07T00:00:00Z",
                "invoiceNumber": "INV-1"
            }
        }
        """;

        Action act = () => JsonSerializer.Deserialize<CloudEvent<InvoiceIssuedEvent>>(json, options);
        act.Should().Throw<JsonException>().WithMessage("*specversion*");
    }

    [Fact]
    public void CloudEventsJsonSerializerContext_DefaultContext_RoundTripsJsonElementAndStringWithoutReflection()
    {
        var options = new JsonSerializerOptions().AddCloudEventsJsonContext();
        options.TypeInfoResolverChain.Should().Contain(CloudEventsJsonSerializerContext.Default);

        using var doc = JsonDocument.Parse("""{"invoiceNumber":"INV-2026-002","amount":125.50}""");
        var cloudEvent = new CloudEvent<JsonElement>(
            id: "018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b",
            source: new Uri("https://billing.ericksonlopez.dev/invoices"),
            type: "billing.invoice-issued",
            data: doc.RootElement.Clone(),
            time: DateTimeOffset.Parse("2026-12-15T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture),
            dataContentType: "application/json",
            correlationId: "corr-1",
            causationId: "caus-1",
            tenantId: "tenant-1");

        string json = JsonSerializer.Serialize(cloudEvent, CloudEventsJsonSerializerContext.Default.CloudEventJsonElement);
        json.Should().Contain("\"specversion\":\"1.0\"");
        json.Should().Contain("\"id\":\"018f6c4a-8d1e-7b2a-9f3e-4d5c6e7f8a9b\"");
        json.Should().Contain("\"source\":\"https://billing.ericksonlopez.dev/invoices\"");
        json.Should().Contain("\"type\":\"billing.invoice-issued\"");
        json.Should().Contain("\"datacontenttype\":\"application/json\"");
        json.Should().Contain("\"data\":{\"invoiceNumber\":\"INV-2026-002\",\"amount\":125.50}");

        var deserialized = JsonSerializer.Deserialize(json, CloudEventsJsonSerializerContext.Default.CloudEventJsonElement);
        deserialized.Should().NotBeNull();
        deserialized!.Id.Should().Be(cloudEvent.Id);
        deserialized.SpecVersion.Should().Be("1.0");
        deserialized.Data.GetProperty("invoiceNumber").GetString().Should().Be("INV-2026-002");

        // Verify string CloudEvent round-trip via options configured with ConfigureForCloudEvents()
        var stringEvent = new CloudEvent<string>(
            id: "ce-str-1",
            source: new Uri("/orders", UriKind.Relative),
            type: "orders.note",
            data: "hello-cloudevents",
            dataContentType: "text/plain");
        string strJson = JsonSerializer.Serialize(stringEvent, options);
        var roundtrippedString = JsonSerializer.Deserialize<CloudEvent<string>>(strJson, options);
        roundtrippedString.Should().NotBeNull();
        roundtrippedString!.Data.Should().Be("hello-cloudevents");
    }
}
