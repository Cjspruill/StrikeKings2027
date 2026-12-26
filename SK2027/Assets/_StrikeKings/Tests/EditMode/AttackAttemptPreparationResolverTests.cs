using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class AttackAttemptPreparationResolverTests
{
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private CardDatabase database;
    private EnergyCardData energyDefinition;

    private CardZoneManager zones;
    private PlayerState attacker;
    private PlayerState defender;

    private MatchState match;

    private AttackSequenceCommitmentResolver commitment;
    private AttackAttemptPreparationResolver resolver;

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
    }

    [TearDown]
    public void TearDown()
    {
        attacker?.Dispose();
        defender?.Dispose();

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

    private void Initialize(
        FighterAbilityType ability = FighterAbilityType.None)
    {
        var serialized = new SerializedObject(fighterOne);

        serialized.FindProperty("abilityType").intValue =
            (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        zones = new CardZoneManager();

        attacker = new PlayerState(
            4,
            fighterOne,
            zones,
            new System.Random(100));

        defender = new PlayerState(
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
            attacker,
            defender);

        var turnManager = new TurnManager(match);

        var validator = new AttackValidator(
            new PhaseManager(match, turnManager));

        commitment = new AttackSequenceCommitmentResolver(
            validator);

        resolver = new AttackAttemptPreparationResolver(
            validator);

        Assert.That(match.TryBeginInitialization(), Is.True);

        attacker.Cards.MarkStartingHandInitialized();
        defender.Cards.MarkStartingHandInitialized();

        Assert.That(match.TryActivate(4), Is.True);

        Assert.That(
            turnManager.TryInitializeCurrentTurn(),
            Is.True);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.EnergyPlacement),
            Is.True);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.Attack),
            Is.True);

        zones.RegisterCard(
            new CardInstance(100, 4, energyDefinition),
            CardZone.Energy);

        zones.RegisterCard(
            new CardInstance(101, 4, energyDefinition),
            CardZone.Energy);
    }

    private AttackSelection Register(
        int id,
        AttackTier assignedTier = AttackTier.Tier1,
        AttackTier? eligibleTier = null,
        int cost = 1,
        int ownerId = 4,
        CardZone zone = CardZone.Hand,
        bool requestSubstitution = false)
    {
        var definition =
            ScriptableObject.CreateInstance<AttackCardData>();

        definitions.Add(definition);

        var serialized = new SerializedObject(definition);

        serialized.FindProperty("eligibleTiers").intValue =
            (int)(eligibleTier ?? assignedTier);

        serialized.FindProperty("energyCost").intValue = cost;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        zones.RegisterCard(
            new CardInstance(id, ownerId, definition),
            zone);

        return new AttackSelection(
            id,
            assignedTier,
            requestSubstitution);
    }

    private AttackChain Commit(params AttackSelection[] selections)
    {
        var result = commitment.TryCommit(
            4,
            9,
            new AttackSequenceSelection(selections));

        Assert.That(result.Success, Is.True);

        return result.Chain;
    }

    private void SimulateFirstAttempt(
        AttackChain chain,
        AttackContactType contactType)
    {
        var result = resolver.TryPrepare(chain);

        Assert.That(result.Success, Is.True);

        int cardId = result.Context.Card.InstanceId;

        Assert.That(
            chain.TryRecordAttempt(
                cardId,
                contactType,
                false),
            Is.True);

        Assert.That(
            zones.TryTransferCard(
                cardId,
                CardZone.Resolving,
                CardZone.DiscardPile),
            Is.True);
    }

    [Test]
    public void TryPrepare_FirstAttack_CreatesContextAndMovesCard()
    {
        Initialize();

        var chain = Commit(
            Register(1),
            Register(2, AttackTier.Tier2));

        int resourceTransactions = 0;

        attacker.ResourceResolver.OnResourceTransactionCommitted += _ =>
            resourceTransactions++;

        var result = resolver.TryPrepare(chain);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackAttemptPreparationOutcome.Prepared));

        Assert.That(result.Context.AttackerId, Is.EqualTo(4));
        Assert.That(result.Context.DefenderId, Is.EqualTo(9));
        Assert.That(result.Context.SequenceId, Is.EqualTo(1));
        Assert.That(result.Context.ChainId, Is.EqualTo(1));
        Assert.That(result.Context.AttemptIndex, Is.Zero);
        Assert.That(result.Context.Card.InstanceId, Is.EqualTo(1));

        Assert.That(result.Context.IsLinkedAttempt, Is.False);
        Assert.That(result.ClosedPreviousChain, Is.False);

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Resolving));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.CommittedAttack));

        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));
        Assert.That(resourceTransactions, Is.Zero);
        Assert.That(match.IsResolving, Is.True);
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    public void TryPrepare_LinkedAttack_PreservesActiveChain(
        AttackContactType previousContact)
    {
        Initialize();

        var chain = Commit(
            Register(1),
            Register(2, AttackTier.Tier2));

        SimulateFirstAttempt(chain, previousContact);

        var result = resolver.TryPrepare(chain);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Context.IsLinkedAttempt, Is.True);
        Assert.That(result.Context.ChainId, Is.EqualTo(1));
        Assert.That(result.ClosedPreviousChain, Is.False);

        Assert.That(
            result.Validation.Link.Value.Outcome,
            Is.EqualTo(AttackLinkOutcome.StandardLink));
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void TryPrepare_AfterMiss_PreparesIndependentAttack(
        AttackContactType previousContact)
    {
        Initialize();

        var chain = Commit(
            Register(1),
            Register(2, AttackTier.Tier2));

        SimulateFirstAttempt(chain, previousContact);

        var result = resolver.TryPrepare(chain);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Context.IsLinkedAttempt, Is.False);
        Assert.That(result.Context.ChainId, Is.Null);
        Assert.That(result.ClosedPreviousChain, Is.False);
    }

    [TestCase(AttackTier.Tier3, false)]
    [TestCase(AttackTier.Tier2, true)]
    public void TryPrepare_LinkUnavailable_ClosesChainBeforeNotification(
        AttackTier secondTier,
        bool stunnedActive)
    {
        Initialize();

        var chain = Commit(
            Register(1),
            Register(2, secondTier));

        SimulateFirstAttempt(
            chain,
            AttackContactType.Contact);

        bool observedClosedChain = false;
        bool observedResolvingCard = false;

        zones.OnTransactionCommitted += _ =>
        {
            observedClosedChain = !chain.HasActiveChain;

            observedResolvingCard =
                zones.GetZone(2) == CardZone.Resolving;
        };

        var result = resolver.TryPrepare(
            chain,
            stunnedActive: stunnedActive);

        Assert.That(result.Success, Is.True);
        Assert.That(result.ClosedPreviousChain, Is.True);
        Assert.That(result.ClosedChainId, Is.EqualTo(1));
        Assert.That(result.Context.ChainId, Is.Null);
        Assert.That(result.Context.IsLinkedAttempt, Is.False);

        Assert.That(chain.HasActiveChain, Is.False);
        Assert.That(observedClosedChain, Is.True);
        Assert.That(observedResolvingCard, Is.True);
    }

    [Test]
    public void TryPrepare_BurnOut_AllowsRepeatedTierLink()
    {
        Initialize();

        var chain = Commit(
            Register(1),
            Register(2));

        SimulateFirstAttempt(
            chain,
            AttackContactType.Contact);

        var result = resolver.TryPrepare(
            chain,
            burnOutActive: true);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Context.IsLinkedAttempt, Is.True);
        Assert.That(result.Context.ChainId, Is.EqualTo(1));

        Assert.That(
            result.Validation.Link.Value.Outcome,
            Is.EqualTo(AttackLinkOutcome.BurnOutLink));
    }

    [Test]
    public void TryPrepare_UnaffordableAttempt_DoesNotMoveCard()
    {
        Initialize();

        var chain = Commit(Register(1, cost: 2));

        Assert.That(
            attacker.ResourceResolver.TrySpendEnergy(1).Success,
            Is.True);

        var result = resolver.TryPrepare(chain);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InsufficientAttemptEnergy));

        Assert.That(result.Context, Is.Null);
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.CommittedAttack));
        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void TryPrepare_NullChain_IsRejected()
    {
        Initialize();

        var result = resolver.TryPrepare(null);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(AttackValidationOutcome.MissingChain));
    }

    [Test]
    public void TryPrepare_WithoutCommitmentRecord_IsRejected()
    {
        Initialize();

        var selection = Register(
            1,
            zone: CardZone.CommittedAttack);

        Assert.That(match.TryBeginResolution(), Is.True);

        var chain = new AttackChain(
            1,
            1,
            4,
            9,
            1,
            1,
            new AttackSequenceSelection(
                new[] { selection }));

        var result = resolver.TryPrepare(chain);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackAttemptPreparationOutcome.CommitmentNotRecorded));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.CommittedAttack));
    }

    [Test]
    public void TryPrepare_WrongSequenceIdentity_IsRejected()
    {
        Initialize();

        var committed = Commit(Register(1));

        var unrelatedChain = new AttackChain(
            2,
            2,
            4,
            9,
            1,
            1,
            committed.Sequence);

        var result = resolver.TryPrepare(unrelatedChain);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackAttemptPreparationOutcome.CommitmentNotRecorded));
    }

    [TestCase(4)]
    [TestCase(9)]
    public void TryPrepare_PreviousResolvingCard_IsRejected(
        int ownerId)
    {
        Initialize();

        var chain = Commit(Register(1));

        Register(
            2,
            ownerId: ownerId,
            zone: CardZone.Resolving);

        var result = resolver.TryPrepare(chain);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackAttemptPreparationOutcome.ResolvingCardPending));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.CommittedAttack));
    }

    [Test]
    public void TryPrepare_RejectedTransfer_DoesNotCloseExistingChain()
    {
        Initialize();

        var chain = Commit(
            Register(1),
            Register(2, AttackTier.Tier3));

        SimulateFirstAttempt(
            chain,
            AttackContactType.Contact);

        AttackAttemptPreparationResult nested = default;

        zones.OnTransactionCommitted += _ =>
        {
            nested = resolver.TryPrepare(chain);
        };

        zones.RegisterCard(
            new CardInstance(102, 4, energyDefinition),
            CardZone.Hand);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(AttackAttemptPreparationOutcome.TransferRejected));

        Assert.That(chain.HasActiveChain, Is.True);
        Assert.That(nested.ClosedPreviousChain, Is.False);
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.CommittedAttack));
    }

    [Test]
    public void TryPrepare_ReentrantPreparation_IsRejected()
    {
        Initialize();

        var chain = Commit(Register(1));

        AttackAttemptPreparationResult nested = default;

        zones.OnTransactionCommitted += _ =>
        {
            nested = resolver.TryPrepare(chain);
        };

        Assert.That(resolver.TryPrepare(chain).Success, Is.True);
        Assert.That(nested.Success, Is.False);

        Assert.That(
            nested.Validation.Outcome,
            Is.EqualTo(AttackValidationOutcome.CardNotCommitted));
    }

    [Test]
    public void TryPrepare_DuplicatePreparation_IsRejected()
    {
        Initialize();

        var chain = Commit(Register(1));

        Assert.That(resolver.TryPrepare(chain).Success, Is.True);

        var second = resolver.TryPrepare(chain);

        Assert.That(second.Success, Is.False);

        Assert.That(
            second.Validation.Outcome,
            Is.EqualTo(AttackValidationOutcome.CardNotCommitted));
    }

    [Test]
    public void TryPrepare_CreatureSubstitution_DoesNotConsumeAbility()
    {
        Initialize(
            FighterAbilityType.AttackTierSubstitution);

        var chain = Commit(
            Register(1),

            Register(
                2,
                AttackTier.Tier2,
                AttackTier.Tier1,
                requestSubstitution: true));

        SimulateFirstAttempt(
            chain,
            AttackContactType.Contact);

        var result = resolver.TryPrepare(chain);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Context.RequestsTierSubstitution,
            Is.True);

        Assert.That(
            result.Validation.RequiresTierSubstitution,
            Is.True);

        Assert.That(attacker.Fighter.TurnAbilityUses, Is.Zero);
    }

    [Test]
    public void TryPrepare_SubstitutionAfterBrokenChain_IsRejected()
    {
        Initialize(
            FighterAbilityType.AttackTierSubstitution);

        var chain = Commit(
            Register(1),

            Register(
                2,
                AttackTier.Tier2,
                AttackTier.Tier1,
                requestSubstitution: true));

        SimulateFirstAttempt(
            chain,
            AttackContactType.Miss);

        var result = resolver.TryPrepare(chain);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.SubstitutionCannotCompleteChain));

        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.CommittedAttack));
        Assert.That(attacker.Fighter.TurnAbilityUses, Is.Zero);
    }

    [Test]
    public void Constructor_NullValidator_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackAttemptPreparationResolver(null));
    }

    [Test]
    public void TryPrepare_IsNotPublic()
    {
        Assert.That(
            typeof(AttackAttemptPreparationResolver)
                .GetMethod("TryPrepare"),
            Is.Null);
    }
}