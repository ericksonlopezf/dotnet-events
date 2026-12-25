# Level 09 — Official Satellite Packages & Ecosystem Adapters

> **Showcase Level 09** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level09_EcosystemAdapters.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level09_EcosystemAdapters.cs)

---

## 1. Overview

Exercises every satellite adapter package under `src/`:
- **`EricksonLopez.Events.CloudEvents`**: `ToCloudEvent` (`string` and `Uri` overloads), `ToEventEnvelope`, both `CloudEvent<TData>` constructors (`Subject`, `ExtensionAttributes`), `ConfigureForCloudEvents()`, `AddCloudEventsJsonContext()`, and `CloudEventsJsonSerializerContext.Default`.
- **`EricksonLopez.Events.OpenTelemetry`**: `Sdk.CreateTracerProviderBuilder().AddEventsInstrumentation()`, `Sdk.CreateMeterProviderBuilder().AddEventsInstrumentation()`, `services.AddEventsTracePropagation()`, `EventTraceContextPropagator.Inject` / `Extract`, `TraceContextPropagationMiddleware`, and `EventsDiagnostics`.
- **`EricksonLopez.Events.Testing`**: `FakeEventPublisher`, `TestEventHandler<TEvent>`, and `EventTestBuilder.For<TEvent>()`.

## 2. Key Patterns

```csharp
using System.Diagnostics;
using System.Text.Json;
using EricksonLopez.Events.CloudEvents;
using EricksonLopez.Events.CloudEvents.Serialization;
using EricksonLopez.Events.OpenTelemetry;
using EricksonLopez.Events.Testing;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

CloudEvent<OrderPlacedIntegrationEvent> ce = envelope.ToCloudEvent(
    defaultSource: "https://fallback.showcase.internal",
    schemaBaseUri: new Uri("https://schemas.showcase.internal/"),
    subject: $"orders/{orderEvt.OrderId}");

JsonSerializerOptions ceJsonOptions = new JsonSerializerOptions().AddCloudEventsJsonContext();

using TracerProvider tracerProvider = Sdk.CreateTracerProviderBuilder()
    .SetSampler(new AlwaysOnSampler())
    .AddEventsInstrumentation()
    .Build();
using MeterProvider meterProvider = Sdk.CreateMeterProviderBuilder()
    .AddEventsInstrumentation()
    .Build();
```
