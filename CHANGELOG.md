# Changelog

All notable changes to `EricksonLopez.Events` are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [3.0.0] - 2026-12-26
### Breaking Changes

- **BC-019: Pure `.NET 10 LTS` (`net10.0`) Target Framework Baseline (Removal of `net8.0` and `net9.0`)**
  - **Component**: `Directory.Build.props` (`Directory.Build.props:9`) and all 6 runtime/testing packages (`EricksonLopez.Events`, `EricksonLopez.Events.Contracts`, `EricksonLopez.Events.CloudEvents`, `EricksonLopez.Events.OpenTelemetry`, `EricksonLopez.Events.Serialization.SystemTextJson`, `EricksonLopez.Events.Testing`)
  - **Previous State**: Packages multi-targeted `net8.0;net9.0;net10.0` (with `EricksonLopez.Events.Generators` targeting `netstandard2.0`).
  - **Current State**: All runtime and testing packages target `net10.0` exclusively (`LangVersion=14.0`, `System.Threading.Lock`, BCL `Guid.CreateVersion7`); `net8.0` and `net9.0` TFMs are removed. `EricksonLopez.Events.Generators` retains `netstandard2.0`.
  - **Impact**: Projects targeting `net8.0` or `net9.0` fail NuGet restore (`NU1202`) when upgrading to `3.0.0`.
  - **Migration**: Upgrade consuming applications and libraries to `<TargetFramework>net10.0</TargetFramework>` before installing `3.0.0` (see [`docs/migration-v3.md`](docs/migration-v3.md)).
    ```xml
    <!-- Before -->
    <TargetFrameworks>net8.0;net9.0;net10.0</TargetFrameworks>

    <!-- After -->
    <TargetFramework>net10.0</TargetFramework>
    ```

- **BC-020: Strong-Name Assembly Identity Enforcement (`PublicKeyToken=f3a287785b2818a1`)**
  - **Component**: `Directory.Build.props` (`Directory.Build.props:28-32`)
  - **Previous State**: Published `2.0.0` NuGet assemblies were unsigned (`PublicKeyToken=null`).
  - **Current State**: All 7 assemblies are strong-name signed using `EricksonLopez.pub.snk` (`PublicKeyToken=f3a287785b2818a1`).
  - **Impact**: Pre-compiled binaries referencing `2.0.0` (`PublicKeyToken=null`) fail CLR assembly binding (`FileLoadException`) unless recompiled against `3.0.0`.
  - **Migration**: Recompile all referencing projects and libraries against `EricksonLopez.Events*` `3.0.0`.
    ```csharp
    // Before: Referenced unsigned 2.0.0 assembly identity (PublicKeyToken=null)
    using System.Reflection;
    AssemblyName name = typeof(EricksonLopez.Events.Contracts.IEvent).Assembly.GetName(); // PublicKeyToken = null

    // After: Recompile against strong-named 3.0.0 assembly identity (PublicKeyToken=f3a287785b2818a1)
    using System.Reflection;
    AssemblyName signedName = typeof(EricksonLopez.Events.Contracts.IEvent).Assembly.GetName();
    ```

- **BC-021: Asynchronous Scope Disposal and Eager Bounds Validation on `InMemoryEventPublisher` & `EventBusOptions`**
  - **Component**: `InMemoryEventPublisher.MaxReentrancyDepth`, `EventBusOptions.Validate()`, `SequentialExecutionStrategy`, `ParallelExecutionStrategy` (`src/EricksonLopez.Events/Dispatch/InMemoryEventPublisher.cs:39-51`)
  - **Previous State**: Handler DI scopes were disposed synchronously via `IDisposable.Dispose()`, `InMemoryEventPublisher.MaxReentrancyDepth` accepted `<= 0` without throwing in the setter, and `EventBusOptions.Validate()` did not validate `MaxTotalCascadeDispatches`.
  - **Current State**: Execution strategies await `IAsyncDisposable.DisposeAsync()`, `InMemoryEventPublisher.MaxReentrancyDepth` throws `ArgumentOutOfRangeException` on `<= 0`, and `EventBusOptions.Validate()` (invoked eagerly in `AddEventBus` and the `EventBus` constructor) throws `InvalidOperationException` when `MaxReentrancyDepth <= 0`, `MaxTotalCascadeDispatches <= 0`, or `MaxDegreeOfParallelism < 0`.
  - **Impact**: Scoped dependencies implementing only `IAsyncDisposable` are disposed asynchronously (failing if synchronous callers block on `PublishAsync`), and invalid bounds fail fast at startup/assignment.
  - **Migration**: Configure `MaxReentrancyDepth >= 1`, `MaxTotalCascadeDispatches >= 1`, and `MaxDegreeOfParallelism >= 0`, and always `await` publication calls.
    ```csharp
    // Before
    using EricksonLopez.Events.Dispatch;
    var publisher = new InMemoryEventPublisher { MaxReentrancyDepth = 0 };

    // After
    using System.Threading;
    using EricksonLopez.Events.Dispatch;
    var publisher = new InMemoryEventPublisher { MaxReentrancyDepth = 10 };
    await publisher.PublishAsync(domainEvent, CancellationToken.None);
    ```

- **BC-022: Prohibition of `HandlerScopePolicy.ReuseAmbientScope` with `EventExecutionMode.Parallel`**
  - **Component**: `ParallelExecutionStrategy.ExecuteAsync` and `EventBusOptions.Validate()` (`src/EricksonLopez.Events/Bus/Execution/ParallelExecutionStrategy.cs:53-58`)
  - **Previous State**: Combining `EventExecutionMode.Parallel` with `HandlerScopePolicy.ReuseAmbientScope` logged a warning and executed handlers concurrently against the shared ambient `IServiceProvider`.
  - **Current State**: Both `EventBusOptions.Validate()` and `ParallelExecutionStrategy.ExecuteAsync` throw `InvalidOperationException` forbidding `HandlerScopePolicy.ReuseAmbientScope` under `EventExecutionMode.Parallel`.
  - **Impact**: Applications configuring `ExecutionMode = EventExecutionMode.Parallel` alongside `ScopePolicy = HandlerScopePolicy.ReuseAmbientScope` throw `InvalidOperationException` at DI registration or dispatch time.
  - **Migration**: Use `HandlerScopePolicy.Auto` or `HandlerScopePolicy.CreatePerHandler` when executing handlers in parallel.
    ```csharp
    // Before
    using EricksonLopez.Events.Bus.Configuration;
    using EricksonLopez.Events.Bus.Extensions;
    services.AddEventBus(options =>
    {
        options.ExecutionMode = EventExecutionMode.Parallel;
        options.ScopePolicy = HandlerScopePolicy.ReuseAmbientScope;
    });

    // After
    using EricksonLopez.Events.Bus.Configuration;
    using EricksonLopez.Events.Bus.Extensions;
    services.AddEventBus(options =>
    {
        options.ExecutionMode = EventExecutionMode.Parallel;
        options.ScopePolicy = HandlerScopePolicy.Auto;
    });
    ```

- **BC-023: `ParallelExecutionStrategy` Single-Handler `AggregateAndContinue` Wraps Exceptions in `EventDispatchException`**
  - **Component**: `ParallelExecutionStrategy.ExecuteAsync` (`src/EricksonLopez.Events/Bus/Execution/ParallelExecutionStrategy.cs:108-111`)
  - **Previous State**: When `ErrorHandlingPolicy.AggregateAndContinue` was active with a single registered handler, `ParallelExecutionStrategy` rethrew the raw handler exception directly.
  - **Current State**: Wraps single-handler failures in `EventDispatchException(typeof(TEvent), new[] { ex })`, matching multi-handler and `SequentialExecutionStrategy` semantics.
  - **Impact**: Callers catching the raw exception type when only one handler is subscribed under `AggregateAndContinue` now observe `EventDispatchException`.
  - **Migration**: Catch `EventDispatchException` and inspect `ex.InnerExceptions` regardless of subscriber count.
    ```csharp
    // Before
    using System;
    try { await eventBus.PublishAsync(orderPlaced, cancellationToken); }
    catch (InvalidOperationException ex) { /* missed when wrapped in EventDispatchException */ }

    // After
    using EricksonLopez.Events.Bus.Exceptions;
    try { await eventBus.PublishAsync(orderPlaced, cancellationToken); }
    catch (EventDispatchException ex) { /* inspect ex.InnerExceptions */ }
    ```

- **BC-024: `AddEventMiddleware(..., ServiceLifetime.Singleton)` Rejects `readonly` Mutable Collection and Buffer Fields**
  - **Component**: `EventBusServiceCollectionExtensions.ValidateSingletonMiddlewareSafety` (`src/EricksonLopez.Events/Bus/Extensions/EventBusServiceCollectionExtensions.cs:334-340`)
  - **Previous State**: `AddEventMiddleware<TMiddleware>(ServiceLifetime.Singleton)` only rejected non-`readonly` instance fields, permitting `readonly` fields typed as arrays, `StringBuilder`, or mutable collections (`List<T>`, `Dictionary<TKey, TValue>`, `HashSet<T>`, `IList<T>`, `IDictionary<TKey, TValue>`).
  - **Current State**: Throws `InvalidOperationException` at DI registration when a `Singleton` middleware declares any `readonly` field holding an array, `StringBuilder`, or non-thread-safe mutable collection type.
  - **Impact**: Existing singleton middleware registrations containing `readonly` mutable collections fail fast with `InvalidOperationException` during startup.
  - **Migration**: Replace mutable collections with `ConcurrentDictionary<TKey, TValue>`, immutable collections, or `AsyncLocal<T>`, or register the middleware as `ServiceLifetime.Transient` / `ServiceLifetime.Scoped`.
    ```csharp
    // Before: Singleton middleware with readonly List<string> field
    using System.Collections.Generic;
    using EricksonLopez.Events.Bus.Extensions;
    using Microsoft.Extensions.DependencyInjection;
    services.AddEventMiddleware<AuditTrailMiddleware>(ServiceLifetime.Singleton);

    // After: Register as Scoped/Transient or use ConcurrentDictionary / AsyncLocal<T>
    using EricksonLopez.Events.Bus.Extensions;
    using Microsoft.Extensions.DependencyInjection;
    services.AddEventMiddleware<AuditTrailMiddleware>(ServiceLifetime.Scoped);
    ```

- **BC-025: `EventMetadata` Rejects ASCII Control Characters and Caps `CustomHeaders` at `8192`**
  - **Component**: `EventMetadata` (`src/EricksonLopez.Events.Contracts/Metadata/EventMetadata.cs:31-101`)
  - **Previous State**: `EventMetadata.Source`, `ContentType`, and `CustomHeaders` accepted ASCII control characters and unbounded header counts.
  - **Current State**: Throws `ArgumentException` when `Source`, `ContentType`, or custom header keys contain ASCII control characters or header values contain NUL (`'\0'`), and throws `ArgumentOutOfRangeException` when `CustomHeaders.Count > EventMetadata.MaxCustomHeaders` (`8192`).
  - **Impact**: Envelopes constructed with control characters in header/source metadata or more than 8192 headers now fail fast with `ArgumentException` or `ArgumentOutOfRangeException`.
  - **Migration**: Strip control characters from metadata strings and enforce header count limits before constructing `EventMetadata`.
    ```csharp
    // Before
    using EricksonLopez.Events.Metadata;
    var metadata = EventMetadata.Create(source: "orders\r\nservice");

    // After
    using EricksonLopez.Events.Metadata;
    var metadata = EventMetadata.Create(source: "orders-service");
    ```

- **BC-026: `CloudEvent<TData>` Binary Constructor Expansion and `ExtensionAttributes` Setter Change (`CP0002`)**
  - **Component**: `CloudEvent<TData>` (`src/EricksonLopez.Events.CloudEvents/CloudEvent.cs:118-205`)
  - **Previous State**: Exposed an 11-parameter constructor without `subject`, declared `ExtensionAttributes` as `{ get; init; }`, and exposed `SpecVersion` as `{ get; }` only.
  - **Current State**: Replaced the 11-parameter `.ctor` with a 12-parameter constructor adding `string? subject = null`, changed `ExtensionAttributes` to `{ get; set; }`, and added an `init` accessor on `SpecVersion` throwing `JsonException` for any value other than `"1.0"`.
  - **Impact**: Pre-compiled `2.0.0` assemblies calling the 11-parameter constructor throw `MissingMethodException`, and payloads with non-`"1.0"` `specversion` throw `JsonException`.
  - **Migration**: Recompile consumers against `3.0.0` and ensure `SpecVersion` equals `"1.0"`.
    ```csharp
    // Before: Compiled against 11-parameter CloudEvent<TData> constructor
    using System;
    using EricksonLopez.Events.CloudEvents;
    var ce = new CloudEvent<OrderPlaced>("id-1", new Uri("https://orders.dev"), "orders.placed", evt, null, null, null, null, null, null, null);

    // After: Recompile against 3.0.0 (optional subject parameter supported)
    using System;
    using EricksonLopez.Events.CloudEvents;
    var ce = new CloudEvent<OrderPlaced>("id-1", new Uri("https://orders.dev"), "orders.placed", evt, subject: "order-123");
    ```

- **BC-027: `CloudEventExtensions` Binary Signature Expansion, Strict Normalization, and `OriginalCloudEventIdHeader` Key Rename**
  - **Component**: `CloudEventExtensions` (`src/EricksonLopez.Events.CloudEvents/CloudEventExtensions.cs:78-205`)
  - **Previous State**: `ToCloudEvent<TEvent>` had 3 parameters without `subject`, stripped hyphens without rejecting invalid characters or >20-character extension names, and `ToEventEnvelope` stored non-GUID source CloudEvent IDs under `"cloudevents.id"`.
  - **Current State**: Replaced the 3-parameter `ToCloudEvent<TEvent>` signature with a 4-parameter overload adding `string? subject = null` (`MissingMethodException` for un-recompiled binaries), throws `InvalidOperationException` for invalid/reserved/>20-char extension attribute names, and stores original CloudEvent IDs under `CloudEventExtensions.OriginalCloudEventIdHeader` (`"originalceid"`).
  - **Impact**: Pre-compiled `2.0.0` callers of `ToCloudEvent` throw `MissingMethodException`, non-conforming custom header names throw `InvalidOperationException`, and lookups for `CustomHeaders["cloudevents.id"]` fail to find the preserved ID.
  - **Migration**: Recompile against `3.0.0`, use `CloudEventExtensions.OriginalCloudEventIdHeader` when reading preserved IDs, and ensure custom header keys normalize to `^[a-z0-9]{1,20}$`.
    ```csharp
    // Before
    using EricksonLopez.Events.CloudEvents;
    var envelope = cloudEvent.ToEventEnvelope();
    string? ceId = envelope.Metadata.CustomHeaders.GetValueOrDefault("cloudevents.id");

    // After
    using System.Collections.Generic;
    using EricksonLopez.Events.CloudEvents;
    var envelope = cloudEvent.ToEventEnvelope();
    string? ceId = envelope.Metadata.CustomHeaders.GetValueOrDefault(CloudEventExtensions.OriginalCloudEventIdHeader);
    ```

- **BC-028: `EventsJsonSerializerOptionsExtensions` Binary Signature Expansion (`CP0002`)**
  - **Component**: `EventsJsonSerializerOptionsExtensions` (`src/EricksonLopez.Events.Serialization.SystemTextJson/EventsJsonSerializerOptionsExtensions.cs:28-95`)
  - **Previous State**: `AddEventsConverters(JsonSerializerOptions)` and `CreateDefaultOptions()` had 1 and 0 parameters respectively.
  - **Current State**: Replaced with `AddEventsConverters(JsonSerializerOptions, IEventTypeRegistry? registry = null)` and `CreateDefaultOptions(IEventTypeRegistry? registry = null)` without preserving the parameterless/1-parameter binary signatures.
  - **Impact**: Pre-compiled `2.0.0` assemblies calling `AddEventsConverters(options)` or `CreateDefaultOptions()` without recompilation throw `MissingMethodException`.
  - **Migration**: Recompile consumer assemblies against `3.0.0` and optionally supply an `IEventTypeRegistry` for polymorphic `IEventEnvelope` deserialization.
    ```csharp
    // Before: Binary bound to 2.0.0 1-parameter AddEventsConverters(options)
    using System.Text.Json;
    using EricksonLopez.Events.Serialization.SystemTextJson;
    JsonSerializerOptions options = new JsonSerializerOptions().AddEventsConverters();

    // After: Recompile against 3.0.0 (optional registry parameter)
    using System.Text.Json;
    using EricksonLopez.Events.Registry;
    using EricksonLopez.Events.Serialization.SystemTextJson;
    JsonSerializerOptions options = new JsonSerializerOptions().AddEventsConverters(StaticEventTypeRegistry.Current);
    ```

- **BC-029: Fail-Closed `JsonException` Wire Validation and `DefaultMaxCustomHeaders` (`256`) Limit**
  - **Component**: `EventMetadataJsonConverter`, `EventVersionJsonConverter`, `EventEnvelopeJsonConverter<TEvent>` (`src/EricksonLopez.Events.Serialization.SystemTextJson/Converters/EventMetadataJsonConverter.cs:19-160`)
  - **Previous State**: Non-string `customHeaders` entries, excessive headers, empty header keys, or invalid `EventVersion` tokens could throw `InvalidOperationException` or pass unchecked.
  - **Current State**: Throws `System.Text.Json.JsonException` when `customHeaders` contains non-string values, empty/whitespace keys, or more than `DefaultMaxCustomHeaders` (`256`) entries, as well as for `EventVersion < 1` or malformed envelope tokens.
  - **Impact**: Callers catching `InvalidOperationException` around `JsonSerializer.Deserialize` or sending >256 custom headers now observe `JsonException`.
  - **Migration**: Catch `System.Text.Json.JsonException` at untrusted JSON boundaries and configure `new EventMetadataJsonConverter(maxCustomHeaders)` explicitly if a limit above 256 (up to 8192) is required.
    ```csharp
    // Before
    using System;
    using System.Text.Json;
    using EricksonLopez.Events.Metadata;
    try { JsonSerializer.Deserialize<EventMetadata>(json, options); }
    catch (InvalidOperationException) { /* missed JsonException */ }

    // After
    using System.Text.Json;
    using EricksonLopez.Events.Metadata;
    try { JsonSerializer.Deserialize<EventMetadata>(json, options); }
    catch (JsonException) { /* reject malformed or oversized wire metadata */ }
    ```

- **BC-030: Roslyn Analyzer `ELE007` Rejects Value-Type (`struct` / `record struct`) Event Handlers**
  - **Component**: `EventHandlerTypeAnalyzer` (`src/EricksonLopez.Events.Generators/Analyzers/EventHandlerTypeAnalyzer.cs:20-67`)
  - **Previous State**: `struct` and `record struct` types implementing `IEventHandler<TEvent>` or `IEnvelopeEventHandler<TEvent>` compiled without diagnostic errors.
  - **Current State**: Enabled-by-default Roslyn analyzer `ELE007` emits `DiagnosticSeverity.Error` rejecting any value-type handler implementing `IEventHandler<T>` or `IEnvelopeEventHandler<T>`.
  - **Impact**: Projects referencing `EricksonLopez.Events.Generators` fail compilation with `ELE007` if any event handler is declared as a `struct` or `record struct`.
  - **Migration**: Convert value-type event handlers to `sealed class` or `sealed record` reference types.
    ```csharp
    // Before: Value-type handler triggers ELE007 compile error
    using System.Threading;
    using System.Threading.Tasks;
    using EricksonLopez.Events.Contracts;
    public readonly record struct OrderHandler : IEventHandler<OrderPlaced>
    {
        public ValueTask HandleAsync(OrderPlaced @event, CancellationToken ct = default) => ValueTask.CompletedTask;
    }

    // After: Declare event handlers as reference types
    using System.Threading;
    using System.Threading.Tasks;
    using EricksonLopez.Events.Contracts;
    public sealed class OrderHandler : IEventHandler<OrderPlaced>
    {
        public ValueTask HandleAsync(OrderPlaced @event, CancellationToken ct = default) => ValueTask.CompletedTask;
    }
    ```

- **BC-031: `AddGeneratedEventHandlers()` Default `ServiceLifetime` Changed from `Transient` to `Scoped`**
  - **Component**: `EventIncrementalGenerator` (`src/EricksonLopez.Events.Generators/EventIncrementalGenerator.cs:404-415`)
  - **Previous State**: Generated `GeneratedEventServiceCollectionExtensions.AddGeneratedEventHandlers(this IServiceCollection services, ServiceLifetime lifetime = ServiceLifetime.Transient)` registered handlers as `Transient` by default.
  - **Current State**: Generated `AddGeneratedEventHandlers` defaults `lifetime` to `ServiceLifetime.Scoped` to align with `AddEventHandler` and scoped infrastructure dependencies.
  - **Impact**: Handlers relying on per-resolution `Transient` instantiation without specifying `ServiceLifetime.Transient` now share a single instance per DI scope.
  - **Migration**: Pass `ServiceLifetime.Transient` explicitly if handlers require transient lifetime semantics.
    ```csharp
    // Before: Relied on implicit Transient default
    using Microsoft.Extensions.DependencyInjection;
    services.AddGeneratedEventHandlers();

    // After: Pass ServiceLifetime.Transient explicitly when transient instantiation is required
    using Microsoft.Extensions.DependencyInjection;
    services.AddGeneratedEventHandlers(ServiceLifetime.Transient);
    ```

- **BC-032: `EricksonLopez.Events.OpenTelemetry` Dependency Narrowed from `OpenTelemetry` SDK to `OpenTelemetry.Api`**
  - **Component**: `EricksonLopez.Events.OpenTelemetry` (`src/EricksonLopez.Events.OpenTelemetry/EricksonLopez.Events.OpenTelemetry.csproj:1-15`)
  - **Previous State**: Referenced the full `OpenTelemetry` SDK package, transitively exposing `Sdk.CreateTracerProviderBuilder()` and exporter packages to consumers.
  - **Current State**: References `OpenTelemetry.Api` (`1.19.0`) exclusively; SDK registration APIs are no longer transitively imported.
  - **Impact**: Host projects relying on transitive `OpenTelemetry` SDK types fail compilation (`CS0246` / `CS0103`) until `OpenTelemetry` is referenced directly.
  - **Migration**: Add an explicit `<PackageReference Include="OpenTelemetry" />` to host applications configuring `TracerProvider` and `MeterProvider`.
    ```csharp
    // Before: Relied on transitive OpenTelemetry SDK package from EricksonLopez.Events.OpenTelemetry
    using OpenTelemetry;
    using EricksonLopez.Events.OpenTelemetry;
    using var tracerProvider = Sdk.CreateTracerProviderBuilder().AddEventsInstrumentation().Build();

    // After: Add explicit OpenTelemetry SDK reference in host project alongside OpenTelemetry.Api
    using OpenTelemetry;
    using OpenTelemetry.Trace;
    using EricksonLopez.Events.OpenTelemetry;
    using var tracerProvider = Sdk.CreateTracerProviderBuilder().AddEventsInstrumentation().Build();
    ```

### Added
- **L0 Envelope & Registry Relocation with Binary Type-Forwarding (`ADR-038`)**: Relocated `EventEnvelope<TEvent>`, `EventEnvelope`, `IEventTypeRegistry`, `EventTypeRegistry`, `EventTypeRegistryBuilder`, `EventTypeDescriptor`, `StaticEventTypeRegistry`, and `EventTypeNotFoundException` into `EricksonLopez.Events.Contracts` with MSBuild `<AssemblyAttribute Include="...TypeForwardedToAttribute">` in `EricksonLopez.Events` so `Serialization.SystemTextJson` and `CloudEvents` depend solely on `Contracts`.
- **CloudEvents v1.0 Source-Generated `JsonSerializerContext` (`ADR-063`)**: Added `CloudEventsJsonSerializerContext` (`CloudEvent<JsonElement>`, `CloudEvent<string>`, `CloudEvent<byte[]>`) and `AddCloudEventsJsonContext()` / `ConfigureForCloudEvents()` via `TypeInfoResolverChain` for zero-reflection Native AOT serialization.
- **Monotonic RFC 9562 UUIDv7 Generator**: Lock-free sub-millisecond monotonic UUIDv7 generation built on .NET 10 `Guid.CreateVersion7` (`EventId.New`, `CorrelationId.New`, `TimeProvider` and `DateTimeOffset` overloads) plus full `ISpanFormattable`, `IUtf8SpanFormattable`, `ISpanParsable<T>` parity across identifiers.
- **Native AOT Value-Type & Polymorphic Envelope Serialization (`ADR-040`)**: Added `EventEnvelopeJsonConverterFactory.RegisterConverter<TEvent>()` (emitted automatically by `EricksonLopez.Events.Generators` via `[ModuleInitializer]` for both `class` and `readonly record struct` events), `PolymorphicEventEnvelopeJsonConverter` (`JsonConverter<IEventEnvelope>`), `AddEventEnvelopeConverter<TEvent>()`, and `ReadAsPropertyName`/`WriteAsPropertyName` dictionary key support on all 6 identifier converters.
- **W3C Distributed Trace Context Propagation (`ADR-039`)**: Added `EventTraceContextPropagator`, `EventTracePropagationContext`, `TraceContextPropagationMiddleware`, and `IServiceCollection.AddEventsTracePropagation()` in `EricksonLopez.Events.OpenTelemetry`, plus remote W3C `traceparent` extraction in `EventBusDiagnostics` and `EventsDiagnostics`.
- **Fan-Out Amplification Guard & Child Metadata Inheritance**: Added `EventBusOptions.MaxTotalCascadeDispatches` (default `1024`), `EventBusOptions.PropagatedHeaderFilter`, `EventMetadata.CreateChildFrom(...)`, and `EventContext.Clear()`.
- **Roslyn Generator Enhancements**: Added assembly-level `[assembly: EventSource]` support, `partial` event deduplication, `Contracts`-only compilation safety, and Rule 9 `[GeneratedCode]` / `global::` deterministic code emission.
- **Canonical Executable Showcase (`EricksonLopez.Events.Showcase`)**: Added unified 12-level Showcase (`Levels 00–11`, `--all` / `-a` dual-mode CLI, `OutputItemType="Analyzer"` Roslyn wiring, OpenTelemetry instrumentation, CloudEvents AOT `JsonSerializerContext`, and 100.00% AST method coverage), synchronized with `docs/showcase/api-inventory.md`, `docs/showcase/functional-map.md`, `docs/cookbook.md`, and `docs/api-reference.md`.

### Changed
- **EventBus & Concurrency Hardening**: Eliminated $O(N^2)$ handler activation storm in `HandlerResolutionHelper`, eliminated value-type payload boxing via typed `HandlerInvoker<TEvent>`, fixed `ParallelExecutionStrategy` `FailFast` primary failure preservation, added polymorphic base/interface handler dispatch, and made `EventBusDiagnostics.TagRedactor` thread-safe via `Volatile.Read`/`Volatile.Write`.
- **Dedicated `EventTypeNotFoundException` on Unregistered Publish**: When `EventBusOptions.ThrowOnUnregisteredEvent` is `true`, `EventBus` throws `EventTypeNotFoundException` (which derives from `InvalidOperationException`, preserving `catch (InvalidOperationException)` compatibility while exposing the unresolved `EventType`).

### Fixed
- **CNCF CloudEvents v1.0.2 Conformance**: Hardened `CloudEvent<TData>` (`Subject`, `DataBase64`, structural `Equals`/`GetHashCode`, strict 1..20 lowercase alphanumeric extension keys, and ASCII control-character header guards).
- **Telemetry Exception Tag Redaction**: Applied `EventBusDiagnostics.TagRedactor` to `exception.message` tags before recording activity error tags.

### Security
- **Hermetic OSS Public Signing & NuGet Supply-Chain Auditing**: Replaced repository private key with public-only `EricksonLopez.pub.snk` (`<PublicSign>true</PublicSign>` locally, full CI signing via `SNK_KEY`), removed external parent `Directory.Build.props` probing, unmasked `NU1901`–`NU1904` (`NuGetAuditLevel=low`), and upgraded `OpenTelemetry.Api` to `1.19.0` (`GHSA-g94r-2vxg-569j`).

## [2.0.0] - 2026-09-20

### Breaking Changes
- **BC-001: IEventTypeRegistry Added Overload Without DIM**
  - **Component**: `src/EricksonLopez.Events/Registry/IEventTypeRegistry.cs:25`
  - **Previous State**: Only single-argument overloads `(EventType, out EventTypeDescriptor?)` and `(Type, out EventTypeDescriptor?)` existed.
  - **Current State**: Added abstract overload `bool TryGetDescriptor(EventType eventType, EventVersion version, [NotNullWhen(true)] out EventTypeDescriptor? descriptor)` without a default interface implementation.
  - **Impact**: External classes implementing `IEventTypeRegistry` fail compilation (`CS0535`).
  - **Migration**: Implement `TryGetDescriptor(EventType, EventVersion, out EventTypeDescriptor?)` in custom `IEventTypeRegistry` implementations.
    ```csharp
    // Before: Custom registry implemented 1-argument overloads only
    public class CustomEventTypeRegistry : IEventTypeRegistry
    {
        public bool TryGetDescriptor(EventType eventType, out EventTypeDescriptor? descriptor) => true;
        public bool TryGetDescriptor(Type clrType, out EventTypeDescriptor? descriptor) => true;
    }

    // After: Implements 2-argument overload (EventType, EventVersion, out descriptor)
    public class CustomEventTypeRegistry : IEventTypeRegistry
    {
        public bool TryGetDescriptor(EventType eventType, out EventTypeDescriptor? descriptor) => true;
        public bool TryGetDescriptor(Type clrType, out EventTypeDescriptor? descriptor) => true;
        public bool TryGetDescriptor(EventType eventType, EventVersion version, [NotNullWhen(true)] out EventTypeDescriptor? descriptor)
        {
            descriptor = new EventTypeDescriptor(eventType, version, typeof(OrderPlaced));
            return true;
        }
    }
    ```

- **BC-002: HandlerDescriptor Constructor Signature Changed**
  - **Component**: `src/EricksonLopez.Events/Bus/Registry/HandlerDescriptor.cs:30`
  - **Previous State**: Exposed a 3-parameter constructor `HandlerDescriptor(Type, Type, Func<object, object, CancellationToken, ValueTask>)`.
  - **Current State**: Replaced with a 4-parameter constructor adding `object? typedInvoker = null`; the 3-parameter `.ctor` symbol was removed from assembly metadata.
  - **Impact**: Assemblies compiled against `v1.0.0` invoking `new HandlerDescriptor(...)` without recompilation throw `MissingMethodException`.
  - **Migration**: Recompile consumer projects against `v2.0.0` or pass `typedInvoker: null` explicitly.
    ```csharp
    // Before: Invoked 3-parameter constructor
    var descriptor = new HandlerDescriptor(handlerType, serviceType, invoker);

    // After: Recompile or pass typedInvoker optional parameter
    var descriptor = new HandlerDescriptor(handlerType, serviceType, invoker, typedInvoker: null);
    ```

- **BC-003: AddEventMiddleware Immutability Guard on Singletons**
  - **Component**: `src/EricksonLopez.Events/Bus/Extensions/EventBusServiceCollectionExtensions.cs:181`
  - **Previous State**: Any `IEventMiddleware` could be registered as `ServiceLifetime.Singleton` regardless of mutable instance fields.
  - **Current State**: Throws `InvalidOperationException` at DI registration time if a singleton middleware declares non-`readonly` instance fields other than `AsyncLocal<T>`.
  - **Impact**: Applications registering stateful `IEventMiddleware` classes as singletons fail fast during service registration.
  - **Migration**: Register stateful middlewares as `ServiceLifetime.Transient` or `ServiceLifetime.Scoped`, or make all instance fields `readonly`.
    ```csharp
    // Before: Registered stateful middleware as Singleton
    services.AddEventMiddleware<StatefulLoggingMiddleware>(ServiceLifetime.Singleton);

    // After: Register stateful middleware as Scoped or make instance fields readonly
    services.AddEventMiddleware<StatefulLoggingMiddleware>(ServiceLifetime.Scoped);
    ```

- **BC-004: StaticEventTypeRegistry.Current Write-Once Invariant**
  - **Component**: `src/EricksonLopez.Events/Registry/StaticEventTypeRegistry.cs:22`
  - **Previous State**: `Current` allowed repeated re-assignments and accepted `null` to reset to `EventTypeRegistry.Empty`.
  - **Current State**: Throws `InvalidOperationException` on subsequent assignments and throws `ArgumentNullException` when set to `null`.
  - **Impact**: Test fixtures or modular hosts re-assigning `StaticEventTypeRegistry.Current` throw `InvalidOperationException` or `ArgumentNullException`.
  - **Migration**: Use `StaticEventTypeRegistry.SetCurrent(registry, allowOverride: true)` or call `StaticEventTypeRegistry.Reset()` between test runs.
    ```csharp
    // Before: Assigned or reset Current multiple times
    StaticEventTypeRegistry.Current = myRegistry;
    StaticEventTypeRegistry.Current = null; // Reset

    // After: Use SetCurrent with allowOverride: true in test fixtures
    StaticEventTypeRegistry.SetCurrent(myRegistry, allowOverride: true);
    StaticEventTypeRegistry.Reset();
    ```

- **BC-005: CloudEventExtensions.ToCloudEvent Normalized Key Guard**
  - **Component**: `src/EricksonLopez.Events.CloudEvents/CloudEventExtensions.cs:88`
  - **Previous State**: Duplicate custom header keys normalizing to the same CloudEvents alphanumeric key silently overwrote earlier values.
  - **Current State**: Throws `InvalidOperationException` identifying conflicting header keys that normalize to the same lowercase alphanumeric attribute name with distinct values.
  - **Impact**: Envelopes carrying custom headers differing only in casing or hyphens with distinct values throw `InvalidOperationException`.
  - **Migration**: Ensure custom header keys normalize uniquely under CloudEvents naming rules before calling `.ToCloudEvent()`.
    ```csharp
    // Before: Conflicting casing keys silently overwrote values
    metadata.CustomHeaders["x-tenant-id"] = "tenant-a";
    metadata.CustomHeaders["X-Tenant-Id"] = "tenant-b";
    var cloudEvent = envelope.ToCloudEvent();

    // After: Guarantee normalized lowercase alphanumeric keys are unique
    metadata.CustomHeaders["tenant_id"] = "tenant-a";
    var cloudEvent = envelope.ToCloudEvent();
    ```

- **BC-006: CloudEventExtensions.ToEventEnvelope Schema Version Default**
  - **Component**: `src/EricksonLopez.Events.CloudEvents/CloudEventExtensions.cs:115`
  - **Previous State**: Omitted `DataSchema` fell back to `StaticEventTypeRegistry.GetVersion<TEvent>()` (which could resolve `v2+`).
  - **Current State**: Defaults strictly to `EventVersion.V1` (`1`) unless parsed from a `DataSchema` URI matching `/v{N}`.
  - **Impact**: Consumers ingesting schema-less `CloudEvent<TEvent>` payloads for `v2+` contracts now observe `Version == EventVersion.V1`.
  - **Migration**: Populate `cloudEvent.DataSchema` with a `/v{version}` URI or construct `EventEnvelope<TEvent>` with an explicit `EventVersion`.
    ```csharp
    // Before: Omitted DataSchema resolved version from registry (v2+)
    var envelope = cloudEvent.ToEventEnvelope();

    // After: Supply explicit DataSchema URI with version segment or specify EventVersion
    var cloudEvent = new CloudEvent<OrderPlaced>
    {
        DataSchema = new Uri("https://schema.ericksonlopez.dev/events/OrderPlaced/v2"),
        Data = orderPlaced
    };
    var envelope = cloudEvent.ToEventEnvelope();
    ```

- **BC-007: EventVersion Default Struct Semantics and Value**
  - **Component**: `src/EricksonLopez.Events.Contracts/Identifiers/EventVersion.cs:18`
  - **Previous State**: `default(EventVersion).Value` evaluated to `0` and `default(EventVersion) == EventVersion.V1` returned `false`.
  - **Current State**: `default(EventVersion).Value` evaluates to `1`, `default(EventVersion) == EventVersion.V1` returns `true`, and `IsUninitialized` exposes raw default state.
  - **Impact**: Code checking `version.Value == 0` to detect uninitialized struct instances evaluates `false`.
  - **Migration**: Replace `version.Value == 0` checks with `version.IsUninitialized`.
    ```csharp
    // Before: Checked Value == 0 for uninitialized struct
    if (version.Value == 0) { /* uninitialized */ }

    // After: Use IsUninitialized property to check for default struct
    if (version.IsUninitialized) { /* uninitialized */ }
    ```

- **BC-008: TenantId Case-Insensitivity and Whitespace Handling**
  - **Component**: `src/EricksonLopez.Events.Contracts/Identifiers/TenantId.cs:35`
  - **Previous State**: Equality comparison on `TenantId` was case-sensitive.
  - **Current State**: Evaluates case-insensitive equality (`StringComparer.OrdinalIgnoreCase`) and trims surrounding whitespace on construction.
  - **Impact**: Identifiers differing only in casing or surrounding whitespace now compare equal.
  - **Migration**: Do not rely on case-sensitive segregation of tenant identifiers.
    ```csharp
    // Before: "tenant-a" and "TENANT-A" compared unequal
    TenantId t1 = new("tenant-a");
    TenantId t2 = new("TENANT-A");
    bool eq = t1 == t2; // False

    // After: Case-insensitive equality evaluation
    TenantId t1 = new("tenant-a");
    TenantId t2 = new("TENANT-A");
    bool eq = t1 == t2; // True (OrdinalIgnoreCase)
    ```

- **BC-009: EventType Case-Insensitive Equality**
  - **Component**: `src/EricksonLopez.Events.Contracts/Identifiers/EventType.cs:28`
  - **Previous State**: Equality comparison on `EventType` was case-sensitive.
  - **Current State**: Evaluates case-insensitive equality (`StringComparer.OrdinalIgnoreCase`).
  - **Impact**: Event types differing only by casing now compare equal in hash sets, dictionaries, and dispatch routing.
  - **Migration**: Treat event type identifiers as case-insensitive tokens across all publishing boundaries.
    ```csharp
    // Before: Event types differing only by casing were distinct
    EventType e1 = new("order.created");
    EventType e2 = new("Order.Created");
    bool eq = e1 == e2; // False

    // After: EventType equality is case-insensitive
    EventType e1 = new("order.created");
    EventType e2 = new("Order.Created");
    bool eq = e1 == e2; // True
    ```

- **BC-010: ParallelExecutionStrategy FailFast Exception Rethrow**
  - **Component**: `src/EricksonLopez.Events/Bus/Execution/ParallelExecutionStrategy.cs:64`
  - **Previous State**: Handler exceptions during parallel dispatch were aggregated or partially swallowed depending on failure mode.
  - **Current State**: Parallel dispatch wraps handler exceptions into `AggregateException` and throws immediately upon pipeline failure.
  - **Impact**: Consumers invoking parallel dispatch observe eager `AggregateException` re-throws instead of deferred logging.
  - **Migration**: Handle `AggregateException` at parallel publish call sites to inspect individual handler failures.
    ```csharp
    // Before: Swallowed individual handler failures in parallel dispatch
    await bus.PublishAsync(evt, strategy: ParallelExecutionStrategy.Instance);

    // After: Catch AggregateException wrapping concurrent handler exceptions
    try
    {
        await bus.PublishAsync(evt, cancellationToken);
    }
    catch (AggregateException ex)
    {
        foreach (var inner in ex.InnerExceptions)
        {
            logger.LogError(inner, "Handler failure during parallel dispatch");
        }
    }
    ```

- **BC-011: ParallelExecutionStrategy Default Handler Scope Policy Auto**
  - **Component**: `src/EricksonLopez.Events/Bus/Execution/ParallelExecutionStrategy.cs:95`
  - **Previous State**: Parallel handler execution reused the ambient publisher scope, risking concurrent multi-threaded access to scoped resources.
  - **Current State**: Defaults `HandlerScopePolicy` to `Auto`, creating an isolated DI scope per parallel handler execution.
  - **Impact**: Scoped services resolved in parallel handlers receive distinct instances rather than sharing state.
  - **Migration**: Configure `options.HandlerScopePolicy = HandlerScopePolicy.ReuseAmbientScope` only if handler thread-safety is independently guaranteed.
    ```csharp
    // Before: Handlers shared the publisher's ambient DI scope
    await bus.PublishAsync(evt, ct);

    // After: Parallel execution defaults to HandlerScopePolicy.Auto, creating per-handler scopes
    // For shared ambient scope, configure HandlerScopePolicy.ReuseAmbientScope explicitly
    options.HandlerScopePolicy = HandlerScopePolicy.ReuseAmbientScope;
    ```

- **BC-012: InMemoryEventPublisher Reentrancy Depth Limit (10)**
  - **Component**: `src/EricksonLopez.Events/Dispatch/InMemoryEventPublisher.cs:40`
  - **Previous State**: Nested event dispatch allowed unbounded recursive invocation until stack overflow occurred.
  - **Current State**: Enforces a strict reentrancy depth limit (default 10) tracked in `AsyncLocal`; throws `InvalidOperationException` on violation.
  - **Impact**: Recursive publishing cascades exceeding depth 10 throw `InvalidOperationException`.
  - **Migration**: Redesign cyclic event dispatch workflows into linear processing pipelines, or adjust `EventBusOptions.MaxReentrancyDepth`.
    ```csharp
    // Before: Recursive event emission ran until StackOverflowException
    // Now: Throws InvalidOperationException when depth exceeds MaxReentrancyDepth (10)
    // Redesign workflows or increase depth limit deliberately
    options.MaxReentrancyDepth = 20;
    ```

- **BC-013: Roslyn Analyzer ELE001 Flags Public Mutable Fields**
  - **Component**: `src/EricksonLopez.Events.Generators/Analyzers/EventImmutabilityAnalyzer.cs:19`
  - **Previous State**: Public mutable fields on event classes produced no compiler warnings.
  - **Current State**: Roslyn Analyzer `ELE001` flags any public non-`readonly` field on types implementing `IEvent` with `DiagnosticSeverity.Error`.
  - **Impact**: Compilation fails for event models declaring public mutable fields.
  - **Migration**: Replace public mutable fields with read-only properties or positional record parameters.
    ```csharp
    // Before: Event declared public non-readonly field
    public record OrderPlaced : IEvent
    {
        public string OrderId; // Triggers ELE001
    }

    // After: Use read-only get-init properties or positional record parameters
    public record OrderPlaced(string OrderId) : IEvent;
    ```

- **BC-014: IEventSubscriber Envelope Handler Overloads**
  - **Component**: `src/EricksonLopez.Events.Contracts/Contracts/IEventSubscriber.cs:24`
  - **Previous State**: `IEventSubscriber` only provided subscriptions accepting `IEventHandler<TEvent>`.
  - **Current State**: Added `SubscribeEnvelope<TEvent>` overloads accepting `IEnvelopeEventHandler<TEvent>`.
  - **Impact**: Custom implementations of `IEventSubscriber` fail compilation with `CS0535`.
  - **Migration**: Implement `SubscribeEnvelope<TEvent>` on custom event subscriber test doubles and adapters.
    ```csharp
    // Before: Custom subscriber implemented raw event handler overloads only
    public class CustomSubscriber : IEventSubscriber
    {
        public void Subscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent { }
    }

    // After: Implements envelope handler overload
    public class CustomSubscriber : IEventSubscriber
    {
        public void Subscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent { }
        public void SubscribeEnvelope<TEvent>(IEnvelopeEventHandler<TEvent> handler) where TEvent : IEvent { }
    }
    ```

- **BC-015: Roslyn Analyzer ELE006 Flags Mutable Collections**
  - **Component**: `src/EricksonLopez.Events.Generators/Analyzers/EventImmutabilityAnalyzer.cs:24`
  - **Previous State**: Mutable collections like `List<T>` or `Dictionary<TKey, TValue>` were permitted on event contracts.
  - **Current State**: Roslyn Analyzer `ELE006` emits compile-time diagnostics when event properties declare mutable collection types.
  - **Impact**: Projects referencing `EricksonLopez.Events.Generators` fail compilation if event models contain mutable collection properties.
  - **Migration**: Replace mutable collection properties with immutable equivalents such as `IReadOnlyList<T>` or `ImmutableArray<T>`.
    ```csharp
    // Before: Event declared List<T> property
    public record OrderPlaced(List<string> ItemIds) : IEvent; // Triggers ELE006

    // After: Use immutable collections such as IReadOnlyList<T> or ImmutableArray<T>
    public record OrderPlaced(IReadOnlyList<string> ItemIds) : IEvent;
    ```

- **BC-016: EventEnvelopeJsonConverter Enforces payload on Structs**
  - **Component**: `src/EricksonLopez.Events.Serialization.SystemTextJson/Converters/EventEnvelopeJsonConverter.cs:60`
  - **Previous State**: Deserializing JSON without a `"payload"` property into an `EventEnvelope<T>` for struct payloads silently produced `default(T)`.
  - **Current State**: Throws `JsonException` if the `"payload"` property is missing, regardless of whether `TEvent` is a class or struct.
  - **Impact**: Deserialization of incomplete JSON payloads now throws `JsonException` deterministically.
  - **Migration**: Ensure all serialized envelope JSON payloads contain a valid `"payload"` property.
    ```csharp
    // Before: Empty JSON object deserialized struct event payload as default struct
    var envelope = JsonSerializer.Deserialize<EventEnvelope<StructEvent>>("{}");

    // After: Throws JsonException if payload property is missing from JSON
    var json = "{\"id\":\"...\",\"payload\":{}}";
    var envelope = JsonSerializer.Deserialize<EventEnvelope<StructEvent>>(json);
    ```

- **BC-017: EventEnvelope Defaults Metadata.Source from Attribute**
  - **Component**: `src/EricksonLopez.Events/Envelopes/EventEnvelope.cs:48`
  - **Previous State**: Envelope creation without an explicit source defaulted `Metadata.Source` to an empty string.
  - **Current State**: Inspects `[EventSource]` attribute on the event CLR type and populates `Metadata.Source` automatically.
  - **Impact**: Envelopes for attributed events carry non-empty `Source` metadata by default.
  - **Migration**: Expect the configured `[EventSource]` value on `envelope.Metadata.Source` or pass an explicit non-empty `Source` override.
    ```csharp
    // Before: Metadata.Source was null or default empty string
    var envelope = EventEnvelope.Create(new OrderPlaced("123"));

    // After: Metadata.Source is populated automatically from [EventSource] attribute
    [EventSource("https://orders.ericksonlopez.dev")]
    public record OrderPlaced(string OrderId) : IEvent;
    var envelope = EventEnvelope.Create(new OrderPlaced("123"));
    // envelope.Metadata.Source is "https://orders.ericksonlopez.dev"
    ```

- **BC-018: EventMetadata Deep Value Equality on CustomHeaders**
  - **Component**: `src/EricksonLopez.Events.Contracts/Metadata/EventMetadata.cs:62`
  - **Previous State**: Used default record reference equality for `CustomHeaders`, causing two `EventMetadata` instances with identical headers to evaluate `!=`.
  - **Current State**: Evaluates deep value equality across `CustomHeaders` (`OrdinalIgnoreCase` keys and `Ordinal` values).
  - **Impact**: Distinct `EventMetadata` instances with matching header entries now compare equal in sets, dictionaries, and assertions.
  - **Migration**: Do not rely on reference inequality between `EventMetadata` instances carrying identical metadata values.
    ```csharp
    // Before: CustomHeaders compared by dictionary reference
    var m1 = new EventMetadata { CustomHeaders = new Dictionary<string, string> { ["k"] = "v" } };
    var m2 = new EventMetadata { CustomHeaders = new Dictionary<string, string> { ["k"] = "v" } };
    bool eq = m1 == m2; // False

    // After: CustomHeaders evaluated by deep value equality
    bool eq = m1 == m2; // True
    ```

### Added
- **`EventContext`**: Ambient async-local context (`EventContext.Current`, `Metadata`, `TenantId`, `CorrelationId`, `CausationId`, `ExecutionTracker`, `SetCurrent`, `SetExecutionTracker`) enabling transparent metadata and execution tracking across asynchronous dispatch pipelines.
- **`IEnvelopeEventHandler<in TEvent>`**: Special-purpose handler contract in `EricksonLopez.Events.Contracts` allowing direct access to `IEventEnvelope<TEvent>` and ambient metadata.
- **`IEventEnvelope<out TEvent>`**: Covariant generic envelope contract enabling polymorphic envelope processing without casting.
- **`HandlerScopePolicy`**: Configurable DI scope resolution strategy (`Auto`, `CreatePerHandler`, `ReuseAmbientScope`) within `EventBusOptions` for parallel dispatch.
- **`CausationDepthLimitMiddleware`**: Built-in middleware protecting in-process event pipelines from cyclic and runaway cascading event emission.
- **`EventEnvelopeJsonConverterFactory`**: Polymorphic `System.Text.Json` converter factory for Native AOT-safe serialization of arbitrary `EventEnvelope<TEvent>` types.
- **Roslyn Analyzer `ELE006`**: Diagnostic analyzer enforcing deep immutability by warning against mutable collection types on `IEvent` properties.
- **`GeneratedEventServiceCollectionExtensions`**: Compile-time generated `services.AddGeneratedEventHandlers()` for zero-reflection DI registration with strongly typed invokers.
- **Benchmark Regression Gate**: Automated CI gate (`verify-benchmark-gate.ps1`, `benchmark-regression-gate.yml`) enforcing a strict 0 B hot-path heap allocation invariant and 5% latency regression threshold vs baseline.

### Changed
- **AOT Smoke Test Project**: Replaced legacy `NativeAotTests` test harness with dedicated executable project `EricksonLopez.Events.AotSmokeTest` configured for standalone compilation with `PublishAot=true`.
- **Stryker Configuration Standardization**: Modularized Stryker mutation configurations to canonical `stryker-*.json` naming convention synchronized with matrix execution in `mutation-testing.yml`.

### Removed
- **In-Memory Transactional Publisher**: Removed `ITransactionalEventPublisher` and `TransactionalEventPublisher` from core in v2.0.0 due to in-memory dual-write data loss risks upon process crash; all durable transactional staging is standardized on `EricksonLopez.Outbox` ([ADR-037](docs/adr/adr-037-deprecation-of-in-memory-transactional-publisher.md)).

## [1.0.0] - 2026-08-25

### Added

#### Core Contracts & Identifiers (`EricksonLopez.Events.Contracts`)
- **`IEvent`**: Foundational event contract defining monotonically ordered `EventId Id` and `DateTimeOffset OccurredAt`.
- **`IDomainEvent`**: Marker contract for in-process facts raised strictly within Aggregate Roots and Domain Boundaries.
- **`IIntegrationEvent`**: Marker contract for versioned, public cross-boundary integration events published to outboxes and message brokers.
- **`EventId`**: 16-byte zero-allocation `readonly record struct` powered by native GUID Version 7 (`Guid.CreateVersion7()`) with `ISpanFormattable`, `IUtf8SpanFormattable`, and `IParsable<EventId>`.
- **`EventType`**: Strongly-typed string-backed value type (`readonly record struct`) for explicit, semantic event type names decoupled from CLR namespaces.
- **`EventVersion`**: Strongly-typed monotonic version identifier (`readonly record struct`) supporting semantic contract evolution.
- **`CorrelationId`, `CausationId`, `TenantId`**: Strongly typed domain contextual identifiers (`readonly record struct`) for ambient correlation, root causation tracing, and multi-tenant partition routing.
- **`EventMetadata` & `EventMetadataBuilder`**: Immutable metadata model backed by `FrozenDictionary<string, string>` for low-allocation, reflection-free header propagation.
- **`EventEnvelope<TEvent>` & `IEventEnvelope`**: Reference-type (`sealed record`) transport envelopes encapsulating payload, typed metadata, and schema versioning.
- **`IEventHandler<in TEvent>`**: Asynchronous event handler abstraction returning `ValueTask`.
- **`IEventPublisher`, `IEventSubscriber`, `IEventBus`**: Clean publication and subscription abstractions.

#### Core Event Bus & Dispatching (`EricksonLopez.Events`)
- **`EventBus`**: High-throughput, thread-safe, reflection-free in-memory event orchestrator with middleware pipeline support, reentrancy guards, and cancellation propagation.
- **`IExecutionStrategy`**: Configurable execution strategies including `SequentialExecutionStrategy` and `ParallelExecutionStrategy`.
- **`ErrorHandlingPolicy`**: Granular error handling policies supporting `FailFast` (immediate abort and throw) and `AggregateAndContinue` (aggregate multi-handler exceptions into `EventDispatchException`).
- **`StaticEventTypeRegistry` & `EventTypeRegistry`**: Static generic cache and O(1) `FrozenDictionary` bidirectional lookup registry with explicit AOT trimming annotations.
- **`InMemoryEventPublisher`**: Lightweight in-memory event publisher utility for testing and local development.
- **`EventsDiagnostics` & `EventBusDiagnostics`**: Zero-cost distributed tracing and metrics powered by standard .NET `ActivitySource` ("EricksonLopez.Events") and `Meter` ("EricksonLopez.Events").

#### Roslyn Source Generator & Analyzers (`EricksonLopez.Events.Generators`)
- **`EventIncrementalGenerator`**: Roslyn incremental source generator generating compile-time `GeneratedEventRegistry` for 100% Native AOT and zero-reflection event discovery.
- **Analyzers**:
  - `ELE001`: Enforces immutability on `IEvent` types — all properties must be `init`-only or read-only.
  - `ELE002`: Validates `[EventVersion]` attribute values — version must be a positive integer (>= 1).
  - `ELE003`: Validates `[EventName]` attribute non-emptiness — semantic event name must be non-null and non-empty.
  - `ELE004`: Validates `[EventSource]` attribute non-emptiness — source identifier must be non-null and non-empty.
  - `ELE005`: Prevents accidental leakage of `IDomainEvent` outside internal domain boundaries.

#### System.Text.Json Native AOT Serialization (`EricksonLopez.Events.Serialization.SystemTextJson`)
- **`EventsJsonSerializerOptionsExtensions`**: Extension method `.AddEventsConverters()` registering zero-reflection JSON converters.
- **Custom JSON Converters**: Native AOT converters for `EventId`, `EventType`, `EventVersion`, `CorrelationId`, `CausationId`, `TenantId`, `EventMetadata`, and polymorphic `EventEnvelope<TEvent>`.

#### CloudEvents 1.0 Adapter (`EricksonLopez.Events.CloudEvents`)
- **`CloudEvent`**: CNCF CloudEvents v1.0 standard envelope model.
- **Bidirectional Mapping Extensions**: `.ToCloudEvent()` and `.ToEventEnvelope()` with seamless mapping of `id`, `source`, `type`, `time`, `data`, and custom extension attributes (`correlationid`, `causationid`, `tenantid`).

#### OpenTelemetry Observability Bridge (`EricksonLopez.Events.OpenTelemetry`)
- **`EventsOpenTelemetryExtensions`**: OpenTelemetry tracer and meter registration helpers for `OpenTelemetry.Trace.TracerProviderBuilder` and `OpenTelemetry.Metrics.MeterProviderBuilder`.

#### Public Testing Suite (`EricksonLopez.Events.Testing`)
- **`FakeEventPublisher`**: Thread-safe in-memory recording event publisher for unit testing with failure simulation and fluent assertions.
- **`TestEventHandler<TEvent>`**: In-memory test handler tracking received events, invocation counts, delays, and callbacks.
- **`EventTestBuilder`**: Fluent builder for synthesizing test event instances, metadata, and envelopes.

#### Architecture, Testing & Benchmarking Infrastructure
- **327 Automated Tests**: Solution-wide automated test suite across 8 test projects with 100% code coverage.
- **100% Mutation Testing Score**: Stryker.NET mutation coverage with 7 modular configurations and a 95% break threshold.
- **Continuous Native AOT CI Matrix**: Executable smoke tests compiled with `PublishAot=true` verified on Windows and Ubuntu runners in GitHub Actions.
- **BenchmarkDotNet Suite**: Micro-benchmarks measuring nanosecond-level throughput and zero allocations for identifiers, formatting, envelopes, registries, and dispatch.

[Unreleased]: https://github.com/ericksonlopezf/dotnet-events/compare/v3.0.0...HEAD
[3.0.0]: https://github.com/ericksonlopezf/dotnet-events/compare/v2.0.0...v3.0.0
[2.0.0]: https://github.com/ericksonlopezf/dotnet-events/compare/v1.0.0...v2.0.0
[1.0.0]: https://github.com/ericksonlopezf/dotnet-events/releases/tag/v1.0.0
