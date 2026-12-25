// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace EricksonLopez.Events.Registry;

/// <summary>
/// Provides an immutable registry for resolving event type descriptors.
/// </summary>
public sealed class EventTypeRegistry : IEventTypeRegistry
{
    private readonly FrozenDictionary<EventType, EventTypeDescriptor> _byEventType;
    private readonly FrozenDictionary<(EventType, EventVersion), EventTypeDescriptor> _byVersionedEventType;
    private readonly FrozenDictionary<Type, EventTypeDescriptor> _byClrType;
    private readonly EventTypeDescriptor[] _allDescriptors;

    /// <summary>
    /// Gets the empty default registry instance.
    /// </summary>
    public static readonly EventTypeRegistry Empty = new(Array.Empty<EventTypeDescriptor>());

    /// <summary>
    /// Initializes a new instance of the <see cref="EventTypeRegistry"/> class with the specified descriptors.
    /// </summary>
    /// <param name="descriptors">The collection of descriptors to register.</param>
    /// <exception cref="ArgumentNullException"><paramref name="descriptors"/> or any descriptor element in the sequence is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Two distinct CLR types collide on the same <see cref="EventType"/> and <see cref="EventVersion"/>.</exception>
    public EventTypeRegistry(IEnumerable<EventTypeDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(descriptors);

        var list = new List<EventTypeDescriptor>();
        var byTypeDict = new Dictionary<EventType, EventTypeDescriptor>();
        var byVersionedDict = new Dictionary<(EventType, EventVersion), EventTypeDescriptor>();
        var byClrDict = new Dictionary<Type, EventTypeDescriptor>();

        foreach (var desc in descriptors)
        {
            ArgumentNullException.ThrowIfNull(desc, nameof(descriptors));

            var versionKey = (desc.EventType, desc.Version);
            if (byVersionedDict.TryGetValue(versionKey, out var existingVersioned) &&
                existingVersioned.ClrType != desc.ClrType)
            {
                throw new InvalidOperationException(
                    $"Conflicting CLR types '{existingVersioned.ClrType.FullName}' and '{desc.ClrType.FullName}' cannot be registered for the same event type '{desc.EventType}' and version '{desc.Version}'.");
            }

            list.Add(desc);

            if (!byTypeDict.TryGetValue(desc.EventType, out var existing) || desc.Version > existing.Version)
            {
                byTypeDict[desc.EventType] = desc;
            }

            byVersionedDict[versionKey] = desc;
            byClrDict[desc.ClrType] = desc;
        }

        _allDescriptors = list.ToArray();
        _byEventType = byTypeDict.ToFrozenDictionary();
        _byVersionedEventType = byVersionedDict.ToFrozenDictionary();
        _byClrType = byClrDict.ToFrozenDictionary();
    }

    /// <inheritdoc />
    public bool TryGetDescriptor(EventType eventType, [NotNullWhen(true)] out EventTypeDescriptor? descriptor) =>
        _byEventType.TryGetValue(eventType, out descriptor);

    /// <inheritdoc />
    public bool TryGetDescriptor(EventType eventType, EventVersion version, [NotNullWhen(true)] out EventTypeDescriptor? descriptor) =>
        _byVersionedEventType.TryGetValue((eventType, version), out descriptor);

    /// <inheritdoc />
    public bool TryGetDescriptor(Type clrType, [NotNullWhen(true)] out EventTypeDescriptor? descriptor)
    {
        ArgumentNullException.ThrowIfNull(clrType);
        return _byClrType.TryGetValue(clrType, out descriptor);
    }

    /// <inheritdoc />
    public bool TryGetDescriptor<TEvent>([NotNullWhen(true)] out EventTypeDescriptor? descriptor)
        where TEvent : IEvent =>
        _byClrType.TryGetValue(typeof(TEvent), out descriptor);

    /// <inheritdoc />
    public IReadOnlyCollection<EventTypeDescriptor> GetAllDescriptors() => _allDescriptors;

    /// <summary>
    /// Creates a builder for constructing a new <see cref="EventTypeRegistry"/>.
    /// </summary>
    /// <returns>A new <see cref="EventTypeRegistryBuilder"/> instance.</returns>
    public static EventTypeRegistryBuilder CreateBuilder() => new();
}
