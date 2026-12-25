// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text.Json;
using AwesomeAssertions;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using Xunit;

namespace EricksonLopez.Events.CloudEvents.Tests;

[Trait("Category", "Unit")]
public sealed class CloudEventsMutationGapTests
{
    private static CloudEvent<OrderCreatedIntegrationEvent> CreateBaseCloudEvent(
        string id = "evt-1",
        Uri? source = null,
        string type = "com.example.order",
        OrderCreatedIntegrationEvent? data = null,
        DateTimeOffset? time = null,
        string? dataContentType = "application/json",
        Uri? dataSchema = null,
        string? correlationId = "corr-1",
        string? causationId = "caus-1",
        string? tenantId = "tenant-1",
        Dictionary<string, object?>? extensions = null,
        string? subject = "orders/1",
        byte[]? dataBase64 = null)
    {
        var ce = new CloudEvent<OrderCreatedIntegrationEvent>(
            id: id,
            source: source ?? new Uri("https://example.com/orders"),
            type: type,
            data: data ?? new OrderCreatedIntegrationEvent(EventId.New(), Guid.Empty, 10m, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            time: time ?? new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            dataContentType: dataContentType,
            dataSchema: dataSchema ?? new Uri("https://example.com/schemas/v1"),
            correlationId: correlationId,
            causationId: causationId,
            tenantId: tenantId,
            extensionAttributes: extensions,
            subject: subject);
        return dataBase64 is null ? ce : ce with { DataBase64 = dataBase64 };
    }

    [Fact]
    public void CloudEvent_SpecVersionInvalid_ThrowsJsonExceptionWithValue()
    {
        var baseCe = CreateBaseCloudEvent();
        Action act = () => _ = baseCe with { SpecVersion = "0.3" };
        act.Should().ThrowExactly<JsonException>().Which.Message.Should().Contain("0.3");
    }

    [Fact]
    public void CloudEvent_EqualityAndHashCode_CheckEveryFieldPairwise()
    {
        var fixedEventId = EventId.New();
        var fixedOrderId = Guid.NewGuid();
        var fixedTime = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var data = new OrderCreatedIntegrationEvent(fixedEventId, fixedOrderId, 100m, fixedTime);
        var ext = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["flag"] = true,
            ["count"] = 42
        };

        var a = CreateBaseCloudEvent(data: data, time: fixedTime, extensions: ext, dataBase64: [1, 2, 3]);
        var b = CreateBaseCloudEvent(data: data, time: fixedTime, extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["FLAG"] = "true", ["count"] = 42 }, dataBase64: [1, 2, 3]);

        CloudEvent<OrderCreatedIntegrationEvent>? nullOther = null;
        a.Equals(nullOther).Should().BeFalse();
        a.Equals(a).Should().BeTrue();
        a.Equals(b).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());

        a.Equals(b with { Id = "evt-2" }).Should().BeFalse();
        a.Equals(b with { Source = new Uri("https://example.com/other") }).Should().BeFalse();
        a.Equals(b with { Type = "com.example.other" }).Should().BeFalse();
        a.Equals(b with { Subject = "orders/2" }).Should().BeFalse();
        a.Equals(b with { Time = fixedTime.AddSeconds(1) }).Should().BeFalse();
        a.Equals(b with { DataContentType = "text/plain" }).Should().BeFalse();
        a.Equals(b with { DataSchema = new Uri("https://example.com/schemas/v2") }).Should().BeFalse();
        a.Equals(b with { Data = data with { Total = 999m } }).Should().BeFalse();
        a.Equals(b with { DataBase64 = [1, 2, 4] }).Should().BeFalse();
        a.Equals(b with { DataBase64 = null }).Should().BeFalse();
        (b with { DataBase64 = null }).Equals(a).Should().BeFalse();
        a.Equals(b with { CorrelationId = "corr-2" }).Should().BeFalse();
        a.Equals(b with { CausationId = "caus-2" }).Should().BeFalse();
        a.Equals(b with { TenantId = "tenant-2" }).Should().BeFalse();

        // Both DataBase64 null
        var noBytes1 = CreateBaseCloudEvent(data: data, time: fixedTime, dataBase64: null);
        var noBytes2 = CreateBaseCloudEvent(data: data, time: fixedTime, dataBase64: null);
        noBytes1.Equals(noBytes2).Should().BeTrue();

        // Extension attribute differences
        var emptyExt1 = CreateBaseCloudEvent(data: data, time: fixedTime, extensions: new Dictionary<string, object?>());
        var emptyExt2 = CreateBaseCloudEvent(data: data, time: fixedTime, extensions: null);
        emptyExt1.Equals(emptyExt2).Should().BeTrue();

        var oneExt = CreateBaseCloudEvent(data: data, time: fixedTime, extensions: new Dictionary<string, object?> { ["k"] = "v" });
        oneExt.Equals(emptyExt2).Should().BeFalse();

        var diffKey = CreateBaseCloudEvent(data: data, time: fixedTime, extensions: new Dictionary<string, object?> { ["other"] = "v" });
        oneExt.Equals(diffKey).Should().BeFalse();

        var diffVal = CreateBaseCloudEvent(data: data, time: fixedTime, extensions: new Dictionary<string, object?> { ["k"] = "different" });
        oneExt.Equals(diffVal).Should().BeFalse();
    }

    [Fact]
    public void CloudEvent_NormalizeExtensionValueString_HandlesBoolFalseNullAndJsonElement()
    {
        CloudEvent<OrderCreatedIntegrationEvent>.NormalizeExtensionValueString(false).Should().Be("false");
        CloudEvent<OrderCreatedIntegrationEvent>.NormalizeExtensionValueString(true).Should().Be("true");
        CloudEvent<OrderCreatedIntegrationEvent>.NormalizeExtensionValueString(null).Should().BeNull();

        using var doc = JsonDocument.Parse("{\"f\":false,\"t\":true,\"s\":\"hi\",\"n\":null}");
        var root = doc.RootElement;
        CloudEvent<OrderCreatedIntegrationEvent>.NormalizeExtensionValueString(root.GetProperty("f")).Should().Be("false");
        CloudEvent<OrderCreatedIntegrationEvent>.NormalizeExtensionValueString(root.GetProperty("t")).Should().Be("true");
        CloudEvent<OrderCreatedIntegrationEvent>.NormalizeExtensionValueString(root.GetProperty("s")).Should().Be("hi");
        CloudEvent<OrderCreatedIntegrationEvent>.NormalizeExtensionValueString(root.GetProperty("n")).Should().BeNull();
    }

    [Fact]
    public void CloudEventExtensions_ToCloudEventStringSource_ValidatesArguments()
    {
        var ev = new OrderCreatedIntegrationEvent(EventId.New(), Guid.NewGuid(), 10m, DateTimeOffset.UtcNow);
        var env = EventEnvelope.Create(ev, EventMetadata.Empty);

        Action actNullEnv = () => ((EventEnvelope<OrderCreatedIntegrationEvent>)null!).ToCloudEvent("https://example.com");
        actNullEnv.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("envelope");

        Action actBlankSource = () => env.ToCloudEvent("   ");
        actBlankSource.Should().ThrowExactly<ArgumentException>().Which.ParamName.Should().Be("defaultSource");

        string invalidUri = "http://[::1:bad";
        Action actInvalidUri = () => env.ToCloudEvent(invalidUri);
        actInvalidUri.Should().ThrowExactly<ArgumentException>()
            .Which.Message.Should().Contain(invalidUri);
    }

    [Theory]
    [InlineData("specversion")]
    [InlineData("id")]
    [InlineData("source")]
    [InlineData("type")]
    [InlineData("datacontenttype")]
    [InlineData("dataschema")]
    [InlineData("subject")]
    [InlineData("time")]
    [InlineData("data")]
    public void CloudEventExtensions_ToCloudEvent_RejectsEveryReservedCloudEventAttribute(string reservedHeader)
    {
        var ev = new OrderCreatedIntegrationEvent(EventId.New(), Guid.NewGuid(), 10m, DateTimeOffset.UtcNow);
        var meta = new EventMetadataBuilder().WithHeader(reservedHeader, "value").Build();
        var env = EventEnvelope.Create(ev, meta);

        Action act = () => env.ToCloudEvent(new Uri("https://example.com"));
        act.Should().ThrowExactly<InvalidOperationException>()
            .Which.Message.Should().Contain("reserved CloudEvents v1.0 attribute");
    }

    [Fact]
    public void CloudEventExtensions_NormalizeExtensionAttributeName_CoversBoundariesAndDigits()
    {
        Action actBlank = () => CloudEventExtensions.NormalizeExtensionAttributeName("   ");
        actBlank.Should().ThrowExactly<ArgumentException>();

        CloudEventExtensions.NormalizeExtensionAttributeName("azAZ09_.-").Should().Be("azaz09");

        string exact20 = new string('a', 20);
        CloudEventExtensions.NormalizeExtensionAttributeName(exact20).Should().Be(exact20);

        string len21 = new string('a', 21);
        Action actTooLong = () => CloudEventExtensions.NormalizeExtensionAttributeName(len21);
        actTooLong.Should().ThrowExactly<InvalidOperationException>()
            .Which.Message.Should().Contain("length 21");

        Action actAllSeparators = () => CloudEventExtensions.NormalizeExtensionAttributeName("._-");
        actAllSeparators.Should().ThrowExactly<InvalidOperationException>();

        Action actInvalidChar = () => CloudEventExtensions.NormalizeExtensionAttributeName("bad@key");
        actInvalidChar.Should().ThrowExactly<InvalidOperationException>()
            .Which.Message.Should().Contain("invalid character '@'");
    }

    [Fact]
    public void CloudEventExtensions_ToEventEnvelope_HandlesBlankSubjectAndDataSchemaWithoutQuery()
    {
        var ceNoSubj = CreateBaseCloudEvent(
            subject: "   ",
            dataSchema: new Uri("https://schemas.example.com/events/order/v4"));

        var env = ceNoSubj.ToEventEnvelope();
        env.Metadata.CustomHeaders.Should().NotContainKey("ce-subject");
        env.Version.Value.Should().Be(4u);

        var ceSubj = CreateBaseCloudEvent(
            subject: "order-99",
            dataSchema: new Uri("https://schemas.example.com/events/order/v7?format=json"));

        var envSubj = ceSubj.ToEventEnvelope();
        envSubj.Metadata.TryGetHeader("ce-subject", out var subjHeader).Should().BeTrue();
        subjHeader.Should().Be("order-99");
        envSubj.Version.Value.Should().Be(7u);
    }

    [Fact]
    public void CloudEventsJsonSerializerOptionsExtensions_AddCloudEventsJsonContext_ValidatesNullAndConfiguresOptions()
    {
        Action actNull = () => ((JsonSerializerOptions)null!).AddCloudEventsJsonContext();
        actNull.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("options");

        var options = new JsonSerializerOptions().AddCloudEventsJsonContext();
        options.PropertyNamingPolicy.Should().Be(JsonNamingPolicy.CamelCase);
        options.PropertyNameCaseInsensitive.Should().BeTrue();
        options.TypeInfoResolverChain.Should().Contain(CloudEventsJsonSerializerContext.Default);
    }
}
