// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Text.Json;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using EricksonLopez.Events.Showcase.Support;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 02: Full configuration of EventBusOptions, EventMetadataBuilder, EventEnvelope factories, and Native AOT JsonSerializerContext.
/// </summary>
public sealed class Level02_ConfigurationAndAotSerialization : ILevel
{
    public int LevelNumber => 2;
    public string Title => "Configuration, Builders & Native AOT Serialization";

    public Task RunAsync()
    {
        // 1. All EventBusOptions properties + Validate()
        var busOptions = new EventBusOptions
        {
            ExecutionMode = EventExecutionMode.Sequential,
            ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue,
            ThrowOnUnregisteredEvent = false,
            MaxReentrancyDepth = 12,
            MaxTotalCascadeDispatches = 256,
            ScopePolicy = HandlerScopePolicy.CreatePerHandler,
            MaxDegreeOfParallelism = 4,
            PropagatedHeaderFilter = static key => !string.Equals(key, "X-Internal-Only", StringComparison.OrdinalIgnoreCase)
        };
        busOptions.Validate();
        ShowcaseAssert.Equal(EventExecutionMode.Sequential, busOptions.ExecutionMode, "ExecutionMode configured");

        // 2. EventMetadataBuilder — all fluent overloads (typed, string, Guid)
        Guid corrGuid = Guid.CreateVersion7();
        Guid causGuid = Guid.CreateVersion7();
        Guid tenantGuid = Guid.CreateVersion7();

        EventMetadata metadataFromGuids = new EventMetadataBuilder()
            .WithCorrelationId(corrGuid)
            .WithCausationId(causGuid)
            .WithTenantId(tenantGuid)
            .WithSource("checkout-api")
            .WithContentType("application/json")
            .WithHeader("X-Region", "us-east-1")
            .Build();

        EventMetadata metadataFromStrings = new EventMetadataBuilder()
            .WithCorrelationId("corr-string-01")
            .WithCausationId("caus-string-01")
            .WithTenantId("tenant-string-01")
            .Build();

        EventMetadata metadata = new EventMetadataBuilder()
            .WithCorrelationId(CorrelationId.New())
            .WithCausationId(EventId.New())
            .WithTenantId(TenantId.From("tenant-enterprise"))
            .WithSource("ordering-service")
            .WithContentType("application/json")
            .WithHeader("X-Client-Version", "3.0.0")
            .Build()
            .WithHeader("X-Region", "eu-west-1");

        ShowcaseAssert.True(metadata.TryGetHeader("x-region", out string? region) && region == "eu-west-1",
            "CustomHeaders uses OrdinalIgnoreCase lookup.");
        ShowcaseAssert.True(metadataFromGuids.TenantId.TryToGuid(out Guid parsedTenantGuid) && parsedTenantGuid == tenantGuid,
            "TenantId.TryToGuid roundtrips Guid-backed TenantId.");
        ShowcaseAssert.True(!metadataFromStrings.CorrelationId.IsEmpty, "String-built CorrelationId is non-empty.");

        // 3. EventEnvelope constructors & factory overloads
        var integrationEvent = new OrderPlacedIntegrationEvent(
            EventId.New(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            420.50m,
            "USD",
            ImmutableArray.Create("SKU-AOT-1"),
            DateTimeOffset.UtcNow);

        EventEnvelope<OrderPlacedIntegrationEvent> viaCreate = EventEnvelope.Create(integrationEvent, metadata);
        EventEnvelope<OrderPlacedIntegrationEvent> viaWrapMetadata = EventEnvelope.Wrap(integrationEvent, metadata);
        EventEnvelope<OrderPlacedIntegrationEvent> viaWrapIds = EventEnvelope.Wrap(
            integrationEvent,
            correlationId: CorrelationId.New(),
            causationId: CausationId.From("CMD-420"),
            tenantId: TenantId.From("tenant-wrap"),
            source: "wrap-factory");
        EventEnvelope<OrderPlacedIntegrationEvent> viaMinimalCtor = new(integrationEvent, metadata);
        EventEnvelope<OrderPlacedIntegrationEvent> viaFullCtor = new(
            id: integrationEvent.Id,
            type: EventType.From("showcase.orders.order-placed"),
            version: EventVersion.V1,
            occurredAt: integrationEvent.OccurredAt,
            payload: integrationEvent,
            metadata: metadata);

        IEventEnvelope untypedEnvelope = viaCreate;
        ShowcaseAssert.True(ReferenceEquals(untypedEnvelope.GetPayload(), integrationEvent), "IEventEnvelope.GetPayload returns payload.");
        ShowcaseAssert.Equal(viaCreate, viaWrapMetadata, "Create and Wrap produce structurally equal envelopes.");
        ShowcaseAssert.Equal("wrap-factory", viaWrapIds.Metadata.Source, "Wrap sets source.");
        ShowcaseAssert.Equal(viaMinimalCtor.Type, viaFullCtor.Type, "Constructors preserve semantic EventType.");

        // 4. Native AOT System.Text.Json serialization using ShowcaseJsonContext
        JsonSerializerOptions aotOptions = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions();
        aotOptions.Converters.Add(new EventMetadataJsonConverter(128));
        var aotContext = new ShowcaseJsonContext(aotOptions);

        string json = JsonSerializer.Serialize(viaCreate, aotContext.EventEnvelopeOrderPlacedIntegrationEvent);
        EventEnvelope<OrderPlacedIntegrationEvent>? roundtrip = JsonSerializer.Deserialize(
            json,
            aotContext.EventEnvelopeOrderPlacedIntegrationEvent);

        ShowcaseAssert.True(roundtrip is not null && roundtrip.Id == viaCreate.Id, "AOT JSON roundtrip succeeds.");
        Console.WriteLine($"  Options Validated   : ExecutionMode={busOptions.ExecutionMode}, MaxCascade={busOptions.MaxTotalCascadeDispatches}");
        Console.WriteLine($"  AOT JSON Size       : {json.Length} chars (zero reflection)");
        return Task.CompletedTask;
    }
}
