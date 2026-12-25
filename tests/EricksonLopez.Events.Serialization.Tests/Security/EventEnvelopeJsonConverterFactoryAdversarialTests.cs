// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using AwesomeAssertions;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Serialization.SystemTextJson.Converters;
using Xunit;

namespace EricksonLopez.Events.Serialization.Tests.Security;

[Trait("Category", "Security")]
public sealed class EventEnvelopeJsonConverterFactoryAdversarialTests
{
    private sealed record SampleValidEvent(EventId Id, DateTimeOffset OccurredAt, string Value) : IEvent;
    private sealed record NonEventRecord(Guid Id, string Name);
    private interface ICustomInterface { }

    [Fact]
    public void CanConvert_MandatedAdversarialTypes_ReturnsExpectedBooleansWithoutCrashing()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        // 1. typeof(EventEnvelope<>) (open generic -> false)
        bool openGeneric = factory.CanConvert(typeof(EventEnvelope<>));
        openGeneric.Should().BeFalse("Open generic typeof(EventEnvelope<>) must be rejected by CanConvert");

        // 2. Non-IEvent generic types (int does not implement IEvent -> false)
        // Note: C# compile-time constraint 'where TEvent : IEvent' prevents writing typeof(EventEnvelope<int>) directly (CS0311).
        // We challenge non-IEvent generic types such as List<int>, Tuple<int>, and dynamically emitted unconstrained generic types.
        bool genericIntList = factory.CanConvert(typeof(List<int>));
        genericIntList.Should().BeFalse("List<int> where int does not implement IEvent must be rejected");

        bool genericIntTuple = factory.CanConvert(typeof(Tuple<int>));
        genericIntTuple.Should().BeFalse("Tuple<int> where int does not implement IEvent must be rejected");

        // Dynamically generated unconstrained type with same generic name
        var ab = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("AdversarialDyn"), AssemblyBuilderAccess.Run);
        var mb = ab.DefineDynamicModule("DynMod");
        var tb = mb.DefineType("EricksonLopez.Events.Envelopes.EventEnvelope`1", TypeAttributes.Public);
        tb.DefineGenericParameters("TEvent");
        var dynamicGenericDef = tb.CreateType();
        var dynamicIntEnvelope = dynamicGenericDef.MakeGenericType(typeof(int));

        bool dynamicIntResult = factory.CanConvert(dynamicIntEnvelope);
        dynamicIntResult.Should().BeFalse("Dynamically synthesized EventEnvelope<int> must be rejected");

        // 3. typeof(IEventEnvelope<>) (open generic interface -> false)
        bool openInterface = factory.CanConvert(typeof(IEventEnvelope<>));
        openInterface.Should().BeFalse("Open generic interface typeof(IEventEnvelope<>) must be rejected");

        // 4. typeof(IEventEnvelope<SampleValidEvent>) (closed interface -> false)
        bool closedInterface = factory.CanConvert(typeof(IEventEnvelope<SampleValidEvent>));
        closedInterface.Should().BeFalse("Interface typeof(IEventEnvelope<SampleValidEvent>) must be rejected; factory only converts concrete EventEnvelope<T>");

        // 5. typeof(EventEnvelope<SampleValidEvent>) (concrete closed type -> true)
        bool closedConcrete = factory.CanConvert(typeof(EventEnvelope<SampleValidEvent>));
        closedConcrete.Should().BeTrue("Concrete closed typeof(EventEnvelope<SampleValidEvent>) must be accepted");
    }

    [Theory]
    [InlineData(typeof(NonEventRecord))]
    [InlineData(typeof(string))]
    [InlineData(typeof(int))]
    [InlineData(typeof(object))]
    [InlineData(typeof(List<EventEnvelope<SampleValidEvent>>))]
    [InlineData(typeof(IEvent))]
    [InlineData(typeof(ICustomInterface))]
    [InlineData(typeof(Nullable<int>))]
    public void CanConvert_AdditionalAdversarialTypes_CleanlyRejectsWithoutExceptions(Type typeToTest)
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        // Must evaluate gracefully without throwing any unhandled exception or crash
        Action act = () => factory.CanConvert(typeToTest);
        act.Should().NotThrow("CanConvert must safely evaluate non-target types without throwing");

        factory.CanConvert(typeToTest).Should().BeFalse();
    }

    [Fact]
    public void CanConvert_NullArgument_ThrowsArgumentNullException()
    {
        var factory = new EventEnvelopeJsonConverterFactory();

        Action act = () => factory.CanConvert(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void CreateConverter_WhenCanConvertIsTrue_SuccessfullyCreatesConverter()
    {
        var factory = new EventEnvelopeJsonConverterFactory();
        var options = new JsonSerializerOptions();

        var converter = factory.CreateConverter(typeof(EventEnvelope<SampleValidEvent>), options);

        converter.Should().NotBeNull();
        converter.Should().BeOfType<EventEnvelopeJsonConverter<SampleValidEvent>>();
    }

    [Fact]
    public void CreateConverter_NullArguments_ThrowsArgumentNullException()
    {
        var factory = new EventEnvelopeJsonConverterFactory();
        var options = new JsonSerializerOptions();

        Action act1 = () => factory.CreateConverter(null!, options);
        act1.Should().Throw<ArgumentNullException>();

        Action act2 = () => factory.CreateConverter(typeof(EventEnvelope<SampleValidEvent>), null!);
        act2.Should().Throw<ArgumentNullException>();
    }
}
