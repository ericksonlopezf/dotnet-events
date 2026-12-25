// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AwesomeAssertions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;
using Xunit;

namespace EricksonLopez.Events.ArchitectureTests;

[Trait("Category", "Architecture")]
public sealed class ArchitectureRulesTests
{
    private static readonly Assembly ContractsAssembly = typeof(IEvent).Assembly;
    private static readonly Assembly EventsAssembly = typeof(EricksonLopez.Events.Bus.EventBus).Assembly;
    private static readonly Assembly SerializationAssembly = typeof(EricksonLopez.Events.Serialization.SystemTextJson.EventsJsonSerializerOptionsExtensions).Assembly;
    private static readonly Assembly OpenTelemetryAssembly = typeof(EricksonLopez.Events.OpenTelemetry.EventsOpenTelemetryExtensions).Assembly;
    private static readonly Assembly GeneratorsAssembly = typeof(EricksonLopez.Events.Generators.EventIncrementalGenerator).Assembly;
    private static readonly Assembly CloudEventsAssembly = typeof(EricksonLopez.Events.CloudEvents.CloudEvent<>).Assembly;
    private static readonly Assembly TestingAssembly = typeof(EricksonLopez.Events.Testing.FakeEventPublisher).Assembly;

    [Fact]
    public void EventsCore_WithForbiddenDependencies_ShouldNotDependOnInfrastructureOrBrokers()
    {
        var forbiddenDependencies = new[]
        {
            "Microsoft.AspNetCore",
            "Microsoft.EntityFrameworkCore",
            "Dapper",
            "MassTransit",
            "RabbitMQ.Client",
            "Confluent.Kafka",
            "Azure.Messaging.ServiceBus",
            "Amazon.SQS",
            "Newtonsoft.Json"
        };

        AssertHasNoForbiddenDependencies(
            ContractsAssembly,
            forbiddenDependencies,
            "Contracts package must not have any dependencies on infrastructure or brokers.");

        AssertHasNoForbiddenDependencies(
            EventsAssembly,
            forbiddenDependencies,
            "Core EventBus package must not have any dependencies on infrastructure or brokers.");
    }

    [Fact]
    public void Serialization_WithForbiddenDependencies_ShouldNotDependOnInfrastructureOrBrokers()
    {
        var forbiddenDependencies = new[]
        {
            "Microsoft.AspNetCore",
            "Microsoft.EntityFrameworkCore",
            "Dapper",
            "MassTransit",
            "RabbitMQ.Client",
            "Confluent.Kafka",
            "Azure.Messaging.ServiceBus",
            "Amazon.SQS",
            "Newtonsoft.Json"
        };

        AssertHasNoForbiddenDependencies(
            SerializationAssembly,
            forbiddenDependencies,
            "Serialization package must not have any dependencies on infrastructure or brokers.");
    }

    [Fact]
    public void OpenTelemetry_WithForbiddenDependencies_ShouldNotDependOnInfrastructureOrBrokers()
    {
        var forbiddenDependencies = new[]
        {
            "Microsoft.AspNetCore",
            "Microsoft.EntityFrameworkCore",
            "Dapper",
            "MassTransit",
            "RabbitMQ.Client",
            "Confluent.Kafka",
            "Azure.Messaging.ServiceBus",
            "Amazon.SQS",
            "System.Text.Json",
            "Newtonsoft.Json"
        };

        AssertHasNoForbiddenDependencies(
            OpenTelemetryAssembly,
            forbiddenDependencies,
            "OpenTelemetry package must not have any dependencies on infrastructure, brokers, or JSON serializers.");
    }

    [Fact]
    public void Generators_WithForbiddenDependencies_ShouldNotDependOnInfrastructureOrBrokers()
    {
        var forbiddenDependencies = new[]
        {
            "Microsoft.AspNetCore",
            "Microsoft.EntityFrameworkCore",
            "Dapper",
            "MassTransit",
            "RabbitMQ.Client",
            "Confluent.Kafka",
            "Azure.Messaging.ServiceBus",
            "Amazon.SQS",
            "System.Text.Json",
            "Newtonsoft.Json"
        };

        AssertHasNoForbiddenDependencies(
            GeneratorsAssembly,
            forbiddenDependencies,
            "Generators package must not have any dependencies on infrastructure, brokers, or runtime serializers.");
    }

    [Fact]
    public void CloudEvents_WithForbiddenDependencies_ShouldNotDependOnInfrastructureOrBrokers()
    {
        var forbiddenDependencies = new[]
        {
            "Microsoft.AspNetCore",
            "Microsoft.EntityFrameworkCore",
            "Dapper",
            "MassTransit",
            "RabbitMQ.Client",
            "Confluent.Kafka",
            "Azure.Messaging.ServiceBus",
            "Amazon.SQS",
            "Newtonsoft.Json"
        };

        AssertHasNoForbiddenDependencies(
            CloudEventsAssembly,
            forbiddenDependencies,
            "CloudEvents package must not have direct dependencies on message broker SDKs or ORMs.");
    }

    [Fact]
    public void Testing_WithForbiddenDependencies_ShouldNotDependOnInfrastructureOrBrokers()
    {
        var forbiddenDependencies = new[]
        {
            "Microsoft.AspNetCore",
            "Microsoft.EntityFrameworkCore",
            "Dapper",
            "MassTransit",
            "RabbitMQ.Client",
            "Confluent.Kafka",
            "Azure.Messaging.ServiceBus",
            "Amazon.SQS",
            "Newtonsoft.Json"
        };

        AssertHasNoForbiddenDependencies(
            TestingAssembly,
            forbiddenDependencies,
            "Testing utilities package must not have direct dependencies on message broker SDKs or ORMs.");
    }

    [Fact]
    public void Identifiers_WhenInNamespace_ShouldBeValueTypesAndImmutable()
    {
        var identifierTypes = ContractsAssembly.GetExportedTypes()
            .Where(t => t.Namespace == typeof(EventId).Namespace)
            .ToList();

        identifierTypes.Should().NotBeEmpty("Identifier types must exist in the domain.");

        foreach (var type in identifierTypes)
        {
            type.IsValueType.Should().BeTrue($"{type.FullName} must be a value type (readonly struct/record struct) for zero heap allocation.");

            // Verify all instance fields are readonly / init-only
            var instanceFields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var field in instanceFields)
            {
                field.IsInitOnly.Should().BeTrue($"Field {field.Name} in {type.Name} must be readonly/init-only to guarantee immutability.");
            }
        }
    }

    [Fact]
    public void EventContracts_WhenDefined_ShouldInheritFromIEvent()
    {
        typeof(IDomainEvent).Should().Implement<IEvent>();
        typeof(IIntegrationEvent).Should().Implement<IEvent>();
    }

    [Fact]
    public void CoreTypes_WhenInAssembly_ShouldResideInEricksonLopezEventsNamespace()
    {
        AssertPublicTypesResideInNamespace(EventsAssembly, "EricksonLopez.Events");
    }

    [Fact]
    public void SerializationTypes_WhenInAssembly_ShouldResideInEricksonLopezEventsSerializationNamespace()
    {
        AssertPublicTypesResideInNamespace(SerializationAssembly, "EricksonLopez.Events.Serialization");
    }

    [Fact]
    public void OpenTelemetryTypes_WhenInAssembly_ShouldResideInEricksonLopezEventsOpenTelemetryNamespace()
    {
        AssertPublicTypesResideInNamespace(OpenTelemetryAssembly, "EricksonLopez.Events.OpenTelemetry");
    }

    [Fact]
    public void GeneratorsTypes_WhenInAssembly_ShouldResideInEricksonLopezEventsGeneratorsNamespace()
    {
        AssertPublicTypesResideInNamespace(GeneratorsAssembly, "EricksonLopez.Events.Generators");
    }

    [Fact]
    public void CloudEventsTypes_WhenInAssembly_ShouldResideInEricksonLopezEventsCloudEventsNamespace()
    {
        AssertPublicTypesResideInNamespace(CloudEventsAssembly, "EricksonLopez.Events.CloudEvents");
    }

    [Fact]
    public void TestingTypes_WhenInAssembly_ShouldResideInEricksonLopezEventsTestingNamespace()
    {
        AssertPublicTypesResideInNamespace(TestingAssembly, "EricksonLopez.Events.Testing");
    }

    private static void AssertPublicTypesResideInNamespace(Assembly assembly, string expectedNamespacePrefix)
    {
        var publicTypes = assembly.GetTypes()
            .Where(static t => t.IsPublic)
            .ToList();

        publicTypes.Should().NotBeEmpty($"Assembly '{assembly.GetName().Name}' must expose at least one public type.");

        var nonCompliantTypes = publicTypes
            .Where(t => t.Namespace is null ||
                        (!t.Namespace.Equals(expectedNamespacePrefix, StringComparison.Ordinal) &&
                         !t.Namespace.StartsWith(expectedNamespacePrefix + ".", StringComparison.Ordinal)))
            .Select(static t => t.FullName ?? t.Name)
            .ToList();

        nonCompliantTypes.Should().BeEmpty(
            $"All public types in '{assembly.GetName().Name}' must reside in namespace '{expectedNamespacePrefix}'.");
    }

    private static void AssertHasNoForbiddenDependencies(
        Assembly assembly,
        IReadOnlyList<string> forbiddenDependencies,
        string because)
    {
        var violations = new HashSet<string>(StringComparer.Ordinal);

        foreach (var referencedAssembly in assembly.GetReferencedAssemblies())
        {
            if (MatchesForbiddenPrefix(referencedAssembly.Name, forbiddenDependencies))
            {
                violations.Add($"AssemblyReference:{referencedAssembly.Name}");
            }
        }

        const BindingFlags AllDeclared =
            BindingFlags.Public |
            BindingFlags.NonPublic |
            BindingFlags.Instance |
            BindingFlags.Static |
            BindingFlags.DeclaredOnly;

        foreach (var type in assembly.GetTypes())
        {
            InspectTypeDependency(type.BaseType, type, forbiddenDependencies, violations);

            foreach (var iface in type.GetInterfaces())
            {
                InspectTypeDependency(iface, type, forbiddenDependencies, violations);
            }

            foreach (var field in type.GetFields(AllDeclared))
            {
                InspectTypeDependency(field.FieldType, type, forbiddenDependencies, violations);
            }

            foreach (var prop in type.GetProperties(AllDeclared))
            {
                InspectTypeDependency(prop.PropertyType, type, forbiddenDependencies, violations);
            }

            foreach (var method in type.GetMethods(AllDeclared))
            {
                InspectTypeDependency(method.ReturnType, type, forbiddenDependencies, violations);
                foreach (var param in method.GetParameters())
                {
                    InspectTypeDependency(param.ParameterType, type, forbiddenDependencies, violations);
                }
            }

            foreach (var ctor in type.GetConstructors(AllDeclared))
            {
                foreach (var param in ctor.GetParameters())
                {
                    InspectTypeDependency(param.ParameterType, type, forbiddenDependencies, violations);
                }
            }
        }

        violations.Should().BeEmpty(because);
    }

    private static void InspectTypeDependency(
        Type? dependencyType,
        Type ownerType,
        IReadOnlyList<string> forbiddenDependencies,
        HashSet<string> violations)
    {
        if (dependencyType is null || dependencyType.IsGenericParameter)
        {
            return;
        }

        while (dependencyType.HasElementType)
        {
            dependencyType = dependencyType.GetElementType()!;
            if (dependencyType.IsGenericParameter)
            {
                return;
            }
        }

        if (dependencyType.IsGenericType)
        {
            foreach (var arg in dependencyType.GetGenericArguments())
            {
                InspectTypeDependency(arg, ownerType, forbiddenDependencies, violations);
            }
        }

        if (MatchesForbiddenPrefix(dependencyType.Namespace, forbiddenDependencies) ||
            MatchesForbiddenPrefix(dependencyType.Assembly.GetName().Name, forbiddenDependencies))
        {
            violations.Add($"{ownerType.FullName}->{dependencyType.FullName}");
        }
    }

    private static bool MatchesForbiddenPrefix(string? candidate, IReadOnlyList<string> forbiddenDependencies)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        for (int i = 0; i < forbiddenDependencies.Count; i++)
        {
            var forbidden = forbiddenDependencies[i];
            if (candidate.Equals(forbidden, StringComparison.OrdinalIgnoreCase) ||
                candidate.StartsWith(forbidden + ".", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
