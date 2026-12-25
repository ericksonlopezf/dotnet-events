# Level 05 — Execution Mechanics, Registries & Concurrency

> **Showcase Level 05** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level05_ExecutionAndConcurrency.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level05_ExecutionAndConcurrency.cs)

---

## 1. Overview

Demonstrates all `EventTypeRegistryBuilder.Register` overloads, all four `IEventTypeRegistry.TryGetDescriptor` overloads plus `GetAllDescriptors()`, bounded parallel execution (`EventExecutionMode.Parallel`, `HandlerScopePolicy.CreatePerHandler`, `MaxDegreeOfParallelism`), and cooperative `CancellationToken` abort behavior.

## 2. Key Patterns

```csharp
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

EventTypeRegistry registry = EventTypeRegistry.CreateBuilder()
    .Register(EventTypeDescriptor.For<OrderPlacedIntegrationEvent>(
        EventType.From("showcase.orders.order-placed"),
        EventVersion.V1,
        "ordering-service"))
    .Register<OrderShippedIntegrationEvent>()
    .Register<InventoryReservedIntegrationEvent>("showcase.inventory.stock-reserved", version: 2, source: "inventory-service")
    .Build();

services.AddEventBus(options =>
{
    options.ExecutionMode = EventExecutionMode.Parallel;
    options.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
    options.MaxDegreeOfParallelism = 2;
    options.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
});
```
