# Level 02 — Configuration, Builders & Native AOT Serialization

> **Showcase Level 02** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level02_ConfigurationAndAotSerialization.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level02_ConfigurationAndAotSerialization.cs)

---

## 1. Overview

Exercises every `EventBusOptions` property and `Validate()`, all `EventMetadataBuilder` overloads (`Guid`, `string`, typed IDs, `EventId`), `EventMetadata.WithHeader` / `TryGetHeader`, `TenantId.TryToGuid`, all `EventEnvelope.Create` / `Wrap` / constructor overloads, and zero-reflection `ShowcaseJsonContext` serialization.

## 2. Key Patterns

```csharp
using System;
using System.Text.Json;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using EricksonLopez.Events.Showcase.Support;

var busOptions = new EventBusOptions
{
    ExecutionMode = EventExecutionMode.Sequential,
    ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue,
    ThrowOnUnregisteredEvent = false,
    MaxReentrancyDepth = 12,
    MaxTotalCascadeDispatches = 256,
    ScopePolicy = HandlerScopePolicy.CreatePerHandler,
    MaxDegreeOfParallelism = 4,
    PropagatedHeaderFilter = static key => !string.Equals(key, "X-Internal-Only", StringComparison.OrdinalIgnoreCase)
};
busOptions.Validate();

EventMetadata metadata = new EventMetadataBuilder()
    .WithCorrelationId(CorrelationId.New())
    .WithCausationId(EventId.New())
    .WithTenantId(TenantId.From("tenant-enterprise"))
    .WithSource("ordering-service")
    .WithContentType("application/json")
    .WithHeader("X-Client-Version", "3.0.0")
    .Build()
    .WithHeader("X-Region", "eu-west-1");

JsonSerializerOptions aotOptions = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions();
aotOptions.Converters.Add(new EventMetadataJsonConverter(128));
var aotContext = new ShowcaseJsonContext(aotOptions);
```
