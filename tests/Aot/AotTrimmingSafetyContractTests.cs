// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Generated;
using EricksonLopez.Events.Identifiers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Aot.Tests;

[EventName("aot.trim.test-event")]
[EventVersion(1)]
public sealed record AotTrimTestEvent(EventId Id, DateTimeOffset OccurredAt, string Value) : IEvent;

public sealed class AotTrimTestHandler : IEventHandler<AotTrimTestEvent>
{
    public static int HandledCount { get; set; }

    public ValueTask HandleAsync(AotTrimTestEvent eventInstance, CancellationToken cancellationToken = default)
    {
        HandledCount++;
        return ValueTask.CompletedTask;
    }
}

[Trait("Category", "Aot")]
public sealed class AotTrimmingSafetyContractTests
{
    [Fact]
    public void AddEventHandler_MethodSignature_EnforcesDynamicallyAccessedMembersOnHandlerType()
    {
        // Arrange
        var method = typeof(EventBusServiceCollectionExtensions).GetMethod(
            nameof(EventBusServiceCollectionExtensions.AddEventHandler),
            BindingFlags.Public | BindingFlags.Static);

        method.Should().NotBeNull();
        var genericArgs = method!.GetGenericArguments();
        genericArgs.Length.Should().Be(2);

        var tHandler = genericArgs[1];

        // Act
        var attr = tHandler.GetCustomAttribute<DynamicallyAccessedMembersAttribute>();

        // Assert
        attr.Should().NotBeNull("THandler must be guarded by [DynamicallyAccessedMembers] for trim-safe DI resolution");
        attr!.MemberTypes.Should().HaveFlag(DynamicallyAccessedMemberTypes.PublicConstructors);
    }

    [Fact]
    public void AddEnvelopeEventHandler_MethodSignature_EnforcesDynamicallyAccessedMembersOnHandlerType()
    {
        // Arrange
        var method = typeof(EventBusServiceCollectionExtensions).GetMethod(
            nameof(EventBusServiceCollectionExtensions.AddEnvelopeEventHandler),
            BindingFlags.Public | BindingFlags.Static);

        method.Should().NotBeNull();
        var genericArgs = method!.GetGenericArguments();
        var tHandler = genericArgs[1];

        // Act
        var attr = tHandler.GetCustomAttribute<DynamicallyAccessedMembersAttribute>();

        // Assert
        attr.Should().NotBeNull();
        attr!.MemberTypes.Should().HaveFlag(DynamicallyAccessedMemberTypes.PublicConstructors);
    }

    [Fact]
    public void AddEventMiddleware_MethodSignature_EnforcesDynamicallyAccessedMembersOnMiddlewareType()
    {
        // Arrange
        var method = typeof(EventBusServiceCollectionExtensions).GetMethod(
            nameof(EventBusServiceCollectionExtensions.AddEventMiddleware),
            BindingFlags.Public | BindingFlags.Static);

        method.Should().NotBeNull();
        var genericArgs = method!.GetGenericArguments();
        var tMiddleware = genericArgs[0];

        // Act
        var attr = tMiddleware.GetCustomAttribute<DynamicallyAccessedMembersAttribute>();

        // Assert
        attr.Should().NotBeNull();
        attr!.MemberTypes.Should().HaveFlag(DynamicallyAccessedMemberTypes.PublicConstructors);
    }

    [Fact]
    public void GeneratedEventRegistry_CreateRegistry_DiscoversCompileTimeEventsWithoutReflection()
    {
        // Act - Invoke compile-time Roslyn source generated registry
        var registry = GeneratedEventRegistry.CreateRegistry();

        // Assert
        registry.Should().NotBeNull();
        registry.TryGetDescriptor<AotCustomerRegisteredEvent>(out var desc).Should().BeTrue();
        desc!.EventType.Value.Should().Be("aot.customer.registered");
        desc.Version.Value.Should().Be(1);
    }

    [Fact]
    public void AddGeneratedEventHandlers_TransientLifetime_RegistersHandlersWithDirectInvokersWithoutReflection()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddEventBus();

        // Act
        services.AddGeneratedEventHandlers(ServiceLifetime.Transient);
        var sp = services.BuildServiceProvider();

        // Assert
        var handler = sp.GetService<AotTrimTestHandler>();
        handler.Should().NotBeNull("Source-generated AddGeneratedEventHandlers must register discovered handlers in DI");
    }
}
