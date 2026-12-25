# System Architecture — EricksonLopez.Events

Technical architecture blueprint, invariant boundaries, and Mermaid 12 AST-grounded diagrams for the **EricksonLopez.Events** ecosystem.

> Canonical executable showcase: [`samples/EricksonLopez.Events.Showcase`](../samples/EricksonLopez.Events.Showcase/EricksonLopez.Events.Showcase.csproj).

---

## 1. Architectural Design Principles

1. **Native AOT-First & Zero Reflection**: `EventBus`, `HandlerRegistry`, `StaticEventTypeRegistry`, `EventEnvelopeJsonConverterFactory`, and `EricksonLopez.Events.Generators` eliminate `Assembly.GetTypes()` scanning and `MethodInfo.Invoke` on hot paths (`IsAotCompatible=true`, `IsTrimmable=true`).
2. **Pure DDD Contracts**: `EricksonLopez.Events.Contracts` has zero third-party dependencies. `IDomainEvent` and `IIntegrationEvent` remain strictly immutable (enforced by Roslyn analyzers `ELE001` and `ELE006`) and segregated (`ELE005`).
3. **Monotonic RFC 9562 UUIDv7 Identity**: `EventId.New()` and `CorrelationId.New()` combine .NET 10 `Guid.CreateVersion7(timestamp)` with a lock-free 12-bit sub-millisecond monotonic counter (`ISpanFormattable`, `IUtf8SpanFormattable`, `ISpanParsable<T>`).
4. **Process vs. Transport Boundary (`ADR-002`, `ADR-028`)**:
   - **`EricksonLopez.Events`**: In-process event contracts, envelopes, ambient `EventContext`, and in-memory dispatch.
   - **`EricksonLopez.Outbox` / `EricksonLopez.Inbox` / `EricksonLopez.Messaging`**: Durable outbox/inbox persistence and external broker transport (Kafka, RabbitMQ, Azure Service Bus).

---

## 2. Package Topology & Dependency Layers (`flowchart TD`)

```mermaid
flowchart TD
    Contracts["EricksonLopez.Events.Contracts (IEvent, Envelopes, Metadata, Identifiers, Registries)"]
    Core["EricksonLopez.Events (EventBus, InMemoryEventPublisher, Middleware, ExecutionStrategies)"]
    STJ["EricksonLopez.Events.Serialization.SystemTextJson (AOT Converters and Polymorphic Envelope)"]
    Cloud["EricksonLopez.Events.CloudEvents (CloudEvent&lt;TData&gt;, CloudEventExtensions, CloudEventsJsonSerializerContext)"]
    OTel["EricksonLopez.Events.OpenTelemetry (AddEventsInstrumentation, EventTraceContextPropagator)"]
    Testing["EricksonLopez.Events.Testing (FakeEventPublisher, TestEventHandler&lt;T&gt;, EventTestBuilder)"]
    Generators["EricksonLopez.Events.Generators (EventIncrementalGenerator and ELE001-ELE007)"]

    Core --> Contracts
    STJ --> Contracts
    Cloud --> Contracts
    Cloud --> STJ
    OTel --> Core
    Testing --> Core
    Generators -. "Compile-Time Roslyn Analysis" .-> Contracts
    Generators -. "Compile-Time Codegen" .-> Core
```

---

## 3. End-to-End Archetype III Flow (`flowchart LR`)

```mermaid
flowchart LR
    S1["1. Aggregate Root (IDomainEvent)"]
    S2["2. Application Service (IIntegrationEvent)"]
    S3["3. Envelope Factory (EventEnvelope.Create and EventMetadataBuilder)"]
    S4["4. In-Process Bus (EventBus and MiddlewarePipeline)"]
    S5["5. Execution Strategy (Sequential or Parallel)"]
    S6["6. Wire Adapter (System.Text.Json AOT or CloudEventExtensions)"]
    S7["7. Telemetry and Context (EventTraceContextPropagator and EventContext)"]

    S1 --> S2 --> S3 --> S4 --> S5 --> S7
    S3 --> S6 --> S7
```

---

## 4. Runtime Sequence Interaction (`sequenceDiagram`)

```mermaid
sequenceDiagram
    autonumber
    actor App as "Application Service"
    participant Bus as "EventBus (IEventBus)"
    participant Ctx as "EventContext (AsyncLocal)"
    participant Pipe as "MiddlewarePipeline"
    participant Strat as "IExecutionStrategy"
    participant Reg as "IHandlerRegistry"
    participant H as "IEventHandler<TEvent>"

    App->>Bus: "PublishAsync<TEvent>(eventInstance, ct)"
    Bus->>Ctx: "SetCurrent(envelope) and SetExecutionTracker(tracker)"
    Bus->>Reg: "GetHandlers(typeof(TEvent))"
    Reg-->>Bus: "IReadOnlyList<HandlerDescriptor>"
    Bus->>Pipe: "Invoke composed IEventMiddleware chain"
    Pipe->>Strat: "ExecuteAsync<TEvent>(handlers, eventInstance, sp, options, ct)"
    Strat->>H: "Invoke HandlerInvoker<TEvent>(handler, eventInstance, ct)"
    H-->>Strat: "ValueTask completed"
    Strat-->>Pipe: "Dispatch completed"
    Pipe-->>Bus: "Pipeline completed"
    Bus->>Ctx: "Dispose() restores previous AsyncLocal state"
    Bus-->>App: "ValueTask completed"
```

---

## 5. Registry & Envelope State Lifecycle (`stateDiagram-v2`)

```mermaid
stateDiagram-v2
    [*] --> EmptyRegistry : "StaticEventTypeRegistry starts Empty"
    EmptyRegistry --> ActiveRegistry : "SetCurrent() or TryInitialize()"
    ActiveRegistry --> ActiveRegistry : "Reset() or SetCurrent(allowOverride = true)"
    ActiveRegistry --> FrozenRegistry : "StaticEventTypeRegistry.Freeze()"
    FrozenRegistry --> FrozenRegistry : "Immutable O(1) GetDescriptor<TEvent>()"
```

---

## 6. Structural Contract Model (`classDiagram`)

```mermaid
classDiagram
    class IEvent {
        <<interface>>
        +EventId Id
        +DateTimeOffset OccurredAt
    }
    class IDomainEvent {
        <<interface>>
    }
    class IIntegrationEvent {
        <<interface>>
    }
    class IEventEnvelope {
        <<interface>>
        +EventId Id
        +EventType Type
        +EventVersion Version
        +DateTimeOffset OccurredAt
        +EventMetadata Metadata
        +object GetPayload()
    }
    class IEventPublisher {
        <<interface>>
        +ValueTask PublishAsync~TEvent~(TEvent eventInstance, CancellationToken ct)
        +ValueTask PublishEnvelopeAsync~TEvent~(IEventEnvelope~TEvent~ envelope, CancellationToken ct)
    }
    class IEventBus {
        <<interface>>
    }
    class EventBus {
        +ValueTask PublishAsync~TEvent~(TEvent eventInstance, CancellationToken ct)
        +ValueTask PublishEnvelopeAsync~TEvent~(IEventEnvelope~TEvent~ envelope, CancellationToken ct)
    }
    IEvent <|-- IDomainEvent
    IEvent <|-- IIntegrationEvent
    IEventPublisher <|-- IEventBus
    IEventBus <|.. EventBus
```

---

## 7. Error Handling & Cascade Decision Tree (`flowchart TD`)

```mermaid
flowchart TD
    Entry["EventBus.PublishAsync&lt;TEvent&gt;(eventInstance)"] --> DepthCheck{"Depth < MaxReentrancyDepth and Cascade <= MaxTotalCascadeDispatches?"}
    DepthCheck -- "No" --> ThrowDepth["Throw InvalidOperationException"]
    DepthCheck -- "Yes" --> RegCheck{"Handlers.Count > 0?"}
    RegCheck -- "No and ThrowOnUnregisteredEvent == true" --> ThrowNotFound["Throw EventTypeNotFoundException"]
    RegCheck -- "No and ThrowOnUnregisteredEvent == false" --> ReturnOk["RecordPublish(count = 0, success = true)"]
    RegCheck -- "Yes" --> PolicyCheck{"ErrorHandlingPolicy?"}
    PolicyCheck -- "FailFast" --> FailFastPath["Cancel siblings and rethrow primary exception"]
    PolicyCheck -- "AggregateAndContinue" --> AggregatePath["Run all handlers and throw EventDispatchException"]
    PolicyCheck -- "All handlers succeed" --> SuccessPath["MarkHandlerCompleted and RecordPublish(success = true)"]
```

---

## 8. Boundary and Responsibility Matrix

| Package | Primary Responsibility | Dependencies | TFM | AOT Support |
|---|---|---|---|---|
| `EricksonLopez.Events.Contracts` | Base contracts, RFC 9562 UUIDv7 identifiers, `EventEnvelope<T>`, `EventMetadata`, `EventContext`, `IEventTypeRegistry`. | BCL only | `net10.0` | 100% |
| `EricksonLopez.Events` | `EventBus`, `InMemoryEventPublisher`, `MiddlewarePipeline`, `SequentialExecutionStrategy`, `ParallelExecutionStrategy`, DI extensions. | `Contracts`, `Microsoft.Extensions.DI.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` | `net10.0` | 100% |
| `EricksonLopez.Events.Serialization.SystemTextJson` | AOT converters for identifiers, `EventMetadata`, `EventEnvelope<T>`, and `PolymorphicEventEnvelopeJsonConverter`. | `Contracts` | `net10.0` | 100% |
| `EricksonLopez.Events.Generators` | Roslyn incremental source generator (`GeneratedEventRegistry`, `AddGeneratedEventHandlers`) and analyzers (`ELE001`–`ELE007`). | `Microsoft.CodeAnalysis.CSharp` | `netstandard2.0` | Compile-time |
| `EricksonLopez.Events.CloudEvents` | CNCF CloudEvents v1.0.2 `CloudEvent<TData>`, bidirectional extensions, and `CloudEventsJsonSerializerContext`. | `Contracts`, `Serialization.SystemTextJson` | `net10.0` | 100% |
| `EricksonLopez.Events.OpenTelemetry` | `AddEventsInstrumentation()`, `AddEventsTracePropagation()`, `EventTraceContextPropagator`, `TraceContextPropagationMiddleware`. | `Events`, `OpenTelemetry.Api` | `net10.0` | 100% |
| `EricksonLopez.Events.Testing` | `FakeEventPublisher`, `TestEventHandler<T>`, `EventTestBuilder`, `EventEnvelopeTestBuilder<T>`. | `Events` | `net10.0` | 100% |
