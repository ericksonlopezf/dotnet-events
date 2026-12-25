# Architecture Overview — EricksonLopez.Events

> **High-throughput, zero-reflection event contracts, in-memory bus orchestration, and ambient primitives for decoupled event-driven .NET applications, architected for trimming and Native AOT.**

---

## 1. Architectural Mission

`EricksonLopez.Events` is the foundational event modeling and dispatching ecosystem within the `EricksonLopez.*` open-source architecture. It provides pure, immutable contracts, monotonically sortable UUIDv7 identifiers, typed ambient metadata, and a zero-reflection in-memory event bus.

It solves the fundamental problem of **architectural coupling**: in traditional systems, domain models often become coupled to message broker transport SDKs (RabbitMQ, Kafka, Azure Service Bus), relational database ORMs, or reflection-heavy in-process mediator pipelines.

```mermaid
flowchart TD
    subgraph L0["Layer 0: Domain Layer (Pure BCL)"]
        Contracts["EricksonLopez.Events.Contracts (IEvent, IDomainEvent, EventId UUIDv7, EventMetadata)"]
    end

    subgraph L1["Layer 1: Application Layer"]
        Core["EricksonLopez.Events (EventBus, ExecutionStrategies, Middleware, StaticEventTypeRegistry)"]
        Generators["EricksonLopez.Events.Generators (Roslyn Incremental Source Generator ELE001-ELE007)"]
    end

    subgraph L2["Layer 2: Adapters & Extensions"]
        STJ["EricksonLopez.Events.Serialization.SystemTextJson (Native AOT STJ Converters)"]
        CloudEvents["EricksonLopez.Events.CloudEvents (CNCF CloudEvents v1.0.2 Mappings)"]
        OTel["EricksonLopez.Events.OpenTelemetry (ActivitySource & Meter Instrumentation)"]
    end

    subgraph TestLayer["Test Infrastructure"]
        Testing["EricksonLopez.Events.Testing (FakeEventPublisher, TestEventHandler, EventTestBuilder)"]
    end

    Contracts --> Core
    Contracts --> STJ
    Contracts --> CloudEvents
    STJ --> CloudEvents
    Core --> OTel
    Core --> Testing
    Generators -. "Emits GeneratedEventRegistry & AOT Converter Initializers" .-> Core
```

---

## 2. Core Architectural Tenets

1. **Native AOT & Trimming First**:
   - Zero runtime reflection in production code paths (`Assembly.GetTypes()` and `Type.MakeGenericType` are strictly eliminated).
   - Roslyn Incremental Generator (`EricksonLopez.Events.Generators`) pre-computes event descriptors and static registries at compile time.
   - Transparent Two-Path model: explicit `[RequiresUnreferencedCode]` annotations for fallback reflection paths ([ADR-021](../adr/adr-021-static-registry-aot-fallback.md)).
2. **Strict Layer Boundary Isolation**:
   - `EricksonLopez.Events.Contracts` depends strictly on the .NET BCL (0 external dependencies).
   - Core dispatchers are purely in-process; network broker mechanics are sovereignly owned by `EricksonLopez.Messaging` ([ADR-028](../adr/adr-028-events-vs-messaging-boundary.md)).
3. **Monotonic Identity & Zero Allocation**:
   - `EventId` is a 16-byte `readonly record struct` powered by native GUID Version 7 (`Guid.CreateVersion7()`).
   - High-order bits contain millisecond Unix timestamps, guaranteeing chronological sorting and eliminating B-Tree index fragmentation in databases ([ADR-003](../adr/adr-003-event-identity.md)).
   - `ISpanFormattable` and `IUtf8SpanFormattable` implementations provide zero-allocation formatting into stack-allocated memory.
4. **Domain Events vs. Integration Events**:
   - `IDomainEvent`: Expresses internal state transitions raised strictly within Aggregate Roots. Kept internal to bounded contexts.
   - `IIntegrationEvent`: Versioned, public contract decorated with `[EventName]`, `[EventVersion]`, and `[EventSource]` published to external services.
5. **Immutable Ambient Metadata**:
   - `EventMetadata` stores `CorrelationId`, `CausationId`, `TenantId`, and custom headers in a `FrozenDictionary<string, string>`, completely eliminating dynamic boxing.

---

## 3. Package Topology & Responsibilities

| Package | Layer | Responsibility | Allowed Dependencies |
| :--- | :---: | :--- | :--- |
| **`EricksonLopez.Events.Contracts`** | L0 | Pure event contracts, `EventId` (monotonic UUIDv7), `EventType`, `EventVersion`, `EventMetadata`, `EventEnvelope<T>`, `IEventTypeRegistry`. | .NET BCL only |
| **`EricksonLopez.Events`** | L1 | In-memory `EventBus`, middleware pipeline, execution strategies, error handling policies (`[TypeForwardedTo]` shim for L0 envelope/registry types). | `Contracts`, `Microsoft.Extensions.*` |
| **`EricksonLopez.Events.Generators`** | Build | Roslyn Incremental Source Generator and analyzers (`ELE001`–`ELE007`). | `Microsoft.CodeAnalysis.CSharp` |
| **`EricksonLopez.Events.Serialization.SystemTextJson`** | L2 | Native AOT JSON converters for identifiers, metadata, typed `EventEnvelope<T>`, and polymorphic `IEventEnvelope`. | `Contracts` |
| **`EricksonLopez.Events.CloudEvents`** | L2 | Bidirectional mapping between `EventEnvelope<T>` and CNCF `CloudEvent<T>` v1.0.2. | `Contracts`, `Serialization.SystemTextJson` |
| **`EricksonLopez.Events.OpenTelemetry`** | L2 | Distributed tracing, metrics, and W3C `traceparent` propagation (`EventTraceContextPropagator`, `TraceContextPropagationMiddleware`). | `Events`, `OpenTelemetry.Api` |
| **`EricksonLopez.Events.Testing`** | Test | Public testing utilities, `FakeEventPublisher` (`IEventBus`), `TestEventHandler<T>`, `EventTestBuilder`. | `Events` |

---

## 4. In-Process EventBus & Execution Strategies

```mermaid
sequenceDiagram
    autonumber
    actor App as "Application Service"
    participant Bus as "EventBus"
    participant Pipe as "Middleware Pipeline"
    participant Strat as "IExecutionStrategy"
    participant H1 as "Handler 1"
    participant H2 as "Handler 2"
    participant Diag as "EventsDiagnostics (ActivitySource / Meter)"

    App->>Bus: "PublishAsync(event, ct)"
    Bus->>Diag: "Start Activity & Increment Counter"
    Bus->>Pipe: "Execute through Middlewares"
    Pipe->>Strat: "ExecuteAsync(handlers, event, ct)"
    alt "Sequential Mode"
        Strat->>H1: "HandleAsync(event, ct)"
        Strat->>H2: "HandleAsync(event, ct)"
    else "Parallel Mode"
        par "Concurrent Dispatch"
            Strat->>H1: "HandleAsync(event, ct)"
        and
            Strat->>H2: "HandleAsync(event, ct)"
        end
    end
    Strat-->>Pipe: "Completed"
    Pipe-->>Bus: "Pipeline Success"
    Bus->>Diag: "Complete Activity (Status: Ok)"
    Bus-->>App: "Completed ValueTask"
```

### Execution Strategy Configurations
1. **`EventExecutionMode.Sequential`**:
   - Executes handlers in deterministic order.
   - Respects `ErrorHandlingPolicy.FailFast` (immediate abort on first exception) or `ErrorHandlingPolicy.AggregateAndContinue` (captures all exceptions and throws `EventDispatchException`).
2. **`EventExecutionMode.Parallel`**:
   - Executes all handlers concurrently using `Task.WhenAll`.
   - Aggregates any encountered exceptions into `EventDispatchException`.

---

## 5. Clean Architecture Integration Flow

```mermaid
flowchart TD
    subgraph Domain["Domain Layer (L0)"]
        Aggregate["Order Aggregate"]
        DomainEvent["OrderCreatedDomainEvent (IDomainEvent)"]
        Aggregate -->|"Raises"| DomainEvent
    end

    subgraph Application["Application Layer (L1)"]
        AppService["OrderAppService"]
        IntegEvent["OrderPlacedIntegrationEvent (IIntegrationEvent)"]
        Envelope["EventEnvelope&lt;OrderPlacedIntegrationEvent&gt;"]
        Bus["IEventBus / IEventPublisher"]

        DomainEvent -->|"Mapped to"| IntegEvent
        IntegEvent -->|"Wrapped in"| Envelope
        AppService -->|"Publishes via"| Bus
    end

    subgraph Infrastructure["Infrastructure Layer (L2)"]
        CloudEvents["CloudEvents Adapter (EricksonLopez.Events.CloudEvents)"]
        STJConv["Native AOT Serialization (EricksonLopez.Events.Serialization.SystemTextJson)"]
        OTel["Distributed Tracing (EricksonLopez.Events.OpenTelemetry)"]

        Bus -->|"Transforms via"| CloudEvents
        Bus -->|"Serializes via"| STJConv
        Bus -->|"Instruments via"| OTel
    end
```

---

## 6. Roslyn Incremental Generator Architecture

`EricksonLopez.Events.Generators` analyzes all user-defined types implementing `IEvent`, `IDomainEvent`, or `IIntegrationEvent` at compile time:

```mermaid
flowchart LR
    Source["C# Source Code"] --> SyntaxProvider["IncrementalValuesProvider&lt;TypeDeclarationSyntax&gt;"]
    SyntaxProvider --> SemanticCheck["FQN Namespace Verification (EricksonLopez.Events.Contracts.IEvent)"]
    SemanticCheck --> Generator["EventIncrementalGenerator"]
    Generator --> SourceOutput["Emit: GeneratedEventRegistry.g.cs"]
    SourceOutput --> AOTApp["Zero-Reflection Native AOT Executable"]
```

Compile-time analyzers guarantee ecosystem rules before build completion:
- **`ELE001`**: Enforces deep immutability on event properties and fields across the inheritance hierarchy.
- **`ELE002`**: Validates positive version numbers ($\ge 1$) in `[EventVersion]`.
- **`ELE003`**: Validates non-empty event name strings in `[EventName]`.
- **`ELE004`**: Validates non-empty event source strings in `[EventSource]`.
- **`ELE005`**: Detects and prevents domain events (`IDomainEvent`) from leaking into `IIntegrationEvent` contracts (including generic collections, arrays, and tuples).
- **`ELE006`**: Flags mutable collection properties or interfaces (`List<T>`, `IList<T>`, `IDictionary<K, V>`, `ConcurrentDictionary<K, V>`) on event contracts.
- **`ELE007`**: Rejects value-type (`struct` / `record struct`) implementations of `IEventHandler<T>` or `IEnvelopeEventHandler<T>`.
