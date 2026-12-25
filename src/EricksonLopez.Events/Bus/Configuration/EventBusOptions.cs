// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Events.Bus.Configuration;

/// <summary>
/// Provides configuration options for the in-process event bus.
/// </summary>
public sealed class EventBusOptions
{
    /// <summary>
    /// Gets or sets the execution mode for handlers dispatching the same event.
    /// </summary>
    /// <value>
    /// An <see cref="EventExecutionMode"/> value. The default value is <see cref="EventExecutionMode.Sequential"/>.
    /// Cannot be combined with <see cref="HandlerScopePolicy.ReuseAmbientScope"/> when set to <see cref="EventExecutionMode.Parallel"/>.
    /// </value>
    public EventExecutionMode ExecutionMode { get; set; } = EventExecutionMode.Sequential;

    /// <summary>
    /// Gets or sets the error handling policy applied when handler failures occur.
    /// </summary>
    /// <value>
    /// An <see cref="ErrorHandlingPolicy"/> value. The default value is <see cref="ErrorHandlingPolicy.FailFast"/>.
    /// </value>
    public ErrorHandlingPolicy ErrorPolicy { get; set; } = ErrorHandlingPolicy.FailFast;

    /// <summary>
    /// Gets or sets a value indicating whether an exception is thrown when publishing an event with no registered handlers.
    /// </summary>
    /// <value>
    /// <see langword="true"/> to throw <see cref="EricksonLopez.Events.Exceptions.EventTypeNotFoundException"/> when no handlers are registered;
    /// otherwise, <see langword="false"/>. The default value is <see langword="false"/>.
    /// </value>
    public bool ThrowOnUnregisteredEvent { get; set; }

    /// <summary>
    /// Gets or sets the maximum allowable reentrancy depth for nested event dispatch chains before throwing an exception.
    /// </summary>
    /// <value>
    /// A positive integer specifying the maximum nested dispatch depth in call levels. The default value is <c>10</c>.
    /// Must be greater than zero.
    /// </value>
    public int MaxReentrancyDepth { get; set; } = 10;

    /// <summary>
    /// Gets or sets the maximum total number of nested cascade event publications allowed within a single root publish operation.
    /// </summary>
    /// <remarks>
    /// Guards against exponential fan-out amplification bombs even when <see cref="MaxReentrancyDepth"/> is not exceeded.
    /// </remarks>
    /// <value>
    /// A positive integer specifying the maximum total cascade dispatches per root operation. The default value is <c>1024</c>.
    /// Must be greater than zero.
    /// </value>
    public int MaxTotalCascadeDispatches { get; set; } = 1024;

    /// <summary>
    /// Gets or sets the dependency injection scope resolution policy for event handlers.
    /// </summary>
    /// <value>
    /// A <see cref="HandlerScopePolicy"/> value. The default value is <see cref="HandlerScopePolicy.Auto"/>.
    /// Cannot be <see cref="HandlerScopePolicy.ReuseAmbientScope"/> when <see cref="ExecutionMode"/> is <see cref="EventExecutionMode.Parallel"/>.
    /// </value>
    public HandlerScopePolicy ScopePolicy { get; set; } = HandlerScopePolicy.Auto;

    /// <summary>
    /// Gets or sets the maximum degree of parallelism when executing in parallel mode.
    /// </summary>
    /// <value>
    /// A non-negative integer specifying the maximum number of concurrent handler executions, or <c>0</c> for unbounded parallelism.
    /// The default value is <c>0</c>. Cannot be negative.
    /// </value>
    public int MaxDegreeOfParallelism { get; set; }

    /// <summary>
    /// Gets or sets an optional filter deciding which custom header keys are inherited by child events published inside a handler.
    /// </summary>
    /// <value>
    /// A predicate accepting a header key and returning <see langword="true"/> to propagate it, or <see langword="null"/>
    /// to use the default hop-specific header exclusion policy. The default value is <see langword="null"/>.
    /// </value>
    public Func<string, bool>? PropagatedHeaderFilter { get; set; }

    /// <summary>
    /// Validates the event bus configuration options, ensuring concurrency invariants and valid depth limits.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <see cref="MaxReentrancyDepth"/> or <see cref="MaxTotalCascadeDispatches"/> is less than or equal to zero,
    /// <see cref="MaxDegreeOfParallelism"/> is negative, or <see cref="ExecutionMode"/> is <see cref="EventExecutionMode.Parallel"/>
    /// while <see cref="ScopePolicy"/> is <see cref="HandlerScopePolicy.ReuseAmbientScope"/>.
    /// </exception>
    public void Validate()
    {
        if (MaxReentrancyDepth <= 0)
        {
            throw new InvalidOperationException($"{nameof(MaxReentrancyDepth)} must be greater than zero.");
        }

        if (MaxTotalCascadeDispatches <= 0)
        {
            throw new InvalidOperationException($"{nameof(MaxTotalCascadeDispatches)} must be greater than zero.");
        }

        if (MaxDegreeOfParallelism < 0)
        {
            throw new InvalidOperationException($"{nameof(MaxDegreeOfParallelism)} cannot be negative.");
        }

        if (ExecutionMode == EventExecutionMode.Parallel && ScopePolicy == HandlerScopePolicy.ReuseAmbientScope)
        {
            throw new InvalidOperationException(
                $"Configuring {nameof(ExecutionMode)} as '{nameof(EventExecutionMode.Parallel)}' with {nameof(ScopePolicy)} as '{nameof(HandlerScopePolicy.ReuseAmbientScope)}' is forbidden. " +
                "Concurrent handlers sharing a single scoped service provider risk corrupting non-thread-safe dependencies (such as DbContext). " +
                $"Use '{nameof(HandlerScopePolicy.CreatePerHandler)}' or '{nameof(HandlerScopePolicy.Auto)}' instead.");
        }
    }
}
