// Copyright © Erickson Lopez. MIT License.
using Xunit;

namespace EricksonLopez.Events.Concurrency.Tests;

/// <summary>
/// Defines an xUnit test collection that prevents parallel interference on global <c>StaticEventTypeRegistry</c> stress tests.
/// </summary>
[CollectionDefinition("StaticRegistryConcurrency", DisableParallelization = true)]
public sealed class StaticRegistryConcurrencyTestGroup;
