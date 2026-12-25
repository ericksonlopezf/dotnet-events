// Copyright © Erickson Lopez. MIT License.
using Xunit;

namespace EricksonLopez.Events.UnitTests.Common;

/// <summary>
/// Defines an xUnit test collection that groups tests interacting with static ActivitySource and Meter instances.
/// </summary>
[CollectionDefinition("Diagnostics", DisableParallelization = true)]
public sealed class DiagnosticsTestFixture;

/// <summary>
/// Defines an xUnit test collection that serializes tests mutating both diagnostics listeners and <c>StaticEventTypeRegistry</c>.
/// </summary>
[CollectionDefinition("DiagnosticsAndStaticRegistry", DisableParallelization = true)]
public sealed class DiagnosticsAndStaticRegistryTestGroup;
