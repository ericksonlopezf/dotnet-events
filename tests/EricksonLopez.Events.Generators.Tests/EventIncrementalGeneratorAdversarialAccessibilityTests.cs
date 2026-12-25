// Copyright © Erickson Lopez. MIT License.
using System.Linq;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Xunit;

namespace EricksonLopez.Events.Generators.Tests;

public sealed class EventIncrementalGeneratorAdversarialAccessibilityTests
{
    [Fact]
    public void Generator_AdversarialAccessibilityCases_ProducesZeroDiagnostics_AndCleanlyExcludesInaccessibleTypes()
    {
        // Challenge 4 adversarial nested accessibility combinations:
        // 1. Public event nested in private class
        // 2. Public handler nested in file-scoped class (file class)
        // 3. Public event nested in internal class nested in public class
        // 4. Public event nested in private record struct
        // Plus valid public event & handler to ensure generator still operates.
        var sourceCode = @"
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace AdversarialAccessibilityApp
{
    // Valid public event & handler
    public sealed record ValidPublicEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;

    public sealed class ValidPublicHandler : IEventHandler<ValidPublicEvent>
    {
        public ValueTask HandleAsync(ValidPublicEvent evt, CancellationToken ct = default) => ValueTask.CompletedTask;
    }

    // Case 1: Public event nested in private class
    public class EnclosingClassForPrivate
    {
        private class PrivateNestedClass
        {
            public sealed record PublicEventInPrivateClass(EventId Id, DateTimeOffset OccurredAt) : IEvent;
        }
    }

    // Case 2: Public handler nested in file-scoped class
    file class FileScopedClassContainer
    {
        public sealed class PublicHandlerInFileClass : IEventHandler<ValidPublicEvent>
        {
            public ValueTask HandleAsync(ValidPublicEvent evt, CancellationToken ct = default) => ValueTask.CompletedTask;
        }
    }

    // Case 3: Public event nested in internal class nested in public class
    public class PublicOuterClass
    {
        internal class InternalMiddleClass
        {
            public sealed record PublicEventInInternalClassInPublicClass(EventId Id, DateTimeOffset OccurredAt) : IEvent;
        }
    }

    // Case 4: Public event in private record struct
    public class EnclosingClassForStruct
    {
        private record struct PrivateRecordStructContainer
        {
            public sealed record PublicEventInPrivateRecordStruct(EventId Id, DateTimeOffset OccurredAt) : IEvent;
        }
    }
}
";

        // Arrange
        var compilation = RoslynTestBed.CreateCompilation(sourceCode, "AdversarialAccessibilityCompilation");

        // Act
        var runResult = RoslynTestBed.RunGenerator(
            new EventIncrementalGenerator(),
            compilation,
            out var outputCompilation,
            out var generatorDiagnostics);

        // Assert Generator Diagnostics
        generatorDiagnostics.Should().BeEmpty("Generator itself must not produce any diagnostic warnings or errors");

        // Assert Output Compilation Diagnostics (Must be 0 errors, specifically no CS0122 or CS9051)
        var outputDiagnostics = outputCompilation.GetDiagnostics();
        var errors = outputDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();

        errors.Should().BeEmpty(
            "Output compilation must have zero compile errors; inaccessible nested types must not cause CS0122 or CS9051. Errors found: {0}",
            string.Join("; ", errors.Select(e => $"{e.Id}: {e.GetMessage()}")));

        // Verify Generated Trees
        var registryTree = runResult.GeneratedTrees.FirstOrDefault(t => t.FilePath.Contains("GeneratedEventRegistry"));
        registryTree.Should().NotBeNull("GeneratedEventRegistry must be generated for valid types");

        var registrySource = registryTree!.ToString();
        // Valid event MUST be included
        registrySource.Should().Contain("ValidPublicEvent");

        // Adversarial types MUST NOT be included
        registrySource.Should().NotContain("PublicEventInPrivateClass");
        registrySource.Should().NotContain("PublicEventInInternalClassInPublicClass");
        registrySource.Should().NotContain("PublicEventInPrivateRecordStruct");

        var extensionsTree = runResult.GeneratedTrees.FirstOrDefault(t => t.FilePath.Contains("GeneratedEventServiceCollectionExtensions"));
        extensionsTree.Should().NotBeNull("GeneratedEventServiceCollectionExtensions must be generated for valid handlers");

        var extensionsSource = extensionsTree!.ToString();
        // Valid handler MUST be included
        extensionsSource.Should().Contain("ValidPublicHandler");

        // File-scoped handler MUST NOT be included
        extensionsSource.Should().NotContain("PublicHandlerInFileClass");
    }

    [Fact]
    public void Generator_DeeplyNestedInaccessibleTypes_AllLevelsEvaluatedCleanly()
    {
        // Challenge: Public event nested inside Public -> Internal -> Public -> Private
        var sourceCode = @"
using System;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

namespace DeeplyNestedApp
{
    public class Level1Public
    {
        internal class Level2Internal
        {
            public class Level3Public
            {
                private class Level4Private
                {
                    public sealed record DeeplyNestedEvent(EventId Id, DateTimeOffset OccurredAt) : IEvent;
                }
            }
        }
    }
}
";
        var compilation = RoslynTestBed.CreateCompilation(sourceCode, "DeeplyNestedCompilation");
        var runResult = RoslynTestBed.RunGenerator(
            new EventIncrementalGenerator(),
            compilation,
            out var outputCompilation,
            out var generatorDiagnostics);

        generatorDiagnostics.Should().BeEmpty();
        var errors = outputCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        errors.Should().BeEmpty();

        var registryTree = runResult.GeneratedTrees.FirstOrDefault(t => t.FilePath.Contains("GeneratedEventRegistry"));
        if (registryTree != null)
        {
            var registrySource = registryTree.ToString();
            registrySource.Should().NotContain("DeeplyNestedEvent");
        }
    }
}
