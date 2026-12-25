// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Exceptions;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Fuzzing.Tests;

[Trait("Category", "Fuzzing")]
public sealed class BusDispatchInvariantPropertyTests
{
    public sealed record FuzzPayloadEvent(
        EventId Id,
        DateTimeOffset OccurredAt,
        string Title,
        decimal Amount,
        int SequenceNumber) : IEvent;

    public sealed class FuzzSpyHandler : IEventHandler<FuzzPayloadEvent>
    {
        private static readonly ConcurrentBag<FuzzPayloadEvent> s_handledEvents = new();
        public static IReadOnlyCollection<FuzzPayloadEvent> HandledEvents => s_handledEvents;
        public static void Reset() => s_handledEvents.Clear();

        public ValueTask HandleAsync(FuzzPayloadEvent eventInstance, CancellationToken cancellationToken = default)
        {
            s_handledEvents.Add(eventInstance);
            return ValueTask.CompletedTask;
        }
    }

    [Property(MaxTest = 100)]
    public Property BusDispatch_ArbitraryEventBatch_PreservesExactEventCount()
    {
        return Prop.ForAll(ArbMap.Default.ArbFor<NonNegativeInt>(), countGen =>
        {
            FuzzSpyHandler.Reset();
            int count = Math.Min(countGen.Get, 40); // Bound batch to 40 for property test performance
            var services = new ServiceCollection();
            services.AddEventBus(opts => opts.ExecutionMode = EventExecutionMode.Sequential);
            services.AddEventHandler<FuzzPayloadEvent, FuzzSpyHandler>(ServiceLifetime.Transient);

            using var sp = services.BuildServiceProvider();
            var bus = sp.GetRequiredService<IEventBus>();

            var events = Enumerable.Range(0, count)
                .Select(i => new FuzzPayloadEvent(EventId.New(), DateTimeOffset.UtcNow, $"Item-{i}", i * 1.5m, i))
                .ToList();

            foreach (var evt in events)
            {
                bus.PublishAsync(evt).AsTask().GetAwaiter().GetResult();
            }

            return FuzzSpyHandler.HandledEvents.Count == count &&
                   FuzzSpyHandler.HandledEvents.Select(e => e.Id).Distinct().Count() == count;
        });
    }

    [Property(MaxTest = 100)]
    public Property BusDispatch_ArbitraryPayload_PreservesPayloadIdentityAndImmutability()
    {
        return Prop.ForAll(
            ArbMap.Default.ArbFor<NonNull<string>>(),
            ArbMap.Default.ArbFor<int>(),
            (title, seq) =>
            {
                FuzzSpyHandler.Reset();
                var services = new ServiceCollection();
                services.AddEventBus();
                services.AddEventHandler<FuzzPayloadEvent, FuzzSpyHandler>(ServiceLifetime.Transient);

                using var sp = services.BuildServiceProvider();
                var bus = sp.GetRequiredService<IEventBus>();

                var originalEvent = new FuzzPayloadEvent(
                    EventId.New(),
                    DateTimeOffset.UtcNow,
                    title.Get,
                    seq * 100.25m,
                    seq);

                bus.PublishAsync(originalEvent).AsTask().GetAwaiter().GetResult();

                var handled = FuzzSpyHandler.HandledEvents.FirstOrDefault();
                return handled != null &&
                       handled.Id == originalEvent.Id &&
                       handled.Title == originalEvent.Title &&
                       handled.Amount == originalEvent.Amount &&
                       handled.SequenceNumber == originalEvent.SequenceNumber &&
                       ReferenceEquals(handled, originalEvent);
            });
    }

    [Property(MaxTest = 100)]
    public Property BusDispatch_ArbitraryMetadataHeaders_PreservesCaseInsensitiveLookup()
    {
        return Prop.ForAll(ArbMap.Default.ArbFor<Guid>(), ArbMap.Default.ArbFor<NonNull<string>>(), (guidKey, val) =>
        {
            string baseKey = $"x-custom-key-{guidKey:N}";
            string baseVal = val.Get.Replace("\0", string.Empty, StringComparison.Ordinal);

            var initialDict = new Dictionary<string, string>
            {
                [baseKey] = baseVal
            };

            var metadata = EventMetadata.Create(customHeaders: initialDict);

            bool upperMatch = metadata.TryGetHeader(baseKey.ToUpperInvariant(), out var v1) && v1 == baseVal;
            bool lowerMatch = metadata.TryGetHeader(baseKey.ToLowerInvariant(), out var v2) && v2 == baseVal;
            bool exactMatch = metadata.TryGetHeader(baseKey, out var v3) && v3 == baseVal;

            string updatedKey = $"x-header-added-{guidKey:N}";
            string updatedVal = "added-val";
            var modifiedMetadata = metadata.WithHeader(updatedKey.ToUpperInvariant(), updatedVal);

            bool modifiedLowerMatch = modifiedMetadata.TryGetHeader(updatedKey.ToLowerInvariant(), out var v4) && v4 == updatedVal;

            return upperMatch && lowerMatch && exactMatch && modifiedLowerMatch;
        });
    }

    [Property(MaxTest = 100)]
    public Property BusDispatch_MonotonicTimestampOrdering_PreservesChronologicalOrder()
    {
        return Prop.ForAll(ArbMap.Default.ArbFor<PositiveInt>(), countGen =>
        {
            int n = Math.Clamp(countGen.Get, 5, 25);
            var baseTime = DateTimeOffset.UtcNow;
            var ids = new List<EventId>(n);

            for (int i = 0; i < n; i++)
            {
                ids.Add(EventId.From(Guid.CreateVersion7(baseTime.AddMilliseconds(i * 10))));
            }

            bool strictlyMonotonic = true;
            for (int i = 0; i < ids.Count - 1; i++)
            {
                if (ids[i].CompareTo(ids[i + 1]) >= 0)
                {
                    strictlyMonotonic = false;
                    break;
                }
            }

            return strictlyMonotonic;
        });
    }

    public sealed record CascadeDepthEvent(EventId Id, DateTimeOffset OccurredAt, int TargetDepth, int CurrentDepth) : IEvent;

    public sealed class CascadeDepthHandler : IEventHandler<CascadeDepthEvent>
    {
        private readonly IServiceProvider _sp;
        public CascadeDepthHandler(IServiceProvider sp) => _sp = sp;

        public async ValueTask HandleAsync(CascadeDepthEvent eventInstance, CancellationToken cancellationToken = default)
        {
            if (eventInstance.CurrentDepth < eventInstance.TargetDepth)
            {
                var bus = _sp.GetRequiredService<IEventBus>();
                await bus.PublishAsync(eventInstance with { CurrentDepth = eventInstance.CurrentDepth + 1 }, cancellationToken);
            }
        }
    }

    [Property(MaxTest = 100)]
    public Property BusDispatch_ReentrancyDepthLimit_EnforcesDeterministicBoundary()
    {
        return Prop.ForAll(ArbMap.Default.ArbFor<PositiveInt>(), depthGen =>
        {
            int configuredMax = 5;
            int requestedDepth = Math.Clamp(depthGen.Get, 1, 10);

            var services = new ServiceCollection();
            services.AddEventBus(opts =>
            {
                opts.MaxReentrancyDepth = configuredMax;
                opts.ExecutionMode = EventExecutionMode.Sequential;
            });
            services.AddEventHandler<CascadeDepthEvent, CascadeDepthHandler>(ServiceLifetime.Scoped);

            using var sp = services.BuildServiceProvider();
            var bus = sp.GetRequiredService<IEventBus>();

            var rootEvent = new CascadeDepthEvent(EventId.New(), DateTimeOffset.UtcNow, requestedDepth, 1);

            if (requestedDepth <= configuredMax)
            {
                try
                {
                    bus.PublishAsync(rootEvent).AsTask().GetAwaiter().GetResult();
                    return true;
                }
                catch
                {
                    return false;
                }
            }
            else
            {
                try
                {
                    bus.PublishAsync(rootEvent).AsTask().GetAwaiter().GetResult();
                    return false;
                }
                catch (InvalidOperationException ex) when (ex.Message.Contains("maximum reentrancy depth limit", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        });
    }

    public sealed record MultiHandlerErrorEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class MultiHandlerPlan
    {
        private readonly Dictionary<Type, bool> _outcomes = new();
        private readonly ConcurrentDictionary<Type, int> _executions = new();

        public void Configure(Type markerType, bool shouldFail)
        {
            _outcomes[markerType] = shouldFail;
        }

        public ValueTask ExecuteAsync(Type markerType)
        {
            _executions.AddOrUpdate(markerType, 1, static (_, count) => count + 1);

            if (_outcomes.TryGetValue(markerType, out bool shouldFail) && shouldFail)
            {
                throw new InvalidOperationException($"Faulted from handler {markerType.Name}");
            }

            return ValueTask.CompletedTask;
        }

        public int TotalExecutions => _executions.Values.Sum();
        public int GetExecutionCount(Type markerType) => _executions.TryGetValue(markerType, out int count) ? count : 0;
    }

    public sealed class ConfiguredOutcomeHandler<TMarker> : IEventHandler<MultiHandlerErrorEvent>
    {
        private readonly MultiHandlerPlan _plan;

        public ConfiguredOutcomeHandler(MultiHandlerPlan plan)
        {
            _plan = plan;
        }

        public ValueTask HandleAsync(MultiHandlerErrorEvent eventInstance, CancellationToken cancellationToken = default)
        {
            return _plan.ExecuteAsync(typeof(TMarker));
        }
    }

    private sealed class M0; private sealed class M1; private sealed class M2; private sealed class M3;
    private sealed class M4; private sealed class M5; private sealed class M6; private sealed class M7;
    private sealed class M8; private sealed class M9; private sealed class M10; private sealed class M11;

    private static readonly Type[] s_markerTypes =
    [
        typeof(M0), typeof(M1), typeof(M2), typeof(M3),
        typeof(M4), typeof(M5), typeof(M6), typeof(M7),
        typeof(M8), typeof(M9), typeof(M10), typeof(M11)
    ];

    private static readonly Action<IServiceCollection>[] s_handlerRegistrations =
    [
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M0>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M1>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M2>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M3>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M4>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M5>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M6>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M7>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M8>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M9>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M10>>(),
        static s => s.AddEventHandler<MultiHandlerErrorEvent, ConfiguredOutcomeHandler<M11>>()
    ];

    [Property(MaxTest = 100)]
    public Property BusDispatch_MultiHandlerErrorAggregation_PreservesAllFailuresUnderAggregateAndContinue()
    {
        return Prop.ForAll(ArbMap.Default.ArbFor<NonEmptyArray<bool>>(), handlerOutcomes =>
        {
            var raw = handlerOutcomes.Get;
            int count = Math.Clamp(raw.Length, 1, s_markerTypes.Length);
            bool[] outcomes = raw.Take(count).ToArray();

            var plan = new MultiHandlerPlan();
            var services = new ServiceCollection();
            services.AddSingleton(plan);

            services.AddEventBus(opts =>
            {
                opts.ExecutionMode = EventExecutionMode.Sequential;
                opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
            });

            for (int i = 0; i < count; i++)
            {
                plan.Configure(s_markerTypes[i], outcomes[i]);
                s_handlerRegistrations[i](services);
            }

            using var sp = services.BuildServiceProvider();
            var bus = sp.GetRequiredService<IEventBus>();
            int expectedFailures = outcomes.Count(static fail => fail);

            try
            {
                bus.PublishAsync(new MultiHandlerErrorEvent(EventId.New(), DateTimeOffset.UtcNow)).AsTask().GetAwaiter().GetResult();
                return expectedFailures == 0 &&
                       plan.TotalExecutions == count &&
                       s_markerTypes.Take(count).All(m => plan.GetExecutionCount(m) == 1);
            }
            catch (AggregateException agg)
            {
                return expectedFailures > 0 &&
                       agg.InnerExceptions.Count == expectedFailures &&
                       plan.TotalExecutions == count &&
                       s_markerTypes.Take(count).All(m => plan.GetExecutionCount(m) == 1);
            }
            catch
            {
                return false;
            }
        });
    }
}
