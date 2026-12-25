// Copyright © Erickson Lopez. MIT License.
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Contracts;

namespace EricksonLopez.Events.Bus.Middleware;

/// <summary>
/// Provides a middleware that guards against distributed causality loops or runaway reentrancy chains
/// by tracking causation depth monotonically using <see cref="AsyncLocal{T}"/>.
/// </summary>
public sealed class CausationDepthLimitMiddleware : IEventMiddleware
{
    /// <summary>
    /// Represents the default header name used to convey causality depth across transport boundaries.
    /// </summary>
    public const string CausationDepthHeaderName = "X-Causation-Depth";

    private static readonly AsyncLocal<int> s_causationDepth = new();

    /// <summary>
    /// Gets the maximum allowed causation depth before publication is rejected.
    /// </summary>
    public int MaxDepth { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="CausationDepthLimitMiddleware"/> class with an explicit depth limit.
    /// </summary>
    /// <param name="maxDepth">The maximum allowable causation depth. Must be greater than zero. The default value is <c>16</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDepth"/> is less than or equal to zero.</exception>
    public CausationDepthLimitMiddleware(int maxDepth = 16)
    {
        if (maxDepth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDepth), "Max depth must be greater than zero.");
        }

        MaxDepth = maxDepth;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CausationDepthLimitMiddleware"/> class synchronized with <see cref="EventBusOptions.MaxReentrancyDepth"/>.
    /// </summary>
    /// <param name="options">The configured <see cref="EventBusOptions"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="EventBusOptions.MaxReentrancyDepth"/> is less than or equal to zero.</exception>
    public CausationDepthLimitMiddleware(EventBusOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.MaxReentrancyDepth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "EventBusOptions.MaxReentrancyDepth must be greater than zero.");
        }

        MaxDepth = options.MaxReentrancyDepth;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="nextHandler"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The current causation depth has reached or exceeded <see cref="MaxDepth"/>.</exception>
    public async ValueTask InvokeAsync<TEvent>(
        TEvent eventInstance,
        EventMiddlewareDelegate<TEvent> nextHandler,
        CancellationToken cancellationToken) where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(nextHandler);

        int currentDepth = s_causationDepth.Value;

        if (currentDepth >= MaxDepth)
        {
            throw new InvalidOperationException(
                $"Causation depth limit ({MaxDepth}) exceeded for event '{typeof(TEvent).Name}'. " +
                $"Current depth: {currentDepth}. Possible distributed cyclic cascade. " +
                "Increase CausationDepthLimitMiddleware.MaxDepth or break the event chain.");
        }

        s_causationDepth.Value = currentDepth + 1;

        IDisposable? depthScope = null;
        if (Context.EventContext.Current is { } activeEnvelope)
        {
            var updatedMetadata = activeEnvelope.Metadata.WithHeader(
                CausationDepthHeaderName,
                (currentDepth + 1).ToString(CultureInfo.InvariantCulture));
            var updatedEnvelope = new Envelopes.EventEnvelope<TEvent>(
                activeEnvelope.Id,
                activeEnvelope.Type,
                activeEnvelope.Version,
                activeEnvelope.OccurredAt,
                eventInstance,
                updatedMetadata);
            depthScope = Context.EventContext.SetCurrent(updatedEnvelope);
        }

        try
        {
            await nextHandler(eventInstance, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            s_causationDepth.Value = currentDepth;
            depthScope?.Dispose();
        }
    }
}
