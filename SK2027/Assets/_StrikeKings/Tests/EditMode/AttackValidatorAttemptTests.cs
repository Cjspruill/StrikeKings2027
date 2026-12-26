using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class AttackValidatorAttemptTests
{
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private CardDatabase database;
    private EnergyCardData energyDefinition;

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
        int availableEnergy = 2,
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

        Assert.That(match.TryBeginResolution(), Is.True);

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
        AttackTier assignedTier = AttackTier.Tier1,
        AttackTier? eligibleTier = null,
        int cost = 1,
        CardZone zone = CardZone.CommittedAttack,
        int ownerId = 4,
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

    private static AttackChain CreateChain(
        params AttackSelection[] selections)
    {
        return CreateChainFor(
            4,
            9,
            1,
            1,
            selections);
    }

    private static AttackChain CreateChainFor(
        int attackerId,
        int defenderId,
        int turnNumber,
        int roundNumber,
        params AttackSelection[] selections)
    {
        return new AttackChain(
            1,
            1,
            attackerId,
            defenderId,
            turnNumber,
            roundNumber,
            new AttackSequenceSelection(selections));
    }

    [Test]
    public void Validate_FirstCommittedAttack_IsValidWithoutMutation()
    {
        Initialize();

        var chain = CreateChain(Register(1));

        var result = validator.ValidateCommittedAttempt(chain);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.SequenceId, Is.EqualTo(1));
        Assert.That(result.AttemptIndex, Is.EqualTo(0));
        Assert.That(result.CardInstanceId, Is.EqualTo(1));

        Assert.That(
            result.Link.Value.Outcome,
            Is.EqualTo(AttackLinkOutcome.FirstAttempt));

        Assert.That(result.Cost.Value.EffectiveCost, Is.EqualTo(1));
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));
        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.CommittedAttack));
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    public void Validate_ContactedPreviousAttack_AllowsStandardLink(
        AttackContactType previousContact)
    {
        Initialize();

        var chain = CreateChain(
            Register(1, zone: CardZone.DiscardPile),
            Register(2, AttackTier.Tier2));

        Assert.That(
            chain.TryRecordAttempt(1, previousContact, false),
            Is.True);

        var result = validator.ValidateCommittedAttempt(chain);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.Link.Value.IsLinked, Is.True);

        Assert.That(
            result.Link.Value.Outcome,
            Is.EqualTo(AttackLinkOutcome.StandardLink));
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void Validate_BrokenChain_AllowsIndependentAttack(
        AttackContactType previousContact)
    {
        Initialize();

        var chain = CreateChain(
            Register(1, zone: CardZone.DiscardPile),
            Register(2, AttackTier.Tier2));

        Assert.That(
            chain.TryRecordAttempt(1, previousContact, false),
            Is.True);

        var result = validator.ValidateCommittedAttempt(chain);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.Link.Value.IsLinked, Is.False);

        Assert.That(
            result.Link.Value.Outcome,
            Is.EqualTo(AttackLinkOutcome.ChainUnavailable));
    }

    [TestCase(
        false, false,
        AttackTier.Tier3,
        AttackLinkOutcome.TierMismatch)]
    [TestCase(
        false, true,
        AttackTier.Tier2,
        AttackLinkOutcome.Stunned)]
    [TestCase(
        true, false,
        AttackTier.Tier1,
        AttackLinkOutcome.BurnOutLink)]
    public void Validate_UsesCurrentLinkRestrictions(
        bool burnOutActive,
        bool stunnedActive,
        AttackTier secondTier,
        AttackLinkOutcome expectedOutcome)
    {
        Initialize();

        var chain = CreateChain(
            Register(1, zone: CardZone.DiscardPile),
            Register(2, secondTier));

        Assert.That(
            chain.TryRecordAttempt(
                1,
                AttackContactType.Contact,
                false),
            Is.True);

        var result = validator.ValidateCommittedAttempt(
            chain,
            burnOutActive: burnOutActive,
            stunnedActive: stunnedActive);

        Assert.That(result.IsValid, Is.True);

        Assert.That(
            result.Link.Value.Outcome,
            Is.EqualTo(expectedOutcome));
    }

    [Test]
    public void Validate_NullChain_IsRejected()
    {
        Initialize();

        var result = validator.ValidateCommittedAttempt(null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.MissingChain));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Validate_TerminalSequence_HasNoPendingAttempt(
        bool interrupted)
    {
        Initialize();

        var chain = CreateChain(Register(1));

        if (interrupted)
        {
            Assert.That(chain.TryInterrupt(), Is.True);
        }
        else
        {
            Assert.That(
                chain.TryRecordAttempt(
                    1,
                    AttackContactType.Contact,
                    false),
                Is.True);
        }

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(AttackValidationOutcome.NoPendingAttempt));
    }

    [TestCase(2, 1)]
    [TestCase(1, 2)]
    public void Validate_StaleTurnOrRound_IsRejected(
        int turnNumber,
        int roundNumber)
    {
        Initialize();

        var chain = CreateChainFor(
            4,
            9,
            turnNumber,
            roundNumber,
            Register(1));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(AttackValidationOutcome.StaleAttackSequence));
    }

    [Test]
    public void Validate_WithoutResolutionLock_IsRejected()
    {
        Initialize();

        Assert.That(match.TryEndResolution(), Is.True);

        var chain = CreateChain(Register(1));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(AttackValidationOutcome.ResolutionNotActive));
    }

    [Test]
    public void Validate_InactiveMatch_IsRejected()
    {
        Initialize();

        Assert.That(match.TryEndResolution(), Is.True);
        Assert.That(match.TryAbortMatch(), Is.True);

        Assert.That(
            validator.ValidateCommittedAttempt(
                CreateChain(Register(1))).Outcome,
            Is.EqualTo(AttackValidationOutcome.MatchInactive));
    }

    [Test]
    public void Validate_IncorrectPhase_IsRejected()
    {
        Initialize();

        Assert.That(match.TryEndResolution(), Is.True);
        Assert.That(match.TryAdvancePhase(MatchPhase.Cleanup), Is.True);

        Assert.That(
            validator.ValidateCommittedAttempt(
                CreateChain(Register(1))).Outcome,
            Is.EqualTo(AttackValidationOutcome.IncorrectPhase));
    }

    [TestCase(99, 9, AttackValidationOutcome.UnknownAttacker)]
    [TestCase(4, 99, AttackValidationOutcome.UnknownDefender)]
    public void Validate_UnknownParticipant_IsRejected(
        int attackerId,
        int defenderId,
        AttackValidationOutcome expectedOutcome)
    {
        Initialize();

        var chain = CreateChainFor(
            attackerId,
            defenderId,
            1,
            1,
            Register(1));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(expectedOutcome));
    }

    [Test]
    public void Validate_NonActiveAttacker_IsRejected()
    {
        Initialize();

        var chain = CreateChainFor(
            9,
            4,
            1,
            1,
            Register(1, ownerId: 9));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(
                AttackValidationOutcome.AttackerNotActivePlayer));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Validate_UnavailableParticipant_IsRejected(
        bool defeatAttacker)
    {
        Initialize();

        var chain = CreateChain(Register(1));

        if (defeatAttacker)
        {
            attacker.ResourceResolver.TryApplyDamage(
                attacker.Durability.CurrentDurability);
        }
        else
        {
            defender.Dispose();
        }

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(
                AttackValidationOutcome.ParticipantUnavailable));
    }

    [Test]
    public void Validate_UnregisteredCard_IsRejected()
    {
        Initialize();

        var chain = CreateChain(
            new AttackSelection(99, AttackTier.Tier1));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(AttackValidationOutcome.UnknownCard));
    }

    [Test]
    public void Validate_WrongCardOwner_IsRejected()
    {
        Initialize();

        var chain = CreateChain(Register(1, ownerId: 9));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(AttackValidationOutcome.WrongCardOwner));
    }

    [Test]
    public void Validate_NonAttackCard_IsRejected()
    {
        Initialize();

        zones.RegisterCard(
            new CardInstance(1, 4, energyDefinition),
            CardZone.CommittedAttack);

        var chain = CreateChain(
            new AttackSelection(1, AttackTier.Tier1));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(AttackValidationOutcome.InvalidCardType));
    }

    [TestCase(CardZone.Hand)]
    [TestCase(CardZone.DiscardPile)]
    [TestCase(CardZone.Resolving)]
    public void Validate_CardNotInCommittedZone_IsRejected(
        CardZone zone)
    {
        Initialize();

        var chain = CreateChain(Register(1, zone: zone));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(AttackValidationOutcome.CardNotCommitted));
    }

    [TestCase(FighterAbilityType.None, 2)]
    [TestCase(FighterAbilityType.IncreasedDamageAndCost, 1)]
    [TestCase(FighterAbilityType.PreserveEnergyOnMiss, 2)]
    public void Validate_InsufficientEffectiveEnergy_IsRejected(
        FighterAbilityType ability,
        int baseCost)
    {
        Initialize(availableEnergy: 1, ability: ability);

        var chain = CreateChain(Register(1, cost: baseCost));

        var result = validator.ValidateCommittedAttempt(chain);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InsufficientAttemptEnergy));

        Assert.That(result.Cost.Value.CanAfford, Is.False);
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(1));
    }

    [Test]
    public void Validate_RecalculatedCostWithFlow_IsAffordable()
    {
        Initialize(availableEnergy: 1);

        var chain = CreateChain(Register(1, cost: 2));

        var result = validator.ValidateCommittedAttempt(
            chain,
            effectCostModifier: -1);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.Cost.Value.EffectiveCost, Is.EqualTo(1));
    }

    [Test]
    public void Validate_CreatureFinalLinkedSubstitution_IsEligible()
    {
        Initialize(ability: FighterAbilityType.AttackTierSubstitution);

        var chain = CreateChain(
            Register(1, zone: CardZone.DiscardPile),
            Register(
                2,
                AttackTier.Tier2,
                AttackTier.Tier1,
                requestSubstitution: true));

        Assert.That(
            chain.TryRecordAttempt(
                1,
                AttackContactType.Contact,
                false),
            Is.True);

        var result = validator.ValidateCommittedAttempt(chain);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.RequiresTierSubstitution, Is.True);
        Assert.That(attacker.Fighter.TurnAbilityUses, Is.Zero);
    }

    [Test]
    public void Validate_CreatureSubstitutionAfterMiss_IsRejected()
    {
        Initialize(ability: FighterAbilityType.AttackTierSubstitution);

        var chain = CreateChain(
            Register(1, zone: CardZone.DiscardPile),
            Register(
                2,
                AttackTier.Tier2,
                AttackTier.Tier1,
                requestSubstitution: true));

        Assert.That(
            chain.TryRecordAttempt(
                1,
                AttackContactType.Miss,
                false),
            Is.True);

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(
                AttackValidationOutcome.SubstitutionCannotCompleteChain));
    }

    [Test]
    public void Validate_SubstitutionAbilityUnavailable_IsRejected()
    {
        Initialize();

        var chain = CreateChain(
            Register(1, zone: CardZone.DiscardPile),
            Register(
                2,
                AttackTier.Tier2,
                AttackTier.Tier1,
                requestSubstitution: true));

        Assert.That(
            chain.TryRecordAttempt(
                1,
                AttackContactType.Contact,
                false),
            Is.True);

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(
                AttackValidationOutcome.TierSubstitutionUnavailable));
    }

    [Test]
    public void Validate_UnnecessarySubstitution_IsRejected()
    {
        Initialize(ability: FighterAbilityType.AttackTierSubstitution);

        var chain = CreateChain(
            Register(1, requestSubstitution: true));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(
                AttackValidationOutcome.UnnecessaryTierSubstitution));
    }

    [Test]
    public void Validate_IneligibleTierWithoutSubstitution_IsRejected()
    {
        Initialize();

        var chain = CreateChain(
            Register(
                1,
                AttackTier.Tier2,
                AttackTier.Tier1));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(AttackValidationOutcome.IneligibleAttackTier));
    }

    [Test]
    public void Validate_StandaloneSubstitution_IsRejected()
    {
        Initialize(ability: FighterAbilityType.AttackTierSubstitution);

        var chain = CreateChain(
            Register(
                1,
                AttackTier.Tier2,
                AttackTier.Tier1,
                requestSubstitution: true));

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InvalidSubstitutionPosition));
    }

    [Test]
    public void Validate_SubstitutionBeforeFinalAttempt_IsRejected()
    {
        Initialize(ability: FighterAbilityType.AttackTierSubstitution);

        var chain = CreateChain(
            Register(1, zone: CardZone.DiscardPile),

            Register(
                2,
                AttackTier.Tier2,
                AttackTier.Tier1,
                requestSubstitution: true),

            Register(3, AttackTier.Tier3));

        Assert.That(
            chain.TryRecordAttempt(
                1,
                AttackContactType.Contact,
                false),
            Is.True);

        Assert.That(
            validator.ValidateCommittedAttempt(chain).Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InvalidSubstitutionPosition));
    }
}