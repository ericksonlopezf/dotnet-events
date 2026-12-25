// Copyright © Erickson Lopez. MIT License.
using System;
using EricksonLopez.Events.Identifiers;

namespace EricksonLopez.Events.Exceptions;

/// <summary>
/// Represents errors that occur when an event type or event handler registration is not found.
/// </summary>
public sealed class EventTypeNotFoundException : InvalidOperationException
{
    /// <summary>
    /// Gets the unresolved semantic event type.
    /// </summary>
    public EventType EventType { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventTypeNotFoundException"/> class for the specified event type.
    /// </summary>
    /// <param name="eventType">The unresolved event type identifier.</param>
    public EventTypeNotFoundException(EventType eventType)
        : base($"Event type '{eventType}' is not registered in the event registry.")
    {
        EventType = eventType;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventTypeNotFoundException"/> class with a custom error message.
    /// </summary>
    /// <param name="eventType">The unresolved event type identifier.</param>
    /// <param name="message">The error message that explains the reason for the exception.</param>
    public EventTypeNotFoundException(EventType eventType, string message)
        : base(message)
    {
        EventType = eventType;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventTypeNotFoundException"/> class with a custom error message and inner exception.
    /// </summary>
    /// <param name="eventType">The unresolved event type identifier.</param>
    /// <param name="message">The error message that explains the reason for the exception.</param>
    /// <param name="innerException">The exception that is the cause of the current exception.</param>
    public EventTypeNotFoundException(EventType eventType, string message, Exception innerException)
        : base(message, innerException)
    {
        EventType = eventType;
    }
}
