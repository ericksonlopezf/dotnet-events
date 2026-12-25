// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using AwesomeAssertions;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using Xunit;

namespace EricksonLopez.Events.Security.Tests;

[Trait("Category", "Security")]
[Trait("SubCategory", "CasingCollation")]
public sealed class EventMetadataCasingAndCollationAttackTests
{
    [Theory]
    [InlineData("x-api-key")]
    [InlineData("X-API-KEY")]
    [InlineData("X-Api-Key")]
    [InlineData("x-ApI-kEy")]
    public void EventMetadata_TryGetHeader_RetrievesValue_UnderAnyAsciiCasingPermutation(string queryKey)
    {
        // Arrange
        var metadata = new EventMetadataBuilder()
            .WithCorrelationId("corr-1")
            .WithHeader("X-Api-Key", "super-secret-token-12345")
            .Build();

        // Act
        bool found = metadata.TryGetHeader(queryKey, out var value);

        // Assert: Must match under OrdinalIgnoreCase
        found.Should().BeTrue();
        value.Should().Be("super-secret-token-12345");
    }

    [Fact]
    public void EventMetadata_WithHeader_OverwritesExistingKey_RegardlessOfCasingWithoutDuplicateKeys()
    {
        // Arrange
        var m1 = new EventMetadataBuilder()
            .WithHeader("X-TENANT-TIER", "Community")
            .Build();

        // Act: Overwrite with lowercase key
        var m2 = m1.WithHeader("x-tenant-tier", "Enterprise");

        // Assert: Must overwrite Community with Enterprise; total custom header count remains 1!
        m2.CustomHeaders.Count.Should().Be(1, "Case-insensitive headers must overwrite rather than duplicate.");
        m2.TryGetHeader("X-Tenant-Tier", out var val).Should().BeTrue();
        val.Should().Be("Enterprise");
    }

    [Fact]
    public void EventMetadata_CollationAttack_OrdinalIgnoreCase_PreventsTurkishIVulnerability()
    {
        // In Turkish collation (tr-TR):
        // Upper-case of 'i' (U+0069) is '\u0130' (LATIN CAPITAL LETTER I WITH DOT ABOVE)
        // Lower-case of 'I' (U+0049) is '\u0131' (LATIN SMALL LETTER DOTLESS I)
        // Systems using CurrentCultureIgnoreCase can suffer authentication bypass when running on Turkish servers.
        // EventMetadata mandates StringComparer.OrdinalIgnoreCase, which guarantees invariant byte-level folding.

        // Arrange
        var metadata = new EventMetadataBuilder()
            .WithHeader("TITLE", "SecureAdminDocument")
            .WithHeader("file", "payroll.csv")
            .Build();

        // Act & Assert
        // 1. Standard ASCII case insensitive match succeeds:
        metadata.TryGetHeader("title", out var titleVal).Should().BeTrue();
        titleVal.Should().Be("SecureAdminDocument");

        metadata.TryGetHeader("FILE", out var fileVal).Should().BeTrue();
        fileVal.Should().Be("payroll.csv");

        // 2. Turkish dotless i ('ı') must NOT match ASCII 'I':
        metadata.TryGetHeader("t\u0131tle", out _).Should().BeFalse(
            "Dotless 'ı' must not match ASCII 'I' under OrdinalIgnoreCase");

        // 3. Turkish dotted I ('İ') must NOT match ASCII 'i':
        metadata.TryGetHeader("f\u0130le", out _).Should().BeFalse(
            "Dotted capital 'İ' must not match ASCII 'i' under OrdinalIgnoreCase");
    }

    [Fact]
    public void EventMetadata_EqualsAndGetHashCode_HarmonizedUnderDifferentHeaderCasing()
    {
        // Arrange: Two metadata instances identical in content, differing solely in header key casing
        var m1 = new EventMetadataBuilder()
            .WithCorrelationId("C-1")
            .WithCausationId("K-1")
            .WithTenantId("T-1")
            .WithHeader("X-Security-Policy", "Strict")
            .Build();

        var m2 = new EventMetadataBuilder()
            .WithCorrelationId("C-1")
            .WithCausationId("K-1")
            .WithTenantId("T-1")
            .WithHeader("x-security-policy", "Strict")
            .Build();

        // Act & Assert
        m1.Equals(m2).Should().BeTrue("Metadata comparison must be case-insensitive for headers");
        m2.Equals(m1).Should().BeTrue();
        m1.GetHashCode().Should().Be(m2.GetHashCode(), "Identical headers differing only in casing must yield identical hash codes");
    }

    [Fact]
    public void EventMetadata_DirectOrdinalFrozenDictionary_NormalizedToOrdinalIgnoreCase()
    {
        // Arrange: A raw FrozenDictionary created with default StringComparer.Ordinal
        var rawOrdinalDict = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["X-Custom-Header"] = "SecretValue"
        }.ToFrozenDictionary(StringComparer.Ordinal);

        // Act: Pass directly to EventMetadata constructor (EVT-DAT-003 scenario)
        var metadata = new EventMetadata(
            CorrelationId.Empty,
            CausationId.Empty,
            TenantId.Empty,
            customHeaders: rawOrdinalDict);

        // Assert: EventMetadata normalizes internal storage to OrdinalIgnoreCase
        metadata.TryGetHeader("x-custom-header", out var val).Should().BeTrue(
            "Constructor must enforce OrdinalIgnoreCase even when supplied with an Ordinal dictionary");
        val.Should().Be("SecretValue");
    }
}
