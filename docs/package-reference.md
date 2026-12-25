# Package Reference & Dependency Graph

---

## 1. Package Dependency Hierarchy

```mermaid
graph TD
    Contracts[EricksonLopez.Events.Contracts]
    Core[EricksonLopez.Events]
    CloudEvents[EricksonLopez.Events.CloudEvents]
    OpenTelemetry[EricksonLopez.Events.OpenTelemetry]
    Serialization[EricksonLopez.Events.Serialization.SystemTextJson]
    Generators[EricksonLopez.Events.Generators]
    Testing[EricksonLopez.Events.Testing]

    Core --> Contracts
    Serialization --> Contracts
    CloudEvents --> Contracts
    CloudEvents --> Serialization
    OpenTelemetry --> Core
    Testing --> Core
    Generators -.->|Compile-Time Analysis| Contracts
    Generators -.->|Compile-Time Codegen| Core
```

---

## 2. NuGet Package Inventory

| Package | Target Frameworks | Description | Direct Dependencies |
|---|---|---|---|
| [`EricksonLopez.Events`](https://www.nuget.org/packages/EricksonLopez.Events) | `net10.0` | In-process event bus, dispatch engine, pipeline middleware, DI extensions | `EricksonLopez.Events.Contracts`, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` |
| [`EricksonLopez.Events.Contracts`](https://www.nuget.org/packages/EricksonLopez.Events.Contracts) | `net10.0` | Core event interfaces (`IDomainEvent`, `IIntegrationEvent`, `IEvent`), `EventEnvelope<T>`, `IEventTypeRegistry` | None (BCL Only) |
| [`EricksonLopez.Events.CloudEvents`](https://www.nuget.org/packages/EricksonLopez.Events.CloudEvents) | `net10.0` | CNCF CloudEvents v1.0.2 schema conversion, bidirectional mapping, and `CloudEventsJsonSerializerContext` | `EricksonLopez.Events.Contracts`, `EricksonLopez.Events.Serialization.SystemTextJson` |
| [`EricksonLopez.Events.OpenTelemetry`](https://www.nuget.org/packages/EricksonLopez.Events.OpenTelemetry) | `net10.0` | W3C Activity tracing, metrics instrumentation, and `TraceContextPropagationMiddleware` | `EricksonLopez.Events`, `OpenTelemetry.Api` |
| [`EricksonLopez.Events.Serialization.SystemTextJson`](https://www.nuget.org/packages/EricksonLopez.Events.Serialization.SystemTextJson) | `net10.0` | Native AOT System.Text.Json converters and polymorphic `IEventEnvelope` serialization | `EricksonLopez.Events.Contracts` |
| [`EricksonLopez.Events.Generators`](https://www.nuget.org/packages/EricksonLopez.Events.Generators) | `netstandard2.0` | Roslyn incremental source generator and compile-time analyzers (`ELE001`–`ELE007`) | `Microsoft.CodeAnalysis.CSharp` (5.9.0), `Microsoft.CodeAnalysis.Analyzers` (5.9.0) |
| [`EricksonLopez.Events.Testing`](https://www.nuget.org/packages/EricksonLopez.Events.Testing) | `net10.0` | Test doubles (`FakeEventPublisher`, `TestEventHandler<T>`), `EventTestBuilder`, and fluent assertions | `EricksonLopez.Events` |

