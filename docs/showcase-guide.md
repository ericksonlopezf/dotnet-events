# Progressive Showcase Guide (Levels 00 to 11)

This guide documents the canonical executable reference implementation in [`samples/EricksonLopez.Events.Showcase`](../samples/EricksonLopez.Events.Showcase/EricksonLopez.Events.Showcase.csproj), alongside specialized harnesses in `samples/ECommerce.Sample` and `samples/NativeAotSample`.

- [Public API AST Inventory](showcase/api-inventory.md)
- [Functional Map & Formal Invariants](showcase/functional-map.md)

---

## Showcase Project Structure

```text
samples/
├── EricksonLopez.Events.Showcase/
│   ├── Program.cs                  # Dual-mode CLI (--all / -a or interactive menu)
│   ├── ILevel.cs                   # Common level contract
│   ├── Support/                    # Events, handlers, middlewares, custom seams & AOT JsonSerializerContext
│   └── Levels/Level00..Level11.cs  # 12 progressive executable levels (100% AST coverage)
├── ECommerce.Sample/               # Multi-assembly Clean Architecture reference sample
└── NativeAotSample/                # Standalone <PublishAot>true</PublishAot> smoke test
```

---

## Progressive Levels Matrix

| Level | Name | Key Concepts | API Involved | Document |
|---|---|---|---|---|
| **00** | **Conceptual & Invariant Foundation** | DDD boundaries, RFC 9562 UUIDv7, zero mediator | `IEvent`, `IDomainEvent`, `EventEnvelope.Create` | [Level 00](showcase/level-00-conceptual-architecture.md) |
| **01** | **Quick Start** | Minimal DI wiring, first handler, publish | `AddEventBus`, `AddEventHandler`, `IEventBus` | [Level 01](showcase/level-01-quick-start.md) |
| **02** | **Configuration & AOT Serialization** | All `EventBusOptions`, builders, `ShowcaseJsonContext` | `EventBusOptions.Validate`, `EventMetadataBuilder`, `EventEnvelope.Wrap` | [Level 02](showcase/level-02-full-configuration.md) |
| **03** | **Real-World Domain Scenarios** | Aggregate roots, DI-free pub/sub, local outbox | `InMemoryEventPublisher`, `IEventSubscriber` | [Level 03](showcase/level-03-real-use-cases.md) |
| **04** | **Pipelines & Roslyn Generators** | Compile-time DI/registry, `IEnvelopeEventHandler<T>`, `ELE001`–`ELE007` | `AddGeneratedEventHandlers`, `AddEnvelopeEventHandler`, `GeneratedEventRegistry` | [Level 04](showcase/level-04-advanced-integration.md) |
| **05** | **Execution & Concurrency** | Parallelism, registries, cooperative cancellation | `EventExecutionMode.Parallel`, `IEventTypeRegistry`, `EventTypeRegistryBuilder` | [Level 05](showcase/level-05-processing.md) |
| **06** | **Fault Models & Recovery** | Error aggregation, fail-fast, cascade guards | `ErrorHandlingPolicy`, `EventDispatchException`, `CausationDepthLimitMiddleware` | [Level 06](showcase/level-06-error-handling.md) |
| **07** | **High-Throughput & Zero-Allocation** | `Span<char>`/`Span<byte>`, `TimeProvider`, struct events | `TryFormat`, `TryParse`, `TelemetryHeartbeatEvent` | [Level 07](showcase/level-07-scalability.md) |
| **08** | **Extensibility & Seams** | Custom strategy, execution tracker, middleware pipeline | `IExecutionStrategy`, `IEventExecutionTracker`, `MiddlewarePipeline.Build` | [Level 08](showcase/level-08-customization.md) |
| **09** | **Ecosystem Adapters** | CNCF CloudEvents v1.0.2, OpenTelemetry W3C, Testing DSL | `ToCloudEvent`, `AddEventsInstrumentation`, `FakeEventPublisher` | [Level 09](showcase/level-09-ecosystem-extensions.md) |
| **10** | **Enterprise Reference Architecture** | End-to-end Clean Architecture + polymorphic outbox | `EventMetadata.CreateChildFrom`, `PolymorphicEventEnvelopeJsonConverter` | [Level 10](showcase/level-10-enterprise-architecture.md) |
| **11** | **Comprehensive API Coverage** | Remaining overloads, property-name converters, registry freeze | `ReadAsPropertyName`, `WriteAsPropertyName`, `EventBusDiagnostics`, `Freeze` | [Level 11](showcase/level-11-comprehensive-coverage.md) |

---

## How to Run the Showcases

```bash
# Run the canonical Showcase (all 12 levels autonomously)
dotnet run --project samples/EricksonLopez.Events.Showcase -c Release -- --all

# Run the ECommerce multi-project sample
dotnet run --project samples/ECommerce.Sample/ECommerce.App -c Release

# Run the Native AOT smoke test
dotnet run --project samples/NativeAotSample -c Release
```
