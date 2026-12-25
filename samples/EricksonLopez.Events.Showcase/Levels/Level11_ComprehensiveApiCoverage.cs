// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Diagnostics;
using EricksonLopez.Events.Bus.Execution;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.OpenTelemetry;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using EricksonLopez.Events.Showcase.Support;
using EricksonLopez.Events.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 11: Comprehensive Public API Coverage Gate — exercises remaining overloads, dictionary-key converters, diagnostics, and registry freeze.
/// </summary>
public sealed class Level11_ComprehensiveApiCoverage : ILevel
{
    public int LevelNumber => 11;
    public string Title => "Comprehensive Public API Coverage Gate";

    public async Task RunAsync()
    {
        // 1. Attribute helper methods (AsEventType, AsEventVersion) + EventSourceAttribute
        var nameAttr = new EventNameAttribute("showcase.orders.order-placed");
        var versionAttr = new EventVersionAttribute(2);
        var sourceAttr = new EventSourceAttribute("showcase-api-gate");
        ShowcaseAssert.Equal(EventType.From("showcase.orders.order-placed"), nameAttr.AsEventType(), "EventNameAttribute.AsEventType");
        ShowcaseAssert.Equal(EventVersion.From(2), versionAttr.AsEventVersion(), "EventVersionAttribute.AsEventVersion");
        ShowcaseAssert.Equal("showcase-api-gate", sourceAttr.Source, "EventSourceAttribute.Source");

        // 2. Identifier Parse / TryParse / TryToGuid / operators
        Guid tGuid = Guid.CreateVersion7();
        TenantId guidTenant = TenantId.From(tGuid);
        ShowcaseAssert.True(guidTenant.TryToGuid(out Guid backGuid) && backGuid == tGuid, "TenantId.TryToGuid");
        ShowcaseAssert.True(TenantId.TryParse(guidTenant.Value, null, out _), "TenantId.TryParse(string, provider)");
        ShowcaseAssert.True(TenantId.TryParse(guidTenant.Value, out _), "TenantId.TryParse(string)");
        ShowcaseAssert.True(TenantId.TryParse(guidTenant.Value.AsSpan(), null, out _), "TenantId.TryParse(Span, provider)");
        ShowcaseAssert.True(TenantId.TryParse(guidTenant.Value.AsSpan(), out _), "TenantId.TryParse(Span)");
        ShowcaseAssert.Equal(guidTenant, TenantId.Parse(guidTenant.Value, CultureInfo.InvariantCulture), "TenantId.Parse(string)");
        ShowcaseAssert.Equal(guidTenant, TenantId.Parse(guidTenant.Value.AsSpan(), CultureInfo.InvariantCulture), "TenantId.Parse(Span)");
        ShowcaseAssert.Equal(guidTenant, (TenantId)tGuid, "explicit operator TenantId(Guid)");

        ShowcaseAssert.True(CorrelationId.TryParse("corr-1", null, out _), "CorrelationId.TryParse");
        ShowcaseAssert.True(CorrelationId.TryParse("corr-1".AsSpan(), out _), "CorrelationId.TryParse(Span)");
        ShowcaseAssert.Equal(CorrelationId.From("corr-1"), CorrelationId.Parse("corr-1"), "CorrelationId.Parse(string)");
        ShowcaseAssert.Equal(CorrelationId.From("corr-1"), CorrelationId.Parse("corr-1".AsSpan(), null), "CorrelationId.Parse(Span)");
        ShowcaseAssert.Equal(tGuid.ToString("D"), CorrelationId.From(tGuid).Value, "CorrelationId.From(Guid)");

        ShowcaseAssert.True(CausationId.TryParse("caus-1", null, out _), "CausationId.TryParse");
        ShowcaseAssert.True(CausationId.TryParse("caus-1".AsSpan(), out _), "CausationId.TryParse(Span)");
        ShowcaseAssert.Equal(CausationId.From("caus-1"), CausationId.Parse("caus-1"), "CausationId.Parse(string)");
        ShowcaseAssert.Equal(CausationId.From("caus-1"), CausationId.Parse("caus-1".AsSpan(), null), "CausationId.Parse(Span)");
        ShowcaseAssert.Equal(tGuid.ToString("D"), CausationId.From(tGuid).Value, "CausationId.From(Guid)");
        ShowcaseAssert.True(CausationId.From(Guid.Empty).IsEmpty, "CausationId.From(Guid.Empty) is Empty");

        ShowcaseAssert.True(EventType.TryParse("evt.type", null, out _), "EventType.TryParse");
        ShowcaseAssert.True(EventType.TryParse("evt.type".AsSpan(), out _), "EventType.TryParse(Span)");
        ShowcaseAssert.Equal(EventType.From("evt.type"), EventType.Parse("evt.type", null), "EventType.Parse(string)");
        ShowcaseAssert.Equal(EventType.From("evt.type"), EventType.Parse("evt.type".AsSpan(), null), "EventType.Parse(Span)");

        ShowcaseAssert.True(EventVersion.TryParse("3", null, out _), "EventVersion.TryParse");
        ShowcaseAssert.True(EventVersion.TryParse("3".AsSpan(), out _), "EventVersion.TryParse(Span)");
        ShowcaseAssert.Equal(EventVersion.From(3u), EventVersion.From(3), "EventVersion.From(uint) matches From(int)");
        ShowcaseAssert.Equal(EventVersion.From(3u), EventVersion.Parse("3"), "EventVersion.Parse(string)");
        ShowcaseAssert.Equal(EventVersion.From(3u), EventVersion.Parse("3".AsSpan(), CultureInfo.InvariantCulture), "EventVersion.Parse(Span)");
        ShowcaseAssert.Equal(EventVersion.From(3u), (EventVersion)3u, "explicit operator EventVersion(uint)");

        ShowcaseAssert.Equal(tGuid, EventId.From(tGuid).Value, "EventId.From(Guid)");
        ShowcaseAssert.Equal(EventId.Empty, EventId.Parse(EventId.Empty.ToString()), "EventId.Parse(string)");
        ShowcaseAssert.True(EventId.TryParse(EventId.Empty.ToString(), out _), "EventId.TryParse(string)");

        // 3. EventEnvelopeJsonConverterFactory.RegisterConverter + AddEventEnvelopeConverter + Dictionary Key Property Converters
        EventEnvelopeJsonConverterFactory.RegisterConverter<OrderPlacedIntegrationEvent>();
        JsonSerializerOptions customOptions = new JsonSerializerOptions()
            .AddEventsConverters(StaticEventTypeRegistry.Current)
            .AddEventEnvelopeConverter<OrderPlacedIntegrationEvent>();

        var dictContext = new ShowcaseJsonContext(customOptions);
        var eventIdKeyMap = new Dictionary<EventId, string> { [EventId.New()] = "evt" };
        var eventTypeKeyMap = new Dictionary<EventType, string> { [EventType.From("a.b")] = "type" };
        var eventVerKeyMap = new Dictionary<EventVersion, string> { [EventVersion.V1] = "v1" };
        var corrKeyMap = new Dictionary<CorrelationId, string> { [CorrelationId.New()] = "corr" };
        var causKeyMap = new Dictionary<CausationId, string> { [CausationId.From("c1")] = "caus" };
        var tenantKeyMap = new Dictionary<TenantId, string> { [TenantId.From("t1")] = "tenant" };

        ShowcaseAssert.True(
            JsonSerializer.Deserialize(JsonSerializer.Serialize(eventIdKeyMap, dictContext.DictionaryEventIdString), dictContext.DictionaryEventIdString)!.Count == 1 &&
            JsonSerializer.Deserialize(JsonSerializer.Serialize(eventTypeKeyMap, dictContext.DictionaryEventTypeString), dictContext.DictionaryEventTypeString)!.Count == 1 &&
            JsonSerializer.Deserialize(JsonSerializer.Serialize(eventVerKeyMap, dictContext.DictionaryEventVersionString), dictContext.DictionaryEventVersionString)!.Count == 1 &&
            JsonSerializer.Deserialize(JsonSerializer.Serialize(corrKeyMap, dictContext.DictionaryCorrelationIdString), dictContext.DictionaryCorrelationIdString)!.Count == 1 &&
            JsonSerializer.Deserialize(JsonSerializer.Serialize(causKeyMap, dictContext.DictionaryCausationIdString), dictContext.DictionaryCausationIdString)!.Count == 1 &&
            JsonSerializer.Deserialize(JsonSerializer.Serialize(tenantKeyMap, dictContext.DictionaryTenantIdString), dictContext.DictionaryTenantIdString)!.Count == 1,
            "All 6 identifier JSON converters roundtrip dictionary property names under AOT.");

        // Explicit ReadAsPropertyName / WriteAsPropertyName verification across all 6 identifier converters
        VerifyPropertyNameRoundTrip(new EventIdJsonConverter(), EventId.New(), customOptions);
        VerifyPropertyNameRoundTrip(new EventTypeJsonConverter(), EventType.From("showcase.prop"), customOptions);
        VerifyPropertyNameRoundTrip(new EventVersionJsonConverter(), EventVersion.From(4), customOptions);
        VerifyPropertyNameRoundTrip(new CorrelationIdJsonConverter(), CorrelationId.From("corr-prop"), customOptions);
        VerifyPropertyNameRoundTrip(new CausationIdJsonConverter(), CausationId.From("caus-prop"), customOptions);
        VerifyPropertyNameRoundTrip(new TenantIdJsonConverter(), TenantId.From("tenant-prop"), customOptions);

        // PolymorphicEventEnvelopeJsonConverter constructors
        _ = new PolymorphicEventEnvelopeJsonConverter();
        _ = new PolymorphicEventEnvelopeJsonConverter(StaticEventTypeRegistry.Current);

        // 4. Direct EventBus, SequentialExecutionStrategy, ParallelExecutionStrategy, HandlerRegistrationToken, EventContext
        var services = new ServiceCollection();
        services.AddScoped<OrderEmailNotificationHandler>();
        using ServiceProvider sp = services.BuildServiceProvider();
        using IServiceScope scope = sp.CreateScope();

        var handlerReg = new HandlerRegistry();
        var descriptor = new HandlerDescriptor(
            typeof(OrderEmailNotificationHandler),
            typeof(IEventHandler<OrderPlacedIntegrationEvent>),
            static (inst, e, ct) => ((IEventHandler<OrderPlacedIntegrationEvent>)inst).HandleAsync((OrderPlacedIntegrationEvent)e, ct));
        var token = new HandlerRegistrationToken(typeof(OrderPlacedIntegrationEvent), descriptor);
        handlerReg.Register(token.EventType, token.Descriptor);
        ShowcaseAssert.True(((IHandlerRegistry)handlerReg).HasHandlers(typeof(OrderPlacedIntegrationEvent)), "IHandlerRegistry.HasHandlers");
        ShowcaseAssert.Equal(1, ((IHandlerRegistry)handlerReg).GetHandlers(typeof(OrderPlacedIntegrationEvent)).Count, "IHandlerRegistry.GetHandlers");

        var busOpts = new EventBusOptions
        {
            ExecutionMode = EventExecutionMode.Sequential,
            ScopePolicy = HandlerScopePolicy.ReuseAmbientScope
        };
        busOpts.Validate();
        var directBus = new EventBus(handlerReg, scope.ServiceProvider, busOpts, [new TraceContextPropagationMiddleware()]);

        var placed = new OrderPlacedIntegrationEvent(
            EventId.New(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            310.00m,
            "USD",
            ImmutableArray.Create("SKU-API-GATE"),
            DateTimeOffset.UtcNow);
        var envelope = EventEnvelope.Create(placed, EventMetadata.Create(tenantId: TenantId.From("tenant-api-gate")));

        // FakeEventPublisher 0-arg GetEvents<TEvent>()
        var fakeGatePublisher = new FakeEventPublisher();
        await fakeGatePublisher.PublishAsync(placed, CancellationToken.None);
        IReadOnlyList<OrderPlacedIntegrationEvent> allPlaced = fakeGatePublisher.GetEvents<OrderPlacedIntegrationEvent>();
        ShowcaseAssert.Equal(1, allPlaced.Count, "FakeEventPublisher.GetEvents<TEvent>() returns published event.");

        await directBus.PublishEnvelopeAsync(envelope, CancellationToken.None);

        // Direct SequentialExecutionStrategy & ParallelExecutionStrategy ExecuteAsync calls
        IExecutionStrategy seqStrategy = new SequentialExecutionStrategy();
        IExecutionStrategy parStrategy = new ParallelExecutionStrategy();
        IReadOnlyList<HandlerDescriptor> handlers = handlerReg.GetHandlers(typeof(OrderPlacedIntegrationEvent));
        await seqStrategy.ExecuteAsync(handlers, placed, scope.ServiceProvider, busOpts, CancellationToken.None);
        await parStrategy.ExecuteAsync(handlers, placed, scope.ServiceProvider, new EventBusOptions { ExecutionMode = EventExecutionMode.Parallel }, CancellationToken.None);

        // CausationDepthLimitMiddleware & TraceContextPropagationMiddleware InvokeAsync
        var depthMw = new CausationDepthLimitMiddleware(8);
        var traceMw = new TraceContextPropagationMiddleware();
        using (EventContext.SetCurrent(envelope))
        using (EventContext.SetExecutionTracker(new InMemoryExecutionTracker()))
        {
            ShowcaseAssert.True(EventContext.Current is not null && EventContext.TenantId.HasValue, "EventContext ambient properties active.");
            await traceMw.InvokeAsync(
                placed,
                (e, ct) => depthMw.InvokeAsync(e, static (_, _) => ValueTask.CompletedTask, ct),
                CancellationToken.None);
            EventContext.MarkHandlerCompleted(placed.Id, typeof(OrderEmailNotificationHandler));
            ShowcaseAssert.True(EventContext.IsHandlerCompleted(placed.Id, typeof(OrderEmailNotificationHandler)), "EventContext tracker check.");
        }
        EventContext.Clear();
        ShowcaseAssert.True(EventContext.Current is null && EventContext.ExecutionTracker is null, "EventContext.Clear clears ambient state.");

        // 5. EventBusDiagnostics TagRedactor, StartPublishActivity, RecordPublish
        EventBusDiagnostics.TagRedactor = static (key, val) => key == "tenant.id" ? "[REDACTED]" : val;
        using (Activity? act = EventBusDiagnostics.StartPublishActivity(placed))
        {
            EventBusDiagnostics.RecordPublish(nameof(OrderPlacedIntegrationEvent), 1.25, 1, success: true);
        }
        EventBusDiagnostics.TagRedactor = null;

        // 6. StaticEventTypeRegistry lifecycle: Reset -> Current setter -> TryInitialize -> GetDescriptor/GetEventType/GetVersion -> Freeze (last in process!)
        StaticEventTypeRegistry.Reset();
        IEventTypeRegistry reg = EventTypeRegistry.CreateBuilder().Register<OrderPlacedIntegrationEvent>().Build();
        StaticEventTypeRegistry.Current = reg;
        StaticEventTypeRegistry.Reset();
        ShowcaseAssert.True(StaticEventTypeRegistry.TryInitialize(reg), "TryInitialize succeeds after Reset.");
        ShowcaseAssert.True(!StaticEventTypeRegistry.TryInitialize(reg), "TryInitialize returns false when already initialized.");
        ShowcaseAssert.Equal(EventType.From("showcase.orders.order-placed"), StaticEventTypeRegistry.GetEventType<OrderPlacedIntegrationEvent>(), "GetEventType");
        ShowcaseAssert.Equal(EventVersion.V1, StaticEventTypeRegistry.GetVersion<OrderPlacedIntegrationEvent>(), "GetVersion");
        ShowcaseAssert.Equal(typeof(OrderPlacedIntegrationEvent), StaticEventTypeRegistry.GetDescriptor<OrderPlacedIntegrationEvent>().ClrType, "GetDescriptor");
        StaticEventTypeRegistry.SetCurrent(reg, allowOverride: true);
        StaticEventTypeRegistry.Freeze();
        ShowcaseAssert.True(StaticEventTypeRegistry.IsFrozen, "StaticEventTypeRegistry.Freeze marks registry immutable.");

        Console.WriteLine("  100% API Gate         : All overloads, converters, diagnostics, strategies, and registry freeze verified.");
    }

    private static void VerifyPropertyNameRoundTrip<T>(JsonConverter<T> converter, T value, JsonSerializerOptions options)
        where T : notnull
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            converter.WriteAsPropertyName(writer, value, options);
            writer.WriteStringValue("ok");
            writer.WriteEndObject();
        }

        byte[] utf8 = stream.ToArray();
        var reader = new Utf8JsonReader(utf8);
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                T parsed = converter.ReadAsPropertyName(ref reader, typeof(T), options);
                ShowcaseAssert.Equal(value, parsed, $"{converter.GetType().Name}.ReadAsPropertyName");
                return;
            }
        }

        throw new InvalidOperationException($"Property name token missing for {typeof(T).Name}.");
    }
}
