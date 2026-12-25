# ADR-038: Pure L0 Contracts Layering & Binary-Compatible Relocation of `EventEnvelope<TEvent>`

| Metadata Field | Value |
|---|---|
| **Status** | Accepted (`Supersedes ADR-001, ADR-006 [partial], ADR-014, ADR-027 [partial]`; v3.0.0 relocated contracts without `[TypeForwardedTo]`) |
| **Audit Commit SHA** | `f2d2690f05f5f40e9bc029c3c50e190b77f247e8` (`f2d2690`) |
| **Phase Reference** | `Phase 03 / Phase 04 / Phase 10 / Phase 32` (Wave 1 Architectural Consolidation) |
| **Scope Covered** | `EricksonLopez.Events.Contracts`, `EricksonLopez.Events`, `Serialization.SystemTextJson`, `CloudEvents`, `Generators` |
| **Epistemic Status** | `[FACT]` problem verification; actionable `[TypeForwardedTo]` binary-compatible design |
| **Findings Addressed** | `EVENTS-ARCH-001`, `EVENTS-ARCH-002`, `EVENTS-ARCH-003`, `EVENTS-ENV-001`, `EVENTS-META-001`, `EVENTS-GEN-001` |

---

## 1. Context & Verified Problem (`[FACT]`)

1. **Concrete Envelope Trapped in L1 (`EVENTS-ARCH-002`)**: At commit `f2d2690`, `IEventEnvelope` and `IEventEnvelope<out TEvent>` reside in L0 `EricksonLopez.Events.Contracts`, whereas `public sealed record EventEnvelope<TEvent>` and `public static class EventEnvelope` reside in L1 `EricksonLopez.Events` (`src/EricksonLopez.Events/Envelopes/EventEnvelopeGeneric.cs:L23-L79`) solely because lines `64–69` invoke `StaticEventTypeRegistry`. Consequently, `EricksonLopez.Events.Serialization.SystemTextJson.csproj:L14`, `EricksonLopez.Events.CloudEvents.csproj:L14`, and application producers (`ECommerce.Application.csproj:L9`) are forced to depend on the entire L1 `EventBus` engine and its `Microsoft.Extensions.DependencyInjection.Abstractions` and `Logging.Abstractions` packages—contradicting seven repository architecture documents (`src/EricksonLopez.Events.Contracts/README.md:L28`, `docs/architecture/overview.md:L69`).
2. **Source Generator Breaks Pure L0 Domain Compilations (`EVENTS-GEN-001`)**: `EventIncrementalGenerator.cs:L207-L239` unconditionally emits `GeneratedEventRegistry.g.cs` referencing `EricksonLopez.Events.Registry.IEventTypeRegistry`, failing compilation (`CS0234`/`CS0246`) whenever a Clean Architecture Domain project references only `Events.Contracts` + `Events.Generators`.
3. **L0 Ambient State & Post-Construction Immutability Breaches (`EVENTS-ARCH-001`, `EVENTS-META-001`, `EVENTS-ENV-001`)**: `EventMetadata.WithHeader` (`EventMetadata.cs:L134-L140`) and C# `with` expressions bypass constructor validation on both `EventMetadata` and `EventEnvelope<TEvent>`, while `EventContext` (`EventContext.cs:L13-L117`) embeds mutable static `AsyncLocal` runtime state in L0 `Contracts`.

---

## 2. Options Considered

- **Option A — Status Quo (Keep `EventEnvelope<T>` in `EricksonLopez.Events`)**: Rejected. Perpetuates L1 bus/DI coupling across every serializer, CloudEvents adapter, Outbox store, and producer assembly.
- **Option B — Hard Breaking Move Without Type Forwarding**: Rejected for `v2.x` because existing compiled assemblies referencing `[EricksonLopez.Events]EricksonLopez.Events.Envelopes.EventEnvelope`1` would throw `TypeLoadException`.
- **Option C — Move `EventEnvelope<TEvent>` & `IEventTypeDescriptorProvider` to `Contracts` with `[assembly: TypeForwardedTo]` in `EricksonLopez.Events` (Selected)**: Preserves 100% binary and source compatibility in `v2.1.0` while decoupling L2 wire packages from L1 `EventBus`.

---

## 3. Decision

1. **Relocate `EventEnvelope<TEvent>` and `EventEnvelope` to `EricksonLopez.Events.Contracts` (`v2.1.0`)**:
   - Provide explicit L0 constructors `EventEnvelope<TEvent>(EventId id, EventType type, EventVersion version, DateTimeOffset occurredAt, TEvent payload, EventMetadata? metadata = null)` with hardened `init` property setters guarding `Payload` against `null`, `Type` against `IsEmpty`, and `Metadata.CustomHeaders` against non-frozen or case-sensitive dictionaries (`EVENTS-ENV-001`, `EVENTS-META-001`).
   - Place `[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(EricksonLopez.Events.Envelopes.EventEnvelope<>))]` and `[assembly: TypeForwardedTo(typeof(EricksonLopez.Events.Envelopes.EventEnvelope))]` inside `EricksonLopez.Events` if binary compatibility for `v2.0.0` assemblies is retained (note: v3.0.0 consolidated contracts directly in `EricksonLopez.Events.Contracts` without `[TypeForwardedTo]`, requiring consumer recompilation; binary type-forwarding remains isolated as a formal ABI decision).
2. **Decouple L2 Wire Adapters (`v2.1.0`)**:
   - Move minimal read-only `EventTypeDescriptor` and `IEventTypeRegistry` lookup contract to `EricksonLopez.Events.Contracts` so `Serialization.SystemTextJson` and `CloudEvents` change their `<ProjectReference>` from `EricksonLopez.Events` to `EricksonLopez.Events.Contracts`, dropping `Microsoft.Extensions.*` transitive dependencies.
3. **Compilation-Aware Source Generation (`v2.0.1`)**:
   - Guard `EventIncrementalGenerator` using `compilation.GetTypeByMetadataName(...)`: emit `GeneratedEventServiceCollectionExtensions.g.cs` only when `Microsoft.Extensions.DependencyInjection.IServiceCollection` and `EricksonLopez.Events.Bus.Registry.HandlerDescriptor` are referenced in the compilation.
4. **Ambient Context Deprecation Path (`v2.1.0 -> v3.0.0`)**:
   - Introduce injectable `IEventContextAccessor` in L1 `EricksonLopez.Events`, deprecate direct `IEventPublisher.PublishEnvelopeAsync` DIM ambient mutation and `IEventSubscriber` throwing DIMs in `v2.1.0`, and remove L0 static `AsyncLocal` state in `v3.0.0`.

```mermaid
flowchart TD
    L0["EricksonLopez.Events.Contracts (L0 - 0 External Dependencies)"]
    L1["EricksonLopez.Events (L1 - EventBus & DI Orchestration)"]
    GEN["EricksonLopez.Events.Generators (L1-Build - netstandard2.0)"]
    STJ["EricksonLopez.Events.Serialization.SystemTextJson (L2 - Contracts + STJ only)"]
    CE["EricksonLopez.Events.CloudEvents (L2 - Contracts + STJ only)"]
    OTEL["EricksonLopez.Events.OpenTelemetry (L2 - Contracts + OpenTelemetry.Api)"]

    L1 -->|"TypeForwardedTo(EventEnvelope<>)"| L0
    STJ --> L0
    CE --> L0
    CE --> STJ
    OTEL --> L0
    GEN -.->|"Compile-Time Conditional Emission"| L0
```

---

## 4. Consequences

- **Positive**: Pure Domain and wire-serialization services depend strictly on zero-dependency L0 `Contracts`; `PureDomainContractsOnly` compiles with `0` errors; `with` expressions can no longer violate `EventMetadata` or `EventEnvelope<T>` invariants; `v2.0.0` compiled binaries remain binary-compatible via `[TypeForwardedTo]`.
- **Negative / Trade-Off**: Consumers upgrading only `EricksonLopez.Events` must upgrade `EricksonLopez.Events.Contracts` in lockstep (`Version="[2.1.0, 3.0.0)"` range pinned in `.nuspec`).
