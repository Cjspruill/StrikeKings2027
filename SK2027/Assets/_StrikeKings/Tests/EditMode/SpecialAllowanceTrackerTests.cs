using NUnit.Framework;
using StrikeKings.Core;

public sealed class SpecialAllowanceTrackerTests
    : MatchFoundationIntegrationFixture
{
    private static void AdvanceToNextTurn(
        MatchState match)
    {
        PlayerState next =
            match.GetOpponent(
                match.ActivePlayer.PlayerId);

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Cleanup));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));

        int nextRound =
            ReferenceEquals(next, match.OpeningPlayer)
                ? match.RoundNumber + 1
                : match.RoundNumber;

        Assert.IsTrue(
            match.TryBeginNextTurn(
                next.PlayerId,
                match.TurnNumber + 1,
                nextRound));
    }

    [TestCase("Abraxas", 1)]
    [TestCase("Greg", 2)]
    public void Allowance_UsesFighterSpecificLimit(
        string fighter,
        int expectedAllowance)
    {
        MatchController controller =
            StartMatch(fighterOne: fighter);

        var tracker =
            new SpecialAllowanceTracker(
                controller.Match);

        PlayerState player = controller.PlayerOne;

        Assert.IsTrue(
            tracker.TryGetAllowance(
                player.PlayerId,
                out int allowance,
                out int uses));

        Assert.AreEqual(expectedAllowance, allowance);

        Assert.AreEqual(0, uses);

        for (int i = 0; i < expectedAllowance; i++)
        {
            Assert.IsTrue(
                tracker.TryRecordCommittedUse(
                    player.PlayerId,
                    controller.TurnNumber,
                    controller.RoundNumber));
        }

        Assert.IsFalse(
            tracker.TryRecordCommittedUse(
                player.PlayerId,
                controller.TurnNumber,
                controller.RoundNumber));

        Assert.IsTrue(
            tracker.TryGetAllowance(
                player.PlayerId,
                out _,
                out int finalUses));

        Assert.AreEqual(
            expectedAllowance,
            finalUses);

        Assert.AreEqual(
            0,
            player.Fighter.RoundAbilityUses);
    }

    [Test]
    public void Allowance_ResetsOnlyAtNewRound()
    {
        MatchController controller =
            StartMatch(
                fighterOne: "Greg",
                fighterTwo: "Bones");

        var tracker =
            new SpecialAllowanceTracker(
                controller.Match);

        int first = controller.PlayerOne.PlayerId;
        int second = controller.PlayerTwo.PlayerId;

        Assert.IsTrue(
            tracker.TryRecordCommittedUse(
                first,
                controller.TurnNumber,
                controller.RoundNumber));

        Assert.IsTrue(
            tracker.TryRecordCommittedUse(
                second,
                controller.TurnNumber,
                controller.RoundNumber));

        AdvanceToNextTurn(controller.Match);

        Assert.IsTrue(
            tracker.TryGetAllowance(
                first,
                out int firstAllowance,
                out int firstUses));

        Assert.IsTrue(
            tracker.TryGetAllowance(
                second,
                out int secondAllowance,
                out int secondUses));

        Assert.AreEqual(2, firstAllowance);
        Assert.AreEqual(1, secondAllowance);

        Assert.AreEqual(1, firstUses);
        Assert.AreEqual(1, secondUses);

        Assert.IsTrue(
            tracker.CanCommit(
                first,
                controller.TurnNumber,
                controller.RoundNumber));

        Assert.IsFalse(
            tracker.CanCommit(
                second,
                controller.TurnNumber,
                controller.RoundNumber));

        AdvanceToNextTurn(controller.Match);

        Assert.IsTrue(
            tracker.TryGetAllowance(
                first,
                out _,
                out firstUses));

        Assert.IsTrue(
            tracker.TryGetAllowance(
                second,
                out _,
                out secondUses));

        Assert.AreEqual(0, firstUses);
        Assert.AreEqual(0, secondUses);
    }

    [TestCase(1, 0)]
    [TestCase(0, 1)]
    public void Allowance_StaleContext_IsRejected(
        int turnOffset,
        int roundOffset)
    {
        MatchController controller = StartMatch();

        var tracker =
            new SpecialAllowanceTracker(
                controller.Match);

        int playerId =
            controller.ActivePlayer.PlayerId;

        Assert.IsFalse(
            tracker.TryRecordCommittedUse(
                playerId,
                controller.TurnNumber + turnOffset,
                controller.RoundNumber + roundOffset));

        Assert.IsTrue(
            tracker.TryGetAllowance(
                playerId,
                out _,
                out int uses));

        Assert.AreEqual(0, uses);
    }

    [Test]
    public void Allowance_InactiveMatch_IsRejected()
    {
        MatchController controller = CreateMatch();

        var tracker =
            new SpecialAllowanceTracker(
                controller.Match);

        Assert.IsFalse(
            tracker.TryRecordCommittedUse(
                controller.PlayerOne.PlayerId,
                controller.TurnNumber,
                controller.RoundNumber));
    }

    [Test]
    public void Allowance_UnknownPlayer_IsRejected()
    {
        MatchController controller = StartMatch();

        var tracker =
            new SpecialAllowanceTracker(
                controller.Match);

        Assert.IsFalse(
            tracker.TryRecordCommittedUse(
                int.MaxValue,
                controller.TurnNumber,
                controller.RoundNumber));
    }
}