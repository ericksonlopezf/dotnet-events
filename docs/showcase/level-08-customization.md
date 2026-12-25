# Level 08 — Custom Extensibility & DI Seam Replacement

> **Showcase Level 08** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level08_ExtensibilityAndSeams.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level08_ExtensibilityAndSeams.cs)

---

## 1. Overview

Provides complete custom implementations of all core public extensibility interfaces: `IExecutionStrategy` (`VerboseSequentialExecutionStrategy`), `IEventExecutionTracker` (`InMemoryExecutionTracker` wired through `EventContext.SetExecutionTracker`), `IEventMiddleware` + `MiddlewarePipeline.Build<TEvent>()`, `IHandlerRegistry` (`HandlerRegistry`), and `IEventTypeRegistry` (`CustomEventTypeRegistry`).

## 2. Key Patterns

```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Showcase.Support;

var handlerRegistry = new HandlerRegistry();
var customStrategy = new VerboseSequentialExecutionStrategy();
await customStrategy.ExecuteAsync(
    handlerRegistry.GetHandlers(typeof(OrderPlacedIntegrationEvent)),
    evt,
    scope.ServiceProvider,
    new EventBusOptions(),
    CancellationToken.None);

var tracker = new InMemoryExecutionTracker();
using (EventContext.SetExecutionTracker(tracker))
{
    EventContext.MarkHandlerCompleted(evt.Id, typeof(OrderEmailNotificationHandler));
    bool done = EventContext.IsHandlerCompleted(evt.Id, typeof(OrderEmailNotificationHandler));
}
```
