using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class AttackPhaseCompletionTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private AttackCardData attackDefinition;

    private CardZoneManager zones;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;
    private TurnManager turnManager;
    private PhaseManager phaseManager;

    private int nextInstanceId;

    private readonly System.Collections.Generic.List<CardData>
    nowOrNeverTestDefinitions =
        new System.Collections.Generic.List<CardData>();

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        zones = new CardZoneManager();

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

        turnManager = new TurnManager(match);

        phaseManager = new PhaseManager(
            match,
            turnManager);

        nextInstanceId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        playerOne.Dispose();
        playerTwo.Dispose();

        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(attackDefinition);

        NowOrNeverTestAttempt.DestroyDefinitions(
    nowOrNeverTestDefinitions);
    }

    private CardInstance RegisterCard(
        PlayerState player,
        CardZone zone)
    {
        var card = new CardInstance(
            nextInstanceId++,
            player.PlayerId,
            attackDefinition);

        zones.RegisterCard(card, zone);

        return card;
    }

    private void ActivateMatch(
        int openingPlayerId = 4)
    {
        Assert.IsTrue(
            match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));
    }

    private void EnterEnergyForCurrentTurn()
    {
        PlayerState player = match.ActivePlayer;

        RegisterCard(
            player,
            CardZone.DrawPile);

        RegisterCard(
            player,
            CardZone.DrawPile);

        Assert.IsTrue(
            phaseManager.ResolveBeginDraw(
                player.PlayerId).Success);
    }

    private void EnterAttackForCurrentTurn()
    {
        EnterEnergyForCurrentTurn();

        Assert.IsTrue(
            phaseManager.TryCompleteEnergyPhase(
                match.ActivePlayer.PlayerId));
    }

    private void EnterAttackPhase(
        int openingPlayerId = 4)
    {
        ActivateMatch(openingPlayerId);

        EnterAttackForCurrentTurn();
    }

    #region Initial State Tests

    [Test]
    public void InitialState_HasNoAttackCompletion()
    {
        Assert.AreEqual(
            0,
            phaseManager.LastAttackCompletionTurnNumber);

        Assert.AreEqual(
            AttackPhaseCompletionReason.None,
            phaseManager.LastAttackCompletionReason);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnAttackPhaseCompleted);

        Assert.IsFalse(
            phaseManager.FailedNowOrNeverThisTurn);
    }

    #endregion

    #region Normal Completion Tests

    [TestCase(4)]
    [TestCase(9)]
    public void CompleteAttackPhase_AllowsPassing(
        int openingPlayerId)
    {
        EnterAttackPhase(openingPlayerId);

        Assert.IsTrue(
            phaseManager.CanCompleteAttackPhase(
                openingPlayerId));

        Assert.IsTrue(
            phaseManager.TryCompleteAttackPhase(
                openingPlayerId));

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);

        Assert.AreEqual(
            AttackPhaseCompletionReason.Normal,
            phaseManager.LastAttackCompletionReason);

        Assert.AreEqual(
            match.TurnNumber,
            phaseManager.LastAttackCompletionTurnNumber);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnAttackPhaseCompleted);

        Assert.IsFalse(
            phaseManager.FailedNowOrNeverThisTurn);

        Assert.AreEqual(1, match.TurnNumber);
        Assert.IsFalse(match.IsResolving);
    }

    #endregion

    #region NowOrNever Completion Tests

    [TestCase(4)]
    [TestCase(9)]
    public void FailedNowOrNever_RecordsCleanupRestriction(
        int openingPlayerId)
    {
        EnterAttackPhase(openingPlayerId);

        NowOrNeverTestAttempt.CreateSyntheticFinalized(
    phaseManager,
    ref nextInstanceId,
    nowOrNeverTestDefinitions);

        Assert.IsTrue(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(
                    openingPlayerId));

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);

        Assert.AreEqual(
            AttackPhaseCompletionReason.FailedNowOrNever,
            phaseManager.LastAttackCompletionReason);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnAttackPhaseCompleted);

        Assert.IsTrue(
            phaseManager.FailedNowOrNeverThisTurn);

        Assert.AreEqual(
            MatchStatus.Active,
            match.Status);

        Assert.IsNull(match.Winner);
    }

    [Test]
    public void FailedNowOrNever_DoesNotAffectNextTurn()
    {
        EnterAttackPhase();

        NowOrNeverTestAttempt.CreateSyntheticFinalized(
    phaseManager,
    ref nextInstanceId,
    nowOrNeverTestDefinitions);

        Assert.IsTrue(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.IsTrue(
            phaseManager.FailedNowOrNeverThisTurn);

        // Mandatory cleanup integration is implemented
        // in the following increments.
        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(2, match.TurnNumber);

        Assert.IsFalse(
            phaseManager.FailedNowOrNeverThisTurn);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnAttackPhaseCompleted);

        EnterAttackForCurrentTurn();

        Assert.IsTrue(
            phaseManager.TryCompleteAttackPhase(9));

        Assert.AreEqual(
            AttackPhaseCompletionReason.Normal,
            phaseManager.LastAttackCompletionReason);

        Assert.AreEqual(
            2,
            phaseManager.LastAttackCompletionTurnNumber);

        Assert.IsFalse(
            phaseManager.FailedNowOrNeverThisTurn);
    }

    #endregion

    #region Context Validation Tests

    [TestCase(9)]
    [TestCase(-1)]
    [TestCase(99)]
    public void CompleteAttackPhase_RejectsUnauthorizedParticipant(
        int playerId)
    {
        EnterAttackPhase();

        Assert.IsFalse(
            phaseManager.CanCompleteAttackPhase(
                playerId));

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(
                playerId));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(
                    playerId));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);
    }

    [Test]
    public void CompleteAttackPhase_RejectsInactiveMatch()
    {
        Assert.IsFalse(
            phaseManager.CanCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.IsTrue(
            match.TryBeginInitialization());

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));
    }

    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    public void CompleteAttackPhase_RejectsIncorrectPhase(
        MatchPhase phase)
    {
        ActivateMatch();

        if (phase != MatchPhase.BeginDraw)
        {
            EnterEnergyForCurrentTurn();

            if (phase != MatchPhase.EnergyPlacement)
            {
                Assert.IsTrue(
                    phaseManager.TryCompleteEnergyPhase(4));

                Assert.IsTrue(
                    match.TryAdvancePhase(
                        MatchPhase.Cleanup));

                if (phase == MatchPhase.End)
                {
                    Assert.IsTrue(
                        match.TryAdvancePhase(
                            MatchPhase.End));
                }
            }
        }

        Assert.AreEqual(
            phase,
            match.CurrentPhase);

        Assert.IsFalse(
            phaseManager.CanCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));
    }

    [Test]
    public void CompleteAttackPhase_RequiresInitializedTurn()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));
    }

    [Test]
    public void CompleteAttackPhase_RequiresResolvedTurnDraw()
    {
        ActivateMatch();

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));

        Assert.IsFalse(
            phaseManager.CanCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));
    }

    #endregion

    #region Resolution Protection Tests

    [Test]
    public void CompleteAttackPhase_RejectsActiveResolution()
    {
        EnterAttackPhase();

        Assert.IsTrue(
            match.TryBeginResolution());

        Assert.IsFalse(
            phaseManager.CanCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);

        Assert.IsTrue(
            match.TryEndResolution());

        Assert.IsTrue(
            phaseManager.TryCompleteAttackPhase(4));
    }

    [TestCase(4, CardZone.CommittedAttack)]
    [TestCase(9, CardZone.CommittedAttack)]
    [TestCase(4, CardZone.Resolving)]
    [TestCase(9, CardZone.Resolving)]
    public void CompleteAttackPhase_RejectsUnresolvedCards(
        int ownerId,
        CardZone zone)
    {
        EnterAttackPhase();

        PlayerState owner =
            match.GetPlayer(ownerId);

        CardInstance unresolvedCard =
            RegisterCard(owner, zone);

        Assert.IsFalse(
            phaseManager.CanCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolvedCard.InstanceId,
                zone,
                CardZone.DiscardPile));

        Assert.IsTrue(
            phaseManager.CanCompleteAttackPhase(4));

        Assert.IsTrue(
            phaseManager.TryCompleteAttackPhase(4));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CompleteAttackPhase_RejectsUnavailableParticipant(
        bool disposed)
    {
        EnterAttackPhase();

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
            phaseManager.CanCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);
    }

    #endregion

    #region Duplicate Protection Tests

    [TestCase(false)]
    [TestCase(true)]
    public void CompleteAttackPhase_RejectsConflictingCompletion(
        bool failedNowOrNever)
    {
        EnterAttackPhase();

        if (failedNowOrNever)
        {
            NowOrNeverTestAttempt.CreateSyntheticFinalized(
    phaseManager,
    ref nextInstanceId,
    nowOrNeverTestDefinitions);

            Assert.IsTrue(
                phaseManager
                    .TryCompleteAttackPhaseAfterFailedNowOrNever(4));
        }
        else
        {
            Assert.IsTrue(
                phaseManager.TryCompleteAttackPhase(4));
        }

        AttackPhaseCompletionReason originalReason =
            phaseManager.LastAttackCompletionReason;

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            originalReason,
            phaseManager.LastAttackCompletionReason);

        Assert.AreEqual(
            failedNowOrNever,
            phaseManager.FailedNowOrNeverThisTurn);
    }

    #endregion

    #region Terminal Protection Tests

    [TestCase(false)]
    [TestCase(true)]
    public void CompleteAttackPhase_RejectsTerminalMatch(
        bool completed)
    {
        EnterAttackPhase();

        if (completed)
        {
            Assert.IsTrue(
                match.TryCompleteMatch(
                    4,
                    VictoryReason.NowOrNever));
        }
        else
        {
            Assert.IsTrue(
                match.TryAbortMatch());
        }

        Assert.IsFalse(
            phaseManager.CanCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteAttackPhase(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.IsFalse(
            phaseManager.FailedNowOrNeverThisTurn);
    }

    #endregion

    #region Query Isolation Tests

    [Test]
    public void CanCompleteAttackPhase_DoesNotMutateState()
    {
        EnterAttackPhase();

        Assert.IsTrue(
            phaseManager.CanCompleteAttackPhase(4));

        Assert.IsTrue(
            phaseManager.CanCompleteAttackPhase(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);

        Assert.AreEqual(
            AttackPhaseCompletionReason.None,
            phaseManager.LastAttackCompletionReason);

        Assert.AreEqual(
            0,
            phaseManager.LastAttackCompletionTurnNumber);

        Assert.IsFalse(match.IsResolving);
    }

    [Test]
    public void FailedNowOrNever_UnmarkedTurn_IsRejected()
    {
        EnterAttackPhase();

        Assert.IsFalse(
            phaseManager
                .CanCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnAttackPhaseCompleted);
    }

    [Test]
    public void FailedNowOrNever_UnfinalizedCommitment_IsRejected()
    {
        EnterAttackPhase();

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            match.RecordAttackCommitment(
                4,
                AttackCommitmentKind.NowOrNever);
        }
        finally
        {
            Assert.IsTrue(match.TryEndResolution());
        }

        Assert.IsTrue(
            match.HasCommittedNowOrNeverThisTurn);

        Assert.IsFalse(
            phaseManager
                .CanCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);
    }

    [Test]
    public void FailedNowOrNever_MatchingDice_IsRejected()
    {
        EnterAttackPhase();

        var evidence =
            NowOrNeverTestAttempt.CreateSyntheticFinalized(
                phaseManager,
                ref nextInstanceId,
                nowOrNeverTestDefinitions,
                3,
                3);

        Assert.IsTrue(evidence.HasMatchingDice);

        Assert.IsFalse(
            phaseManager
                .CanCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);

        Assert.IsTrue(match.IsActive);
        Assert.IsNull(match.Winner);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FailedNowOrNever_ChangedResources_AreRejected(
        bool replenishEnergy)
    {
        EnterAttackPhase();

        NowOrNeverTestAttempt.CreateSyntheticFinalized(
            phaseManager,
            ref nextInstanceId,
            nowOrNeverTestDefinitions);

        if (replenishEnergy)
        {
            var definition =
                ScriptableObject
                    .CreateInstance<EnergyCardData>();

            nowOrNeverTestDefinitions.Add(definition);

            zones.RegisterCard(
                new CardInstance(
                    nextInstanceId++,
                    playerOne.PlayerId,
                    definition),
                CardZone.Energy);
        }
        else
        {
            Assert.IsTrue(
                playerOne.ResourceResolver
                    .TryApplyDamage(1).Success);
        }

        Assert.IsFalse(
            phaseManager
                .CanCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);
    }

    [Test]
    public void FailedNowOrNever_CardRemovedFromDiscard_IsRejected()
    {
        EnterAttackPhase();

        var evidence =
            NowOrNeverTestAttempt.CreateSyntheticFinalized(
                phaseManager,
                ref nextInstanceId,
                nowOrNeverTestDefinitions);

        Assert.IsTrue(
            zones.TryTransferCard(
                evidence.Card.InstanceId,
                CardZone.DiscardPile,
                CardZone.Hand));

        Assert.IsFalse(
            phaseManager
                .CanCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.IsFalse(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);
    }

    [Test]
    public void FailedNowOrNever_ValidQuery_DoesNotMutateState()
    {
        EnterAttackPhase();

        var evidence =
            NowOrNeverTestAttempt.CreateSyntheticFinalized(
                phaseManager,
                ref nextInstanceId,
                nowOrNeverTestDefinitions);

        int discardCount =
            playerOne.DiscardCount;

        Assert.IsTrue(
            phaseManager
                .CanCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.IsTrue(
            phaseManager
                .CanCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);

        Assert.AreEqual(
            discardCount,
            playerOne.DiscardCount);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnAttackPhaseCompleted);

        Assert.IsNull(match.Winner);

        Assert.AreSame(
            evidence,
            match.CurrentNowOrNeverFinalization
                .VictoryEvidence);

        Assert.IsTrue(
            phaseManager
                .TryCompleteAttackPhaseAfterFailedNowOrNever(4));

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);
    }

    #endregion
}