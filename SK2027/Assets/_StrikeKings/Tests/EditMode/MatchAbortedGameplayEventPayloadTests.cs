using System;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchAbortedGameplayEventPayloadTests
{
    [TestCase("UserCanceled")]
    [TestCase("ApplicationShutdown")]
    [TestCase("InitializationFailed")]
    [TestCase("PlaytestCanceled")]
    public void Constructor_PreservesAbortReason(
        string reason)
    {
        var payload =
            new MatchAbortedGameplayEventPayload(reason);

        Assert.That(
            payload.AbortReason,
            Is.EqualTo(reason));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsInvalidAbortReason(
        string reason)
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                new MatchAbortedGameplayEventPayload(
                    reason));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("abortReason"));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type =
            typeof(MatchAbortedGameplayEventPayload);

        Assert.That(type.IsSealed, Is.True);

        foreach (var property in type.GetProperties())
            Assert.That(property.CanWrite, Is.False);
    }

    [Test]
    public void Payload_InheritsBaseContract()
    {
        GameplayEventPayload payload =
            new MatchAbortedGameplayEventPayload(
                "UserCanceled");

        Assert.That(
            payload,
            Is.TypeOf<MatchAbortedGameplayEventPayload>());
    }
}