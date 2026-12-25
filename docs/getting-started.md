# Getting Started — EricksonLopez.Events

A practical 5-minute guide to start using **EricksonLopez.Events** in .NET applications.

---

## 1. Prerequisites & Package Selection

- **.NET SDK**: `10.0.100` or higher (pinned in [`global.json`](../global.json)). Runtime packages target `net10.0` (`LangVersion=14.0`, `ImplicitUsings=disable`, `Nullable=enable`).

Install packages according to your architectural layer:

| Layer / Scenario | Package | Purpose |
|---|---|---|
| **Domain Layer** | `EricksonLopez.Events.Contracts` | Zero-dependency `IEvent`, `IDomainEvent`, `IIntegrationEvent`, `EventEnvelope<T>`, `EventMetadata`, UUIDv7 IDs |
| **Application / Host** | `EricksonLopez.Events` | `EventBus`, `InMemoryEventPublisher`, `MiddlewarePipeline`, `IExecutionStrategy`, Microsoft DI extensions |
| **Compile-Time AOT & Rules** | `EricksonLopez.Events.Generators` | Roslyn `netstandard2.0` incremental source generator (`AddGeneratedEventHandlers`) and `ELE001`–`ELE007` analyzers |
| **JSON Wire Serialization** | `EricksonLopez.Events.Serialization.SystemTextJson` | NativeAOT converters for identifiers, `EventMetadata`, `EventEnvelope<T>`, and polymorphic `IEventEnvelope` |
| **CNCF Interoperability** | `EricksonLopez.Events.CloudEvents` | Bidirectional `CloudEvent<TData>` mapping and `CloudEventsJsonSerializerContext` |
| **Observability** | `EricksonLopez.Events.OpenTelemetry` | `ActivitySource`/`Meter` instrumentation and W3C `traceparent`/`tracestate`/`baggage` propagation |
| **Unit Testing** | `EricksonLopez.Events.Testing` | `FakeEventPublisher`, `TestEventHandler<T>`, and `EventTestBuilder` |

```bash
# In your Domain project
dotnet add package EricksonLopez.Events.Contracts

# In your Application / Host project (API or Console)
dotnet add package EricksonLopez.Events
dotnet add package EricksonLopez.Events.Generators
dotnet add package EricksonLopez.Events.Serialization.SystemTextJson
```

---

## 2. Define Your First Event

Create an immutable domain or integration event:

```csharp
using System;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace MyApp.Events;

[EventName("users.user-registered")]
[EventVersion(1)]
[EventSource("identity-service")]
public sealed record UserRegisteredEvent(
    EventId Id,
    string UserId,
    string Email,
    DateTimeOffset OccurredAt) : IEvent;
```

---

## 3. Create a Handler

Implement the `IEventHandler<TEvent>` interface:

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;

namespace MyApp.Handlers;

public sealed class SendWelcomeEmailHandler : IEventHandler<UserRegisteredEvent>
{
    public ValueTask HandleAsync(UserRegisteredEvent eventInstance, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"[Email] Sending welcome to: {eventInstance.Email} (ID: {eventInstance.UserId})");
        return ValueTask.CompletedTask;
    }
}
```

---

## 4. Configure Dependency Injection

Register the bus and handlers in `Program.cs`:

```csharp
using EricksonLopez.Events.Bus.Extensions;
using Microsoft.Extensions.DependencyInjection;
using MyApp.Events;
using MyApp.Handlers;

var services = new ServiceCollection();

// 1. Register the EventBus
services.AddEventBus();

// 2. Register the handler
services.AddEventHandler<UserRegisteredEvent, SendWelcomeEmailHandler>();

using var serviceProvider = services.BuildServiceProvider();
```

---

## 5. Publish an Event

Resolve `IEventBus` and dispatch the event:

```csharp
using System;
using System.Threading;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;
using MyApp.Events;

using var scope = serviceProvider.CreateScope();
var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

var evt = new UserRegisteredEvent(
    EventId.New(), // Monotonic RFC 9562 UUIDv7
    "usr_42",
    "developer@example.com",
    DateTimeOffset.UtcNow);

await bus.PublishAsync(evt, CancellationToken.None);
```

### Dependency Injection Lifetimes

| Service / Method | Default Lifetime | Notes |
|---|---|---|
| `EventBusOptions` / `IHandlerRegistry` | `Singleton` | Validated eagerly on `AddEventBus()` |
| `IEventBus` / `IEventPublisher` | `Scoped` | Carries per-scope `IServiceProvider` and ambient `EventContext` |
| `AddEventHandler<TEvent, THandler>()` | `Scoped` | Configurable via `ServiceLifetime` parameter |
| `AddGeneratedEventHandlers()` | `Scoped` | Emitted by `EricksonLopez.Events.Generators` (`v3.0.0+`) |
| `AddEventMiddleware<TMiddleware>()` | `Transient` | `Singleton` enforces field immutability / thread-safety guards |

---

## Next Steps
- Explore the [Official Cookbook](cookbook.md) for recipes and advanced patterns.
- Browse the [API Reference](api-reference.md) for all methods and data structures.
- Run the canonical [Showcase](showcase-guide.md) (`dotnet run --project samples/EricksonLopez.Events.Showcase -c Release -- --all`) to see all 12 levels (`00–11`) in action.
