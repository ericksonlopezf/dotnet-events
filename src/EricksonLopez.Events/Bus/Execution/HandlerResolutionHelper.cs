// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Events.Bus.Execution;

internal static class HandlerResolutionHelper
{
    public static object? ResolveHandler<TEvent>(
        IServiceProvider serviceProvider,
        HandlerDescriptor descriptor,
        Dictionary<Type, object?>? fallbackCache = null,
        bool isIsolatedScope = false)
        where TEvent : IEvent =>
        ResolveHandler<TEvent>(serviceProvider, descriptor, out _, fallbackCache, isIsolatedScope);

    public static object? ResolveHandler<TEvent>(
        IServiceProvider serviceProvider,
        HandlerDescriptor descriptor,
        out bool ownsCreatedInstance,
        Dictionary<Type, object?>? fallbackCache = null,
        bool isIsolatedScope = false)
        where TEvent : IEvent
    {
        ownsCreatedInstance = false;

        if (descriptor.DecoratedServiceIndex >= 0)
        {
            var decoratedServices = EnumerateServices<TEvent>(serviceProvider, descriptor);
            if (decoratedServices is not null)
            {
                int currentIndex = 0;
                foreach (var svc in decoratedServices)
                {
                    if (currentIndex == descriptor.DecoratedServiceIndex)
                    {
                        return svc;
                    }

                    currentIndex++;
                }
            }
        }

        var instance = serviceProvider.GetService(descriptor.HandlerType);
        if (instance is not null)
        {
            return instance;
        }

        if (descriptor.AllowDirectActivation && isIsolatedScope)
        {
            ownsCreatedInstance = true;
            return ActivatorUtilities.CreateInstance(serviceProvider, descriptor.HandlerType);
        }

        if (fallbackCache is not null && fallbackCache.TryGetValue(descriptor.HandlerType, out var cached))
        {
            return cached;
        }

        var directServices = EnumerateServices<TEvent>(serviceProvider, descriptor);
        if (directServices is not null)
        {
            object? matched = null;
            foreach (var svc in directServices)
            {
                if (svc is not null)
                {
                    var svcType = svc.GetType();
                    fallbackCache?.TryAdd(svcType, svc);

                    if (matched is null && (svcType == descriptor.HandlerType || descriptor.HandlerType.IsAssignableFrom(svcType)))
                    {
                        matched = svc;
                    }
                }
            }

            if (matched is not null)
            {
                return matched;
            }
        }

        return serviceProvider.GetService(descriptor.ServiceType);
    }

    private static IEnumerable<object?>? EnumerateServices<TEvent>(
        IServiceProvider serviceProvider,
        HandlerDescriptor descriptor)
        where TEvent : IEvent
    {
        if (descriptor.ServiceEnumerableResolver is not null)
        {
            return descriptor.ServiceEnumerableResolver(serviceProvider);
        }

        if (descriptor.ServiceType == typeof(IEventHandler<TEvent>))
        {
            return serviceProvider.GetService<IEnumerable<IEventHandler<TEvent>>>();
        }

        if (descriptor.ServiceType == typeof(IEnvelopeEventHandler<TEvent>))
        {
            return serviceProvider.GetService<IEnumerable<IEnvelopeEventHandler<TEvent>>>();
        }

        return null;
    }
}
