// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace EricksonLopez.Events.Registry;

/// <summary>
/// Provides a builder for constructing immutable <see cref="EventTypeRegistry"/> instances.
/// </summary>
public sealed class EventTypeRegistryBuilder
{
    private readonly List<EventTypeDescriptor> _descriptors = new();

    /// <summary>Registers an existing event type descriptor in the builder.</summary>
    /// <param name="descriptor">The descriptor to register.</param>
    /// <returns>The current builder instance to support method chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
    public EventTypeRegistryBuilder Register(EventTypeDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        _descriptors.Add(descriptor);
        return this;
    }

    /// <summary>
    /// Registers an event type by resolving its semantic name, version, and source attributes from <typeparamref name="TEvent"/>.
    /// </summary>
    /// <typeparam name="TEvent">The CLR type of the event to register.</typeparam>
    /// <returns>The current builder instance to support method chaining.</returns>
    public EventTypeRegistryBuilder Register<TEvent>() where TEvent : IEvent
    {
        _descriptors.Add(StaticEventTypeRegistry.ResolveFromAttributes<TEvent>());
        return this;
    }

    /// <summary>Registers an event type with the specified semantic name, version, and source.</summary>
    /// <typeparam name="TEvent">The CLR type of the event to register.</typeparam>
    /// <param name="eventTypeName">The semantic event type name (for example, <c>orders.order-created</c>).</param>
    /// <param name="version">The schema version number. Must be greater than or equal to <c>1</c>. The default value is <c>1</c>.</param>
    /// <param name="source">The optional originating source identifier or URI.</param>
    /// <returns>The current builder instance to support method chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="eventTypeName"/> is <see langword="null"/>, empty, white-space, or contains ASCII control characters.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is equal to zero.</exception>
    public EventTypeRegistryBuilder Register<TEvent>(
        string eventTypeName,
        uint version = 1,
        string? source = null) where TEvent : IEvent
    {
        _descriptors.Add(EventTypeDescriptor.For<TEvent>(
            EventType.From(eventTypeName),
            EventVersion.From(version),
            source));
        return this;
    }

    /// <summary>Builds and returns the immutable <see cref="EventTypeRegistry"/> containing all registered descriptors.</summary>
    /// <returns>A new <see cref="EventTypeRegistry"/> containing all registered descriptors.</returns>
    /// <exception cref="InvalidOperationException">Two distinct CLR types collide on the same <see cref="EventType"/> and <see cref="EventVersion"/>.</exception>
    public EventTypeRegistry Build() => new(_descriptors);
}
