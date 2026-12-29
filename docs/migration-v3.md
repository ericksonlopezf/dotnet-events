# Migration Guide — `EricksonLopez.Events` v2.0.0 to v3.0.0

This guide documents every breaking change between the published **v2.0.0** baseline on NuGet.org (`3e5fd64`) and the **v3.0.0** release candidate across target frameworks, strong-name assembly identity, binary CLR signatures, Roslyn analyzers/generators, runtime invariants, serialization, CloudEvents, and OpenTelemetry.

---

## 1. Pure `.NET 10 LTS` (`net10.0`) Target Framework Baseline (`BC-019`)

### What Changed
All runtime, serialization, CloudEvents, OpenTelemetry, and testing packages (`EricksonLopez.Events`, `EricksonLopez.Events.Contracts`, `EricksonLopez.Events.CloudEvents`, `EricksonLopez.Events.OpenTelemetry`, `EricksonLopez.Events.Serialization.SystemTextJson`, and `EricksonLopez.Events.Testing`) now target `net10.0` exclusively, retiring `net8.0` and `net9.0`. `EricksonLopez.Events.Generators` continues to target `netstandard2.0` (`Roslyn 5.9.0`).

### Migration
Update all consuming projects to `<TargetFramework>net10.0</TargetFramework>` before upgrading to `3.0.0`.

---

## 2. Strong-Name Assembly Identity & Binary Recompilation (`BC-020`, `BC-026`, `BC-027`, `BC-028`)

### What Changed
- **Strong-Name Signing (`BC-020`)**: All 7 assemblies are now strong-name signed with `EricksonLopez.snk` (`PublicSign=false`, Standard 2A, `PublicKeyToken=f3a287785b2818a1`) instead of unsigned (`PublicKeyToken=null`) in `2.0.0`.
- **`CloudEvent<TData>` (`BC-026`)**: Added optional `string? subject = null` to the constructor (replacing the 11-parameter `.ctor`), changed `ExtensionAttributes` from `{ get; init; }` to `{ get; set; }`, and added `SpecVersion` validation (`init` throws `JsonException` if `!= "1.0"`).
- **`CloudEventExtensions` (`BC-027`)**: Replaced the 3-parameter `ToCloudEvent<TEvent>` method with a 4-parameter overload adding `string? subject = null`, enforced strict CNCF v1.0.2 extension attribute normalization (`^[a-z0-9]{1,20}$`, non-reserved names), and renamed the preserved source CloudEvent ID header key in `ToEventEnvelope` from `"cloudevents.id"` to `CloudEventExtensions.OriginalCloudEventIdHeader` (`"originalceid"`).
- **`EventsJsonSerializerOptionsExtensions` (`BC-028`)**: Replaced `AddEventsConverters(JsonSerializerOptions)` and `CreateDefaultOptions()` with overloads accepting `IEventTypeRegistry? registry = null`.

### Migration
Recompile all downstream assemblies against `3.0.0`, replace `"cloudevents.id"` header lookups with `CloudEventExtensions.OriginalCloudEventIdHeader`, and ensure CloudEvents custom header names normalize to 1..20 lowercase alphanumeric characters:

```csharp
using System;
using System.Text.Json;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson;

JsonSerializerOptions options = new JsonSerializerOptions()
    .AddEventsConverters(StaticEventTypeRegistry.Current);

JsonSerializerOptions cloudOptions = new JsonSerializerOptions()
    .ConfigureForCloudEvents();

var envelope = cloudEvent.ToEventEnvelope();
string? originalCeId = envelope.Metadata.CustomHeaders.GetValueOrDefault(
    CloudEventExtensions.OriginalCloudEventIdHeader);
```

---

## 3. EventBus Runtime Guards, Scope Disposal & DI Safety (`BC-021`, `BC-022`, `BC-023`, `BC-024`)

### What Changed
- **Async Scope Disposal & Eager Bounds Validation (`BC-021`)**: `SequentialExecutionStrategy` and `ParallelExecutionStrategy` await `IAsyncDisposable.DisposeAsync()` on per-handler DI scopes; `InMemoryEventPublisher.MaxReentrancyDepth` throws `ArgumentOutOfRangeException` on `<= 0`; `EventBusOptions.Validate()` (called eagerly in `AddEventBus` and `EventBus` constructor) throws `InvalidOperationException` when `MaxReentrancyDepth <= 0`, `MaxTotalCascadeDispatches <= 0`, or `MaxDegreeOfParallelism < 0`.
- **Forbidden `Parallel` + `ReuseAmbientScope` (`BC-022`)**: `EventBusOptions.Validate()` and `ParallelExecutionStrategy.ExecuteAsync` throw `InvalidOperationException` when `ExecutionMode == EventExecutionMode.Parallel` is combined with `HandlerScopePolicy.ReuseAmbientScope`.
- **Single-Handler `AggregateAndContinue` Parity (`BC-023`)**: Under `ErrorHandlingPolicy.AggregateAndContinue`, `ParallelExecutionStrategy` wraps single-handler exceptions in `EventDispatchException` consistently with multi-handler and sequential execution.
- **Singleton Middleware Mutable-Collection Guard (`BC-024`)**: `AddEventMiddleware<T>(ServiceLifetime.Singleton)` throws `InvalidOperationException` if any `readonly` field holds an array, `StringBuilder`, or non-thread-safe mutable collection (`List<T>`, `Dictionary<K,V>`, `HashSet<T>`, etc.).

### Migration

```csharp
using System;
using System.Collections.Concurrent;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Extensions;
using Microsoft.Extensions.DependencyInjection;

services.AddEventBus(options =>
{
    options.ExecutionMode = EventExecutionMode.Parallel;
    options.ScopePolicy = HandlerScopePolicy.Auto; // ReuseAmbientScope is forbidden in Parallel mode
    options.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
    options.MaxReentrancyDepth = 10;
    options.MaxTotalCascadeDispatches = 1024;
});

// Use ConcurrentDictionary or Transient/Scoped lifetime for stateful middlewares
services.AddEventMiddleware<MetricsMiddleware>(ServiceLifetime.Singleton);
```

---

## 4. Fail-Closed Metadata & JSON Wire Validation (`BC-025`, `BC-029`)

### What Changed
- **`EventMetadata` Control Character & Header Cap Guards (`BC-025`)**: `EventMetadata.Source`, `ContentType`, and `CustomHeaders` reject ASCII control characters (and NUL `'\0'` in header values) with `ArgumentException`, and enforce `EventMetadata.MaxCustomHeaders` (`8192`) with `ArgumentOutOfRangeException`.
- **Fail-Closed JSON Deserialization (`BC-029`)**: `EventMetadataJsonConverter`, `EventVersionJsonConverter`, `EventEnvelopeJsonConverter<TEvent>`, and `CloudEvent<TData>.SpecVersion` throw `System.Text.Json.JsonException` on non-string `customHeaders` entries, empty header keys, >256 custom headers (`DefaultMaxCustomHeaders`), `EventVersion < 1`, or `specversion != "1.0"`.

### Migration
Catch `System.Text.Json.JsonException` at untrusted payload boundaries and sanitize header strings before constructing `EventMetadata`.

---

## 5. Roslyn Analyzer `ELE007`, Generator `Scoped` Default & OpenTelemetry Surface (`BC-030`, `BC-031`, `BC-032`)

### What Changed
- **Roslyn Analyzer `ELE007` (`BC-030`)**: `EventHandlerTypeAnalyzer` (`DiagnosticSeverity.Error`, enabled by default) fails compilation on any `struct` or `record struct` implementing `IEventHandler<T>` or `IEnvelopeEventHandler<T>`.
- **`AddGeneratedEventHandlers()` Default Lifetime (`BC-031`)**: `EventIncrementalGenerator` changed the default `lifetime` parameter of `AddGeneratedEventHandlers(...)` from `ServiceLifetime.Transient` to `ServiceLifetime.Scoped`.
- **`EricksonLopez.Events.OpenTelemetry` Dependency Surface (`BC-032`)**: Replaced the `OpenTelemetry` SDK dependency with `OpenTelemetry.Api` (`1.22.0`).

### Migration
Convert value-type handlers to `sealed class` / `sealed record`, pass `ServiceLifetime.Transient` explicitly if transient lifetime is required, and reference `OpenTelemetry` directly in host applications:

```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

services.AddGeneratedEventHandlers(ServiceLifetime.Transient);
services.AddEventsTracePropagation();
services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddEventsInstrumentation())
    .WithMetrics(metrics => metrics.AddEventsInstrumentation());

public sealed class OrderPlacedHandler : IEventHandler<OrderPlacedEvent>
{
    public ValueTask HandleAsync(OrderPlacedEvent @event, CancellationToken ct = default)
        => ValueTask.CompletedTask;
}
```
