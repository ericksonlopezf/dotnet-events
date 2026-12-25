# Functional Map & Invariant Specification — EricksonLopez.Events

Comprehensive Archetype III (Async Messaging, Distributed Transactions & Sagas — L0 Foundation) functional map detailing real transitions, formal invariant axes, per-transition contracts, and Mermaid 12 architectural diagrams derived strictly from the Phase 1 AST inventory.

> Canonical showcase copy: [`docs/showcase/functional-map.md`](showcase/functional-map.md).

---

## 1. Archetype III Architectural Positioning

`EricksonLopez.Events` is the **L0 foundational event contract, envelope, identity, and in-process dispatch layer** for Archetype III systems (`EricksonLopez.Outbox`, `EricksonLopez.Inbox`, `EricksonLopez.Messaging`, `EricksonLopez.Webhooks`, `EricksonLopez.Processes`):

- **In-Scope Responsibility**: Immutable `IEvent` / `IDomainEvent` / `IIntegrationEvent` contracts, RFC 9562 monotonic UUIDv7 identity (`EventId`, `CorrelationId`, `CausationId`, `TenantId`), immutable `EventMetadata` and `EventEnvelope<TEvent>`, `EventContext` ambient `AsyncLocal` propagation, `IEventBus` (`EventBus`) and `InMemoryEventPublisher` in-process dispatch, `IEventTypeRegistry` / `StaticEventTypeRegistry`, Native AOT `System.Text.Json` converters, CNCF CloudEvents v1.0.2 bidirectional mapping, OpenTelemetry W3C `traceparent`/`tracestate`/`baggage` propagation, `EricksonLopez.Events.Testing` test doubles, and `EricksonLopez.Events.Generators` compile-time Roslyn generation (`ELE001`–`ELE007`).
- **Scope Boundary**: Durable relational outbox persistence belongs to `EricksonLopez.Outbox`, durable consumer deduplication belongs to `EricksonLopez.Inbox`, physical broker transport belongs to `EricksonLopez.Messaging`, and long-running saga orchestration belongs to `EricksonLopez.Processes`.

---

## 2. The Five Formal Invariant Axes

### Axis (a): Caller Preconditions
1. **Event Contract Immutability (`ELE001`, `ELE006`, `ELE007`)**: Every event implementing `IEvent` must expose `EventId Id` and `DateTimeOffset OccurredAt`, must not expose mutable public setters or non-`readonly` fields (`ELE001`), and should use immutable collections (`ELE006`). Handlers registered in DI must be reference types (`ELE007`).
2. **Identifier & Header Hygiene**: `EventType` rejects null/whitespace and ASCII control characters (`< 0x20` or `0x7F`); `CorrelationId`, `CausationId`, `TenantId`, `EventMetadata.Source`, `EventMetadata.ContentType`, and header keys/values reject ASCII control characters / NUL bytes (`\0`). `EventVersion` enforces `>= 1` (`ELE002`).
3. **Configuration Validity**: `EventBusOptions.Validate()` requires `MaxReentrancyDepth > 0`, `MaxTotalCascadeDispatches > 0`, `MaxDegreeOfParallelism >= 0`, and forbids `ExecutionMode == EventExecutionMode.Parallel` paired with `ScopePolicy == HandlerScopePolicy.ReuseAmbientScope`.
4. **Singleton Middleware Thread Safety**: `AddEventMiddleware<TMiddleware>(ServiceLifetime.Singleton)` rejects middleware types containing writable instance fields or mutable non-thread-safe collection fields (`List<T>`, `Dictionary<,>`, arrays, `StringBuilder`, etc.).
5. **AOT Readiness**: Serialization under Native AOT requires compile-time `[JsonSerializable]` registration via `JsonSerializerContext` (or `CloudEventsJsonSerializerContext`) and `EventEnvelopeJsonConverterFactory.RegisterConverter<TEvent>()` (auto-emitted by `EricksonLopez.Events.Generators`).

### Axis (b): Atomicity & Consistency Boundary
1. **Single-Process Boundary**: `EventBus` and `InMemoryEventPublisher` execute atomically within the current .NET process memory; they do **not** provide distributed two-phase commit across external databases and brokers.
2. **Atomic Packaging for Outbox Handoff**: `EventEnvelope.Create` / `EventEnvelope.Wrap` atomically binds `(Id, Type, Version, OccurredAt, Payload, Metadata)` into a deeply immutable `sealed record` (`FrozenDictionary` headers) before an application service persists the serialized `IEventEnvelope` into a transactional outbox (`EricksonLopez.Outbox`).
3. **Write-Once Global Type Registry**: `StaticEventTypeRegistry` protects against mid-flight registry poisoning via write-once `Current` / `TryInitialize` semantics and irreversible `Freeze()`.
4. **Scoped Handler Isolation**: Under `HandlerScopePolicy.Auto` (with `Parallel`) or `CreatePerHandler`, each handler invocation receives an isolated `IServiceScope` deterministically disposed (`DisposeAsync` when `IAsyncDisposable`) before dispatch completes.

### Axis (c): Failure Model
1. **Guard Exceptions on Contract Violation**: Null arguments (`ArgumentNullException`), invalid identifiers/versions (`ArgumentException`, `ArgumentOutOfRangeException`), invalid bus options or frozen registry mutations (`InvalidOperationException`), unregistered events when `ThrowOnUnregisteredEvent == true` (`EventTypeNotFoundException`), and malformed untrusted JSON (`JsonException`) fail closed immediately.
2. **Handler Failure Policies**:
   - `ErrorHandlingPolicy.FailFast`: Stops on the first handler exception and rethrows the original primary failure (canceling sibling parallel tasks via linked `CancellationTokenSource`).
   - `ErrorHandlingPolicy.AggregateAndContinue`: Executes all remaining handlers, collects all non-cancellation exceptions, and throws `EventDispatchException` (subclass of `AggregateException`) preserving `EventType` and `InnerExceptions`.
3. **Validation Boundary**: Custom `IEventMiddleware` validators signal payload rule violations with `EventValidationException`. Downstream domain layers using `EricksonLopez.Result` handle expected domain outcomes explicitly inside handlers without using exceptions for business control flow.

### Axis (d): Temporal Semantics
1. **Monotonic RFC 9562 UUIDv7 Ordering**: `EventId.New()` and `CorrelationId.New()` combine .NET 10 `Guid.CreateVersion7(timestamp)` with a lock-free `Interlocked.CompareExchange` 12-bit sub-millisecond counter (`0..4095`, overflowing smoothly to `lastMs + 1`). `TimeProvider` overloads enable deterministic clock injection in tests.
2. **Occurrence Timestamp Preservation**: `EventEnvelope<TEvent>` inherits `payload.OccurredAt` when `occurredAt == default`, and `CloudEventExtensions.ToCloudEvent` normalizes `Time` to UTC.
3. **Bounded Cascade Depth & Amplification**: `EventBus` bounds nested `AsyncLocal` recursion via `MaxReentrancyDepth` (default `10`) and exponential fan-out via `MaxTotalCascadeDispatches` (default `1024`). `CausationDepthLimitMiddleware` tracks cross-hop causality via `X-Causation-Depth` (`MaxDepth`, default `16`).
4. **Cooperative Cancellation**: `CancellationToken` flows through `IEventPublisher`, `MiddlewarePipeline`, `IExecutionStrategy`, `SemaphoreSlim` throttling, and `IEventHandler<TEvent>` / `IEnvelopeEventHandler<TEvent>`.

### Axis (e): Safety & Liveness Guarantees Under Concurrency
1. **Zero Data Races on Subscriptions & Lookups**: `InMemoryEventPublisher` uses copy-on-write arrays (`CopyOnWriteList`); `EventTypeRegistry` uses `FrozenDictionary`; `HandlerRegistry` uses `ConcurrentDictionary` with precompiled `HandlerInvoker<TEvent>` delegates (zero `MethodInfo.Invoke`).
2. **Ambient Context CAS Restoration**: `EventContext.SetCurrent` and `EventContext.SetExecutionTracker` restore previous `AsyncLocal` values via `Interlocked.Exchange` + `ReferenceEquals` checks on `Dispose()`, preventing cross-task context corruption.
3. **Idempotent Handler Retry Guard**: `EventContext.IsHandlerCompleted` / `MarkHandlerCompleted` backed by `IEventExecutionTracker` prevents duplicate handler execution for non-empty `EventId` values during transactional retries, while ignoring `EventId.Empty` to prevent cross-instance poisoning.
4. **Bounded Concurrency & DoS Protection**: `EventBusOptions.MaxDegreeOfParallelism` bounds concurrent handler tasks via `SemaphoreSlim`; `EventMetadataJsonConverter` bounds wire `customHeaders` via `DefaultMaxCustomHeaders` (`256`) / `EventMetadata.MaxCustomHeaders` (`8192`); `EventBusDiagnostics.TagRedactor` sanitizes sensitive telemetry tags before export.

---

## 3. End-to-End Archetype III Lifecycle & Diagrams

### 3.1. Package & Layer Topology

```mermaid
flowchart TD
    Contracts["EricksonLopez.Events.Contracts (L0 Pure Contracts and UUIDv7)"]
    Core["EricksonLopez.Events (EventBus, Middleware, Strategies, Registry)"]
    STJ["EricksonLopez.Events.Serialization.SystemTextJson (AOT Converters)"]
    Cloud["EricksonLopez.Events.CloudEvents (CNCF CloudEvents v1.0.2)"]
    OTel["EricksonLopez.Events.OpenTelemetry (W3C Trace Propagation and Metrics)"]
    Testing["EricksonLopez.Events.Testing (FakeEventPublisher, Spies, Builders)"]
    Generators["EricksonLopez.Events.Generators (Roslyn Generator and ELE001-ELE007)"]
    Outbox["EricksonLopez.Outbox and Inbox / Messaging (L3 Out-of-Scope Consumers)"]

    Core --> Contracts
    STJ --> Contracts
    Cloud --> Contracts
    Cloud --> STJ
    OTel --> Core
    Testing --> Core
    Generators -. "Compile-Time Analysis" .-> Contracts
    Generators -. "Compile-Time Codegen" .-> Core
    Outbox -. "Consumes Envelopes and Metadata" .-> Contracts
    Outbox -. "Consumes Polymorphic JSON" .-> STJ
```

### 3.2. Eight-Stage Archetype III Flow

```mermaid
flowchart LR
    S1["1. Command or Aggregate Entry (EventId.New)"]
    S2["2. Domain Processing (IDomainEvent to IIntegrationEvent)"]
    S3["3. Envelope Packaging (EventMetadataBuilder and EventEnvelope.Create)"]
    S4["4. In-Process Pipeline (EventBus, MiddlewarePipeline, CausationDepthLimit)"]
    S5["5. Wire Serialization (System.Text.Json AOT or ToCloudEvent)"]
    S6["6. Consumer Ingestion (PolymorphicEventEnvelopeJsonConverter or ToEventEnvelope)"]
    S7["7. Handler Execution and Idempotency (IExecutionStrategy and IEventExecutionTracker)"]
    S8["8. Telemetry Completion and Scope Disposal (EventContext.Dispose and Diagnostics)"]

    S1 --> S2 --> S3 --> S4 --> S5 --> S6 --> S7 --> S8
```

### 3.3. Runtime Sequence Interaction

```mermaid
sequenceDiagram
    autonumber
    actor Caller as "Application Service"
    participant Bus as "EventBus (IEventBus)"
    participant Ctx as "EventContext (AsyncLocal)"
    participant Diag as "EventBusDiagnostics"
    participant Pipe as "MiddlewarePipeline"
    participant Strat as "IExecutionStrategy"
    participant Scope as "IServiceScope"
    participant Handler as "IEventHandler<TEvent>"

    Caller->>Bus: "PublishEnvelopeAsync<TEvent>(envelope, ct)"
    Bus->>Bus: "Enforce MaxReentrancyDepth and MaxTotalCascadeDispatches"
    Bus->>Ctx: "SetCurrent(activeEnvelope) and SetExecutionTracker(tracker)"
    Bus->>Diag: "StartPublishActivity<TEvent>(eventInstance)"
    Bus->>Pipe: "Invoke composed IEventMiddleware chain"
    Pipe->>Strat: "ExecuteAsync<TEvent>(handlers, eventInstance, sp, options, ct)"
    alt "Parallel ExecutionMode"
        Strat->>Scope: "Create isolated IServiceScope per handler"
        Scope->>Handler: "Invoke HandlerInvoker<TEvent> (ValueTask)"
    else "Sequential ExecutionMode"
        Strat->>Handler: "Invoke handlers in registration order"
    end
    Strat-->>Pipe: "Complete or throw EventDispatchException"
    Pipe-->>Bus: "Unwind middleware scopes"
    Bus->>Diag: "RecordPublish(eventType, elapsedMs, count, success)"
    Bus->>Ctx: "Restore previous EventContext via Dispose()"
    Bus-->>Caller: "Complete ValueTask"
```

### 3.4. Registry & Dispatch State Machine

```mermaid
stateDiagram-v2
    [*] --> Uninitialized : "StaticEventTypeRegistry starts Empty"
    Uninitialized --> Initialized : "SetCurrent() or TryInitialize() or AddGeneratedEventHandlers()"
    Initialized --> Initialized : "SetCurrent(registry, allowOverride = true) or Reset()"
    Initialized --> Frozen : "StaticEventTypeRegistry.Freeze()"
    Frozen --> Frozen : "Read-only O(1) GetDescriptor<TEvent>()"

    state "EventBus Dispatch State" as Dispatch {
        [*] --> GuardCheck
        GuardCheck --> ActiveContext : "Depth and Cascade within limits"
        GuardCheck --> Faulted : "Depth or Cascade limit exceeded"
        ActiveContext --> MiddlewareChain : "EventContext.SetCurrent()"
        MiddlewareChain --> ExecutingHandlers : "IExecutionStrategy.ExecuteAsync()"
        ExecutingHandlers --> Completed : "All handlers succeeded"
        ExecutingHandlers --> AggregatedFailure : "AggregateAndContinue collected errors"
        ExecutingHandlers --> FastFailure : "FailFast aborted on first error"
        Completed --> Cleanup
        AggregatedFailure --> Cleanup
        FastFailure --> Cleanup
        Cleanup --> [*] : "Restore AsyncLocal and record metrics"
    }
```

---

## 4. Per-Transition Contracts

| Stage | Input Type | Responsible Component | Observable Mutation / Side Effect | Output Type |
|---|---|---|---|---|
| **1. Event Creation** | Domain parameters, `TimeProvider` | Aggregate / `EventId.New()` / `CorrelationId.New()` | Lock-free CAS increment on monotonic RFC 9562 UUIDv7 state | `IDomainEvent` / `IIntegrationEvent` |
| **2. Metadata & Envelope Packaging** | `TEvent`, `CorrelationId`, `CausationId`, `TenantId`, headers | `EventMetadataBuilder`, `EventEnvelope.Create<TEvent>()` | Freezes headers into `FrozenDictionary`; resolves `(Type, Version, Source)` from `StaticEventTypeRegistry` | `EventEnvelope<TEvent>` / `IEventEnvelope<TEvent>` |
| **3. Ambient Context & Trace Injection** | `IEventEnvelope<TEvent>`, `Activity.Current` | `EventContext.SetCurrent()`, `TraceContextPropagationMiddleware`, `EventTraceContextPropagator` | Pushes `AsyncLocal` envelope frame; injects W3C `traceparent`/`tracestate`/`baggage` headers | Disposable `EventContext` scope |
| **4. Middleware & Causality Guard** | `TEvent`, `IReadOnlyList<IEventMiddleware>` | `MiddlewarePipeline.Build<TEvent>()`, `CausationDepthLimitMiddleware` | Increments `AsyncLocal` depth; attaches `X-Causation-Depth`; rejects loops `>= MaxDepth` | `EventMiddlewareDelegate<TEvent>` |
| **5. Registry & Handler Resolution** | `Type` (`typeof(TEvent)`), `EventType`, `EventVersion` | `IEventTypeRegistry`, `IHandlerRegistry`, `HandlerRegistry` | Resolves cached `HandlerDescriptor[]` with zero reflection; checks `IsHandlerCompleted` | `IReadOnlyList<HandlerDescriptor>` |
| **6. Handler Execution & Scope Control** | `IReadOnlyList<HandlerDescriptor>`, `EventBusOptions`, `IServiceProvider` | `SequentialExecutionStrategy` / `ParallelExecutionStrategy` | Creates/disposes per-handler `IServiceScope` (if configured); invokes `HandlerInvoker<TEvent>`; marks completed | `ValueTask` or `EventDispatchException` |
| **7. Wire & CloudEvents Serialization** | `EventEnvelope<TEvent>` / `IEventEnvelope` | `EventEnvelopeJsonConverter<TEvent>`, `PolymorphicEventEnvelopeJsonConverter`, `CloudEventExtensions` | Emits AOT JSON or CNCF CloudEvent v1.0.2 (`specversion="1.0"`, normalized extensions); enforces header caps | UTF-8 JSON / `CloudEvent<TEvent>` |
| **8. Telemetry & Cleanup** | Elapsed ticks, handler count, outcome | `EventBusDiagnostics`, `EventsDiagnostics`, `EventContext` | Sanitizes tags via `TagRedactor`; emits `Activity` + `Meter` metrics; restores `AsyncLocal` state | Completed `ValueTask` |
