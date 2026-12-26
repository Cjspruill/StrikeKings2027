using System;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchEnumerationTests
{
    [Test]
    public void MatchMode_ContainsApprovedReleaseModes()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                MatchMode.None,
                MatchMode.PlayerVsAI,
                MatchMode.LocalPlayerVsPlayer
            },
            Enum.GetValues(typeof(MatchMode)));
    }

    [Test]
    public void MatchPhase_FollowsApprovedPhaseOrder()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                MatchPhase.None,
                MatchPhase.BeginDraw,
                MatchPhase.EnergyPlacement,
                MatchPhase.Attack,
                MatchPhase.Cleanup,
                MatchPhase.End
            },
            Enum.GetValues(typeof(MatchPhase)));
    }

    [Test]
    public void MatchStatus_ContainsLifecycleStates()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                MatchStatus.NotStarted,
                MatchStatus.Initializing,
                MatchStatus.Active,
                MatchStatus.Completed,
                MatchStatus.Aborted
            },
            Enum.GetValues(typeof(MatchStatus)));
    }

    [Test]
    public void VictoryReason_ContainsApprovedVictoryConditions()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                VictoryReason.None,
                VictoryReason.DurabilityDepleted,
                VictoryReason.DeckExhaustion,
                VictoryReason.NowOrNever
            },
            Enum.GetValues(typeof(VictoryReason)));
    }

    [Test]
    public void DefaultValues_DoNotRepresentActiveGameplay()
    {
        Assert.AreEqual(
            MatchMode.None, default(MatchMode));

        Assert.AreEqual(
            MatchPhase.None, default(MatchPhase));

        Assert.AreEqual(
            MatchStatus.NotStarted, default(MatchStatus));

        Assert.AreEqual(
            VictoryReason.None, default(VictoryReason));
    }
}