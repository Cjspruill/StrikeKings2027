using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class MatchStateResolutionTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        var zones = new CardZoneManager();

        playerOne = new PlayerState(
            4,
            fighterOne,
            zones,
            new System.Random(100));

        playerTwo = new PlayerState(
            9,
            fighterTwo,
            zones,
            new System.Random(200));

        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse,
            AIDifficulty.Medium,
            12345,
            database,
            fighterOne,
            fighterTwo);

        match = new MatchState(
            settings,
            playerOne,
            playerTwo);
    }

    [TearDown]
    public void TearDown()
    {
        playerOne.Dispose();
        playerTwo.Dispose();

        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
    }

    private void ActivateMatch(int openingPlayerId = 4)
    {
        Assert.IsTrue(match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));
    }

    private void AdvanceToAttack()
    {
        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));
    }

    private void AdvanceToEnd()
    {
        AdvanceToAttack();

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Cleanup));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));
    }

    private void FinalizeDefeat(PlayerState player)
    {
        player.Durability.ApplyDamage(
            player.Durability.CurrentDurability);

        Assert.IsTrue(
            player.Durability.TryFinalizeDefeat());
    }

    private void AssertTerminalProtection()
    {
        Assert.IsTrue(match.IsTerminal);
        Assert.IsFalse(match.IsActive);
        Assert.IsFalse(match.IsResolving);

        Assert.IsNull(match.ActivePlayer);

        Assert.AreEqual(
            MatchPhase.None,
            match.CurrentPhase);

        Assert.IsFalse(
            match.TryBeginInitialization());

        Assert.IsFalse(
            match.TryActivate(4));

        Assert.IsFalse(
            match.TryBeginResolution());

        Assert.IsFalse(
            match.TryEndResolution());

        Assert.IsFalse(
            match.TryAdvancePhase(
                MatchPhase.BeginDraw));

        Assert.IsFalse(
            match.TryBeginNextTurn(9, 2, 1));

        Assert.IsFalse(
            match.TryCompleteMatch(
                4,
                VictoryReason.NowOrNever));

        Assert.IsFalse(match.TryAbortMatch());
    }

    #region Resolution Tests

    [Test]
    public void BeginResolution_RequiresActiveMatch()
    {
        Assert.IsFalse(
            match.TryBeginResolution());

        Assert.IsTrue(
            match.TryBeginInitialization());

        Assert.IsFalse(
            match.TryBeginResolution());
    }

    [Test]
    public void Resolution_BeginsAndEndsExactlyOnce()
    {
        ActivateMatch();

        Assert.IsTrue(match.TryBeginResolution());
        Assert.IsTrue(match.IsResolving);

        Assert.IsFalse(match.TryBeginResolution());

        Assert.IsTrue(match.TryEndResolution());
        Assert.IsFalse(match.IsResolving);

        Assert.IsFalse(match.TryEndResolution());
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BeginResolution_RejectsUnavailableParticipant(
        bool disposed)
    {
        ActivateMatch();

        if (disposed)
        {
            playerTwo.Dispose();
        }
        else
        {
            playerTwo.Durability.ApplyDamage(
                playerTwo.Durability.CurrentDurability);
        }

        Assert.IsFalse(
            match.TryBeginResolution());
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Resolution_BlocksMatchProgression(
        bool atEndPhase)
    {
        ActivateMatch();

        if (atEndPhase)
            AdvanceToEnd();

        Assert.IsTrue(
            match.TryBeginResolution());

        if (atEndPhase)
        {
            Assert.IsFalse(
                match.TryBeginNextTurn(9, 2, 1));
        }
        else
        {
            Assert.IsFalse(
                match.TryAdvancePhase(
                    MatchPhase.EnergyPlacement));
        }

        Assert.IsTrue(
            match.TryEndResolution());

        if (atEndPhase)
        {
            Assert.IsTrue(
                match.TryBeginNextTurn(9, 2, 1));
        }
        else
        {
            Assert.IsTrue(
                match.TryAdvancePhase(
                    MatchPhase.EnergyPlacement));
        }
    }

    [Test]
    public void EndResolution_AllowsPendingDefeat()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryBeginResolution());

        playerTwo.Durability.ApplyDamage(
            playerTwo.Durability.CurrentDurability);

        Assert.IsTrue(
            playerTwo.Durability.IsDefeatPending);

        Assert.IsTrue(
            match.TryEndResolution());

        Assert.IsFalse(match.IsResolving);

        Assert.IsFalse(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));
    }

    [Test]
    public void EndResolution_RejectsMissingResolution()
    {
        ActivateMatch();

        Assert.IsFalse(
            match.TryEndResolution());
    }

    #endregion

    #region Victory Validation Tests

    [Test]
    public void CompleteMatch_RequiresActiveMatch()
    {
        Assert.IsFalse(
            match.TryCompleteMatch(
                4,
                VictoryReason.NowOrNever));

        Assert.IsTrue(
            match.TryBeginInitialization());

        Assert.IsFalse(
            match.TryCompleteMatch(
                4,
                VictoryReason.NowOrNever));
    }

    [TestCase(VictoryReason.None)]
    [TestCase((VictoryReason)99)]
    public void CompleteMatch_RejectsInvalidVictoryReason(
        VictoryReason reason)
    {
        ActivateMatch();

        FinalizeDefeat(playerTwo);

        Assert.IsFalse(
            match.TryCompleteMatch(4, reason));

        Assert.IsNull(match.Winner);
        Assert.IsTrue(match.IsActive);
    }

    [TestCase(-1)]
    [TestCase(99)]
    public void CompleteMatch_RejectsUnknownWinner(
        int winnerId)
    {
        ActivateMatch();

        Assert.IsFalse(
            match.TryCompleteMatch(
                winnerId,
                VictoryReason.DurabilityDepleted));
    }

    [TestCase(VictoryReason.DurabilityDepleted)]
    [TestCase(VictoryReason.DeckExhaustion)]
    public void CompleteMatch_RequiresFinalizedDefeat(
        VictoryReason reason)
    {
        ActivateMatch();

        Assert.IsFalse(
            match.TryCompleteMatch(4, reason));

        playerTwo.Durability.ApplyDamage(
            playerTwo.Durability.CurrentDurability);

        Assert.IsTrue(
            playerTwo.Durability.IsDefeatPending);

        Assert.IsFalse(
            match.TryCompleteMatch(4, reason));

        Assert.IsNull(match.Winner);

        Assert.AreEqual(
            VictoryReason.None,
            match.VictoryReason);
    }

    [TestCase(VictoryReason.DurabilityDepleted, 4, 9)]
    [TestCase(VictoryReason.DurabilityDepleted, 9, 4)]
    [TestCase(VictoryReason.DeckExhaustion, 4, 9)]
    [TestCase(VictoryReason.DeckExhaustion, 9, 4)]
    public void CompleteMatch_RecordsFinalizedVictory(
        VictoryReason reason,
        int winnerId,
        int defeatedId)
    {
        ActivateMatch();

        FinalizeDefeat(
            match.GetPlayer(defeatedId));

        Assert.IsTrue(
            match.TryCompleteMatch(
                winnerId,
                reason));

        Assert.AreEqual(
            MatchStatus.Completed,
            match.Status);

        Assert.AreEqual(winnerId, match.WinnerId);
        Assert.AreEqual(reason, match.VictoryReason);

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.AreEqual(4, match.OpeningPlayerId);

        AssertTerminalProtection();

        Assert.AreEqual(winnerId, match.WinnerId);
        Assert.AreEqual(reason, match.VictoryReason);
    }

    [Test]
    public void CompleteMatch_RejectsInactiveWinner()
    {
        ActivateMatch();

        FinalizeDefeat(playerTwo);

        playerOne.Durability.ApplyDamage(
            playerOne.Durability.CurrentDurability);

        Assert.IsFalse(
            match.TryCompleteMatch(
                4,
                VictoryReason.DurabilityDepleted));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void CompleteMatch_RejectsDisposedParticipant(
        bool disposeWinner)
    {
        ActivateMatch();

        FinalizeDefeat(playerTwo);

        if (disposeWinner)
            playerOne.Dispose();
        else
            playerTwo.Dispose();

        Assert.IsFalse(
            match.TryCompleteMatch(
                4,
                VictoryReason.DurabilityDepleted));
    }

    [Test]
    public void CompleteMatch_RejectsActiveResolution()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryBeginResolution());

        FinalizeDefeat(playerTwo);

        Assert.IsFalse(
            match.TryCompleteMatch(
                4,
                VictoryReason.DurabilityDepleted));

        Assert.IsTrue(
            match.TryEndResolution());

        Assert.IsTrue(
            match.TryCompleteMatch(
                4,
                VictoryReason.DurabilityDepleted));
    }

    #endregion

    #region NowOrNever Victory Tests

    [Test]
    public void NowOrNeverVictory_RequiresAttackPhase()
    {
        ActivateMatch();

        Assert.IsFalse(
            match.TryCompleteMatch(
                4,
                VictoryReason.NowOrNever));
    }

    [Test]
    public void NowOrNeverVictory_RequiresActiveParticipant()
    {
        ActivateMatch();
        AdvanceToAttack();

        Assert.IsFalse(
            match.TryCompleteMatch(
                9,
                VictoryReason.NowOrNever));
    }

    [TestCase(4)]
    [TestCase(9)]
    public void NowOrNeverVictory_DoesNotRequireDurabilityDefeat(
        int openingPlayerId)
    {
        ActivateMatch(openingPlayerId);
        AdvanceToAttack();

        int firstDurability =
            playerOne.Durability.CurrentDurability;

        int secondDurability =
            playerTwo.Durability.CurrentDurability;

        Assert.IsTrue(
            match.TryCompleteMatch(
                openingPlayerId,
                VictoryReason.NowOrNever));

        Assert.AreEqual(
            openingPlayerId,
            match.WinnerId);

        Assert.AreEqual(
            VictoryReason.NowOrNever,
            match.VictoryReason);

        Assert.AreEqual(
            firstDurability,
            playerOne.Durability.CurrentDurability);

        Assert.AreEqual(
            secondDurability,
            playerTwo.Durability.CurrentDurability);

        AssertTerminalProtection();
    }

    #endregion

    #region Abort Tests

    [Test]
    public void Abort_RequiresStartedInitialization()
    {
        Assert.IsFalse(match.TryAbortMatch());

        Assert.AreEqual(
            MatchStatus.NotStarted,
            match.Status);
    }

    [Test]
    public void Abort_AllowsInitializingMatch()
    {
        Assert.IsTrue(
            match.TryBeginInitialization());

        Assert.IsTrue(match.TryAbortMatch());

        Assert.AreEqual(
            MatchStatus.Aborted,
            match.Status);

        Assert.IsNull(match.Winner);

        AssertTerminalProtection();
    }

    [Test]
    public void Abort_AllowsActiveMatch()
    {
        ActivateMatch();

        Assert.IsTrue(match.TryAbortMatch());

        Assert.AreEqual(
            MatchStatus.Aborted,
            match.Status);

        Assert.IsNull(match.Winner);

        Assert.AreEqual(
            VictoryReason.None,
            match.VictoryReason);

        AssertTerminalProtection();
    }

    [Test]
    public void Abort_RejectsActiveResolution()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryBeginResolution());

        Assert.IsFalse(match.TryAbortMatch());

        Assert.IsTrue(
            match.TryEndResolution());

        Assert.IsTrue(
            match.TryAbortMatch());
    }

    [Test]
    public void Abort_AllowsUnavailableParticipant()
    {
        ActivateMatch();

        playerTwo.Dispose();

        Assert.IsTrue(match.TryAbortMatch());

        AssertTerminalProtection();
    }

    #endregion
}