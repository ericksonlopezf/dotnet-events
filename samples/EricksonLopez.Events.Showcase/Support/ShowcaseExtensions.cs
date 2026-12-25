// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Execution;
using EricksonLopez.Events.Bus.Registry;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Registry;

namespace EricksonLopez.Events.Showcase.Support;

public static class ShowcaseAssert
{
    public static void True(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Assertion failed: {message}");
        }
    }

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Assertion failed ({message}): expected '{expected}', actual '{actual}'.");
        }
    }
}

public sealed class VerboseSequentialExecutionStrategy : IExecutionStrategy
{
    private int _executedCount;
    public int ExecutedCount => Volatile.Read(ref _executedCount);

    public async ValueTask ExecuteAsync<TEvent>(
        IReadOnlyList<HandlerDescriptor> handlers,
        TEvent eventInstance,
        IServiceProvider serviceProvider,
        EventBusOptions options,
        CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(eventInstance);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(options);

        List<Exception>? exceptions = null;
        for (int i = 0; i < handlers.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var descriptor = handlers[i];
            object? instance = serviceProvider.GetService(descriptor.HandlerType)
                ?? serviceProvider.GetService(descriptor.ServiceType);
            if (instance is null)
            {
                continue;
            }

            try
            {
                await descriptor.Invoker(instance, eventInstance, cancellationToken);
                Interlocked.Increment(ref _executedCount);
            }
            catch (Exception ex) when (options.ErrorPolicy == ErrorHandlingPolicy.AggregateAndContinue)
            {
                exceptions ??= new List<Exception>();
                exceptions.Add(ex);
            }
        }

        if (exceptions is not null)
        {
            throw new EventDispatchException(typeof(TEvent), exceptions);
        }
    }
}

public sealed class InMemoryExecutionTracker : IEventExecutionTracker
{
    private readonly ConcurrentDictionary<(EventId, Type), byte> _completed = new();

    public int TrackedCount => _completed.Count;

    public bool IsCompleted(EventId eventId, Type handlerType)
    {
        ArgumentNullException.ThrowIfNull(handlerType);
        return _completed.ContainsKey((eventId, handlerType));
    }

    public void MarkCompleted(EventId eventId, Type handlerType)
    {
        ArgumentNullException.ThrowIfNull(handlerType);
        _completed.TryAdd((eventId, handlerType), 0);
    }
}

public sealed class CustomEventTypeRegistry : IEventTypeRegistry
{
    private readonly Dictionary<EventType, EventTypeDescriptor> _byType = new();
    private readonly Dictionary<(EventType, EventVersion), EventTypeDescriptor> _byVersioned = new();
    private readonly Dictionary<Type, EventTypeDescriptor> _byClr = new();

    public CustomEventTypeRegistry(params EventTypeDescriptor[] descriptors)
    {
        foreach (var descriptor in descriptors)
        {
            _byType[descriptor.EventType] = descriptor;
            _byVersioned[(descriptor.EventType, descriptor.Version)] = descriptor;
            _byClr[descriptor.ClrType] = descriptor;
        }
    }

    public bool TryGetDescriptor(EventType eventType, [NotNullWhen(true)] out EventTypeDescriptor? descriptor) =>
        _byType.TryGetValue(eventType, out descriptor);

    public bool TryGetDescriptor(EventType eventType, EventVersion version, [NotNullWhen(true)] out EventTypeDescriptor? descriptor) =>
        _byVersioned.TryGetValue((eventType, version), out descriptor);

    public bool TryGetDescriptor(Type clrType, [NotNullWhen(true)] out EventTypeDescriptor? descriptor)
    {
        ArgumentNullException.ThrowIfNull(clrType);
        return _byClr.TryGetValue(clrType, out descriptor);
    }

    public bool TryGetDescriptor<TEvent>([NotNullWhen(true)] out EventTypeDescriptor? descriptor) where TEvent : IEvent =>
        _byClr.TryGetValue(typeof(TEvent), out descriptor);

    public IReadOnlyCollection<EventTypeDescriptor> GetAllDescriptors() => _byClr.Values;
}

public sealed record OutboxMessageRecord(
    EventId Id,
    EventType EventType,
    EventVersion Version,
    string PayloadJson,
    DateTimeOffset CreatedAtUtc);

public sealed class InMemoryOutboxStore
{
    private readonly ConcurrentQueue<OutboxMessageRecord> _records = new();
    private readonly ShowcaseJsonContext _jsonContext;

    public InMemoryOutboxStore(JsonSerializerOptions serializerOptions)
    {
        ArgumentNullException.ThrowIfNull(serializerOptions);
        _jsonContext = new ShowcaseJsonContext(serializerOptions);
    }

    public IReadOnlyCollection<OutboxMessageRecord> Records => _records.ToArray();

    public ValueTask EnqueueAsync(IEventEnvelope envelope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        cancellationToken.ThrowIfCancellationRequested();

        string json = JsonSerializer.Serialize(envelope, _jsonContext.IEventEnvelope);
        _records.Enqueue(new OutboxMessageRecord(
            envelope.Id,
            envelope.Type,
            envelope.Version,
            json,
            DateTimeOffset.UtcNow));

        return ValueTask.CompletedTask;
    }

    public IEventEnvelope? DeserializeRecord(OutboxMessageRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return JsonSerializer.Deserialize(record.PayloadJson, _jsonContext.IEventEnvelope);
    }
}
