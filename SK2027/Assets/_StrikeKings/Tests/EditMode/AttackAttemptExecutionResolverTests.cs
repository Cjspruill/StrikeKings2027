using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private const int Seed = 12345;

    private FighterData fighterOne;
    private FighterData fighterTwo;
    private CardDatabase database;
    private EnergyCardData energyDefinition;

    private CardZoneManager zones;
    private PlayerState attacker;
    private PlayerState defender;

    private MatchState match;

    private DiceService dice;
    private DiceService referenceDice;
    private RandomService gameplayRandomness;

    private AttackSequenceCommitmentResolver commitment;
    private AttackAttemptPreparationResolver preparationResolver;
    private AttackAttemptExecutionResolver resolver;

    private AttackChain chain;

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
        FighterAbilityType ability = FighterAbilityType.None,
        int availableEnergy = 3)
    {
        var serialized = new SerializedObject(fighterOne);

        serialized.FindProperty("abilityType").intValue =
            (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        zones = new CardZoneManager();

        attacker = new PlayerState(4, fighterOne, zones);
        defender = new PlayerState(9, fighterTwo, zones);

        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse,
            AIDifficulty.Medium,
            Seed,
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

        preparationResolver =
            new AttackAttemptPreparationResolver(validator);

        gameplayRandomness = new RandomService(Seed);

        dice = new DiceService(gameplayRandomness);

        referenceDice =
            new DiceService(new RandomService(Seed));

        resolver = new AttackAttemptExecutionResolver(
            match,
            new AccuracyResolver(dice));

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

        for (int i = 0; i < availableEnergy; i++)
        {
            zones.RegisterCard(
                new CardInstance(
                    100 + i,
                    4,
                    energyDefinition),
                CardZone.Energy);
        }
    }

    private AttackSelection Register(
        int id,
        int cost = 1,
        int accuracy = 3,
        bool isKick = false,
        AttackTier assignedTier = AttackTier.Tier1,
        AttackTier? eligibleTier = null,
        bool requestSubstitution = false,
        int damage = 10,
        FinisherType finisherType = FinisherType.None)
    {
        var definition =
            ScriptableObject.CreateInstance<AttackCardData>();

        definitions.Add(definition);

        var serialized = new SerializedObject(definition);

        serialized.FindProperty("energyCost").intValue = cost;
        serialized.FindProperty("accuracy").intValue = accuracy;
        serialized.FindProperty("damage").intValue = damage;
        serialized.FindProperty("finisherType").intValue =
            (int)finisherType;

        serialized.FindProperty("eligibleTiers").intValue =
            (int)(eligibleTier ?? assignedTier);

        if (isKick)
        {
            serialized.FindProperty("classification").intValue =
                (int)AttackClassification.Kick;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();

        zones.RegisterCard(
            new CardInstance(id, 4, definition),
            CardZone.Hand);

        return new AttackSelection(
            id,
            assignedTier,
            requestSubstitution);
    }

    private AttackAttemptPreparationResult PrepareSingle(
        AttackSelection selection,
        int effectCostModifier = 0)
    {
        var committed = commitment.TryCommit(
            4,
            9,
            new AttackSequenceSelection(
                new[] { selection }),
            effectCostModifier);

        Assert.That(committed.Success, Is.True);

        chain = committed.Chain;

        var prepared = preparationResolver.TryPrepare(
            chain,
            effectCostModifier);

        Assert.That(prepared.Success, Is.True);

        return prepared;
    }

    private AttackAttemptPreparationResult PrepareSecond(
     AttackSelection second,
     bool burnOutActive = false)
    {
        var first = Register(1, cost: 0);

        var committed = commitment.TryCommit(
            4,
            9,
            new AttackSequenceSelection(
                new[] { first, second }));

        Assert.That(committed.Success, Is.True);

        chain = committed.Chain;

        Assert.That(
            preparationResolver.TryPrepare(chain).Success,
            Is.True);

        Assert.That(
            chain.TryRecordAttempt(
                1,
                AttackContactType.Contact,
                false),
            Is.True);

        Assert.That(
            zones.TryTransferCard(
                1,
                CardZone.Resolving,
                CardZone.DiscardPile),
            Is.True);

        var prepared = preparationResolver.TryPrepare(
    chain,
    burnOutActive: burnOutActive);

        Assert.That(prepared.Success, Is.True);

        return prepared;
    }

    [Test]
    public void TryBegin_StandardAttack_PaysBeforeAccuracy()
    {
        Initialize();

        var prepared = PrepareSingle(Register(1));

        int expectedRoll = referenceDice.RollD6().FirstDie;

        var result = resolver.TryBegin(chain, prepared);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Execution.IsPaymentFinalized, Is.True);

        Assert.That(
            result.Execution.CostTransaction.Value.EnergySpent,
            Is.EqualTo(1));

        Assert.That(
            result.Execution.Accuracy.RawRoll,
            Is.EqualTo(expectedRoll));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));

        Assert.That(
            dice.RollD6().FirstDie,
            Is.EqualTo(referenceDice.RollD6().FirstDie));
    }

    [Test]
    public void TryBegin_ZeroAccuracy_DoesNotAdvanceRandomness()
    {
        Initialize();

        var prepared = PrepareSingle(
            Register(1, accuracy: 0));

        var result = resolver.TryBegin(chain, prepared);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Execution.Accuracy.WasBypassed, Is.True);
        Assert.That(result.Execution.IsPaymentFinalized, Is.True);

        Assert.That(
            dice.RollD6().FirstDie,
            Is.EqualTo(referenceDice.RollD6().FirstDie));
    }

    [Test]
    public void TryBegin_StandardMiss_StillPaysCost()
    {
        Initialize();

        var prepared = PrepareSingle(Register(1));

        var result = resolver.TryBegin(
            chain,
            prepared,
            effectRollModifier: -6);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Execution.Accuracy.IsSuccessful, Is.False);
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [TestCase(-6, false)]
    [TestCase(6, true)]
    public void TryBegin_Neteru_DefersPaymentUntilContactClassification(
        int rollModifier,
        bool expectedAccuracySuccess)
    {
        Initialize(FighterAbilityType.PreserveEnergyOnMiss);

        var prepared = PrepareSingle(Register(1));

        var result = resolver.TryBegin(
            chain,
            prepared,
            effectRollModifier: rollModifier);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Execution.Accuracy.IsSuccessful,
            Is.EqualTo(expectedAccuracySuccess));

        Assert.That(
            result.Execution.PaymentState,
            Is.EqualTo(AttackCostTransactionState.AwaitingContact));

        Assert.That(result.Execution.CostTransaction.HasValue, Is.False);
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(3));
    }

    [TestCase(true, 1)]
    [TestCase(false, 0)]
    public void TryBegin_Gigatross_AppliesKickRollModifierOnly(
        bool isKick,
        int expectedModifier)
    {
        Initialize(FighterAbilityType.IncreasedKickAccuracy);

        var prepared = PrepareSingle(
            Register(1, isKick: isKick));

        var result = resolver.TryBegin(chain, prepared);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Execution.Accuracy.AppliedRollModifier,
            Is.EqualTo(expectedModifier));

        Assert.That(
            result.Execution.Accuracy.Threshold.EffectiveThreshold,
            Is.EqualTo(3));
    }

    [TestCase(0, 2)]
    [TestCase(-1, 1)]
    public void TryBegin_Titan_PaysModifiedCost(
        int effectCostModifier,
        int expectedCost)
    {
        Initialize(FighterAbilityType.IncreasedDamageAndCost);

        var prepared = PrepareSingle(
            Register(1),
            effectCostModifier);

        var result = resolver.TryBegin(chain, prepared);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Execution.CostTransaction.Value.EnergySpent,
            Is.EqualTo(expectedCost));
    }

    [Test]
    public void TryBegin_LinkedAttack_AppliesLinkThresholdModifier()
    {
        Initialize();

        var prepared = PrepareSecond(
            Register(2, assignedTier: AttackTier.Tier2));

        var result = resolver.TryBegin(chain, prepared);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Execution.Link.IsLinked, Is.True);

        Assert.That(
            result.Execution.Accuracy.Threshold.EffectiveThreshold,
            Is.EqualTo(2));
    }

    [Test]
    public void TryBegin_CreatureSubstitution_ConsumesUseEvenOnMiss()
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var prepared = PrepareSecond(
            Register(
                2,
                assignedTier: AttackTier.Tier2,
                eligibleTier: AttackTier.Tier1,
                requestSubstitution: true));

        var result = resolver.TryBegin(
            chain,
            prepared,
            effectRollModifier: -6);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Execution.TierSubstitutionAuthorized,
            Is.True);

        Assert.That(result.Execution.Accuracy.IsSuccessful, Is.False);
        Assert.That(attacker.Fighter.TurnAbilityUses, Is.EqualTo(1));
        Assert.That(attacker.Fighter.AttackAbilityUses, Is.EqualTo(1));
    }

    [Test]
    public void TryBegin_CostBecomesUnaffordable_DoesNotRoll()
    {
        Initialize(availableEnergy: 2);

        var prepared = PrepareSingle(Register(1, cost: 2));

        Assert.That(
            attacker.ResourceResolver.TrySpendEnergy(1).Success,
            Is.True);

        var result = resolver.TryBegin(chain, prepared);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackAttemptStartOutcome.CostRejected));

        Assert.That(result.Execution, Is.Null);

        Assert.That(
            dice.RollD6().FirstDie,
            Is.EqualTo(referenceDice.RollD6().FirstDie));
    }

    [Test]
    public void TryBegin_UnaffordableSubstitution_DoesNotConsumeAbility()
    {
        Initialize(
            FighterAbilityType.AttackTierSubstitution,
            availableEnergy: 2);

        var prepared = PrepareSecond(
            Register(
                2,
                cost: 2,
                assignedTier: AttackTier.Tier2,
                eligibleTier: AttackTier.Tier1,
                requestSubstitution: true));

        attacker.ResourceResolver.TrySpendEnergy(1);

        var result = resolver.TryBegin(chain, prepared);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackAttemptStartOutcome.CostRejected));

        Assert.That(attacker.Fighter.TurnAbilityUses, Is.Zero);

        Assert.That(
            dice.RollD6().FirstDie,
            Is.EqualTo(referenceDice.RollD6().FirstDie));
    }

    [Test]
    public void TryBegin_SubstitutionAbilityBecomesUnavailable_IsRejected()
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var prepared = PrepareSecond(
            Register(
                2,
                assignedTier: AttackTier.Tier2,
                eligibleTier: AttackTier.Tier1,
                requestSubstitution: true));

        Assert.That(
            attacker.AbilityResolver.TryResolveAttackTierSubstitution(
                () => true),
            Is.True);

        var result = resolver.TryBegin(chain, prepared);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackAttemptStartOutcome.TierSubstitutionRejected));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(3));
        Assert.That(result.Execution, Is.Null);
    }

    [Test]
    public void TryBegin_DefaultPreparation_IsRejected()
    {
        Initialize();

        var result = resolver.TryBegin(null, default);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackAttemptStartOutcome.InvalidPreparation));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void TryBegin_StalePreparation_IsRejected(int staleState)
    {
        Initialize();

        var prepared = PrepareSingle(Register(1));

        AttackChain selectedChain = chain;

        switch (staleState)
        {
            case 0:
                Assert.That(
                    zones.TryTransferCard(
                        1,
                        CardZone.Resolving,
                        CardZone.DiscardPile),
                    Is.True);
                break;

            case 1:
                Assert.That(match.TryEndResolution(), Is.True);
                break;

            case 2:
                selectedChain = null;
                break;
        }

        var result = resolver.TryBegin(selectedChain, prepared);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackAttemptStartOutcome.StalePreparation));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(3));
    }

    [Test]
    public void TryBegin_CopiedPreparation_CannotExecuteTwice()
    {
        Initialize();

        var prepared = PrepareSingle(Register(1));

        var copy = prepared;

        Assert.That(resolver.TryBegin(chain, prepared).Success, Is.True);

        var duplicate = resolver.TryBegin(chain, copy);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackAttemptStartOutcome.AlreadyStarted));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [Test]
    public void TryBegin_ReentrantExecution_IsRejected()
    {
        Initialize();

        var prepared = PrepareSingle(Register(1));

        AttackAttemptStartResult nested = default;

        attacker.ResourceResolver.OnResourceTransactionCommitted += _ =>
        {
            nested = resolver.TryBegin(chain, prepared);
        };

        Assert.That(
            resolver.TryBegin(chain, prepared).Success,
            Is.True);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(AttackAttemptStartOutcome.AlreadyStarted));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Constructor_NullDependency_Throws(bool nullMatch)
    {
        Initialize();

        Assert.Throws<ArgumentNullException>(
            () => new AttackAttemptExecutionResolver(
                nullMatch ? null : match,
                nullMatch ? new AccuracyResolver(dice) : null));
    }

    [Test]
    public void TryBegin_IsNotPublic()
    {
        Assert.That(
            typeof(AttackAttemptExecutionResolver)
                .GetMethod("TryBegin"),
            Is.Null);
    }
}