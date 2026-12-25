# Level 11 — Comprehensive Public API Coverage Gate

> **Showcase Level 11** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level11_ComprehensiveApiCoverage.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level11_ComprehensiveApiCoverage.cs)

---

## 1. Overview

Dedicated API surface gate exercising every remaining overload, constructor, attribute helper, dictionary-key JSON converter, diagnostic hook, strategy invocation, and registry lifecycle operation to guarantee **100.00% AST and semantic coverage** (`0` uncovered public methods):
- `EventNameAttribute.AsEventType()`, `EventVersionAttribute.AsEventVersion()`, `EventSourceAttribute.Source`
- All `Parse` / `TryParse` (`string` and `ReadOnlySpan<char>`), `TryToGuid`, and explicit/implicit conversion operators
- `EventEnvelopeJsonConverterFactory.RegisterConverter<T>()`, `AddEventEnvelopeConverter<T>()`, and `ReadAsPropertyName` / `WriteAsPropertyName` across all 6 identifier converters
- Direct `EventBus`, `HandlerRegistrationToken`, `SequentialExecutionStrategy.ExecuteAsync`, `ParallelExecutionStrategy.ExecuteAsync`, `HandlerScopePolicy.ReuseAmbientScope`, `CausationDepthLimitMiddleware.InvokeAsync`, `TraceContextPropagationMiddleware.InvokeAsync`, and `EventContext.Clear()`
- `EventBusDiagnostics.TagRedactor`, `StartPublishActivity`, `RecordPublish`
- `StaticEventTypeRegistry.Reset()`, `Current`, `TryInitialize`, `GetDescriptor<T>()`, `GetEventType<T>()`, `GetVersion<T>()`, and `Freeze()`
