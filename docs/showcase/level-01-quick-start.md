# Level 01 — Quick Start: First Event, Handler & DI Dispatch

> **Showcase Level 01** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level01_QuickStart.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level01_QuickStart.cs)

---

## 1. Overview

Demonstrates the minimal production setup: registering `AddEventBus()`, registering a typed handler via `AddEventHandler<TEvent, THandler>()`, resolving `IEventBus` inside an `IServiceScope`, and publishing an immutable integration event with monotonic UUIDv7 identity.

## 2. Executable Code

```csharp
using System;
using System.Collections.Immutable;
using System.Threading;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEventBus();
services.AddEventHandler<OrderPlacedIntegrationEvent, OrderEmailNotificationHandler>();

using ServiceProvider provider = services.BuildServiceProvider();
using IServiceScope scope = provider.CreateScope();

IEventBus bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

var orderPlaced = new OrderPlacedIntegrationEvent(
    Id: EventId.New(),
    OrderId: Guid.CreateVersion7(),
    CustomerId: Guid.CreateVersion7(),
    TotalAmount: 299.99m,
    Currency: "USD",
    LineItems: ImmutableArray.Create("SKU-KEYBOARD", "SKU-MOUSE"),
    OccurredAt: DateTimeOffset.UtcNow);

await bus.PublishAsync(orderPlaced, CancellationToken.None);
```
