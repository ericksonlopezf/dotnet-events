# Features Catalog & Specifications

Exhaustive catalog of features, types, and architectural capabilities provided by `EricksonLopez.Events`.

---

## 1. Package Inventory & Capabilities

### 1. `EricksonLopez.Events.Contracts`
- `IDomainEvent`: Marker interface for immutable domain events contained within aggregate boundaries.
- `IIntegrationEvent`: Contract for cross-boundary distributed asynchronous events.
- `IEvent`: Foundational base contract defining canonical event typing (`Id`, `OccurredAt`).
- `IEventEnvelope<out T>`: Read-only covariant contract for structured event envelopes.
- `EventEnvelope<T>`: Universal, immutable reference type (`sealed record class`) carrying `Id`, `EventType`, `EventSource`, `OccurredAt`, `Payload`, and extensible `Metadata`.
- `IEventPublisher`: Primary contract for in-process asynchronous event dispatching (`PublishAsync<T>`).
- `IEventHandler<T>`: Strongly-typed event consumer contract (`ValueTask HandleAsync(T eventInstance, CancellationToken ct)`).
- `IEnvelopeEventHandler<T>`: Strongly-typed envelope consumer contract (`ValueTask HandleAsync(IEventEnvelope<T> envelope, CancellationToken ct)`).
- Attributes: `[EventName]`, `[EventSource]`, `[EventVersion]`.

### 2. `EricksonLopez.Events`
- `IEventBus`: Core event bus contract extending `IEventPublisher`.
- `EventBus`: Centralized in-process event orchestration engine with pipeline middleware support.
- Middleware Pipeline: `IEventMiddleware`, `EventMiddlewareDelegate`, `CausationDepthLimitMiddleware`.
- Scope & Invocation: `HandlerScopePolicy` (`Auto`, `CreatePerHandler`, `ReuseAmbientScope`), zero-allocation delegate dispatch via `HandlerInvoker<TEvent>`.
- Dependency Injection Extensions:
  - `services.AddEventBus(options => ...)`
  - `services.AddEventHandler<TEvent, THandler>(lifetime)`
  - `services.AddEnvelopeEventHandler<TEvent, THandler>(lifetime)`
  - `services.AddEventMiddleware<TMiddleware>(lifetime)`

### 3. `EricksonLopez.Events.CloudEvents`
- `CloudEvent<TData>`: Full CNCF CloudEvents v1.0.2 standard representation (`id`, `source`, `type`, `specversion`, `time`, `datacontenttype`, `dataschema`, `subject`, `data_base64`, `data`, and `ExtensionAttributes`).
- `CloudEventsJsonSerializerContext` and `CloudEventsJsonSerializerOptionsExtensions`: Native AOT `System.Text.Json` `JsonSerializerContext` and `ConfigureForCloudEvents()` / `AddCloudEventsJsonContext()`.
- `CloudEventExtensions`: Bidirectional mapping methods (`ToCloudEvent()`, `ToEventEnvelope()`) between `EventEnvelope<T>` and CNCF CloudEvents.

### 4. `EricksonLopez.Events.Generators`
- Roslyn Incremental Source Generator (`EventIncrementalGenerator`) emitting `GeneratedEventRegistry`, `GeneratedEventEnvelopeConverterInitializer`, and `AddGeneratedEventHandlers()` (`ServiceLifetime.Scoped` default).
- Compile-time Roslyn Analyzers:
  - `ELE001`: Event immutability enforcement (`readonly record struct` or `sealed record`).
  - `ELE002`: Positive integer validation on `[EventVersion]`.
  - `ELE003`: Non-empty event name validation on `[EventName]`.
  - `ELE004`: Non-empty event source URI validation on `[EventSource]`.
  - `ELE005`: Architectural boundary check preventing domain events from leaking into integration contracts.
  - `ELE006`: Flags mutable collection types (`List<T>`, `Dictionary<K, V>`, `ConcurrentDictionary<K, V>`) on event contracts.
  - `ELE007`: Rejects value-type (`struct` / `record struct`) implementations of `IEventHandler<T>` or `IEnvelopeEventHandler<T>`.

### 5. `EricksonLopez.Events.OpenTelemetry`
- Activity tracing via BCL `ActivitySource ("EricksonLopez.Events")`.
- Metrics counters for published events, dispatched handlers, and execution duration using `Meter ("EricksonLopez.Events")`.
- W3C `traceparent`, `tracestate`, and `baggage` propagation via `EventTraceContextPropagator`, `TraceContextPropagationMiddleware`, and `AddEventsTracePropagation()`.

### 6. `EricksonLopez.Events.Serialization.SystemTextJson`
- Strongly typed Native AOT `System.Text.Json` converters for identifiers (`ReadAsPropertyName`/`WriteAsPropertyName` supported), `EventMetadata`, `EventEnvelope<TEvent>` (via `EventEnvelopeJsonConverterFactory`), and polymorphic `IEventEnvelope` (`PolymorphicEventEnvelopeJsonConverter`).

### 7. `EricksonLopez.Events.Testing`
- `FakeEventPublisher`, `TestEventHandler<TEvent>`, and `EventTestBuilder` / `EventEnvelopeTestBuilder<TEvent>` with declarative assertion helpers.

