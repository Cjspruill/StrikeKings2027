using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class AttackValidatorTierTests
{
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private CardDatabase database;

    private CardZoneManager zones;
    private PlayerState attacker;
    private PlayerState defender;

    private MatchState match;
    private AttackValidator validator;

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
    }

    private AttackSelection Register(
        int id,
        AttackTier eligibleTiers,
        AttackTier assignedTier,
        bool requestSubstitution = false)
    {
        var definition =
            ScriptableObject.CreateInstance<AttackCardData>();

        definitions.Add(definition);

        var serialized = new SerializedObject(definition);

        serialized.FindProperty("eligibleTiers").intValue =
            (int)eligibleTiers;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        zones.RegisterCard(
            new CardInstance(id, 4, definition),
            CardZone.Hand);

        return new AttackSelection(
            id,
            assignedTier,
            requestSubstitution);
    }

    private AttackValidationResult Validate(
        params AttackSelection[] selections)
    {
        return validator.ValidateTierEligibility(
            4,
            9,
            new AttackSequenceSelection(selections));
    }

    [TestCase(AttackTier.Tier1, AttackTier.Tier1)]
    [TestCase(
        AttackTier.Tier1 | AttackTier.Tier2,
        AttackTier.Tier2)]
    [TestCase(
        AttackTier.Tier1 | AttackTier.Tier3,
        AttackTier.Tier3)]
    [TestCase(
        AttackTier.Tier2 | AttackTier.Tier3,
        AttackTier.Tier2)]
    [TestCase(
        AttackTier.Tier1 | AttackTier.Tier2 | AttackTier.Tier3,
        AttackTier.Tier3)]
    public void Validate_PrintedEligibleTier_IsValid(
        AttackTier eligibleTiers,
        AttackTier assignedTier)
    {
        Initialize();

        var result = Validate(
            Register(1, eligibleTiers, assignedTier));

        Assert.That(result.IsValid, Is.True);
    }

    [TestCase(AttackTier.Tier1, AttackTier.Tier2)]
    [TestCase(AttackTier.Tier2, AttackTier.Tier3)]
    [TestCase(AttackTier.Tier3, AttackTier.Tier1)]
    [TestCase(AttackTier.None, AttackTier.Tier1)]
    public void Validate_IneligibleTierWithoutSubstitution_IsRejected(
        AttackTier eligibleTiers,
        AttackTier assignedTier)
    {
        Initialize();

        var result = Validate(
            Register(1, eligibleTiers, assignedTier));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.IneligibleAttackTier));

        Assert.That(result.RejectedSelectionIndex, Is.EqualTo(0));
        Assert.That(result.RejectedCardInstanceId, Is.EqualTo(1));
    }

    [TestCase(AttackTier.Tier1, AttackTier.Tier1)]
    [TestCase(AttackTier.Tier1, AttackTier.Tier3)]
    [TestCase(AttackTier.Tier2, AttackTier.Tier2)]
    public void Validate_IndividuallyEligibleTiers_AreValidSelections(
        AttackTier firstTier,
        AttackTier secondTier)
    {
        Initialize();

        var result = Validate(
            Register(1, firstTier, firstTier),
            Register(2, secondTier, secondTier));

        Assert.That(result.IsValid, Is.True);
    }

    private static IEnumerable<TestCaseData> AllAssignedTierOrders()
    {
        var tiers = new[] { AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3 };
        foreach (var first in tiers)
        {
            yield return new TestCaseData(new object[] { new[] { first } });
            foreach (var second in tiers)
            {
                yield return new TestCaseData(new object[] { new[] { first, second } });
                foreach (var third in tiers)
                    yield return new TestCaseData(new object[] { new[] { first, second, third } });
            }
        }
    }

    [TestCaseSource(nameof(AllAssignedTierOrders))]
    public void Validate_AllAssignedOrders_RejectsFirstDescendingTier(AttackTier[] tiers)
    {
        Initialize();
        var selections = new AttackSelection[tiers.Length];
        int rejectedIndex = -1;
        for (int i = 0; i < tiers.Length; i++)
        {
            selections[i] = Register(i + 1,
                AttackTier.Tier1 | AttackTier.Tier2 | AttackTier.Tier3, tiers[i]);
            if (i > 0 && rejectedIndex == -1 && (int)tiers[i] < (int)tiers[i - 1])
                rejectedIndex = i;
        }
        var result = Validate(selections);
        Assert.That(result.IsValid, Is.EqualTo(rejectedIndex == -1));
        if (rejectedIndex >= 0)
        {
            Assert.That(result.Outcome, Is.EqualTo(AttackValidationOutcome.DescendingAttackTier));
            Assert.That(result.RejectedSelectionIndex, Is.EqualTo(rejectedIndex));
            Assert.That(result.RejectedCardInstanceId, Is.EqualTo(rejectedIndex + 1));
        }
        foreach (var selection in selections)
            Assert.That(zones.GetZone(selection.CardInstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(attacker.Fighter.TurnAbilityUses, Is.Zero);
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void Validate_DescendingCreatureSubstitution_IsRejectedEvenWithBurnOut(
        bool burnOut, bool stunned)
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);
        var sequence = new AttackSequenceSelection(new[]
        {
            Register(1, AttackTier.Tier3, AttackTier.Tier3),
            Register(2, AttackTier.Tier3, AttackTier.Tier1, true)
        });
        var result = validator.ValidateTierEligibility(4, 9, sequence, burnOut, stunned);
        Assert.That(result.Outcome, Is.EqualTo(AttackValidationOutcome.DescendingAttackTier));
        Assert.That(result.RejectedSelectionIndex, Is.EqualTo(1));
        Assert.That(attacker.AbilityResolver.CanResolveAttackTierSubstitution(), Is.True);
    }

    [TestCase(AttackTier.Tier1, AttackTier.Tier2)]
    [TestCase(AttackTier.Tier2, AttackTier.Tier3)]
    public void Validate_CreatureCanCompleteTwoCardChain(
        AttackTier firstTier,
        AttackTier substitutedTier)
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var result = Validate(
            Register(1, firstTier, firstTier),
            Register(
                2,
                AttackTier.Tier1,
                substitutedTier,
                true));

        Assert.That(result.IsValid, Is.True);
        Assert.That(attacker.Fighter.TurnAbilityUses, Is.Zero);
    }

    [Test]
    public void Validate_CreatureCanCompleteThreeCardChain()
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var result = Validate(
            Register(1, AttackTier.Tier1, AttackTier.Tier1),
            Register(2, AttackTier.Tier2, AttackTier.Tier2),
            Register(3, AttackTier.Tier1, AttackTier.Tier3, true));

        Assert.That(result.IsValid, Is.True);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Validate_SubstitutionBeforeFinalLink_IsRejected(
        int substitutionIndex)
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var first = Register(
            1,
            substitutionIndex == 0
                ? AttackTier.Tier3
                : AttackTier.Tier1,
            AttackTier.Tier1,
            substitutionIndex == 0);

        var second = Register(
            2,
            substitutionIndex == 1
                ? AttackTier.Tier1
                : AttackTier.Tier2,
            AttackTier.Tier2,
            substitutionIndex == 1);

        var third = Register(
            3,
            AttackTier.Tier3,
            AttackTier.Tier3);

        var result = Validate(first, second, third);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InvalidSubstitutionPosition));

        Assert.That(
            result.RejectedSelectionIndex,
            Is.EqualTo(substitutionIndex));
    }

    [Test]
    public void Validate_StandaloneSubstitution_IsRejected()
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var result = Validate(
            Register(1, AttackTier.Tier1, AttackTier.Tier3, true));

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InvalidSubstitutionPosition));
    }

    [Test]
    public void Validate_FighterWithoutSubstitutionAbility_IsRejected()
    {
        Initialize();

        var result = Validate(
            Register(1, AttackTier.Tier1, AttackTier.Tier1),
            Register(2, AttackTier.Tier1, AttackTier.Tier2, true));

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.TierSubstitutionUnavailable));
    }

    [Test]
    public void Validate_ExhaustedSubstitutionAbility_IsRejected()
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        Assert.That(
            attacker.AbilityResolver.TryResolveAttackTierSubstitution(
                () => true),
            Is.True);

        var result = Validate(
            Register(1, AttackTier.Tier1, AttackTier.Tier1),
            Register(2, AttackTier.Tier1, AttackTier.Tier2, true));

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.TierSubstitutionUnavailable));
    }

    [Test]
    public void Validate_SubstitutionOfPrintedEligibleTier_IsRejected()
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var result = Validate(
            Register(1, AttackTier.Tier1, AttackTier.Tier1),
            Register(2, AttackTier.Tier2, AttackTier.Tier2, true));

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.UnnecessaryTierSubstitution));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Validate_SubstitutionCannotRepairEarlierChain(
        bool invalidEarlierLink)
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        AttackValidationResult result;

        if (invalidEarlierLink)
        {
            result = Validate(
                Register(1, AttackTier.Tier1, AttackTier.Tier1),
                Register(2, AttackTier.Tier1, AttackTier.Tier1),
                Register(3, AttackTier.Tier1, AttackTier.Tier2, true));
        }
        else
        {
            result = Validate(
                Register(1, AttackTier.Tier1, AttackTier.Tier1),
                Register(2, AttackTier.Tier1, AttackTier.Tier3, true));
        }

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.SubstitutionCannotCompleteChain));
    }

    [TestCase(true, false, AttackTier.Tier3, true)]
    [TestCase(false, true, AttackTier.Tier2, false)]
    [TestCase(true, true, AttackTier.Tier3, false)]
    public void Validate_Substitution_RespectsChainEffectRestrictions(
        bool burnOutActive,
        bool stunnedActive,
        AttackTier substitutedTier,
        bool expectedValidity)
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var sequence = new AttackSequenceSelection(
            new[]
            {
                Register(
                    1,
                    AttackTier.Tier1,
                    AttackTier.Tier1),

                Register(
                    2,
                    AttackTier.Tier1,
                    substitutedTier,
                    true)
            });

        var result = validator.ValidateTierEligibility(
            4,
            9,
            sequence,
            burnOutActive,
            stunnedActive);

        Assert.That(result.IsValid, Is.EqualTo(expectedValidity));

        Assert.That(
            result.Outcome,
            Is.EqualTo(expectedValidity
                ? AttackValidationOutcome.Valid
                : AttackValidationOutcome.SubstitutionCannotCompleteChain));
    }

    [Test]
    public void Validate_RepeatedSubstitutionValidation_DoesNotConsumeUse()
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var first = Register(
            1,
            AttackTier.Tier1,
            AttackTier.Tier1);

        var second = Register(
            2,
            AttackTier.Tier1,
            AttackTier.Tier2,
            true);

        for (int i = 0; i < 10; i++)
        {
            Assert.That(Validate(first, second).IsValid, Is.True);
        }

        Assert.That(attacker.Fighter.TurnAbilityUses, Is.Zero);

        Assert.That(
            attacker.AbilityResolver.CanResolveAttackTierSubstitution(),
            Is.True);
    }

    [Test]
    public void Validate_InvalidCardSelection_TakesPriority()
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var sequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(
                    99,
                    AttackTier.Tier2,
                    true)
            });

        var result = validator.ValidateTierEligibility(
            4,
            9,
            sequence);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.UnknownCard));
    }
}
