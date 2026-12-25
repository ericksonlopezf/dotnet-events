# ADR-039: Unified `EventBus` Dispatch Engine, Strategy Contract Parity & W3C Distributed Telemetry

| Metadata Field | Value |
|---|---|
| **Status** | Accepted (`Supersedes ADR-008, ADR-009 [partial], ADR-017 [partial], ADR-019, ADR-032, ADR-033 [partial]`) |
| **Audit Commit SHA** | `f2d2690f05f5f40e9bc029c3c50e190b77f247e8` (`f2d2690`) |
| **Phase Reference** | `Phase 09 / Phase 12 / Phase 13 / Phase 14 / Phase 19 / Phase 32` (Waves 0, 1, 2 & 6) |
| **Scope Covered** | `EricksonLopez.Events` (`EventBus`, `InMemoryEventPublisher`, strategies, middlewares, diagnostics) & `Events.OpenTelemetry` |
| **Epistemic Status** | `[FACT]` empirical divergence & telemetry proof; deterministic unification architecture |
| **Findings Addressed** | `EVENTS-ARCH-004`, `EVENTS-ARCH-005`, `EVENTS-CTX-001`..`003`, `EVENTS-BUS-001`..`007`, `EVENTS-OTEL-001`..`003`, `EVENTS-PERF-002`, `EVENTS-SEC-003` |

---

## 1. Context & Verified Problem (`[FACT]`)

1. **Dual In-Process Buses with 9 Behavioral Divergences (`EVENTS-ARCH-004`, `EVENTS-BUS-007`)**: `EventBus` and `InMemoryEventPublisher` coexist in `EricksonLopez.Events` with incompatible middleware execution, error handling, idempotency tracking, DI scoping, duplicate-handler semantics (`CopyOnWriteList` `Array.IndexOf` dropping stateless record handlers), and diagnostic schemas.
2. **Broken Strategy & Context Contracts (`EVENTS-CTX-001`, `EVENTS-BUS-001`, `EVENTS-BUS-002`, `EVENTS-BUS-003`, `EVENTS-BUS-004`)**:
   - `PublishEnvelopeAsync` routes through `EventContext.Current` and `ReferenceEquals(GetPayload(), eventInstance)`, double-boxing `struct` events and overwriting custom envelope `Source`, `ContentType`, and `CausationId`.
   - `ParallelExecutionStrategy` throws raw handler exceptions when `handlers.Count == 1` (`L64`) vs `EventDispatchException` when `Count >= 2` (`L195`) under `AggregateAndContinue`, and masks root-cause internal `TaskCanceledException` timeouts under `FailFast` (`L189`).
   - `HandlerResolutionHelper` bypasses DI interface decorators and creates $O(N^2)$ zombie `IDisposable` handler instances; `Scoped` `EventBus` allocates `1,664 B` rebuilding `_pipelineCache` per scope even on `0` publishes.
3. **Incompatible Diagnostics & Missing W3C Propagation (`EVENTS-OTEL-001`, `EVENTS-OTEL-002`, `EVENTS-OTEL-003`, `EVENTS-ARCH-005`)**: `EventsDiagnostics` (`"EricksonLopez.Events"`) and `EventBusDiagnostics` (`"EricksonLopez.Events.Bus"`) emit incompatible tag/metric schemas, `EventBus.RecordException:L198` leaks unredacted secrets in `exception.message`, `EventsDiagnostics.StartPublishActivity:L52` allocates interpolated strings when OTel is disabled, and `0` lines of W3C `traceparent`/`tracestate`/`baggage` propagation exist despite `Events.OpenTelemetry` pulling the full `OpenTelemetry 1.19.0` SDK.

---

## 2. Decision

1. **Single Canonical Dispatch Engine (`EventBus`)**:
   - Extract a `Singleton` `EventBusPipelineEngine` holding `_pipelineCache` and stateless `SequentialExecutionStrategy` / `ParallelExecutionStrategy` instances so per-scope `EventBus` resolution allocates `< 32 B` (`EVENTS-BUS-004`).
   - Pass `IEventEnvelope<TEvent>` directly through an internal `PublishCoreAsync<TEvent>(IEventEnvelope<TEvent> envelope, CancellationToken ct)` pathway—eliminating `isSameEvent` and `GetPayload()` struct boxing (`EVENTS-CTX-001`).
   - Enforce `100%` exception parity between `Sequential` and `Parallel` across `Count == 1` and `Count >= 2` (`EVENTS-BUS-001`), preserve root handler `TaskCanceledException` timeouts by checking `oce.CancellationToken == siblingCancelCts.Token` (`EVENTS-BUS-002`), resolve handlers via factory/keyed descriptors supporting DI decorators in $O(N)$ (`EVENTS-BUS-003`), and bound total cascade dispatches via `EventBusOptions.MaxTotalCascadeDispatches = 256` (`EVENTS-SEC-003`).
   - Mark `InMemoryEventPublisher` `[Obsolete]` in `v2.1.0` (providing `EventBus.CreateStandalone(...)` for DI-free unit tests) and remove it in `v3.0.0`.
2. **Unified Zero-Overhead Diagnostics & W3C Context Propagation**:
   - Guard all activity creation with `if (!ActivitySource.HasListeners()) return null;` before string formatting (`EVENTS-PERF-002`), and route `exception.message` through `Volatile.Read(ref s_tagRedactor)` (`EVENTS-OTEL-003`).
   - Standardize on OpenTelemetry `messaging.*` semantic conventions under canonical source/meter `"EricksonLopez.Events"` (keeping `"EricksonLopez.Events.Bus"` aliased in `AddEventsInstrumentation()` throughout `v2.x`).
   - Downgrade `EricksonLopez.Events.OpenTelemetry` to `OpenTelemetry.Api` and implement `DistributedContextPropagator.Current` W3C `traceparent`, `tracestate`, and `baggage` injection into `EventMetadata` on publish and `ActivityLink` / parent `ActivityContext` extraction on consume (`EVENTS-OTEL-002`).

```mermaid
sequenceDiagram
    participant P as "Producer (PublishEnvelopeAsync)"
    participant B as "Scoped EventBus + Singleton PipelineEngine"
    participant W as "W3C DistributedContextPropagator"
    participant S as "ExecutionStrategy (Seq / Parallel)"
    participant H as "Decorated IEventHandler<T>"

    P->>B: PublishCoreAsync(IEventEnvelope<T> - zero struct boxing)
    B->>W: Inject traceparent / tracestate into EventMetadata (if listeners active)
    B->>S: ExecuteAsync(envelope, options, ct)
    S->>H: HandleAsync (O(N) DI resolution, 100% ErrorHandlingPolicy parity)
    H-->>S: ValueTask / Fault (redacted via TagRedactor)
```

---

## 3. Consequences

- **Positive**: Eliminates 9-way bus behavioral divergence, closes struct metadata corruption and `Parallel` single-handler exception bugs, restores DI decorator compatibility, cuts idle scope allocation from `1,664 B` to `< 32 B`, and delivers real W3C distributed trace continuity across Outbox/Broker hops without pulling the full `OpenTelemetry` SDK.
- **Negative / Trade-Off**: Callers catching raw exceptions from 1-handler `Parallel` `AggregateAndContinue` pipelines will now consistently receive `EventDispatchException` matching `Count >= 2` and `Sequential`.
