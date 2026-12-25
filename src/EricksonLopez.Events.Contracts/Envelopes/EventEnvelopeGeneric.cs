// Copyright © Erickson Lopez. MIT License.
using System;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Registry;

namespace EricksonLopez.Events.Envelopes;

/// <summary>
/// Represents an immutable envelope wrapping an event payload along with ambient metadata and transport headers.
/// </summary>
/// <remarks>
/// <para>Defaults are resolved at construction time:</para>
/// <list type="bullet">
/// <item><description>If <c>id</c> is empty, the envelope inherits <see cref="IEvent.Id"/> from the payload.</description></item>
/// <item><description>If <c>type</c> is empty, the semantic event type is resolved from <see cref="StaticEventTypeRegistry"/>.</description></item>
/// <item><description>If <c>version</c> is uninitialized, the schema version is resolved from <see cref="StaticEventTypeRegistry"/>.</description></item>
/// <item><description>If <c>occurredAt</c> is the default, the timestamp is inherited from the payload.</description></item>
/// </list>
/// </remarks>
/// <typeparam name="TEvent">The type of the event payload.</typeparam>
public sealed record EventEnvelope<TEvent> : IEventEnvelope<TEvent> where TEvent : IEvent
{
    private readonly EventType _type;
    private readonly EventVersion _version;
    private readonly TEvent _payload = default!;
    private readonly EventMetadata _metadata = EventMetadata.Empty;

    /// <inheritdoc />
    public EventId Id { get; init; }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The initialized value is empty (<see cref="EventType.IsEmpty"/> is <see langword="true"/>).</exception>
    public EventType Type
    {
        get => _type;
        init
        {
            if (value.IsEmpty)
            {
                throw new ArgumentException("Event envelope Type cannot be empty.", nameof(Type));
            }

            _type = value;
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The initialized value is uninitialized (<see cref="EventVersion.IsUninitialized"/> is <see langword="true"/>).</exception>
    public EventVersion Version
    {
        get => _version;
        init
        {
            if (value.IsUninitialized)
            {
                throw new ArgumentException("Event envelope Version cannot be uninitialized.", nameof(Version));
            }

            _version = value;
        }
    }

    /// <inheritdoc />
    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>Gets the strongly-typed event payload carried within this envelope.</summary>
    /// <exception cref="ArgumentNullException">The initialized value is <see langword="null"/>.</exception>
    public TEvent Payload
    {
        get => _payload;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Payload));
            _payload = value;
        }
    }

    /// <inheritdoc />
    public EventMetadata Metadata
    {
        get => _metadata;
        init => _metadata = value ?? EventMetadata.Empty;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventEnvelope{TEvent}"/> class wrapping the specified payload and optional metadata.
    /// </summary>
    /// <param name="payload">The event payload instance.</param>
    /// <param name="metadata">The optional ambient event metadata.</param>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    public EventEnvelope(TEvent payload, EventMetadata? metadata = null)
        : this(EventId.Empty, EventType.Empty, default, default, payload, metadata)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventEnvelope{TEvent}"/> class with the specified payload and envelope metadata.
    /// </summary>
    /// <param name="id">The unique identifier of the event.</param>
    /// <param name="type">The semantic event type.</param>
    /// <param name="version">The schema version of the event.</param>
    /// <param name="occurredAt">The timestamp when the event occurred.</param>
    /// <param name="payload">The event payload instance.</param>
    /// <param name="metadata">The optional ambient event metadata.</param>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    public EventEnvelope(
        EventId id,
        EventType type,
        EventVersion version,
        DateTimeOffset occurredAt,
        TEvent payload,
        EventMetadata? metadata = null)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var descriptor = StaticEventTypeRegistry.GetDescriptor<TEvent>();

        Id = id.IsEmpty ? payload.Id : id;
        Type = type.IsEmpty ? descriptor.EventType : type;
        Version = version.IsUninitialized ? descriptor.Version : version;
        OccurredAt = occurredAt == default ? payload.OccurredAt : occurredAt;
        Payload = payload;

        var meta = metadata ?? EventMetadata.Empty;
        if (string.IsNullOrEmpty(meta.Source) && !string.IsNullOrEmpty(descriptor.Source))
        {
            meta = meta with { Source = descriptor.Source };
        }

        Metadata = meta;
    }

    /// <inheritdoc />
    object IEventEnvelope.GetPayload() => Payload;
}
