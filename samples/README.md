# Samples and Showcase Directory — EricksonLopez.Events

This directory contains the canonical executable Showcase and specialized reference harnesses for **EricksonLopez.Events**.

---

## Available Projects

### 1. `EricksonLopez.Events.Showcase` (Canonical Reference Showcase — Levels 00 to 11)
Canonical executable specification covering 100% of all 7 `src/` packages (including `EricksonLopez.Events.Generators`, `CloudEvents`, `OpenTelemetry`, `Serialization.SystemTextJson`, and `Testing`):
- **`Levels/Level00_*.cs`..`Level11_*.cs`**: Progressive curriculum from Conceptual & Invariant Foundation (`Level 00`) through Comprehensive Public API Coverage Gate (`Level 11`).
- **`Support/`**: Clean Architecture domain/integration events, handlers, middlewares, custom `IExecutionStrategy`, custom `IEventExecutionTracker`, local `InMemoryOutboxStore`, and Native AOT `ShowcaseJsonContext`.
- **Dual-Mode Execution**: Interactive menu or autonomous CI verification (`--all` / `-a`).

```bash
# Run all 12 Showcase levels non-interactively
dotnet run --project samples/EricksonLopez.Events.Showcase -c Release -- --all
```

---

### 2. `ECommerce.Sample`
Multi-layer e-commerce DDD sample (`ECommerce.Domain`, `ECommerce.Application`, `ECommerce.Infrastructure`, `ECommerce.App`).

```bash
dotnet run --project samples/ECommerce.Sample/ECommerce.App -c Release
```

---

### 3. `NativeAotSample`
Standalone `<PublishAot>true</PublishAot>` & Trimming smoke test with `EricksonLopez.Events.Generators` and zero runtime reflection.

```bash
dotnet run --project samples/NativeAotSample -c Release
```
