using System;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

public class GameplayEventPayloadTests
{
    [Test]
    public void PayloadBase_IsAbstract()
    {
        Assert.That(
            typeof(GameplayEventPayload).IsAbstract,
            Is.True);
    }

    [Test]
    public void PayloadBase_HasNoPublicConstructors()
    {
        Assert.That(
            typeof(GameplayEventPayload).GetConstructors(),
            Is.Empty);
    }

    [Test]
    public void PayloadBase_ConstructorIsInternal()
    {
        var constructors =
            typeof(GameplayEventPayload).GetConstructors(
                BindingFlags.Instance |
                BindingFlags.NonPublic);

        Assert.That(constructors.Length, Is.EqualTo(1));

        Assert.That(
            constructors[0].IsAssembly,
            Is.True);
    }

    [TestCase(typeof(CardGameplayEventPayload))]
    [TestCase(typeof(DeckRefreshGameplayEventPayload))]
    public void Payload_InheritsBaseContract(Type type)
    {
        Assert.That(
            typeof(GameplayEventPayload)
                .IsAssignableFrom(type),
            Is.True);
    }

    [TestCase(typeof(CardGameplayEventPayload))]
    [TestCase(typeof(DeckRefreshGameplayEventPayload))]
    public void Payload_IsSealed(Type type)
    {
        Assert.That(type.IsSealed, Is.True);
    }

    [TestCase(typeof(CardGameplayEventPayload))]
    [TestCase(typeof(DeckRefreshGameplayEventPayload))]
    public void Payload_PublicPropertiesAreReadOnly(Type type)
    {
        foreach (var property in type.GetProperties())
        {
            Assert.That(
                property.CanWrite,
                Is.False,
                $"{property.Name} must be immutable.");
        }
    }
}