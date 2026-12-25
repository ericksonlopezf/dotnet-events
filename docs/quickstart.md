# Quickstart — EricksonLopez.Events

Get started with **EricksonLopez.Events** in under 3 minutes. Build strongly typed in-process event pipelines with monotonic UUIDv7 identity, ambient metadata, and W3C OpenTelemetry trace propagation.

---

## 1. Installation

```bash
dotnet add package EricksonLopez.Events
dotnet add package EricksonLopez.Events.Contracts
```

---

## 2. Define an Immutable Event

Events implement `IEvent` (`IDomainEvent` for internal bounded-context facts or `IIntegrationEvent` for cross-service contracts):

```csharp
using System;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace InventoryApp.Orders;

public sealed record OrderShippedEvent(
    EventId Id,
    Guid OrderId,
    string TrackingNumber,
    DateTimeOffset OccurredAt) : IDomainEvent;
```

---

## 3. Implement an Event Handler

Create a reference-type handler implementing `IEventHandler<TEvent>` and returning `ValueTask`:

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;

namespace InventoryApp.Orders;

public sealed class OrderShippedEventHandler : IEventHandler<OrderShippedEvent>
{
    public ValueTask HandleAsync(OrderShippedEvent eventInstance, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Order {eventInstance.OrderId} shipped with tracking {eventInstance.TrackingNumber}.");
        return ValueTask.CompletedTask;
    }
}
```

---

## 4. Register and Publish via Dependency Injection

```csharp
using System;
using System.Threading;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using InventoryApp.Orders;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEventBus();
services.AddEventHandler<OrderShippedEvent, OrderShippedEventHandler>();

using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();
var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

var evt = new OrderShippedEvent(EventId.New(), Guid.NewGuid(), "TRK-98234", DateTimeOffset.UtcNow);
await bus.PublishAsync(evt, CancellationToken.None);
```
