// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 01: Quick Start — defines an immutable event, registers EventBus + handler in DI, and publishes end-to-end.
/// </summary>
public sealed class Level01_QuickStart : ILevel
{
    public int LevelNumber => 1;
    public string Title => "Quick Start — First Event, Handler & DI Dispatch";

    public async Task RunAsync()
    {
        var services = new ServiceCollection();
        services.AddEventBus();
        services.AddEventHandler<OrderPlacedIntegrationEvent, OrderEmailNotificationHandler>();

        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        IEventBus bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

        var orderPlaced = new OrderPlacedIntegrationEvent(
            Id: EventId.New(),
            OrderId: Guid.CreateVersion7(),
            CustomerId: Guid.CreateVersion7(),
            TotalAmount: 299.99m,
            Currency: "USD",
            LineItems: ImmutableArray.Create("SKU-KEYBOARD", "SKU-MOUSE"),
            OccurredAt: DateTimeOffset.UtcNow);

        await bus.PublishAsync(orderPlaced, CancellationToken.None);

        var handler = scope.ServiceProvider.GetRequiredService<OrderEmailNotificationHandler>();
        ShowcaseAssert.True(handler.Handled, "OrderEmailNotificationHandler must execute on PublishAsync.");
        Console.WriteLine($"  Published EventId={orderPlaced.Id}, OrderId={orderPlaced.OrderId}, Handled={handler.Handled}");
    }
}
