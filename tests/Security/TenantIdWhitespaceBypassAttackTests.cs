// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Events.Bus;
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Events.Security.Tests;

[Trait("Category", "Security")]
[Trait("SubCategory", "MultiTenancy")]
public sealed class TenantIdWhitespaceBypassAttackTests
{
    public sealed record SecurityProbeEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   ")]
    [InlineData("\t")]
    [InlineData("\r\n")]
    [InlineData(" \t \r\n ")]
    public void TenantId_PureWhitespace_EvaluatesToIsEmptyTrue(string whitespaceString)
    {
        // Arrange & Act
        var tenant = new TenantId(whitespaceString);
        var tenantFrom = TenantId.From(whitespaceString);

        // Assert: Must evaluate as empty
        tenant.IsEmpty.Should().BeTrue("Whitespace-only tenant strings must be classified as empty");
        tenantFrom.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("   ")]
    [InlineData("\t")]
    [InlineData("\r\n")]
    public void TenantId_WhitespaceString_EqualsTenantIdEmptyAndZeroHashCode(string whitespaceString)
    {
        // Arrange
        var t1 = new TenantId(whitespaceString);
        var tEmpty = TenantId.Empty;

        // Act & Assert
        (t1 == tEmpty).Should().BeTrue("Whitespace TenantId must equate to TenantId.Empty");
        t1.Equals(tEmpty).Should().BeTrue();
        tEmpty.Equals(t1).Should().BeTrue();
        t1.GetHashCode().Should().Be(0, "Empty / whitespace TenantId must hash to 0");
        t1.CompareTo(tEmpty).Should().Be(0, "Empty / whitespace TenantId must compare equivalent to TenantId.Empty");
    }

    [Fact]
    public void TenantId_TryParse_WithWhitespace_ReturnsTrueAndSetsEmptyTenantId()
    {
        // Act
        bool parsed = TenantId.TryParse("   ", null, out var result);

        // Assert
        parsed.Should().BeTrue();
        result.IsEmpty.Should().BeTrue();
        (result == TenantId.Empty).Should().BeTrue();
    }

    [Fact]
    public async Task CausationDepthLimitMiddleware_WithZeroDepthHeader_ShouldNotBypassLimit()
    {
        // Reproduces Audit finding ATK-001:
        // Attacker injects "X-Causation-Depth: 0" in incoming headers to attempt resetting reentrancy depth counter.
        // The middleware must track depth via AsyncLocal<int>, ignoring incoming header injection.

        // Arrange
        var services = new ServiceCollection();
        services.AddEventBus(opts => opts.ExecutionMode = EventExecutionMode.Sequential);
        services.AddSingleton<IEventMiddleware>(new CausationDepthLimitMiddleware(maxDepth: 3));

        services.AddEventHandler<SecurityProbeEvent, ReentrantAttackHandler>(ServiceLifetime.Singleton);

        var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IEventBus>();

        // Act
        Func<Task> act = async () =>
        {
            var meta = new EventMetadataBuilder()
                .WithHeader(CausationDepthLimitMiddleware.CausationDepthHeaderName, "0")
                .Build();
            var env = EventEnvelope.Create(new SecurityProbeEvent(EventId.New(), DateTimeOffset.UtcNow), meta);
            await bus.PublishEnvelopeAsync(env);
        };

        // Assert: Middleware throws InvalidOperationException when depth limit (3) is exceeded,
        // proving header injection attack ATK-001 fails to bypass depth limit!
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Causation depth limit (3) exceeded*");
    }

    private sealed class ReentrantAttackHandler : IEventHandler<SecurityProbeEvent>
    {
        private readonly IEventBus _bus;
        private int _counter;

        public ReentrantAttackHandler(IEventBus bus) => _bus = bus;

        public async ValueTask HandleAsync(SecurityProbeEvent @event, CancellationToken cancellationToken = default)
        {
            if (++_counter < 10)
            {
                // Attacker attempts to spoof depth 0 on each nested call:
                var forgedMeta = new EventMetadataBuilder()
                    .WithHeader(CausationDepthLimitMiddleware.CausationDepthHeaderName, "0")
                    .Build();
                var forgedEnv = EventEnvelope.Create(new SecurityProbeEvent(EventId.New(), DateTimeOffset.UtcNow), forgedMeta);
                await _bus.PublishEnvelopeAsync(forgedEnv, cancellationToken);
            }
        }
    }
}
