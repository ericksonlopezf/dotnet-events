// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Exceptions;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Showcase.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.Showcase.Levels;

/// <summary>
/// Level 06: Demonstrates FailFast vs AggregateAndContinue, exception contracts, and causality/cascade loop guards.
/// </summary>
public sealed class Level06_FaultModelsAndRecovery : ILevel
{
    public int LevelNumber => 6;
    public string Title => "Fault Models, Error Handling & Cascade Guards";

    public async Task RunAsync()
    {
        var paymentEvt = new PaymentAttemptedEvent(
            EventId.New(),
            Guid.CreateVersion7(),
            99.00m,
            DateTimeOffset.UtcNow);

        // 1. ErrorHandlingPolicy.AggregateAndContinue preserves sibling execution and wraps failures
        {
            var services = new ServiceCollection();
            services.AddEventBus(opts =>
            {
                opts.ExecutionMode = EventExecutionMode.Sequential;
                opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
            });
            services.AddEventHandler<PaymentAttemptedEvent, PaymentAuditHandler>();
            services.AddEventHandler<PaymentAttemptedEvent, FailingPaymentHandler>();
            services.AddEventHandler<PaymentAttemptedEvent, PaymentLedgerHandler>();

            using ServiceProvider sp = services.BuildServiceProvider();
            using IServiceScope scope = sp.CreateScope();
            var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

            EventDispatchException? captured = null;
            try
            {
                await bus.PublishAsync(paymentEvt, CancellationToken.None);
            }
            catch (EventDispatchException ex)
            {
                captured = ex;
            }

            ShowcaseAssert.True(captured is not null && captured.InnerExceptions.Count == 1,
                "AggregateAndContinue throws EventDispatchException with aggregated failures.");
            ShowcaseAssert.True(scope.ServiceProvider.GetRequiredService<PaymentAuditHandler>().Handled,
                "First handler ran.");
            ShowcaseAssert.True(scope.ServiceProvider.GetRequiredService<PaymentLedgerHandler>().Handled,
                "Third handler ran after second handler faulted.");
        }

        // 2. ErrorHandlingPolicy.FailFast stops immediately
        {
            var services = new ServiceCollection();
            services.AddEventBus(opts => opts.ErrorPolicy = ErrorHandlingPolicy.FailFast);
            services.AddEventHandler<PaymentAttemptedEvent, FailingPaymentHandler>();
            services.AddEventHandler<PaymentAttemptedEvent, PaymentLedgerHandler>();

            using ServiceProvider sp = services.BuildServiceProvider();
            using IServiceScope scope = sp.CreateScope();
            var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

            bool threwFailFast = false;
            try
            {
                await bus.PublishAsync(paymentEvt, CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                threwFailFast = true;
            }

            ShowcaseAssert.True(threwFailFast, "FailFast rethrows first handler exception immediately.");
            ShowcaseAssert.True(!scope.ServiceProvider.GetRequiredService<PaymentLedgerHandler>().Handled,
                "Second handler skipped after FailFast abort.");
        }

        // 3. ThrowOnUnregisteredEvent throws EventTypeNotFoundException
        {
            var services = new ServiceCollection();
            services.AddEventBus(opts => opts.ThrowOnUnregisteredEvent = true);
            using ServiceProvider sp = services.BuildServiceProvider();
            using IServiceScope scope = sp.CreateScope();
            var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

            bool threwNotFound = false;
            try
            {
                await bus.PublishAsync(new UnhandledDiagnosticEvent(EventId.New(), "Unregistered", DateTimeOffset.UtcNow), CancellationToken.None);
            }
            catch (EventTypeNotFoundException)
            {
                threwNotFound = true;
            }

            ShowcaseAssert.True(threwNotFound, "ThrowOnUnregisteredEvent=true throws EventTypeNotFoundException.");
        }

        // 4. CausationDepthLimitMiddleware + MaxReentrancyDepth guard against infinite cascades
        {
            var options = new EventBusOptions { MaxReentrancyDepth = 3 };
            options.Validate();
            var depthMiddleware = new CausationDepthLimitMiddleware(options);
            var explicitDepthMiddleware = new CausationDepthLimitMiddleware(maxDepth: 2);
            ShowcaseAssert.Equal(3, depthMiddleware.MaxDepth, "CausationDepthLimitMiddleware(EventBusOptions) sets MaxDepth.");
            ShowcaseAssert.Equal(2, explicitDepthMiddleware.MaxDepth, "CausationDepthLimitMiddleware(int) sets MaxDepth.");
            ShowcaseAssert.Equal("X-Causation-Depth", CausationDepthLimitMiddleware.CausationDepthHeaderName, "Canonical header name.");

            var services = new ServiceCollection();
            services.AddEventBus(opts => opts.MaxReentrancyDepth = 3);
            services.AddEventHandler<CascadeHopEvent, CascadeHopHandler>();
            using ServiceProvider sp = services.BuildServiceProvider();
            using IServiceScope scope = sp.CreateScope();
            var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();

            bool depthExceeded = false;
            try
            {
                await bus.PublishAsync(new CascadeHopEvent(EventId.New(), RemainingHops: 5, DateTimeOffset.UtcNow), CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                depthExceeded = true;
            }

            ShowcaseAssert.True(depthExceeded, "Cyclic or excessive cascade aborts with InvalidOperationException.");
        }

        // 5. Exception constructors verification
        var dispatchEx1 = new EventDispatchException(typeof(OrderPlacedIntegrationEvent), [new TimeoutException("Timeout")]);
        var dispatchEx2 = new EventDispatchException(typeof(OrderPlacedIntegrationEvent), "Custom failure", [new TimeoutException("Timeout")]);
        var notFound1 = new EventTypeNotFoundException(EventType.From("missing.event"));
        var notFound2 = new EventTypeNotFoundException(EventType.From("missing.event"), "Not found");
        var notFound3 = new EventTypeNotFoundException(EventType.From("missing.event"), "Not found", new InvalidOperationException("Inner"));
        var valEx1 = new EventValidationException("Invalid payload");
        var valEx2 = new EventValidationException("Invalid payload", new ArgumentException("Negative amount"));

        ShowcaseAssert.Equal(typeof(OrderPlacedIntegrationEvent), dispatchEx1.EventType, "EventDispatchException.EventType");
        ShowcaseAssert.True(dispatchEx2.Message.StartsWith("Custom failure", StringComparison.Ordinal), "EventDispatchException custom message");
        ShowcaseAssert.Equal(EventType.From("missing.event"), notFound1.EventType, "EventTypeNotFoundException.EventType");
        ShowcaseAssert.Equal("Not found", notFound2.Message, "EventTypeNotFoundException message");
        ShowcaseAssert.True(notFound3.InnerException is InvalidOperationException, "EventTypeNotFoundException inner exception");
        ShowcaseAssert.Equal("Invalid payload", valEx1.Message, "EventValidationException message");
        ShowcaseAssert.True(valEx2.InnerException is ArgumentException, "EventValidationException inner exception");

        Console.WriteLine("  Verified              : AggregateAndContinue, FailFast, EventTypeNotFoundException, Cascade Guards");
    }
}
