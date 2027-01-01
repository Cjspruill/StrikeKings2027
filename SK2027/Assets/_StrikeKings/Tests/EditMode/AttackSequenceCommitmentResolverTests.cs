using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class AttackSequenceCommitmentResolverTests
{
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private CardDatabase database;
    private EnergyCardData energyDefinition;

    private CardZoneManager zones;
    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;
    private TurnManager turnManager;

    private AttackValidator validator;
    private AttackSequenceCommitmentResolver resolver;

    private readonly List<AttackCardData> definitions =
        new List<AttackCardData>();

    [SetUp]
    public void SetUp()
    {
        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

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

        validator = new AttackValidator(
            new PhaseManager(match, turnManager));

        resolver = new AttackSequenceCommitmentResolver(
            validator);

        Assert.That(match.TryBeginInitialization(), Is.True);

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.That(match.TryActivate(4), Is.True);

        EnterAttack();

        zones.RegisterCard(
            new CardInstance(100, 4, energyDefinition),
            CardZone.Energy);

        zones.RegisterCard(
            new CardInstance(101, 4, energyDefinition),
            CardZone.Energy);
    }

    [TearDown]
    public void TearDown()
    {
        playerOne.Dispose();
        playerTwo.Dispose();

        foreach (var definition in definitions)
        {
            UnityEngine.Object.DestroyImmediate(definition);
        }

        definitions.Clear();

        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(energyDefinition);
    }

    private void EnterAttack()
    {
        Assert.That(
            turnManager.TryInitializeCurrentTurn(),
            Is.True);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.EnergyPlacement),
            Is.True);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.Attack),
            Is.True);
    }

    private AttackSelection Register(
        int id,
        AttackTier tier = AttackTier.Tier1,
        int cost = 0,
        int ownerId = 4,
        CardZone zone = CardZone.Hand)
    {
        var definition =
            ScriptableObject.CreateInstance<AttackCardData>();

        definitions.Add(definition);

        var serialized = new SerializedObject(definition);

        serialized.FindProperty("energyCost").intValue = cost;

        serialized.FindProperty("eligibleTiers").intValue =
            (int)tier;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        zones.RegisterCard(
            new CardInstance(id, ownerId, definition),
            zone);

        return new AttackSelection(id, tier);
    }

    private AttackSequenceCommitmentResult Commit(
        params AttackSelection[] selections)
    {
        return resolver.TryCommit(
            4,
            9,
            new AttackSequenceSelection(selections));
    }

    private void SimulateSingleAttemptCompletion(
        AttackChain chain)
    {
        int cardId = chain.CurrentSelection.CardInstanceId;

        Assert.That(
            chain.TryRecordAttempt(
                cardId,
                AttackContactType.Contact,
                false),
            Is.True);

        Assert.That(
            zones.TryTransferCard(
                cardId,
                CardZone.CommittedAttack,
                CardZone.DiscardPile),
            Is.True);

        Assert.That(match.TryEndResolution(), Is.True);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void TryCommit_ValidSequence_CommitsAllCardsAtomically(
        int cardCount)
    {
        var selections = new AttackSelection[cardCount];

        for (int i = 0; i < cardCount; i++)
        {
            selections[i] = Register(i + 1);
        }

        int transactions = 0;

        zones.OnTransactionCommitted += _ => transactions++;

        var result = Commit(selections);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackSequenceCommitmentOutcome.Committed));

        Assert.That(result.Chain, Is.Not.Null);
        Assert.That(result.Chain.IsActive, Is.True);
        Assert.That(result.Chain.Sequence.Count, Is.EqualTo(cardCount));
        Assert.That(result.Chain.ResolvedAttemptCount, Is.Zero);

        Assert.That(result.Chain.SequenceId, Is.EqualTo(1));
        Assert.That(result.Chain.InitialChainId, Is.EqualTo(1));

        Assert.That(match.IsResolving, Is.True);
        Assert.That(match.HasCommittedAttackThisTurn, Is.True);

        Assert.That(
            playerOne.GetZoneCount(CardZone.CommittedAttack),
            Is.EqualTo(cardCount));

        Assert.That(playerOne.HandCount, Is.Zero);
        Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(2));
        Assert.That(transactions, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TryCommit_SecondSequenceSameTurn_IsRejected(
        bool useNewResolver)
    {
        var first = Commit(Register(1));

        SimulateSingleAttemptCompletion(first.Chain);

        var secondSelection = Register(2);

        var selectedResolver = useNewResolver
            ? new AttackSequenceCommitmentResolver(validator)
            : resolver;

        var second = selectedResolver.TryCommit(
            4,
            9,
            new AttackSequenceSelection(
                new[] { secondSelection }));

        Assert.That(second.Success, Is.False);

        Assert.That(
            second.Validation.Outcome,
            Is.EqualTo(AttackValidationOutcome.AttackAlreadyCommitted));

        Assert.That(match.IsResolving, Is.False);
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void TryCommit_NullSequence_DoesNotAcquireResolutionLock()
    {
        var result = resolver.TryCommit(4, 9, null);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(AttackValidationOutcome.MissingSequence));

        Assert.That(result.Chain, Is.Null);
        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    public void TryCommit_InvalidSecondCard_DoesNotMoveFirstCard(
        CardZone invalidZone)
    {
        var result = Commit(
            Register(1),
            Register(2, zone: invalidZone));

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(AttackValidationOutcome.CardNotInHand));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Hand));
        Assert.That(zones.GetZone(2), Is.EqualTo(invalidZone));
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void TryCommit_UnknownCard_DoesNotConsumeCommitment()
    {
        var invalid = Commit(
            new AttackSelection(99, AttackTier.Tier1));

        Assert.That(invalid.Success, Is.False);
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);

        var valid = Commit(Register(1));

        Assert.That(valid.Success, Is.True);
    }

    [Test]
    public void TryCommit_UnaffordableFirstCard_IsRejected()
    {
        var result = Commit(Register(1, cost: 3));

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InsufficientInitialEnergy));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Hand));
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void TryCommit_LaterUnaffordableCard_RejectsAtomically()
    {
        var result = Commit(
            Register(1, cost: 2),
            Register(2, AttackTier.Tier2, cost: 3));

        Assert.That(result.Success, Is.False);
        Assert.That(result.Validation.Outcome, Is.EqualTo(AttackValidationOutcome.InsufficientSequenceEnergy));
        Assert.That(result.Validation.RejectedSelectionIndex, Is.EqualTo(1));
        Assert.That(result.Validation.SequenceEnergy.Value.RequiredEnergy, Is.EqualTo(5L));
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Hand));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.Hand));
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(match.IsResolving, Is.False);
        Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(2));

        // Rejected commitment does not consume the turn's attack.
        Assert.That(Commit(new AttackSelection(1, AttackTier.Tier1)).Success, Is.True);
        Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [Test]
    public void TryCommit_ExactBudgetCommitsCardsButDoesNotSpendEnergy()
    {
        var first = Register(1, cost: 1);
        var second = Register(2, AttackTier.Tier2, cost: 1);
        int transactions = 0;
        zones.OnTransactionCommitted += _ => transactions++;

        var result = Commit(first, second);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Validation.SequenceEnergy.Value.RequiredEnergy, Is.EqualTo(2));
        Assert.That(result.Validation.SequenceEnergy.Value.RemainingEnergy, Is.Zero);
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.CommittedAttack));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.CommittedAttack));
        Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(2));
        Assert.That(transactions, Is.EqualTo(1));
    }

    [Test]
    public void TryCommit_ExistingResolutionLock_IsPreserved()
    {
        var selection = Register(1);

        Assert.That(match.TryBeginResolution(), Is.True);

        var result = Commit(selection);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(AttackValidationOutcome.ResolutionInProgress));

        Assert.That(match.IsResolving, Is.True);
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void TryCommit_RejectedTransfer_ReleasesAcquiredLock()
    {
        var selection = Register(1);

        AttackSequenceCommitmentResult result = default;

        zones.OnTransactionCommitted += _ =>
        {
            result = Commit(selection);
        };

        zones.RegisterCard(
            new CardInstance(102, 4, energyDefinition),
            CardZone.Hand);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackSequenceCommitmentOutcome.TransferRejected));

        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void TryCommit_Notification_ExposesFinalCommitmentState()
    {
        var first = Register(1);
        var second = Register(2, AttackTier.Tier2);

        bool callbackExecuted = false;
        bool observedCommitment = false;
        bool observedResolution = false;
        int observedCardCount = 0;

        zones.OnTransactionCommitted += _ =>
        {
            callbackExecuted = true;

            observedCommitment =
                match.HasCommittedAttackThisTurn;

            observedResolution = match.IsResolving;

            observedCardCount =
                playerOne.GetZoneCount(CardZone.CommittedAttack);
        };

        Assert.That(Commit(first, second).Success, Is.True);

        Assert.That(callbackExecuted, Is.True);
        Assert.That(observedCommitment, Is.True);
        Assert.That(observedResolution, Is.True);
        Assert.That(observedCardCount, Is.EqualTo(2));
    }

    [Test]
    public void TryCommit_ReentrantCommitment_IsRejected()
    {
        var first = Register(1);
        var second = Register(2);

        AttackSequenceCommitmentResult nested = default;

        zones.OnTransactionCommitted += _ =>
        {
            nested = Commit(second);
        };

        Assert.That(Commit(first).Success, Is.True);
        Assert.That(nested.Success, Is.False);

        Assert.That(
            nested.Validation.Outcome,
            Is.EqualTo(AttackValidationOutcome.ResolutionInProgress));

        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void TryCommit_NextTurn_AllowsNewSequence()
    {
        var first = Commit(Register(1));

        SimulateSingleAttemptCompletion(first.Chain);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.Cleanup),
            Is.True);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.End),
            Is.True);

        Assert.That(turnManager.TryAdvanceTurn(), Is.True);

        EnterAttack();

        Assert.That(match.HasCommittedAttackThisTurn, Is.False);

        var secondSelection = Register(2, ownerId: 9);

        var second = resolver.TryCommit(
            9,
            4,
            new AttackSequenceSelection(
                new[] { secondSelection }));

        Assert.That(second.Success, Is.True);
        Assert.That(second.Chain.SequenceId, Is.EqualTo(2));
        Assert.That(match.LastAttackCommitmentTurnNumber, Is.EqualTo(2));
    }

    [Test]
    public void Constructor_NullValidator_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackSequenceCommitmentResolver(null));
    }

    [Test]
    public void TryCommit_IsNotPublic()
    {
        Assert.That(
            typeof(AttackSequenceCommitmentResolver)
                .GetMethod("TryCommit"),
            Is.Null);
    }
}
