// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace EricksonLopez.Events.Bus.Registry;

/// <summary>
/// Provides a thread-safe registry for storing and resolving exact and polymorphic event handler descriptors.
/// </summary>
public sealed class HandlerRegistry : IHandlerRegistry
{
    private static readonly HandlerDescriptor[] EmptyHandlers = Array.Empty<HandlerDescriptor>();
    private readonly ConcurrentDictionary<Type, HandlerDescriptor[]> _handlers = new();
    private readonly ConcurrentDictionary<Type, HandlerDescriptor[]> _resolvedCache = new();
    private readonly Func<Type, HandlerDescriptor[]> _resolveFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="HandlerRegistry"/> class.
    /// </summary>
    public HandlerRegistry()
    {
        _resolveFactory = ComputeEffectiveHandlers;
    }

    /// <summary>
    /// Registers a handler descriptor for the specified event type.
    /// </summary>
    /// <param name="eventType">The type of the event.</param>
    /// <param name="descriptor">The handler descriptor to register.</param>
    /// <exception cref="ArgumentNullException"><paramref name="eventType"/> or <paramref name="descriptor"/> is <see langword="null"/>.</exception>
    public void Register(Type eventType, HandlerDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        ArgumentNullException.ThrowIfNull(descriptor);

        _handlers.AddOrUpdate(
            eventType,
            _ => new[] { descriptor },
            (_, existing) =>
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    if (existing[i].HandlerType == descriptor.HandlerType &&
                        existing[i].ServiceType == descriptor.ServiceType)
                    {
                        return existing;
                    }
                }

                var updated = new HandlerDescriptor[existing.Length + 1];
                Array.Copy(existing, updated, existing.Length);
                updated[^1] = descriptor;
                return updated;
            });

        _resolvedCache.Clear();
    }

    /// <inheritdoc />
    public IReadOnlyList<HandlerDescriptor> GetHandlers(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        if (_handlers.IsEmpty)
        {
            return EmptyHandlers;
        }

        return _resolvedCache.GetOrAdd(eventType, _resolveFactory);
    }

    /// <inheritdoc />
    public bool HasHandlers(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        return GetHandlers(eventType).Count > 0;
    }

    private HandlerDescriptor[] ComputeEffectiveHandlers(Type eventType)
    {
        _handlers.TryGetValue(eventType, out var exact);

        List<HandlerDescriptor>? combined = null;
        foreach (var pair in _handlers)
        {
            if (pair.Key == eventType || !pair.Key.IsAssignableFrom(eventType))
            {
                continue;
            }

            if (combined is null)
            {
                combined = new List<HandlerDescriptor>(
                    (exact?.Length ?? 0) + pair.Value.Length);
                if (exact is not null)
                {
                    combined.AddRange(exact);
                }
            }

            foreach (var candidate in pair.Value)
            {
                bool alreadyPresent = false;
                for (int i = 0; i < combined.Count; i++)
                {
                    if (combined[i].HandlerType == candidate.HandlerType &&
                        combined[i].ServiceType == candidate.ServiceType)
                    {
                        alreadyPresent = true;
                        break;
                    }
                }

                if (!alreadyPresent)
                {
                    combined.Add(candidate);
                }
            }
        }

        if (combined is not null)
        {
            return combined.Count > 0 ? combined.ToArray() : EmptyHandlers;
        }

        return exact ?? EmptyHandlers;
    }
}
