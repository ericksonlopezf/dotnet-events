# Level 04 — Advanced Pipelines, Envelope Handlers & Roslyn Generators

> **Showcase Level 04** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level04_PipelinesAndGenerators.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level04_PipelinesAndGenerators.cs)

---

## 1. Overview

Exercises compile-time code emitted by `EricksonLopez.Events.Generators` (`GeneratedEventRegistry.CreateRegistry()` and `services.AddGeneratedEventHandlers()`), explicit `AddEnvelopeEventHandler<TEvent, THandler>()`, `EventPublisherExtensions.PublishAsync` (`EventEnvelope<T>` and `IEventEnvelope<T>` overloads), middleware pipelines, polymorphic base event handlers (`AuditBaseEvent`), and compile-time `ELE001`–`ELE007` validation.

## 2. Key Patterns

```csharp
using System.Threading;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Generated;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

IEventTypeRegistry generatedRegistry = GeneratedEventRegistry.CreateRegistry();

var services = new ServiceCollection();
services.AddEventBus();
services.AddGeneratedEventHandlers(ServiceLifetime.Scoped);
services.AddEventMiddleware<LoggingEventMiddleware>(ServiceLifetime.Scoped);
services.AddEventMiddleware<TimingEventMiddleware>(ServiceLifetime.Scoped);
services.AddEventMiddleware<PayloadValidationMiddleware>(ServiceLifetime.Singleton);
```
