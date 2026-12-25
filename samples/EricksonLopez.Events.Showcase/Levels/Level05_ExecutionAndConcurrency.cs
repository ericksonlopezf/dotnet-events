// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 05: Parallel execution, scope policies, all IEventTypeRegistry / EventTypeRegistryBuilder overloads, and cancellation.
/// </summary>
public sealed class Level05_ExecutionAndConcurrency : ILevel
{
    public int LevelNumber => 5;
    public string Title => "Execution Mechanics, Registries & Concurrency";

    public async Task RunAsync()
    {
        // 1. Build EventTypeRegistry exercising all 3 EventTypeRegistryBuilder.Register overloads
        EventTypeRegistry registry = EventTypeRegistry.CreateBuilder()
            .Register(EventTypeDescriptor.For<OrderPlacedIntegrationEvent>(
                EventType.From("showcase.orders.order-placed"),
                EventVersion.V1,
                "ordering-service"))
            .Register<OrderShippedIntegrationEvent>()
            .Register<InventoryReservedIntegrationEvent>("showcase.inventory.stock-reserved", version: 2, source: "inventory-service")
            .Build();

        // Exercise all 4 IEventTypeRegistry.TryGetDescriptor overloads + GetAllDescriptors
        ShowcaseAssert.True(registry.TryGetDescriptor(EventType.From("showcase.orders.order-placed"), out var byType) && byType is not null,
            "TryGetDescriptor(EventType) resolved.");
        ShowcaseAssert.True(registry.TryGetDescriptor(EventType.From("showcase.inventory.stock-reserved"), EventVersion.From(2), out var byVer) && byVer is not null,
            "TryGetDescriptor(EventType, EventVersion) resolved.");
        ShowcaseAssert.True(registry.TryGetDescriptor(typeof(OrderShippedIntegrationEvent), out var byClr) && byClr is not null,
            "TryGetDescriptor(Type) resolved.");
        ShowcaseAssert.True(registry.TryGetDescriptor<InventoryReservedIntegrationEvent>(out var byGeneric) && byGeneric is not null,
            "TryGetDescriptor<TEvent>() resolved.");
        ShowcaseAssert.Equal(3, registry.GetAllDescriptors().Count, "Registry contains 3 descriptors.");

        // 2. Parallel execution with MaxDegreeOfParallelism & CreatePerHandler
        var parallelServices = new ServiceCollection();
        parallelServices.AddEventBus(options =>
        {
            options.ExecutionMode = EventExecutionMode.Parallel;
            options.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
            options.MaxDegreeOfParallelism = 2;
            options.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
        });
        parallelServices.AddEventHandler<OrderPlacedIntegrationEvent, ThreadSafeAuditHandler>(ServiceLifetime.Singleton);
        parallelServices.AddEventHandler<OrderPlacedIntegrationEvent, ThreadSafeMetricsHandler>(ServiceLifetime.Singleton);

        using ServiceProvider parallelProvider = parallelServices.BuildServiceProvider();
        using IServiceScope parallelScope = parallelProvider.CreateScope();
        var bus = parallelScope.ServiceProvider.GetRequiredService<IEventBus>();

        var orderEvt = new OrderPlacedIntegrationEvent(
            EventId.New(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            750.00m,
            "USD",
            ImmutableArray.Create("SKU-CONCURRENT"),
            DateTimeOffset.UtcNow);

        await bus.PublishAsync(orderEvt, CancellationToken.None);

        var auditHandler = parallelScope.ServiceProvider.GetRequiredService<ThreadSafeAuditHandler>();
        var metricsHandler = parallelScope.ServiceProvider.GetRequiredService<ThreadSafeMetricsHandler>();
        ShowcaseAssert.Equal(1, auditHandler.InvocationCount, "ThreadSafeAuditHandler invoked once in parallel mode.");
        ShowcaseAssert.Equal(1, metricsHandler.InvocationCount, "ThreadSafeMetricsHandler invoked once in parallel mode.");

        // 3. Cooperative CancellationToken propagation
        var cancelServices = new ServiceCollection();
        cancelServices.AddEventBus();
        cancelServices.AddEventHandler<OrderPlacedIntegrationEvent, CancellationAwareOrderHandler>();
        using ServiceProvider cancelProvider = cancelServices.BuildServiceProvider();
        using IServiceScope cancelScope = cancelProvider.CreateScope();
        var cancelBus = cancelScope.ServiceProvider.GetRequiredService<IEventBus>();

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        bool canceled = false;
        try
        {
            await cancelBus.PublishAsync(orderEvt, cts.Token);
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }
        ShowcaseAssert.True(canceled, "Canceled token must abort dispatch with OperationCanceledException.");

        // 4. Scoped handler invocation with InventoryReservedHandler
        var inventoryServices = new ServiceCollection();
        inventoryServices.AddEventBus();
        inventoryServices.AddEventHandler<InventoryReservedIntegrationEvent, InventoryReservedHandler>();
        using ServiceProvider inventoryProvider = inventoryServices.BuildServiceProvider();
        using IServiceScope inventoryScope = inventoryProvider.CreateScope();
        var inventoryBus = inventoryScope.ServiceProvider.GetRequiredService<IEventBus>();

        var inventoryEvt = new InventoryReservedIntegrationEvent(
            EventId.New(),
            orderEvt.OrderId,
            "WH-EAST-01",
            Quantity: 3,
            DateTimeOffset.UtcNow);

        await inventoryBus.PublishAsync(inventoryEvt, CancellationToken.None);

        var inventoryHandler = inventoryScope.ServiceProvider.GetRequiredService<InventoryReservedHandler>();
        ShowcaseAssert.True(inventoryHandler.Reserved, "InventoryReservedHandler handled InventoryReservedIntegrationEvent.");

        Console.WriteLine($"  Registry Descriptors  : {registry.GetAllDescriptors().Count}");
        Console.WriteLine($"  Parallel Executions   : Audit={auditHandler.InvocationCount}, Metrics={metricsHandler.InvocationCount}");
        Console.WriteLine($"  Inventory Reserved    : {inventoryHandler.Reserved}");
    }
}
