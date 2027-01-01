using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class AttackValidatorDeclarationTests
{
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private CardDatabase database;
    private EnergyCardData energyDefinition;

    private CardZoneManager zones;
    private PlayerState attacker;
    private PlayerState defender;

    private AttackValidator validator;

    private readonly List<AttackCardData> attackDefinitions =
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

        foreach (var definition in attackDefinitions)
        {
            UnityEngine.Object.DestroyImmediate(definition);
        }

        attackDefinitions.Clear();

        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(energyDefinition);
    }

    private void Initialize(
        int availableEnergy,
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

        var match = new MatchState(
            settings,
            attacker,
            defender);

        var turnManager = new TurnManager(match);

        validator = new AttackValidator(
            new PhaseManager(match, turnManager));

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

    private AttackSelection RegisterAttack(
        int id,
        int cost,
        AttackTier eligibleTier = AttackTier.Tier1,
        AttackTier assignedTier = AttackTier.Tier1)
    {
        var definition =
            ScriptableObject.CreateInstance<AttackCardData>();

        attackDefinitions.Add(definition);

        var serialized = new SerializedObject(definition);

        serialized.FindProperty("energyCost").intValue = cost;

        serialized.FindProperty("eligibleTiers").intValue =
            (int)eligibleTier;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        zones.RegisterCard(
            new CardInstance(id, 4, definition),
            CardZone.Hand);

        return new AttackSelection(id, assignedTier);
    }

    private AttackValidationResult Validate(
        AttackSelection selection,
        int effectCostModifier = 0)
    {
        return validator.ValidateDeclaration(
            4,
            9,
            new AttackSequenceSelection(
                new[] { selection }),
            effectCostModifier);
    }

    [TestCase(0, 0, true)]
    [TestCase(1, 0, false)]
    [TestCase(2, 1, false)]
    [TestCase(2, 2, true)]
    [TestCase(2, 3, true)]
    public void Validate_StandardAttack_RequiresInitialAffordability(
        int cost,
        int availableEnergy,
        bool expectedValidity)
    {
        Initialize(availableEnergy);

        var result = Validate(RegisterAttack(1, cost));

        Assert.That(result.IsValid, Is.EqualTo(expectedValidity));
        Assert.That(result.InitialCost.HasValue, Is.True);

        Assert.That(
            result.InitialCost.Value.EffectiveCost,
            Is.EqualTo(cost));

        Assert.That(
            result.Outcome,
            Is.EqualTo(expectedValidity
                ? AttackValidationOutcome.Valid
                : AttackValidationOutcome.InsufficientInitialEnergy));

        Assert.That(
            attacker.Energy.AvailableEnergy,
            Is.EqualTo(availableEnergy));

        if (!expectedValidity)
        {
            Assert.That(
                result.RejectedSelectionIndex,
                Is.EqualTo(0));

            Assert.That(
                result.RejectedCardInstanceId,
                Is.EqualTo(1));
        }
    }

    [TestCase(0, 0, false)]
    [TestCase(0, 1, true)]
    [TestCase(2, 2, false)]
    [TestCase(2, 3, true)]
    public void Validate_Titan_IncludesMandatoryAdditionalCost(
        int baseCost,
        int availableEnergy,
        bool expectedValidity)
    {
        Initialize(
            availableEnergy,
            FighterAbilityType.IncreasedDamageAndCost);

        var result = Validate(
            RegisterAttack(1, baseCost));

        Assert.That(result.IsValid, Is.EqualTo(expectedValidity));

        Assert.That(
            result.InitialCost.Value.FighterCostModifier,
            Is.EqualTo(1));

        Assert.That(
            result.InitialCost.Value.EffectiveCost,
            Is.EqualTo(baseCost + 1));
    }

    [TestCase(0, 0, true)]
    [TestCase(2, 1, false)]
    [TestCase(2, 2, true)]
    public void Validate_Neteru_StillRequiresFullAffordability(
        int cost,
        int availableEnergy,
        bool expectedValidity)
    {
        Initialize(
            availableEnergy,
            FighterAbilityType.PreserveEnergyOnMiss);

        var result = Validate(RegisterAttack(1, cost));

        Assert.That(result.IsValid, Is.EqualTo(expectedValidity));

        Assert.That(
            result.InitialCost.Value.EffectiveCost,
            Is.EqualTo(cost));

        Assert.That(
            attacker.Energy.AvailableEnergy,
            Is.EqualTo(availableEnergy));
    }

    [TestCase(1, 0, 0, true)]
    [TestCase(2, 1, 1, true)]
    [TestCase(3, 1, 2, false)]
    [TestCase(0, 0, 0, true)]
    public void Validate_Flow_ReducesInitialCost(
        int baseCost,
        int availableEnergy,
        int expectedCost,
        bool expectedValidity)
    {
        Initialize(availableEnergy);

        var result = Validate(
            RegisterAttack(1, baseCost),
            effectCostModifier: -1);

        Assert.That(result.IsValid, Is.EqualTo(expectedValidity));

        Assert.That(
            result.InitialCost.Value.EffectiveCost,
            Is.EqualTo(expectedCost));

        Assert.That(
            result.InitialCost.Value.EffectCostModifier,
            Is.EqualTo(-1));
    }

    [TestCase(0, 0, true)]
    [TestCase(2, 2, true)]
    [TestCase(2, 1, false)]
    public void Validate_TitanWithFlow_CombinesModifiers(
        int baseCost,
        int availableEnergy,
        bool expectedValidity)
    {
        Initialize(
            availableEnergy,
            FighterAbilityType.IncreasedDamageAndCost);

        var result = Validate(
            RegisterAttack(1, baseCost),
            effectCostModifier: -1);

        Assert.That(result.IsValid, Is.EqualTo(expectedValidity));

        Assert.That(
            result.InitialCost.Value.EffectiveCost,
            Is.EqualTo(baseCost));
    }

    [TestCase(1, 3, 1)]
    [TestCase(0, 3, 0)]
    public void Validate_AffordableFirstAttack_RejectsUnaffordableSequence(
        int firstCost,
        int secondCost,
        int availableEnergy)
    {
        Initialize(availableEnergy);

        var sequence = new AttackSequenceSelection(
            new[]
            {
                RegisterAttack(1, firstCost),

                RegisterAttack(
                    2,
                    secondCost,
                    AttackTier.Tier2,
                    AttackTier.Tier2)
            });

        var result = validator.ValidateDeclaration(
            4,
            9,
            sequence);

        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Outcome, Is.EqualTo(AttackValidationOutcome.InsufficientSequenceEnergy));
        Assert.That(result.RejectedSelectionIndex, Is.EqualTo(1));
        Assert.That(result.RejectedCardInstanceId, Is.EqualTo(2));
        Assert.That(result.SequenceEnergy.Value.RequiredEnergy, Is.EqualTo((long)firstCost + secondCost));

        Assert.That(
            result.InitialCost.Value.EffectiveCost,
            Is.EqualTo(firstCost));

        Assert.That(
            attacker.Energy.AvailableEnergy,
            Is.EqualTo(availableEnergy));
    }

    [TestCase(FighterAbilityType.None, 0, 3, 2, 1, 0, 3, true)]
    [TestCase(FighterAbilityType.None, 0, 3, 2, 2, 0, 4, false)]
    [TestCase(FighterAbilityType.None, 0, 3, 1, 1, 2, 4, false)]
    [TestCase(FighterAbilityType.None, -1, 3, 2, 2, 2, 3, true)]
    [TestCase(FighterAbilityType.IncreasedDamageAndCost, 0, 3, 0, 0, 0, 3, true)]
    [TestCase(FighterAbilityType.IncreasedDamageAndCost, -1, 3, 2, 1, 0, 3, true)]
    [TestCase(FighterAbilityType.PreserveEnergyOnMiss, 0, 2, 1, 1, 1, 3, false)]
    [TestCase(FighterAbilityType.None, -1, 0, 0, 1, 2, 1, false)]
    public void Validate_WholeSequenceBudgetUsesGuaranteedPerCardCosts(
        FighterAbilityType ability, int effectModifier, int energy,
        int first, int second, int third, int expectedRequired, bool valid)
    {
        Initialize(energy, ability);
        var sequence = new AttackSequenceSelection(new[]
        {
            RegisterAttack(1, first),
            RegisterAttack(2, second, AttackTier.Tier2, AttackTier.Tier2),
            RegisterAttack(3, third, AttackTier.Tier3, AttackTier.Tier3)
        });
        int transactions = 0;
        zones.OnTransactionCommitted += _ => transactions++;
        for (int i = 0; i < 3; i++)
        {
            var result = validator.ValidateDeclaration(4, 9, sequence, effectModifier);
            Assert.That(result.IsValid, Is.EqualTo(valid));
            Assert.That(result.SequenceEnergy.Value.RequiredEnergy, Is.EqualTo(expectedRequired));
            Assert.That(result.SequenceEnergy.Value.CanAfford, Is.EqualTo(valid));
            Assert.That(result.SequenceEnergy.Value.RemainingEnergy, Is.EqualTo(System.Math.Max(0, energy - expectedRequired)));
            if (!valid)
                Assert.That(result.Outcome, Is.EqualTo(AttackValidationOutcome.InsufficientSequenceEnergy));
        }
        Assert.That(transactions, Is.Zero);
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(attacker.Fighter.TurnAbilityUses, Is.Zero);
        foreach (var selection in sequence.Selections)
            Assert.That(zones.GetZone(selection.CardInstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void Validate_UnaffordableFirstAttack_CannotUseLaterFreeAttack()
    {
        Initialize(0);

        var sequence = new AttackSequenceSelection(
            new[]
            {
                RegisterAttack(1, 2),

                RegisterAttack(
                    2,
                    0,
                    AttackTier.Tier2,
                    AttackTier.Tier2)
            });

        var result = validator.ValidateDeclaration(
            4,
            9,
            sequence);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InsufficientInitialEnergy));

        Assert.That(result.RejectedCardInstanceId, Is.EqualTo(1));
    }

    [Test]
    public void Validate_MissingSequence_SkipsAffordability()
    {
        Initialize(3);

        var result = validator.ValidateDeclaration(
            4,
            9,
            null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.MissingSequence));

        Assert.That(result.InitialCost.HasValue, Is.False);
    }

    [Test]
    public void Validate_UnregisteredCard_SkipsAffordability()
    {
        Initialize(3);

        var result = Validate(
            new AttackSelection(99, AttackTier.Tier1));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.UnknownCard));

        Assert.That(result.InitialCost.HasValue, Is.False);
    }

    [Test]
    public void Validate_InvalidTier_SkipsAffordability()
    {
        Initialize(3);

        var result = Validate(
            RegisterAttack(
                1,
                2,
                AttackTier.Tier1,
                AttackTier.Tier3));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.IneligibleAttackTier));

        Assert.That(result.InitialCost.HasValue, Is.False);
    }

    [Test]
    public void Validate_UsesCurrentEnergyRatherThanPreviousEvaluation()
    {
        Initialize(2);

        var selection = RegisterAttack(1, 2);

        Assert.That(Validate(selection).IsValid, Is.True);

        Assert.That(
            attacker.ResourceResolver.TrySpendEnergy(1).Success,
            Is.True);

        var result = Validate(selection);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InsufficientInitialEnergy));

        Assert.That(
            result.InitialCost.Value.AvailableEnergy,
            Is.EqualTo(1));
    }

    [Test]
    public void Validate_PreviouslyAffordableSequenceRechecksLiveBudget()
    {
        Initialize(3);
        var sequence = new AttackSequenceSelection(new[]
        {
            RegisterAttack(1, 2),
            RegisterAttack(2, 1, AttackTier.Tier2, AttackTier.Tier2)
        });
        Assert.That(validator.ValidateDeclaration(4, 9, sequence).IsValid, Is.True);
        Assert.That(attacker.ResourceResolver.TrySpendEnergy(1).Success, Is.True);
        var result = validator.ValidateDeclaration(4, 9, sequence);
        Assert.That(result.Outcome, Is.EqualTo(AttackValidationOutcome.InsufficientSequenceEnergy));
        Assert.That(result.InitialCost.Value.CanAfford, Is.True);
        Assert.That(result.SequenceEnergy.Value.AvailableEnergy, Is.EqualTo(2));
        Assert.That(result.SequenceEnergy.Value.RequiredEnergy, Is.EqualTo(3));
        Assert.That(result.RejectedSelectionIndex, Is.EqualTo(1));
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Hand));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void Validate_RepeatedDeclarationValidation_DoesNotSpendEnergy()
    {
        Initialize(3);

        var selection = RegisterAttack(1, 2);

        int transactionCount = 0;

        zones.OnTransactionCommitted += _ => transactionCount++;

        for (int i = 0; i < 10; i++)
        {
            Assert.That(Validate(selection).IsValid, Is.True);
        }

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(3));
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Hand));
        Assert.That(transactionCount, Is.Zero);
    }

    [Test]
    public void Validate_ExtremeTitanCost_DoesNotOverflow()
    {
        Initialize(
            6,
            FighterAbilityType.IncreasedDamageAndCost);

        var result = Validate(
            RegisterAttack(1, int.MaxValue));

        Assert.That(result.IsValid, Is.False);

        Assert.That(
            result.InitialCost.Value.EffectiveCost,
            Is.EqualTo(2147483648L));

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InsufficientInitialEnergy));
    }
}
