// Copyright © Erickson Lopez. MIT License.
using System;
using AwesomeAssertions;
using EricksonLopez.Events.Identifiers;
using Xunit;

namespace EricksonLopez.Events.UnitTests.Adversarial.Identifiers;

[Trait("Category", "Unit")]
public sealed class IdentifiersDefaultInvariantsTests
{
    [Fact]
    public void DefaultTenantId_ToString_ReturnsEmptyString_HonoringNonNullContract()
    {
        // Validates EVT-MOD-001 Remediation:
        TenantId defaultTenant = default;

        string str = defaultTenant.ToString();
        str.Should().NotBeNull();
        str.Should().Be(string.Empty, "default(TenantId).ToString() returns string.Empty instead of null.");
    }

    [Fact]
    public void DefaultCorrelationId_ToString_ReturnsEmptyString_HonoringNonNullContract()
    {
        CorrelationId defaultCorrelation = default;

        string str = defaultCorrelation.ToString();
        str.Should().NotBeNull();
        str.Should().Be(string.Empty, "default(CorrelationId).ToString() returns string.Empty instead of null.");
    }

    [Fact]
    public void DefaultCausationId_ToString_ReturnsEmptyString_HonoringNonNullContract()
    {
        CausationId defaultCausation = default;

        string str = defaultCausation.ToString();
        str.Should().NotBeNull();
        str.Should().Be(string.Empty, "default(CausationId).ToString() returns string.Empty instead of null.");
    }

    [Fact]
    public void EventVersion_DefaultStruct_MaintainsConsistentEqualityAndStringRepresentation()
    {
        // Validates EVENTS-ID-001 Remediation:
        // default(EventVersion) preserves IsUninitialized == true (Leibniz-consistent inequality with V1)
        // while projecting effective Value == 1u and "1" string formatting.
        EventVersion defaultVersion = default;

        defaultVersion.IsUninitialized.Should().BeTrue();
        EventVersion.V1.IsUninitialized.Should().BeFalse();
        defaultVersion.Value.Should().Be(1u);
        defaultVersion.ToString().Should().Be("1");

        // String representations and numeric ordering match effective V1:
        (defaultVersion.ToString() == EventVersion.V1.ToString()).Should().BeTrue();
        defaultVersion.CompareTo(EventVersion.V1).Should().Be(0);

        // Leibniz's Law: unequal IsUninitialized observable properties entail structural inequality:
        (defaultVersion == EventVersion.V1).Should().BeFalse();
        (defaultVersion <= EventVersion.V1).Should().BeTrue();
    }
}
