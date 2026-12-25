// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;

namespace EricksonLopez.Events.Context;

/// <summary>
/// Provides ambient context for the event envelope currently being processed within the asynchronous execution flow.
/// </summary>
public static class EventContext
{
    private static readonly AsyncLocal<IEventEnvelope?> s_current = new();

    private static readonly AsyncLocal<IEventExecutionTracker?> s_tracker = new();

    /// <summary>
    /// Gets the envelope of the event currently being processed, or <see langword="null"/> if no event envelope is active.
    /// </summary>
    public static IEventEnvelope? Current => s_current.Value;

    /// <summary>
    /// Gets the ambient event metadata of the event currently being processed, or <see langword="null"/>.
    /// </summary>
    public static EventMetadata? Metadata => s_current.Value?.Metadata;

    /// <summary>
    /// Gets the non-empty tenant identifier of the current event, or <see langword="null"/> when no envelope is active or the tenant identifier is empty.
    /// </summary>
    public static TenantId? TenantId =>
        s_current.Value?.Metadata is { TenantId: { IsEmpty: false } tenantId } ? tenantId : null;

    /// <summary>
    /// Gets the non-empty correlation identifier of the current event, or <see langword="null"/> when no envelope is active or the correlation identifier is empty.
    /// </summary>
    public static CorrelationId? CorrelationId =>
        s_current.Value?.Metadata is { CorrelationId: { IsEmpty: false } correlationId } ? correlationId : null;

    /// <summary>
    /// Gets the non-empty causation identifier of the current event, or <see langword="null"/> when no envelope is active or the causation identifier is empty.
    /// </summary>
    public static CausationId? CausationId =>
        s_current.Value?.Metadata is { CausationId: { IsEmpty: false } causationId } ? causationId : null;

    /// <summary>
    /// Gets the ambient event execution tracker, or <see langword="null"/> if no tracker is active.
    /// </summary>
    public static IEventExecutionTracker? ExecutionTracker => s_tracker.Value;

    /// <summary>
    /// Determines whether the specified handler has already completed processing for the given event ID.
    /// </summary>
    /// <remarks>
    /// Events with an empty <see cref="EventId"/> (<see cref="EventId.Empty"/>) always return <see langword="false"/>
    /// and are never deduplicated across instances.
    /// </remarks>
    /// <param name="eventId">The unique event identifier.</param>
    /// <param name="handlerType">The type of the event handler.</param>
    /// <returns><see langword="true"/> if <paramref name="eventId"/> is non-empty and the handler has completed processing; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="handlerType"/> is <see langword="null"/>.</exception>
    public static bool IsHandlerCompleted(EventId eventId, Type handlerType)
    {
        ArgumentNullException.ThrowIfNull(handlerType);
        if (eventId.IsEmpty)
        {
            return false;
        }

        return s_tracker.Value?.IsCompleted(eventId, handlerType) ?? false;
    }

    /// <summary>
    /// Marks the specified handler as completed processing for the given event ID.
    /// </summary>
    /// <remarks>
    /// Events with an empty <see cref="EventId"/> (<see cref="EventId.Empty"/>) are ignored to prevent cross-instance poisoning.
    /// </remarks>
    /// <param name="eventId">The unique event identifier.</param>
    /// <param name="handlerType">The type of the event handler.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handlerType"/> is <see langword="null"/>.</exception>
    public static void MarkHandlerCompleted(EventId eventId, Type handlerType)
    {
        ArgumentNullException.ThrowIfNull(handlerType);
        if (eventId.IsEmpty)
        {
            return;
        }

        s_tracker.Value?.MarkCompleted(eventId, handlerType);
    }

    /// <summary>
    /// Clears any ambient event envelope and execution tracker attached to the current asynchronous execution flow.
    /// </summary>
    public static void Clear()
    {
        s_current.Value = null;
        s_tracker.Value = null;
    }

    /// <summary>
    /// Sets the current event execution tracker within an ambient asynchronous scope.
    /// </summary>
    /// <param name="tracker">The event execution tracker to attach.</param>
    /// <returns>A disposable scope that restores the previous tracker upon disposal.</returns>
    public static IDisposable SetExecutionTracker(IEventExecutionTracker? tracker)
    {
        var previous = s_tracker.Value;
        s_tracker.Value = tracker;
        return new TrackerScope(previous, tracker);
    }

    /// <summary>
    /// Sets the current event envelope within an ambient asynchronous scope.
    /// </summary>
    /// <param name="envelope">The event envelope to attach to the ambient context.</param>
    /// <returns>A disposable scope that restores the previous ambient envelope upon disposal.</returns>
    public static IDisposable SetCurrent(IEventEnvelope? envelope)
    {
        var previous = s_current.Value;
        s_current.Value = envelope;
        return new Scope(previous, envelope);
    }

    private sealed class Scope(IEventEnvelope? previous, IEventEnvelope? current) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0 &&
                ReferenceEquals(s_current.Value, current))
            {
                s_current.Value = previous;
            }
        }
    }

    private sealed class TrackerScope(IEventExecutionTracker? previous, IEventExecutionTracker? current) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0 &&
                ReferenceEquals(s_tracker.Value, current))
            {
                s_tracker.Value = previous;
            }
        }
    }
}
