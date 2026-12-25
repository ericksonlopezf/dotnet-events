// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Events.Bus.Registry;

/// <summary>
/// Represents a registered event handler and its invocation metadata.
/// </summary>
public sealed class HandlerDescriptor
{
    /// <summary>
    /// Gets the concrete implementation type of the handler.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    public Type HandlerType { get; }

    /// <summary>
    /// Gets the resolved service interface type.
    /// </summary>
    public Type ServiceType { get; }

    /// <summary>
    /// Gets the invocation delegate that executes the handler asynchronously.
    /// </summary>
    public Func<object, object, CancellationToken, ValueTask> Invoker { get; }

    /// <summary>
    /// Gets the strongly typed invocation delegate, if available, avoiding boxing for value-type events.
    /// </summary>
    public object? TypedInvoker { get; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="HandlerType"/> was confirmed registered via its
    /// <see cref="ServiceType"/> in <c>IServiceCollection</c> without a separate concrete <see cref="HandlerType"/> registration,
    /// permitting O(1) direct activation per isolated handler scope instead of O(N) enumerable enumeration.
    /// </summary>
    internal bool AllowDirectActivation { get; set; }

    /// <summary>
    /// Gets or sets the zero-based registration index within <see cref="ServiceType"/> when a DI decorator
    /// has replaced the pass-through interface registration, or <c>-1</c> when undecorated.
    /// </summary>
    internal int DecoratedServiceIndex { get; set; } = -1;

    /// <summary>
    /// Gets or sets an AOT-safe delegate returning all registered instances of <see cref="ServiceType"/>
    /// from an <see cref="IServiceProvider"/> (used for polymorphic and decorated interface resolution).
    /// </summary>
    internal Func<IServiceProvider, IEnumerable<object?>>? ServiceEnumerableResolver { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="HandlerDescriptor"/> class with the specified types, invocation delegate, and optional typed invoker.
    /// </summary>
    /// <param name="handlerType">The concrete handler implementation type.</param>
    /// <param name="serviceType">The service interface type.</param>
    /// <param name="invoker">The invoker delegate.</param>
    /// <param name="typedInvoker">The optional strongly typed invoker delegate.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handlerType"/>, <paramref name="serviceType"/>, or <paramref name="invoker"/> is <see langword="null"/>.</exception>
    public HandlerDescriptor(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type handlerType,
        Type serviceType,
        Func<object, object, CancellationToken, ValueTask> invoker,
        object? typedInvoker = null)
    {
        HandlerType = handlerType ?? throw new ArgumentNullException(nameof(handlerType));
        ServiceType = serviceType ?? throw new ArgumentNullException(nameof(serviceType));
        Invoker = invoker ?? throw new ArgumentNullException(nameof(invoker));
        TypedInvoker = typedInvoker;
    }
}
