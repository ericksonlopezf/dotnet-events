// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Diagnostics;
using EricksonLopez.Events.Metadata;

namespace EricksonLopez.Events.OpenTelemetry;

/// <summary>
/// Represents extracted W3C Trace Context and Baggage values from an <see cref="EventMetadata"/> carrier.
/// </summary>
/// <remarks>
/// A <see langword="default"/> instance has <see cref="HasActivityContext"/> equal to <see langword="false"/> and
/// a <see langword="null"/> <see cref="Baggage"/> list, whereas <see cref="EventTraceContextPropagator.Extract"/>
/// always initializes <see cref="Baggage"/> to a non-null read-only list.
/// </remarks>
/// <param name="ActivityContext">The extracted W3C <see cref="System.Diagnostics.ActivityContext"/>, or <c>default</c> when none is present.</param>
/// <param name="Baggage">The extracted W3C baggage key-value pairs.</param>
public readonly record struct EventTracePropagationContext(
    ActivityContext ActivityContext,
    IReadOnlyList<KeyValuePair<string, string?>> Baggage)
{
    /// <summary>
    /// Gets a value indicating whether a valid W3C <see cref="System.Diagnostics.ActivityContext"/> was extracted.
    /// </summary>
    public bool HasActivityContext => ActivityContext != default;
}
