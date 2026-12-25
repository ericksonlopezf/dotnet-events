# Level 06 — Fault Models, Error Handling & Cascade Guards

> **Showcase Level 06** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level06_FaultModelsAndRecovery.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level06_FaultModelsAndRecovery.cs)

---

## 1. Overview

Contrasts `ErrorHandlingPolicy.AggregateAndContinue` (collecting all handler errors into `EventDispatchException` while continuing sibling handlers) against `ErrorHandlingPolicy.FailFast`, verifies `ThrowOnUnregisteredEvent` (`EventTypeNotFoundException`), demonstrates `CausationDepthLimitMiddleware` and `MaxReentrancyDepth` cyclic cascade guards, and exercises all `EventDispatchException`, `EventTypeNotFoundException`, and `EventValidationException` constructors.

## 2. Key Patterns

```csharp
using System;
using System.Threading;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEventBus(opts =>
{
    opts.ExecutionMode = EventExecutionMode.Sequential;
    opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
});
services.AddEventHandler<PaymentAttemptedEvent, PaymentAuditHandler>();
services.AddEventHandler<PaymentAttemptedEvent, FailingPaymentHandler>();
services.AddEventHandler<PaymentAttemptedEvent, PaymentLedgerHandler>();

try
{
    await bus.PublishAsync(paymentEvt, CancellationToken.None);
}
catch (EventDispatchException ex)
{
    Console.WriteLine($"Aggregated {ex.InnerExceptions.Count} failures for {ex.EventType.Name}.");
}
```
