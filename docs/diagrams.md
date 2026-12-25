# Architecture Diagrams — EricksonLopez.Events

All diagrams are grounded in the Phase 1 AST public API surface and synchronized with the canonical executable showcase at [`samples/EricksonLopez.Events.Showcase`](../samples/EricksonLopez.Events.Showcase/EricksonLopez.Events.Showcase.csproj).

---

## 1. Package Dependency Graph

```mermaid
flowchart TD
    Contracts["EricksonLopez.Events.Contracts (IEvent, IDomainEvent, IIntegrationEvent, Envelopes, Metadata, Identifiers, Registries)"]
    Core["EricksonLopez.Events (EventBus, MiddlewarePipeline, IExecutionStrategy, Diagnostics, InMemoryEventPublisher)"]
    CloudEvents["EricksonLopez.Events.CloudEvents (CloudEvent&lt;TData&gt;, ToCloudEvent, ToEventEnvelope, CloudEventsJsonSerializerContext)"]
    OTel["EricksonLopez.Events.OpenTelemetry (AddEventsInstrumentation, AddEventsTracePropagation, EventTraceContextPropagator)"]
    STJ["EricksonLopez.Events.Serialization.SystemTextJson (AddEventsConverters, CreateDefaultOptions, PolymorphicEventEnvelopeJsonConverter)"]
    Testing["EricksonLopez.Events.Testing (FakeEventPublisher, TestEventHandler&lt;T&gt;, EventTestBuilder)"]
    Generators["EricksonLopez.Events.Generators (EventIncrementalGenerator, ELE001-ELE007)"]

    Core --> Contracts
    CloudEvents --> Contracts
    CloudEvents --> STJ
    STJ --> Contracts
    OTel --> Core
    Testing --> Core
    Generators -. "Compile-Time Analysis" .-> Contracts
    Generators -. "Compile-Time Codegen" .-> Core
```

---

## 2. End-to-End Event Dispatch Lifecycle

```mermaid
sequenceDiagram
    autonumber
    actor Caller as "Application Service / Aggregate"
    participant Bus as "IEventBus (EventBus)"
    participant Diag as "EventBusDiagnostics"
    participant Ctx as "EventContext (AsyncLocal)"
    participant Pipe as "MiddlewarePipeline"
    participant Strat as "IExecutionStrategy"
    participant Scope as "IServiceScope"
    participant Handler as "IEventHandler<T>"

    Caller->>Bus: "PublishAsync<TEvent>(eventInstance, ct)"
    Bus->>Bus: "Check MaxReentrancyDepth and MaxTotalCascadeDispatches"
    Bus->>Diag: "StartPublishActivity<TEvent>(eventInstance)"
    activate Diag
    Bus->>Ctx: "SetCurrent(envelope)"
    activate Ctx
    Bus->>Pipe: "Build pipeline from IEventMiddleware[]"
    activate Pipe
    Pipe->>Strat: "ExecuteAsync<TEvent>(handlers, eventInstance, sp, options, ct)"
    activate Strat

    alt "ExecutionMode == Sequential"
        loop "Each Handler"
            Strat->>Scope: "CreateScope() when CreatePerHandler"
            Scope->>Handler: "HandleAsync(eventInstance, ct)"
            Handler-->>Strat: "ValueTask completed"
        end
    else "ExecutionMode == Parallel"
        par "Concurrent Handler Tasks"
            Strat->>Scope: "CreateScope() per handler"
            Scope->>Handler: "HandleAsync(eventInstance, ct)"
        and
            Strat->>Scope: "CreateScope() per handler"
            Scope->>Handler: "HandleAsync(eventInstance, ct)"
        end
    end

    Strat-->>Pipe: "Complete"
    deactivate Strat
    Pipe-->>Bus: "Complete"
    deactivate Pipe
    Bus->>Diag: "RecordPublish(eventType, elapsedMs, count, success)"
    Bus->>Ctx: "Dispose() restores previous envelope"
    deactivate Ctx
    deactivate Diag
    Bus-->>Caller: "ValueTask completed"
```

---

## 3. Middleware Pipeline Construction

```mermaid
flowchart LR
    subgraph Build["MiddlewarePipeline.Build&lt;TEvent&gt;(middlewares, terminal)"]
        direction LR
        M0["Middleware 1 (IEventMiddleware)"]
        M1["Middleware 2 (IEventMiddleware)"]
        M2["Middleware N (IEventMiddleware)"]
        T["Terminal (EventMiddlewareDelegate&lt;T&gt;)"]
        M0 -->|"InvokeAsync(evt, next, ct)"| M1
        M1 -->|"InvokeAsync(evt, next, ct)"| M2
        M2 -->|"InvokeAsync(evt, next, ct)"| T
    end

    Caller["EventBus.PublishAsync()"] --> M0
    T --> Strat["IExecutionStrategy.ExecuteAsync()"]
```

---

## 4. StaticEventTypeRegistry State Machine

```mermaid
stateDiagram-v2
    [*] --> Empty : "Initial state (EventTypeRegistry.Empty)"
    Empty --> Initialized : "SetCurrent() or TryInitialize()"
    Initialized --> Initialized : "SetCurrent(registry, allowOverride = true)"
    Initialized --> Empty : "Reset() when not frozen"
    Initialized --> Frozen : "Freeze()"
    Frozen --> Frozen : "IsFrozen == true"
    Initialized --> Error_AlreadyInit : "SetCurrent() with allowOverride = false"
    Frozen --> Error_Frozen : "SetCurrent() or Reset() when frozen"
```

---

## 5. Error Handling Policy Decision Tree

```mermaid
flowchart TD
    Dispatch["EventBus dispatches event to N handlers"]
    Dispatch --> H1["Handler 1 - OK"]
    Dispatch --> H2["Handler 2 - FAIL"]
    Dispatch --> H3["Handler 3 - OK"]
    H2 --> Policy{"ErrorHandlingPolicy?"}
    Policy -- "FailFast" --> FF["Stop immediately and rethrow first exception"]
    Policy -- "AggregateAndContinue" --> Agg["Continue remaining handlers and throw EventDispatchException"]
    FF --> FFResult["Caller catches original exception type"]
    Agg --> AggResult["Caller catches EventDispatchException with InnerExceptions"]
```

---

## 6. EventEnvelope to CloudEvent Roundtrip

```mermaid
flowchart LR
    subgraph Domain["In-Process Domain"]
        Event["IIntegrationEvent (TEvent)"]
        Meta["EventMetadata"]
        Envelope["EventEnvelope&lt;TEvent&gt;"]
    end
    subgraph CloudEventsSpec["CloudEvents v1.0.2 CNCF"]
        CE["CloudEvent&lt;TData&gt; (specversion 1.0)"]
    end
    subgraph Transport["Broker / HTTP"]
        JSON["UTF-8 JSON payload"]
    end
    Event --> Envelope
    Meta --> Envelope
    Envelope -->|"ToCloudEvent(defaultSource)"| CE
    CE -->|"ToEventEnvelope()"| Envelope
    CE -->|"AddCloudEventsJsonContext()"| JSON
    JSON --> CE
```
