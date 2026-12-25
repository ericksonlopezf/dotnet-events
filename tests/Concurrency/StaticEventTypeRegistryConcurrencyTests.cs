// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Registry;
using Xunit;

namespace EricksonLopez.Events.Concurrency.Tests;

[Collection("StaticRegistryConcurrency")]
[Trait("Category", "Concurrency")]
public sealed class StaticEventTypeRegistryConcurrencyTests : IDisposable
{
    public sealed record RegistryStressEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public StaticEventTypeRegistryConcurrencyTests()
    {
        StaticEventTypeRegistry.Reset();
    }

    public void Dispose()
    {
        StaticEventTypeRegistry.Reset();
    }

    [Fact]
    public async Task StaticEventTypeRegistry_ConcurrentResetReadAndSetCurrent_NeverCorruptsStateOrThrowsUnexpectedly()
    {
        // Arrange
        const int iterations = 300;
        var exceptions = new ConcurrentBag<Exception>();

        var customDescriptor = new EventTypeDescriptor(
            typeof(RegistryStressEvent),
            EventType.From("custom.stress.event"),
            EventVersion.From(2));

        var customRegistry = new EventTypeRegistry(new[] { customDescriptor });

        // Act: Concurrently execute readers, resetters, and setters
        var t1 = Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < iterations; i++)
                {
                    var descriptor = StaticEventTypeRegistry.GetDescriptor<RegistryStressEvent>();
                    descriptor.Should().NotBeNull();
                    descriptor.EventType.Value.Should().NotBeNullOrEmpty();
                    descriptor.Version.Value.Should().BeGreaterThanOrEqualTo(1u);

                    var eventType = StaticEventTypeRegistry.GetEventType<RegistryStressEvent>();
                    eventType.Value.Should().NotBeNullOrEmpty();

                    var version = StaticEventTypeRegistry.GetVersion<RegistryStressEvent>();
                    version.Value.Should().BeGreaterThanOrEqualTo(1u);
                }
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        var t2 = Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < iterations; i++)
                {
                    var current = StaticEventTypeRegistry.Current;
                    current.Should().NotBeNull();
                }
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        var t3 = Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < iterations; i++)
                {
                    StaticEventTypeRegistry.Reset();
                }
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        var t4 = Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < iterations; i++)
                {
                    StaticEventTypeRegistry.SetCurrent(customRegistry, allowOverride: true);
                }
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        await Task.WhenAll(t1, t2, t3, t4);

        // Assert: No unexpected exceptions occurred during concurrent resets/reads/writes
        exceptions.Should().BeEmpty();
    }

    [Fact]
    public void StaticEventTypeRegistry_Reset_ThenSetCurrentWithoutOverride_SucceedsDeterministically()
    {
        // Arrange
        StaticEventTypeRegistry.Reset();

        var registry = new EventTypeRegistry(Array.Empty<EventTypeDescriptor>());

        // Act
        StaticEventTypeRegistry.SetCurrent(registry, allowOverride: false);

        // Assert
        StaticEventTypeRegistry.Current.Should().BeSameAs(registry);

        // Second set without allowOverride must fail
        Action act = () => StaticEventTypeRegistry.SetCurrent(registry, allowOverride: false);
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*StaticEventTypeRegistry is already initialized*");
    }
}
