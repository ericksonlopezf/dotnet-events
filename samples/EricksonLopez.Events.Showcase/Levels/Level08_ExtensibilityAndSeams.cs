// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 08: Custom extensibility seams — IExecutionStrategy, IEventMiddleware, IEventExecutionTracker, IHandlerRegistry, IEventTypeRegistry.
/// </summary>
public sealed class Level08_ExtensibilityAndSeams : ILevel
{
    public int LevelNumber => 8;
    public string Title => "Custom Extensibility & DI Seam Replacement";

    public async Task RunAsync()
    {
        var evt = new OrderPlacedIntegrationEvent(
            EventId.New(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            210.00m,
            "USD",
            ImmutableArray.Create("SKU-CUSTOM"),
            DateTimeOffset.UtcNow);

        // 1. Custom IExecutionStrategy + HandlerRegistry + IHandlerRegistry
        var services = new ServiceCollection();
        services.AddScoped<OrderEmailNotificationHandler>();
        services.AddScoped<OrderInventoryHandler>();
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        var handlerRegistry = new HandlerRegistry();
        handlerRegistry.Register(
            typeof(OrderPlacedIntegrationEvent),
            new HandlerDescriptor(
                typeof(OrderEmailNotificationHandler),
                typeof(IEventHandler<OrderPlacedIntegrationEvent>),
                static (inst, e, ct) => ((IEventHandler<OrderPlacedIntegrationEvent>)inst).HandleAsync((OrderPlacedIntegrationEvent)e, ct),
                new HandlerInvoker<OrderPlacedIntegrationEvent>(static (inst, e, ct) =>
                    ((IEventHandler<OrderPlacedIntegrationEvent>)inst).HandleAsync(e, ct))));

        ShowcaseAssert.True(handlerRegistry.HasHandlers(typeof(OrderPlacedIntegrationEvent)), "HandlerRegistry.HasHandlers returns true.");
        var descriptors = handlerRegistry.GetHandlers(typeof(OrderPlacedIntegrationEvent));
        ShowcaseAssert.Equal(1, descriptors.Count, "HandlerRegistry.GetHandlers returns registered descriptor.");

        var customStrategy = new VerboseSequentialExecutionStrategy();
        await customStrategy.ExecuteAsync(descriptors, evt, scope.ServiceProvider, new EventBusOptions(), CancellationToken.None);
        ShowcaseAssert.Equal(1, customStrategy.ExecutedCount, "Custom IExecutionStrategy executed handler.");

        // 2. Custom IEventExecutionTracker + EventContext.SetExecutionTracker (idempotent retry guard)
        var tracker = new InMemoryExecutionTracker();
        using (EventContext.SetExecutionTracker(tracker))
        {
            ShowcaseAssert.True(!EventContext.IsHandlerCompleted(evt.Id, typeof(OrderEmailNotificationHandler)),
                "Handler not yet marked completed.");
            EventContext.MarkHandlerCompleted(evt.Id, typeof(OrderEmailNotificationHandler));
            ShowcaseAssert.True(EventContext.IsHandlerCompleted(evt.Id, typeof(OrderEmailNotificationHandler)),
                "Handler marked completed for idempotent retries.");
            ShowcaseAssert.Equal(1, tracker.TrackedCount, "Tracker recorded completion.");
        }

        // 3. Explicit MiddlewarePipeline.Build<TEvent>() + direct IEventMiddleware.InvokeAsync
        var logMw = new LoggingEventMiddleware();
        var timingMw = new TimingEventMiddleware();
        EventMiddlewareDelegate<OrderPlacedIntegrationEvent> terminal = static (_, _) => ValueTask.CompletedTask;
        EventMiddlewareDelegate<OrderPlacedIntegrationEvent> pipeline = MiddlewarePipeline.Build([logMw, timingMw], terminal);

        await pipeline(evt, CancellationToken.None);
        ShowcaseAssert.Equal(2, logMw.Entries.Count, "LoggingEventMiddleware recorded BEFORE and AFTER.");

        // Direct InvokeAsync check on custom middleware
        await timingMw.InvokeAsync(evt, terminal, CancellationToken.None);
        ShowcaseAssert.True(timingMw.LastElapsedMs >= 0d, "TimingEventMiddleware measured elapsed time.");

        // 4. Custom IEventTypeRegistry implementation
        IEventTypeRegistry customTypeRegistry = new CustomEventTypeRegistry(
            EventTypeDescriptor.For<OrderPlacedIntegrationEvent>(EventType.From("custom.order.placed"), EventVersion.V1, "custom-source"));
        ShowcaseAssert.True(customTypeRegistry.TryGetDescriptor<OrderPlacedIntegrationEvent>(out var customDesc) && customDesc is not null,
            "CustomEventTypeRegistry resolved descriptor.");

        Console.WriteLine($"  Custom Strategy Executed : {customStrategy.ExecutedCount}");
        Console.WriteLine($"  Execution Tracker Count  : {tracker.TrackedCount}");
        Console.WriteLine($"  Middleware Log Entries   : {logMw.Entries.Count}");
    }
}
