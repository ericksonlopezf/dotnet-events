# ADR-040: Source-Generated Native AOT Polymorphic Envelope Serialization & Normative CNCF CloudEvents v1.0.2 Conformance

| Metadata Field | Value |
|---|---|
| **Status** | Accepted (`Supersedes ADR-010, ADR-011, ADR-012 [partial], ADR-013 [partial], ADR-021, ADR-025, ADR-034`) |
| **Audit Commit SHA** | `f2d2690f05f5f40e9bc029c3c50e190b77f247e8` (`f2d2690`) |
| **Phase Reference** | `Phase 16 / Phase 17 / Phase 18 / Phase 24 / Phase 32` (Waves 0, 4 & 5) |
| **Scope Covered** | `Serialization.SystemTextJson`, `CloudEvents`, `Generators`, `AotSmokeTest`, `NativeAotSample` |
| **Epistemic Status** | `[FACT]` empirical Native AOT `NotSupportedException` & CNCF SDK `ArgumentException` proofs; AOT-safe solution |
| **Findings Addressed** | `EVENTS-AOT-001`..`003`, `EVENTS-STJ-001`..`003`, `EVENTS-CE-001`..`004`, `EVENTS-REG-001`, `EVENTS-SEC-002` |

---

## 1. Context & Verified Problem (`[FACT]`)

1. **Native AOT Crash Behind `[UnconditionalSuppressMessage]` (`EVENTS-AOT-001`, `EVENTS-AOT-003`)**: `EventEnvelopeJsonConverterFactory.CreateConverter` (`EventEnvelopeJsonConverterFactory.cs:L38-L51`) silences `IL2026` and `IL3050` over `typeof(EventEnvelopeJsonConverter<>).MakeGenericType(eventType)` + `Activator.CreateInstance`. In compiled `PublishAot=true` binaries (`AdversarialNativeAot.exe`), any value-type `readonly record struct` event lacks `__Canon` shared native code and **crashes at runtime with `System.NotSupportedException` despite `0` build warnings**. Meanwhile, omitting the converter in `JsonSerializerContext` (`NativeAotSample`) emits `"metadata":{}` wire-format drift.
2. **Absent Polymorphic `IEventEnvelope` Deserialization & Silent Token Coercion (`EVENTS-STJ-001`, `EVENTS-STJ-002`, `EVENTS-STJ-003`)**: `JsonSerializer.Deserialize<IEventEnvelope>` throws `NotSupportedException` (blocking Outbox/Broker consumers), malformed `"id"`, `"occurredAt"`, `"version": 0/-99`, and `"tenantId": 99999` are silently coerced or skipped (`TenantId.Empty`), and all 6 identifier converters lack `ReadAsPropertyName`/`WriteAsPropertyName`.
3. **CNCF CloudEvents v1.0.2 Non-Conformance (`EVENTS-CE-001`..`004`)**: `ToEventEnvelope` replaces valid non-UUID CloudEvents `id` values with `payload.Id` and injects `"cloudevents.id"`, whose `'.'` character crashes official `CloudNative.CloudEvents 2.8.0` (`ArgumentException`); `specversion: "2.0"` is accepted silently; `subject` and `data_base64` are absent; `ExtensionAttributes` is a mutable `Dictionary` breaking `record` value equality; and `ConfigureForCloudEvents()` leaks raw `EventId` struct properties on the wire.

---

## 2. Decision

1. **Eliminate All False `[UnconditionalSuppressMessage]` Attributes & Generate Closed AOT Converters**:
   - Remove `[UnconditionalSuppressMessage("IL2026"/"IL3050")]` from `EventEnvelopeJsonConverterFactory` and `StaticEventTypeRegistry.Cache<TEvent>`, annotating reflection fallbacks honestly with `[RequiresDynamicCode]` and `[RequiresUnreferencedCode]`.
   - Extend `EventIncrementalGenerator` (`EricksonLopez.Events.Generators`) to emit a zero-reflection `GeneratedEventJsonTypeResolver` mapping `(EventType, EventVersion)` $\leftrightarrow$ statically closed `EventEnvelopeJsonConverter<TEvent>` and `JsonSerializerContext.GetTypeInfo(typeof(TEvent))` delegates—working identically for both `class` and `readonly record struct` events under `PublishAot=true` with zero `"metadata":{}` wire drift!
2. **AOT-Safe Non-Generic Polymorphic `IEventEnvelope` Deserialization & Fail-Fast Wire Validation**:
   - Add `PolymorphicEventEnvelopeJsonConverter : JsonConverter<IEventEnvelope>` resolving `(type, version)` against `IEventTypeRegistry` (with collision rejection in `EventTypeRegistry` constructor, `EVENTS-REG-001`) and dispatching directly to the registered closed `EventEnvelopeJsonConverter<TEvent>`.
   - Enforce strict `JsonException` rejection on invalid `id`, `version < 1`, malformed `occurredAt`, whitespace `type`, non-string `tenantId`/`correlationId`/`causationId`, and header count `> MaxCustomHeaders` (`64` default, `EVENTS-SEC-002`), and override `ReadAsPropertyName`/`WriteAsPropertyName` on all 6 identifier converters.
3. **100% Normative CNCF CloudEvents v1.0.2 Redesign**:
   - Validate incoming `specversion == "1.0"` on deserialization (`JsonException` otherwise); add `string? Subject` and `byte[]? DataBase64`; permit nullable `TData? Data` and relative RFC 3986 `UriKind.RelativeOrAbsolute` `Source`.
   - Replace mutable `Dictionary<string, object?>? ExtensionAttributes` with `IReadOnlyDictionary<string, JsonElement>` + structural `Equals`/`GetHashCode`; enforce strict `^[a-z0-9]{1,20}$` extension attribute naming (preserving original non-UUID CloudEvents `id` in `"originalceid"` rather than illegal dotted `"cloudevents.id"`); register `AddEventsConverters()` automatically inside `ConfigureForCloudEvents()`; and parse `dataschema` version from the terminal `/v{N}` segment via `LastIndexOf`.

```mermaid
flowchart LR
    JSON["Incoming UTF-8 JSON (Outbox / Broker)"]
    POLY["PolymorphicEventEnvelopeJsonConverter (IEventEnvelope)"]
    REG["GeneratedEventRegistry + Closed Converter Map (0 Reflection)"]
    CONV["EventEnvelopeJsonConverter&lt;TEvent&gt; (Class or Struct AOT-Safe)"]

    JSON -->|"Strict Fail-Fast Token & Quota Check"| POLY
    POLY -->|"Lookup (EventType, EventVersion)"| REG
    REG -->|"Static Generic Dispatch (No MakeGenericType)"| CONV
```

---

## 3. Consequences

- **Positive**: Native AOT binaries support both `class` and `readonly record struct` event envelopes with zero runtime crashes and byte-identical JSON output; Outbox and Messaging libraries gain non-generic `IEventEnvelope` deserialization; silent multi-tenant/version wire corruption is eliminated; and bidirectional round-trips with official CNCF `CloudNative.CloudEvents` pass 100%.
- **Negative / Trade-Off**: Native AOT consumers not referencing `EricksonLopez.Events.Generators` will receive explicit compile-time `IL2026`/`IL3050` diagnostics guiding them to enable the Source Generator or register closed `EventEnvelopeJsonConverter<TEvent>` types in their `JsonSerializerContext`.
