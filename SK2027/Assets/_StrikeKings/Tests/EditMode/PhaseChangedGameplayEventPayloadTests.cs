using System;
using NUnit.Framework;
using StrikeKings.Core;

public class PhaseChangedGameplayEventPayloadTests
{
    [TestCase("Draw", "Placement")]
    [TestCase("Placement", "Attack")]
    [TestCase("Attack", "Cleanup")]
    [TestCase("Cleanup", "Draw")]
    public void Constructor_PreservesPhaseTransition(
        string previous,
        string current)
    {
        var payload =
            new PhaseChangedGameplayEventPayload(
                previous, current);

        Assert.That(
            payload.PreviousPhase,
            Is.EqualTo(previous));

        Assert.That(
            payload.CurrentPhase,
            Is.EqualTo(current));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsInvalidPreviousPhase(
        string phase)
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                new PhaseChangedGameplayEventPayload(
                    phase, "Attack"));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("previousPhase"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsInvalidCurrentPhase(
        string phase)
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                new PhaseChangedGameplayEventPayload(
                    "Draw", phase));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("currentPhase"));
    }

    [TestCase("Draw")]
    [TestCase("Attack")]
    [TestCase("Cleanup")]
    public void Constructor_RejectsUnchangedPhase(
        string phase)
    {
        Assert.Throws<ArgumentException>(() =>
            new PhaseChangedGameplayEventPayload(
                phase, phase));
    }

    [Test]
    public void Constructor_DoesNotEnforceTransitionRules()
    {
        var payload =
            new PhaseChangedGameplayEventPayload(
                "TestPhaseA",
                "TestPhaseB");

        Assert.That(
            payload.CurrentPhase,
            Is.EqualTo("TestPhaseB"));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type =
            typeof(PhaseChangedGameplayEventPayload);

        Assert.That(type.IsSealed, Is.True);

        foreach (var property in type.GetProperties())
            Assert.That(property.CanWrite, Is.False);
    }

    [Test]
    public void Payload_InheritsBaseContract()
    {
        GameplayEventPayload payload =
            new PhaseChangedGameplayEventPayload(
                "Draw", "Placement");

        Assert.That(
            payload,
            Is.TypeOf<PhaseChangedGameplayEventPayload>());
    }
}