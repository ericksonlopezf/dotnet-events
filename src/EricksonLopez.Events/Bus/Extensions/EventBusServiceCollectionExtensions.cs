// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using System.Threading;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace EricksonLopez.Events.Bus.Extensions;

/// <summary>
/// Provides extension methods for registering <see cref="IEventBus"/> and related eventing services in an <see cref="IServiceCollection"/>.
/// </summary>
public static class EventBusServiceCollectionExtensions
{
    /// <summary>
    /// Registers core event bus services into the specified service collection.
    /// </summary>
    /// <remarks>
    /// Uses <c>TryAdd*</c> registrations so repeated calls are safe: <see cref="EventBusOptions"/> and
    /// <see cref="IHandlerRegistry"/> are registered as singletons, while <see cref="IEventBus"/> and
    /// <see cref="IEventPublisher"/> are registered as scoped services.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceCollection"/> to configure.</param>
    /// <param name="configure">An optional delegate to configure <see cref="EventBusOptions"/>.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The configured <see cref="EventBusOptions"/> fails validation.</exception>
    public static IServiceCollection AddEventBus(
        this IServiceCollection services,
        Action<EventBusOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new EventBusOptions();
        configure?.Invoke(options);
        options.Validate();

        services.TryAddSingleton(options);
        services.TryAddSingleton<IHandlerRegistry>(sp =>
        {
            var registry = new HandlerRegistry();
            var tokens = sp.GetServices<HandlerRegistrationToken>();

            var concreteRegistrations = new HashSet<Type>();
            var serviceRegistrationsByInterface = new Dictionary<Type, List<ServiceDescriptor>>();
            foreach (var sd in services)
            {
                concreteRegistrations.Add(sd.ServiceType);
                if (!serviceRegistrationsByInterface.TryGetValue(sd.ServiceType, out var list))
                {
                    list = new List<ServiceDescriptor>();
                    serviceRegistrationsByInterface[sd.ServiceType] = list;
                }
                list.Add(sd);
            }

            var registeredHandlerTypesByService = new Dictionary<Type, HashSet<Type>>();
            var handlerOrdinalByService = new Dictionary<Type, int>();

            foreach (var token in tokens)
            {
                if (!registeredHandlerTypesByService.TryGetValue(token.Descriptor.ServiceType, out var handlerSet))
                {
                    handlerSet = new HashSet<Type>();
                    registeredHandlerTypesByService[token.Descriptor.ServiceType] = handlerSet;
                }
                handlerSet.Add(token.Descriptor.HandlerType);
            }

            foreach (var token in tokens)
            {
                var descriptor = token.Descriptor;
                handlerOrdinalByService.TryGetValue(descriptor.ServiceType, out int currentOrdinal);
                handlerOrdinalByService[descriptor.ServiceType] = currentOrdinal + 1;

                if (serviceRegistrationsByInterface.TryGetValue(descriptor.ServiceType, out var interfaceDescriptors))
                {
                    if (!concreteRegistrations.Contains(descriptor.HandlerType))
                    {
                        for (int i = 0; i < interfaceDescriptors.Count; i++)
                        {
                            if (interfaceDescriptors[i].ImplementationType == descriptor.HandlerType)
                            {
                                descriptor.AllowDirectActivation = true;
                                break;
                            }
                        }
                    }

                    var knownHandlers = registeredHandlerTypesByService[descriptor.ServiceType];
                    bool hasDecorator = false;
                    for (int i = 0; i < interfaceDescriptors.Count; i++)
                    {
                        var sd = interfaceDescriptors[i];
                        if (sd.ImplementationFactory is not null)
                        {
                            if (sd.ImplementationFactory.Target is not IPassThroughHandlerFactoryMarker)
                            {
                                hasDecorator = true;
                                break;
                            }
                        }
                        else if (sd.ImplementationInstance is not null)
                        {
                            if (!knownHandlers.Contains(sd.ImplementationInstance.GetType()))
                            {
                                hasDecorator = true;
                                break;
                            }
                        }
                        else if (sd.ImplementationType is not null && !knownHandlers.Contains(sd.ImplementationType))
                        {
                            hasDecorator = true;
                            break;
                        }
                    }

                    if (hasDecorator && currentOrdinal < interfaceDescriptors.Count)
                    {
                        descriptor.DecoratedServiceIndex = currentOrdinal;
                    }
                }

                registry.Register(token.EventType, descriptor);
            }

            return registry;
        });

        services.TryAddSingleton<MiddlewareRegistrationProbe>(_ =>
        {
            bool anyMiddleware = false;
            foreach (var sd in services)
            {
                if (sd.ServiceType == typeof(IEventMiddleware))
                {
                    anyMiddleware = true;
                    break;
                }
            }

            return new MiddlewareRegistrationProbe(anyMiddleware);
        });

        services.TryAddScoped<IEventBus>(sp =>
        {
            var registry = sp.GetRequiredService<IHandlerRegistry>();
            var resolvedOptions = sp.GetRequiredService<EventBusOptions>();
            var probe = sp.GetRequiredService<MiddlewareRegistrationProbe>();
            var logger = sp.GetService<ILogger<EventBus>>();

            Func<IReadOnlyList<IEventMiddleware>>? middlewareFactory = probe.HasMiddlewares
                ? () =>
                {
                    var items = sp.GetServices<IEventMiddleware>();
                    return items is IReadOnlyList<IEventMiddleware> list ? list : new List<IEventMiddleware>(items);
                }
            : null;

            return EventBus.CreateFromContainer(registry, sp, resolvedOptions, middlewareFactory, logger);
        });
        services.TryAddScoped<IEventPublisher>(sp => sp.GetRequiredService<IEventBus>());

        return services;
    }

    /// <summary>
    /// Registers a strongly typed event handler into the service collection and handler registry.
    /// </summary>
    /// <typeparam name="TEvent">The type of event to handle.</typeparam>
    /// <typeparam name="THandler">The type of the event handler implementation.</typeparam>
    /// <param name="services">The <see cref="IServiceCollection"/> to configure.</param>
    /// <param name="lifetime">The service lifetime for the handler. The default value is <see cref="ServiceLifetime.Scoped"/>.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddEventHandler<TEvent, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        this IServiceCollection services,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TEvent : IEvent
        where THandler : class, IEventHandler<TEvent>
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAdd(new ServiceDescriptor(typeof(THandler), typeof(THandler), lifetime));
        services.Add(new ServiceDescriptor(typeof(IEventHandler<TEvent>), PassThroughHandlerFactory<THandler>.Instance.Resolve, lifetime));

        HandlerInvoker<TEvent> typedInvoker = static (handlerInstance, eventInstance, ct) =>
            ((IEventHandler<TEvent>)handlerInstance).HandleAsync(eventInstance, ct);

        var descriptor = new HandlerDescriptor(
            typeof(THandler),
            typeof(IEventHandler<TEvent>),
            static (handlerInstance, eventInstance, ct) =>
                ((IEventHandler<TEvent>)handlerInstance).HandleAsync((TEvent)eventInstance, ct),
            typedInvoker)
        {
            ServiceEnumerableResolver = static sp => sp.GetServices<IEventHandler<TEvent>>()
        };

        services.AddSingleton(new HandlerRegistrationToken(typeof(TEvent), descriptor));

        return services;
    }

    /// <summary>
    /// Registers a strongly typed envelope event handler into the service collection and handler registry.
    /// </summary>
    /// <typeparam name="TEvent">The type of event contained in the envelope to handle.</typeparam>
    /// <typeparam name="THandler">The type of the envelope event handler implementation.</typeparam>
    /// <param name="services">The <see cref="IServiceCollection"/> to configure.</param>
    /// <param name="lifetime">The service lifetime for the handler. The default value is <see cref="ServiceLifetime.Scoped"/>.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddEnvelopeEventHandler<TEvent, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        this IServiceCollection services,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TEvent : IEvent
        where THandler : class, IEnvelopeEventHandler<TEvent>
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAdd(new ServiceDescriptor(typeof(THandler), typeof(THandler), lifetime));
        services.Add(new ServiceDescriptor(typeof(IEnvelopeEventHandler<TEvent>), PassThroughHandlerFactory<THandler>.Instance.Resolve, lifetime));

        HandlerInvoker<TEvent> typedInvoker = static (handlerInstance, eventInstance, ct) =>
        {
            var envelope = ResolveOrCreateEnvelope(eventInstance);
            return ((IEnvelopeEventHandler<TEvent>)handlerInstance).HandleAsync(envelope, ct);
        };

        var descriptor = new HandlerDescriptor(
            typeof(THandler),
            typeof(IEnvelopeEventHandler<TEvent>),
            static (handlerInstance, eventInstance, ct) =>
            {
                var typedEvent = (TEvent)eventInstance;
                var envelope = ResolveOrCreateEnvelope(typedEvent);
                return ((IEnvelopeEventHandler<TEvent>)handlerInstance).HandleAsync(envelope, ct);
            },
            typedInvoker)
        {
            ServiceEnumerableResolver = static sp => sp.GetServices<IEnvelopeEventHandler<TEvent>>()
        };

        services.AddSingleton(new HandlerRegistrationToken(typeof(TEvent), descriptor));

        return services;
    }

    /// <summary>
    /// Registers an event middleware into the pipeline with the specified lifetime.
    /// </summary>
    /// <typeparam name="TMiddleware">The type of the event middleware implementation.</typeparam>
    /// <param name="services">The <see cref="IServiceCollection"/> to configure.</param>
    /// <param name="lifetime">
    /// The service lifetime for the middleware. The default value is <see cref="ServiceLifetime.Transient"/>.
    /// </param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="lifetime"/> is <see cref="ServiceLifetime.Singleton"/> and <typeparamref name="TMiddleware"/>
    /// contains writable instance fields or non-thread-safe mutable collection fields.
    /// </exception>
    public static IServiceCollection AddEventMiddleware<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TMiddleware>(
        this IServiceCollection services,
        ServiceLifetime lifetime = ServiceLifetime.Transient)
        where TMiddleware : class, IEventMiddleware
    {
        ArgumentNullException.ThrowIfNull(services);

        if (lifetime == ServiceLifetime.Singleton)
        {
            ValidateSingletonMiddlewareSafety(typeof(TMiddleware));
        }

        services.Add(new ServiceDescriptor(typeof(IEventMiddleware), typeof(TMiddleware), lifetime));
        return services;
    }

    private static Envelopes.IEventEnvelope<TEvent> ResolveOrCreateEnvelope<TEvent>(TEvent eventInstance)
        where TEvent : IEvent
    {
        if (Context.EventContext.Current is Envelopes.IEventEnvelope<TEvent> matchingEnvelope)
        {
            return matchingEnvelope;
        }

        if (Context.EventContext.Current is { } activeEnvelope)
        {
            return new Envelopes.EventEnvelope<TEvent>(
                activeEnvelope.Id,
                activeEnvelope.Type,
                activeEnvelope.Version,
                activeEnvelope.OccurredAt,
                eventInstance,
                activeEnvelope.Metadata);
        }

        return Envelopes.EventEnvelope.Create(eventInstance, Context.EventContext.Metadata);
    }

    private static void ValidateSingletonMiddlewareSafety(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type middlewareType)
    {
        for (var currentType = middlewareType;
             currentType is not null && currentType != typeof(object);
             currentType = currentType.BaseType)
        {
            foreach (var field in currentType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (IsAsyncLocalField(field))
                {
                    continue;
                }

                if (!field.IsInitOnly)
                {
                    throw new InvalidOperationException(
                        $"Middleware '{middlewareType.FullName}' cannot be registered as Singleton because it contains " +
                        $"mutable instance field '{field.Name}' of type '{field.FieldType.Name}' (declared on '{currentType.Name}'). " +
                        "Singleton middlewares are shared across all concurrent event dispatches and must be fully thread-safe. " +
                        "Either use ServiceLifetime.Transient (default), ServiceLifetime.Scoped, " +
                        "or make the field readonly/AsyncLocal<T>.");
                }

                if (IsKnownNonThreadSafeMutableType(field.FieldType))
                {
                    throw new InvalidOperationException(
                        $"Middleware '{middlewareType.FullName}' cannot be registered as Singleton because readonly field '{field.Name}' " +
                        $"holds a non-thread-safe mutable collection or buffer of type '{field.FieldType.Name}'. " +
                        "Use ConcurrentDictionary, ImmutableCollections, AsyncLocal<T>, or ServiceLifetime.Transient/Scoped.");
                }
            }
        }
    }

    private static bool IsAsyncLocalField(FieldInfo field)
    {
        var fieldType = field.FieldType;
        return fieldType.IsGenericType &&
               fieldType.GetGenericTypeDefinition() == typeof(AsyncLocal<>);
    }

    private static bool IsKnownNonThreadSafeMutableType(Type fieldType)
    {
        if (fieldType.IsArray || fieldType == typeof(StringBuilder))
        {
            return true;
        }

        if (!fieldType.IsGenericType)
        {
            return false;
        }

        var genericDef = fieldType.GetGenericTypeDefinition();
        return genericDef == typeof(List<>) ||
               genericDef == typeof(Dictionary<,>) ||
               genericDef == typeof(HashSet<>) ||
               genericDef == typeof(Queue<>) ||
               genericDef == typeof(Stack<>) ||
               genericDef == typeof(LinkedList<>) ||
               genericDef == typeof(SortedDictionary<,>) ||
               genericDef == typeof(SortedList<,>) ||
               genericDef == typeof(SortedSet<>) ||
               genericDef == typeof(IList<>) ||
               genericDef == typeof(IDictionary<,>) ||
               genericDef == typeof(ICollection<>) ||
               genericDef == typeof(ISet<>);
    }

    private interface IPassThroughHandlerFactoryMarker;

    private sealed class PassThroughHandlerFactory<THandler> : IPassThroughHandlerFactoryMarker
        where THandler : notnull
    {
        public static readonly PassThroughHandlerFactory<THandler> Instance = new();
        private readonly Type _handlerType = typeof(THandler);

        public object Resolve(IServiceProvider sp) => sp.GetRequiredService(_handlerType);
    }

    private sealed record MiddlewareRegistrationProbe(bool HasMiddlewares);
}
