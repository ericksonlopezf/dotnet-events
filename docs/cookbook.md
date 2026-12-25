# EricksonLopez.Events Cookbook

Official collection of production recipes and practical patterns for building event-driven systems, Domain-Driven Design (DDD), Clean Architecture, W3C OpenTelemetry propagation, and 100% Native AOT-compatible applications on .NET 10 LTS.

---

## Table of Contents

1. [Recipe 1: Pure Domain Events with EventId (UUIDv7)](#recipe-1-pure-domain-events-with-eventid-uuidv7)
2. [Recipe 2: Metadata Enrichment with EventMetadataBuilder](#recipe-2-metadata-enrichment-with-eventmetadatabuilder)
3. [Recipe 3: In-Process Dispatch with IEventBus and Dependency Injection](#recipe-3-in-process-dispatch-with-ieventbus-and-dependency-injection)
4. [Recipe 4: Concurrent Execution Strategies (Sequential vs Parallel)](#recipe-4-concurrent-execution-strategies-sequential-vs-parallel)
5. [Recipe 5: Resilience and Error Handling with ErrorHandlingPolicy](#recipe-5-resilience-and-error-handling-with-errorhandlingpolicy)
6. [Recipe 6: Pipeline Interception with Custom Middlewares](#recipe-6-pipeline-interception-with-custom-middlewares)
7. [Recipe 7: Native AOT Serialization and Deserialization without Reflection](#recipe-7-native-aot-serialization-and-deserialization-without-reflection)
8. [Recipe 8: Interoperability with CNCF CloudEvents v1.0.2](#recipe-8-interoperability-with-cncf-cloudevents-v102)
9. [Recipe 9: Isolated Unit Tests with the Testing DSL](#recipe-9-isolated-unit-tests-with-the-testing-dsl)
10. [Recipe 10: Polymorphic Outbox Envelopes and W3C Trace Context Propagation](#recipe-10-polymorphic-outbox-envelopes-and-w3c-trace-context-propagation)

---

## Recipe 1: Pure Domain Events with EventId (UUIDv7)

### Problem
In DDD and Clean Architecture, aggregates emit domain events that must be immutable, chronologically sortable for B-Tree indexes, and completely decoupled from transport brokers or reflection-based mediators.

### Solution
Implement `IDomainEvent` in immutable `sealed record` types using `EventId.New()` (monotonic RFC 9562 UUID Version 7) so aggregates emit pure facts without infrastructure dependencies.

### Complete Code
```csharp
using System;
using System.Collections.Generic;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace MyProject.Domain;

public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.CreateVersion7());
}

public sealed record OrderPlacedDomainEvent(
    EventId Id,
    OrderId OrderId,
    decimal TotalAmount,
    string Currency,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed class Order
{
    private readonly List<IDomainEvent> _domainEvents = new();

    public OrderId Id { get; }
    public decimal Total { get; }
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public Order(OrderId id, decimal total)
    {
        Id = id;
        Total = total;

        _domainEvents.Add(new OrderPlacedDomainEvent(
            EventId.New(),
            id,
            total,
            "USD",
            DateTimeOffset.UtcNow));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
```

### Explanation
1. `OrderPlacedDomainEvent` implements `IDomainEvent` (which inherits `IEvent`), providing `Id` and `OccurredAt`.
2. `EventId.New()` combines .NET 10 `Guid.CreateVersion7()` with a lock-free sub-millisecond monotonic counter so rapid emissions remain strictly ordered.
3. The aggregate stores events internally and exposes a read-only view (`DomainEvents`) until the application layer dispatches or persists them and calls `ClearDomainEvents()`.

### Best Practices
- Model domain events as `sealed record` or `readonly record struct` with immutable collections (`ImmutableArray<T>` or `IReadOnlyList<T>`) to satisfy Roslyn analyzers `ELE001` and `ELE006`.
- Keep `IDomainEvent` strictly inside the `Domain` layer; translate to `IIntegrationEvent` at the application boundary (`ELE005`).

### Common Pitfalls
- Using `Guid.NewGuid()` (random UUIDv4) instead of `EventId.New()`, which destroys chronological ordering and causes database B-Tree index fragmentation.
- Exposing mutable setters or `List<T>` properties on event contracts, which triggers compile-time `ELE001` errors or `ELE006` warnings.

---

## Recipe 2: Metadata Enrichment with EventMetadataBuilder

### Problem
Distributed correlation, causation chains, tenant isolation keys, and transport headers must accompany events across boundaries without polluting business payload schemas.

### Solution
Use `EventMetadataBuilder` to construct an immutable `EventMetadata` instance backed by `FrozenDictionary`, and wrap the payload with `EventEnvelope.Create<TEvent>()`.

### Complete Code
```csharp
using System;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;

namespace MyProject.Application;

[EventName("billing.invoices.invoice-issued")]
[EventVersion(1)]
[EventSource("billing-service")]
public sealed record InvoiceIssuedIntegrationEvent(
    EventId Id,
    Guid InvoiceId,
    decimal AmountDue,
    DateTimeOffset OccurredAt) : IIntegrationEvent;

public static class MetadataRecipe
{
    public static EventEnvelope<InvoiceIssuedIntegrationEvent> WrapInvoiceEvent(
        InvoiceIssuedIntegrationEvent invoiceEvent,
        CorrelationId correlationId,
        CausationId causationId,
        TenantId tenantId)
    {
        EventMetadata metadata = new EventMetadataBuilder()
            .WithCorrelationId(correlationId)
            .WithCausationId(causationId)
            .WithTenantId(tenantId)
            .WithSource("billing-service")
            .WithContentType("application/json")
            .WithHeader("X-Environment", "Production")
            .WithHeader("X-Correlation-Chain", "Gateway->Billing")
            .Build();

        return EventEnvelope.Create(invoiceEvent, metadata);
    }
}
```

### Explanation
1. `[EventName]`, `[EventVersion]`, and `[EventSource]` establish explicit wire identity independent of CLR namespaces.
2. `EventMetadataBuilder` validates identifiers and headers against ASCII control characters before freezing `CustomHeaders` into a `FrozenDictionary<string, string>` on `Build()`.
3. `EventEnvelope.Create(invoiceEvent, metadata)` resolves semantic type and version from `StaticEventTypeRegistry` and returns an immutable `EventEnvelope<InvoiceIssuedIntegrationEvent>`.

### Best Practices
- Derive downstream child metadata using `EventMetadata.CreateChildFrom(parentEnvelope)` to propagate `CorrelationId` and `TenantId` automatically while linking `CausationId` to the parent `EventId`.
- Use `StaticEventTypeRegistry.Freeze()` at startup after registering all descriptors to prevent runtime registry tampering.

### Common Pitfalls
- Embedding correlation or tenant fields directly into every event payload when ambient `EventMetadata` and `EventContext` already carry them uniformly.
- Passing raw unvalidated control characters (`\r`, `\n`, `\0`) into header keys or identifiers, which throws `ArgumentException`.

---

## Recipe 3: In-Process Dispatch with IEventBus and Dependency Injection

### Problem
An application needs to dispatch events asynchronously to multiple DI-registered subscribers without runtime assembly scanning or reflection overhead.

### Solution
Register `AddEventBus()` and `AddEventHandler<TEvent, THandler>()` (or compile-time `AddGeneratedEventHandlers()`), then publish via `IEventBus`.

### Complete Code
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;

namespace MyProject.Application;

public sealed record UserRegisteredEvent(
    EventId Id,
    string UserId,
    string Email,
    DateTimeOffset OccurredAt) : IEvent;

public sealed class SendWelcomeEmailHandler : IEventHandler<UserRegisteredEvent>
{
    public ValueTask HandleAsync(UserRegisteredEvent eventInstance, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Sending welcome email to {eventInstance.Email} (User: {eventInstance.UserId}).");
        return ValueTask.CompletedTask;
    }
}

public sealed class AuditRegistrationHandler : IEventHandler<UserRegisteredEvent>
{
    public ValueTask HandleAsync(UserRegisteredEvent eventInstance, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Recording audit for user {eventInstance.UserId}.");
        return ValueTask.CompletedTask;
    }
}

public static class DispatchRecipe
{
    public static async Task RunAsync()
    {
        var services = new ServiceCollection();

        services.AddEventBus(options =>
        {
            options.ExecutionMode = EventExecutionMode.Sequential;
            options.ErrorPolicy = ErrorHandlingPolicy.FailFast;
            options.MaxReentrancyDepth = 10;
        });

        services.AddEventHandler<UserRegisteredEvent, SendWelcomeEmailHandler>();
        services.AddEventHandler<UserRegisteredEvent, AuditRegistrationHandler>();

        using ServiceProvider serviceProvider = services.BuildServiceProvider();
        using IServiceScope scope = serviceProvider.CreateScope();

        IEventBus eventBus = scope.ServiceProvider.GetRequiredService<IEventBus>();
        var evt = new UserRegisteredEvent(EventId.New(), "usr_123", "alice@example.com", DateTimeOffset.UtcNow);
        await eventBus.PublishAsync(evt, CancellationToken.None);
    }
}
```

### Explanation
1. `AddEventBus` configures `EventBusOptions`, validates invariants via `options.Validate()`, and registers `IHandlerRegistry` and scoped `IEventBus` / `IEventPublisher`.
2. `AddEventHandler<TEvent, THandler>` emits a precompiled `HandlerInvoker<TEvent>` delegate (zero reflection and zero value-type boxing).
3. Calling `PublishAsync` resolves handlers from the active DI scope and awaits each `ValueTask` with cooperative `CancellationToken` support.

### Best Practices
- Reference `EricksonLopez.Events.Generators` and call `services.AddGeneratedEventHandlers()` in large applications so handlers are discovered at compile time.
- Resolve `IEventBus` from a request or job `IServiceScope` rather than the root container so scoped dependencies like `DbContext` are properly bounded.

### Common Pitfalls
- Defining handlers as `struct` or `record struct` (rejected at compile time by analyzer `ELE007`).
- Ignoring `CancellationToken` inside asynchronous handlers, preventing graceful shutdown or `FailFast` cancellation.

---

## Recipe 4: Concurrent Execution Strategies (Sequential vs Parallel)

### Problem
Ordered domain side effects must execute deterministically one after another, whereas independent I/O notifications should execute concurrently with bounded parallelism and safe DI scopes.

### Solution
Configure `EventBusOptions.ExecutionMode`, `ScopePolicy`, and `MaxDegreeOfParallelism` to select sequential or bounded parallel execution safely.

### Complete Code
```csharp
using System;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;

namespace MyProject.Execution;

public sealed record PaymentReceivedEvent(EventId Id, decimal Amount, DateTimeOffset OccurredAt) : IEvent;

public static class ExecutionModeRecipe
{
    public static ServiceProvider ConfigureSequentialBus()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Sequential;
            opts.ScopePolicy = HandlerScopePolicy.ReuseAmbientScope;
        });
        return services.BuildServiceProvider();
    }

    public static ServiceProvider ConfigureParallelBus()
    {
        var services = new ServiceCollection();
        services.AddEventBus(opts =>
        {
            opts.ExecutionMode = EventExecutionMode.Parallel;
            opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
            opts.MaxDegreeOfParallelism = 4;
        });
        return services.BuildServiceProvider();
    }
}
```

### Explanation
1. `EventExecutionMode.Sequential` invokes handlers in registration order, allowing safe reuse of the ambient transaction/DI scope.
2. `EventExecutionMode.Parallel` runs handlers concurrently via `Task.WhenAll`, bounded by `MaxDegreeOfParallelism`, and isolates each handler in its own `IServiceScope` (`HandlerScopePolicy.Auto` or `CreatePerHandler`).

### Best Practices
- Use `EventExecutionMode.Sequential` whenever handlers share a single unit-of-work `DbContext` or require deterministic ordering.
- Set `MaxDegreeOfParallelism` to a positive bound when parallel handlers perform external HTTP or I/O calls.

### Common Pitfalls
- Pairing `EventExecutionMode.Parallel` with `HandlerScopePolicy.ReuseAmbientScope`: `EventBusOptions.Validate()` rejects this combination with `InvalidOperationException` to prevent concurrent `DbContext` corruption.
- Using non-thread-safe shared singleton state across parallel handlers without synchronization primitives (`Interlocked` or `ConcurrentQueue`).

---

## Recipe 5: Resilience and Error Handling with ErrorHandlingPolicy

### Problem
When multiple handlers process the same event, a single transient failure should optionally allow sibling handlers to finish and report all exceptions together rather than aborting silently or losing earlier errors.

### Solution
Configure `ErrorHandlingPolicy.AggregateAndContinue` in `EventBusOptions` and catch `EventDispatchException` to inspect `EventType` and `InnerExceptions`.

### Complete Code
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;

namespace MyProject.Resilience;

public sealed record CustomerDeactivatedEvent(EventId Id, string CustomerId, DateTimeOffset OccurredAt) : IEvent;

public static class ResilienceRecipe
{
    public static async Task DispatchWithResilienceAsync(IEventBus bus, CustomerDeactivatedEvent evt, CancellationToken ct)
    {
        try
        {
            await bus.PublishAsync(evt, ct);
        }
        catch (EventDispatchException ex)
        {
            Console.WriteLine($"Dispatch failed for event '{ex.EventType.Name}' ({ex.InnerExceptions.Count} handler failure(s)).");

            foreach (Exception inner in ex.InnerExceptions)
            {
                Console.WriteLine($"  -> Exception type: {inner.GetType().Name}");
            }
        }
    }
}
```

### Explanation
1. Under `ErrorHandlingPolicy.AggregateAndContinue`, `SequentialExecutionStrategy` and `ParallelExecutionStrategy` execute every registered handler even when one or more throw.
2. Any non-cancellation failures are collected into a single `EventDispatchException` (a subclass of `AggregateException`) exposing `EventType` and `InnerExceptions`.

### Best Practices
- Use `ErrorHandlingPolicy.FailFast` inside transactional units of work where any failure must abort immediately, and `AggregateAndContinue` for best-effort side-effect fan-out.
- Distinguish `OperationCanceledException` (cooperative cancellation) from domain or transient handler failures.

### Common Pitfalls
- Assuming `ParallelExecutionStrategy` swallows single-handler failures: in v3.0.0+, single-handler faults under `AggregateAndContinue` also wrap into `EventDispatchException`.
- Catching `EventDispatchException` when `ErrorPolicy` is `FailFast`, which rethrows the primary inner exception directly instead.

---

## Recipe 6: Pipeline Interception with Custom Middlewares

### Problem
Cross-cutting behaviors such as structured logging, payload validation, timing, and recursion depth limiting must wrap all event dispatches consistently without duplicating boilerplate in every handler.

### Solution
Implement `IEventMiddleware` and register it via `AddEventMiddleware<TMiddleware>(lifetime)`.

### Complete Code
```csharp
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace MyProject.Middlewares;

public sealed class StopwatchLoggingMiddleware : IEventMiddleware
{
    public async ValueTask InvokeAsync<TEvent>(
        TEvent eventInstance,
        EventMiddlewareDelegate<TEvent> nextHandler,
        CancellationToken cancellationToken) where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(eventInstance);
        ArgumentNullException.ThrowIfNull(nextHandler);

        Console.WriteLine($"[Pipeline] Starting dispatch of {typeof(TEvent).Name} (Id: {eventInstance.Id})...");
        var sw = Stopwatch.StartNew();

        try
        {
            await nextHandler(eventInstance, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            sw.Stop();
            Console.WriteLine($"[Pipeline] Finished {typeof(TEvent).Name} in {sw.Elapsed.TotalMilliseconds:F2} ms.");
        }
    }
}

public static class MiddlewareRegistration
{
    public static void ConfigurePipeline(IServiceCollection services)
    {
        services.AddEventBus();
        services.AddEventMiddleware<StopwatchLoggingMiddleware>(ServiceLifetime.Singleton);
        services.AddEventMiddleware<CausationDepthLimitMiddleware>(ServiceLifetime.Singleton);
    }
}
```

### Explanation
1. `MiddlewarePipeline.Build<TEvent>()` compiles the registered `IEventMiddleware` list into a lightweight delegate chain terminating at the execution strategy.
2. `AddEventMiddleware<TMiddleware>(ServiceLifetime.Singleton)` statically verifies at registration time that singleton middlewares contain no mutable non-`readonly` fields or non-thread-safe collections (`List<T>`, `Dictionary<,>`, arrays).

### Best Practices
- Keep singleton middlewares completely stateless or backed exclusively by `AsyncLocal<T>` / concurrent collections.
- Use `CausationDepthLimitMiddleware` when re-entrant events cross async or messaging hops to enforce `X-Causation-Depth`.

### Common Pitfalls
- Registering a stateful middleware with mutable instance fields as `ServiceLifetime.Singleton`, which fails fast at startup with `InvalidOperationException`.
- Forgetting to invoke `await nextHandler(eventInstance, cancellationToken)` when the middleware is not intentionally short-circuiting.

---

## Recipe 7: Native AOT Serialization and Deserialization without Reflection

### Problem
Applications published with `<PublishAot>true</PublishAot>` and trimming enabled fail at runtime if `System.Text.Json` attempts reflection-based contract resolution or `MakeGenericType` converter instantiation.

### Solution
Declare a compile-time `JsonSerializerContext` configured with the converters from `EricksonLopez.Events.Serialization.SystemTextJson` and pass `EventsJsonSerializerOptionsExtensions.CreateDefaultOptions()`.

### Complete Code
```csharp
using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;

namespace MyProject.Serialization;

[EventName("finance.payments.received")]
[EventVersion(1)]
public sealed record PaymentReceivedIntegrationEvent(
    EventId Id,
    string PaymentRef,
    decimal Amount,
    DateTimeOffset OccurredAt) : IIntegrationEvent;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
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
[JsonSerializable(typeof(PaymentReceivedIntegrationEvent))]
[JsonSerializable(typeof(EventEnvelope<PaymentReceivedIntegrationEvent>))]
public sealed partial class FinanceJsonContext : JsonSerializerContext
{
}

public static class AotSerializationHelper
{
    private static readonly FinanceJsonContext Context =
        new(EventsJsonSerializerOptionsExtensions.CreateDefaultOptions());

    public static string SerializeEnvelope(EventEnvelope<PaymentReceivedIntegrationEvent> envelope)
    {
        return JsonSerializer.Serialize(envelope, Context.EventEnvelopePaymentReceivedIntegrationEvent);
    }

    public static EventEnvelope<PaymentReceivedIntegrationEvent>? DeserializeEnvelope(string json)
    {
        return JsonSerializer.Deserialize(json, Context.EventEnvelopePaymentReceivedIntegrationEvent);
    }
}
```

### Explanation
1. `[JsonSerializable(typeof(EventEnvelope<PaymentReceivedIntegrationEvent>))]` generates compile-time `JsonTypeInfo<T>` metadata with zero runtime reflection.
2. When `EricksonLopez.Events.Generators` is referenced, `GeneratedEventEnvelopeConverterInitializer` also emits a `[ModuleInitializer]` calling `EventEnvelopeJsonConverterFactory.RegisterConverter<TEvent>()` for every `class` and `readonly record struct` event.
3. All six identifier converters implement `ReadAsPropertyName` and `WriteAsPropertyName`, enabling AOT-safe `Dictionary<EventId, T>` and `Dictionary<TenantId, T>` serialization.

### Best Practices
- Always serialize and deserialize using `JsonTypeInfo<T>` properties on your `JsonSerializerContext` rather than reflection-based `JsonSerializer.Serialize<T>(value, options)` overloads.
- Use `new EventMetadataJsonConverter(maxCustomHeaders)` to enforce strict wire limits on untrusted payloads.

### Common Pitfalls
- Omitting `EventEnvelope<TEvent>` or `TEvent` from `[JsonSerializable]` attributes, resulting in `NotSupportedException` under Native AOT.
- Constructing `EventEnvelope<TEvent>` for a `readonly record struct` event under Native AOT without referencing `EricksonLopez.Events.Generators` or calling `options.AddEventEnvelopeConverter<TEvent>()`.

---

## Recipe 8: Interoperability with CNCF CloudEvents v1.0.2

### Problem
Events must traverse heterogeneous cloud gateways and brokers (Azure Event Grid, AWS EventBridge, Knative, Kafka) using the CNCF CloudEvents v1.0 JSON schema without losing correlation, causation, tenant context, or schema version.

### Solution
Use `ToCloudEvent()`, `ToEventEnvelope()`, and `AddCloudEventsJsonContext()` from `EricksonLopez.Events.CloudEvents`.

### Complete Code
```csharp
using System;
using System.Text.Json;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;

namespace MyProject.CloudEventsIntegration;

public sealed record SensorReadingEvent(EventId Id, string DeviceId, double Temperature, DateTimeOffset OccurredAt) : IEvent;

public static class CloudEventsRecipe
{
    public static CloudEvent<SensorReadingEvent> ExportToCloudEvent(SensorReadingEvent payload)
    {
        EventMetadata metadata = new EventMetadataBuilder()
            .WithCorrelationId(CorrelationId.New())
            .WithSource("https://iot.mycompany.com/sensors/sensor-01")
            .WithTenantId(TenantId.From("tenant-iot-primary"))
            .Build();

        EventEnvelope<SensorReadingEvent> envelope = EventEnvelope.Create(payload, metadata);

        return envelope.ToCloudEvent(
            defaultSource: new Uri("https://iot.mycompany.com"),
            schemaBaseUri: new Uri("https://schemas.mycompany.com/"),
            subject: $"sensors/{payload.DeviceId}");
    }

    public static EventEnvelope<SensorReadingEvent> ImportFromCloudEvent(CloudEvent<SensorReadingEvent> cloudEvent)
    {
        return cloudEvent.ToEventEnvelope();
    }

    public static string SerializeStandardCloudEvent(CloudEvent<string> cloudEvent)
    {
        JsonSerializerOptions options = new JsonSerializerOptions().AddCloudEventsJsonContext();
        return JsonSerializer.Serialize(cloudEvent, CloudEventsJsonSerializerContext.Default.CloudEventString);
    }
}
```

### Explanation
1. `ToCloudEvent()` maps `Id`, `Type`, `OccurredAt` (UTC), `Source`, `Subject`, `DataSchema` (`schemas/{type}/v{version}`), `CorrelationId`, `CausationId`, `TenantId`, and normalized extension attributes (`^[a-z0-9]{1,20}$`).
2. `ToEventEnvelope()` restores the native `EventEnvelope<TEvent>`, preserving any non-UUID `id` under `CloudEventExtensions.OriginalCloudEventIdHeader` (`originalceid`) and parsing `/v{N}` from `DataSchema`.
3. `AddCloudEventsJsonContext()` attaches `CloudEventsJsonSerializerContext.Default` to `TypeInfoResolverChain` for zero-reflection serialization of `CloudEvent<JsonElement>`, `CloudEvent<string>`, and `CloudEvent<byte[]>`.

### Best Practices
- Ensure custom header keys normalize uniquely to lowercase alphanumeric names of at most 20 characters (`MaxExtensionAttributeNameLength`) before exporting to CloudEvents.
- Always supply `DataSchema` with a `/v{N}` suffix when exporting v2+ contracts so `ToEventEnvelope()` restores the exact schema version.

### Common Pitfalls
- Having two custom headers that differ only by hyphens or casing (e.g., `x-tenant-tag` and `X_Tenant_Tag`) with different values, which throws `InvalidOperationException` on key normalization collision.
- Supplying a `specversion` other than `"1.0"` on incoming JSON, which `CloudEvent<TData>.SpecVersion` rejects with `JsonException`.

---

## Recipe 9: Isolated Unit Tests with the Testing DSL

### Problem
Unit tests for domain aggregates and application services need deterministic verification of emitted events, metadata propagation, handler timing, and failure behavior without heavy mocking frameworks or DI container spin-up.

### Solution
Use `FakeEventPublisher`, `TestEventHandler<TEvent>`, and `EventTestBuilder.For<TEvent>()` from `EricksonLopez.Events.Testing`.

### Complete Code
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Testing;

namespace MyProject.Tests;

public sealed record UserBannedEvent(EventId Id, string UserId, string Reason, DateTimeOffset OccurredAt) : IEvent;

public sealed class UserManagementService
{
    private readonly IEventPublisher _publisher;

    public UserManagementService(IEventPublisher publisher) => _publisher = publisher;

    public async Task BanUserAsync(string userId, string reason, CancellationToken ct)
    {
        var evt = new UserBannedEvent(EventId.New(), userId, reason, DateTimeOffset.UtcNow);
        await _publisher.PublishAsync(evt, ct);
    }
}

public static class TestingRecipe
{
    public static async Task VerifyUserBanPublishingAsync()
    {
        var fakePublisher = new FakeEventPublisher();
        var service = new UserManagementService(fakePublisher);

        await service.BanUserAsync("user_456", "Violation of terms", CancellationToken.None);

        fakePublisher
            .ShouldHavePublished<UserBannedEvent>()
            .ShouldHavePublished<UserBannedEvent>(e => e.UserId == "user_456" && e.Reason == "Violation of terms")
            .ShouldHavePublishedCount<UserBannedEvent>(1);

        EventEnvelope<UserBannedEvent> synthetic = EventTestBuilder
            .For(fakePublisher.GetSingleEvent<UserBannedEvent>())
            .WithCorrelationId("test-corr-01")
            .WithTenantId("tenant-test")
            .Build();

        var spyHandler = new TestEventHandler<UserBannedEvent>();
        await spyHandler.HandleAsync(synthetic.Payload, CancellationToken.None);
    }
}
```

### Explanation
1. `FakeEventPublisher` implements `IEventBus` (`IEventPublisher`), records every published event and `EventEnvelope`, and exposes fluent assertions (`ShouldHavePublished`, `ShouldNotHavePublished`, `ShouldHavePublishedCount`, `GetSingleEvent`).
2. `SimulateFailure(exception, count)` deterministically injects transient publish faults for retry testing.
3. `TestEventHandler<TEvent>` captures invocation timestamps and supports `WithDelay`, `WithException`, and sync/async `WithCallback`.

### Best Practices
- Call `fakePublisher.Reset()` and `spyHandler.Reset()` between test cases when reusing fixtures, and inject `TimeProvider` for deterministic UUIDv7 timestamps.
- Use `EventTestBuilder.For(payload)` to construct synthetic envelopes with explicit `CorrelationId`, `TenantId`, and `Version` in consumer handler tests.

### Common Pitfalls
- Calling `GetSingleEvent<TEvent>()` when zero or more than one event of `TEvent` was published, which throws `InvalidOperationException`.
- Passing a non-positive `failureCount` to `SimulateFailure`, which throws `ArgumentOutOfRangeException`.

---

## Recipe 10: Polymorphic Outbox Envelopes and W3C Trace Context Propagation

### Problem
Archetype III services persist heterogeneous domain/integration envelopes into a single transactional outbox table and require W3C `traceparent` / `tracestate` / `baggage` headers plus polymorphic `IEventEnvelope` deserialization without reflection.

### Solution
Combine `AddEventsTracePropagation()`, `EventsJsonSerializerOptionsExtensions.CreateDefaultOptions(registry)`, and `PolymorphicEventEnvelopeJsonConverter` inside a Native AOT `JsonSerializerContext`.

### Complete Code
```csharp
using System;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.OpenTelemetry;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Microsoft.Extensions.DependencyInjection;

namespace MyProject.Reliability;

[EventName("orders.completed")]
[EventVersion(1)]
[EventSource("orders-api")]
public sealed record OrderCompletedEvent(
    EventId Id,
    Guid OrderId,
    decimal Total,
    DateTimeOffset OccurredAt) : IIntegrationEvent;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    Converters = [
        typeof(EventIdJsonConverter),
        typeof(EventTypeJsonConverter),
        typeof(EventVersionJsonConverter),
        typeof(CorrelationIdJsonConverter),
        typeof(CausationIdJsonConverter),
        typeof(TenantIdJsonConverter),
        typeof(EventMetadataJsonConverter),
        typeof(PolymorphicEventEnvelopeJsonConverter)
    ])]
[JsonSerializable(typeof(IEventEnvelope))]
[JsonSerializable(typeof(EventMetadata))]
[JsonSerializable(typeof(OrderCompletedEvent))]
[JsonSerializable(typeof(EventEnvelope<OrderCompletedEvent>))]
public sealed partial class OutboxJsonContext : JsonSerializerContext
{
}

public static class OutboxRelayRecipe
{
    public static async Task<IEventEnvelope?> RoundtripWithTraceAsync(CancellationToken ct)
    {
        EventTypeRegistry registry = EventTypeRegistry.CreateBuilder()
            .Register<OrderCompletedEvent>()
            .Build();

        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventsTracePropagation();

        using var activity = new Activity("Order.Complete")
            .SetIdFormat(ActivityIdFormat.W3C)
            .Start();

        var evt = new OrderCompletedEvent(EventId.New(), Guid.CreateVersion7(), 199.99m, DateTimeOffset.UtcNow);
        EventMetadata metadata = EventTraceContextPropagator.Inject(
            EventMetadata.Create(correlationId: CorrelationId.New(), tenantId: TenantId.From("tenant-a")),
            activity);

        EventEnvelope<OrderCompletedEvent> envelope = EventEnvelope.Create(evt, metadata);

        JsonSerializerOptions options = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions(registry);
        EventEnvelopeJsonConverterFactory.RegisterConverter<OrderCompletedEvent>();
        var jsonContext = new OutboxJsonContext(options);

        string json = JsonSerializer.Serialize<IEventEnvelope>(envelope, jsonContext.IEventEnvelope);
        IEventEnvelope? restored = JsonSerializer.Deserialize(json, jsonContext.IEventEnvelope);

        await Task.CompletedTask;
        return restored;
    }
}
```

### Explanation
1. `EventTraceContextPropagator.Inject` (or `TraceContextPropagationMiddleware` via `AddEventsTracePropagation()`) embeds W3C `traceparent`, `tracestate`, and `baggage` into `EventMetadata.CustomHeaders`.
2. `PolymorphicEventEnvelopeJsonConverter` reads `"type"` and `"version"` from JSON, resolves the CLR type from `IEventTypeRegistry`, and delegates to the pre-registered AOT `EventEnvelopeJsonConverter<TEvent>`.
3. Downstream outbox/inbox relays (`EricksonLopez.Outbox`, `EricksonLopez.Inbox`) extract the W3C context via `EventTraceContextPropagator.Extract` to link distributed spans across process boundaries.

### Best Practices
- Always register every polymorphic event type in both `IEventTypeRegistry` and `[JsonSerializable(typeof(EventEnvelope<TEvent>))]` (plus `EventEnvelopeJsonConverterFactory.RegisterConverter<TEvent>()` or `EricksonLopez.Events.Generators`).
- Use `EventBusDiagnostics.TagRedactor` to redact sensitive tenant or exception details before exporting telemetry spans.

### Common Pitfalls
- Serializing `IEventEnvelope` with `OutboxJsonContext.Default.IEventEnvelope` without passing `EventsJsonSerializerOptionsExtensions.CreateDefaultOptions(registry)` when custom `IEventTypeRegistry` resolution is required.
- Relying on in-memory `EventBus` alone for cross-service durability instead of persisting envelopes in `EricksonLopez.Outbox`.
