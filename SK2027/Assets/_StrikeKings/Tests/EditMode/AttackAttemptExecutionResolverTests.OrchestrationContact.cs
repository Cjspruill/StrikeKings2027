using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    [TestCase(
        AttackDefenseReaction.None,
        AttackContactType.Contact,
        10)]
    [TestCase(
        AttackDefenseReaction.Evade,
        AttackContactType.ForcedMiss,
        0)]
    [TestCase(
        AttackDefenseReaction.SideStep,
        AttackContactType.ForcedMiss,
        0)]
    [TestCase(
        AttackDefenseReaction.Block,
        AttackContactType.Blocked,
        5)]
    [TestCase(
        AttackDefenseReaction.PerfectBlock,
        AttackContactType.Blocked,
        0)]
    public void TryResolveContact_ValidReaction_AwaitsFinalization(
        AttackDefenseReaction reaction,
        AttackContactType expectedContact,
        int expectedDamage)
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: 6).Success,
            Is.True);

        int durabilityBefore =
            defender.Durability.CurrentDurability;

        var result = chainResolver.TryResolveContact(
            session,
            reaction);

        Assert.That(result.Success, Is.True);

        Assert.That(
            session.State,
            Is.EqualTo(
                AttackChainResolutionState.AwaitingFinalization));

        Assert.That(session.CurrentResolution.HasValue, Is.True);

        Assert.That(
            session.CurrentAttackResult,
            Is.SameAs(result.Attack));

        Assert.That(
            result.Attack.ContactType,
            Is.EqualTo(expectedContact));

        Assert.That(
            result.Attack.CalculatedDamage,
            Is.EqualTo(expectedDamage));

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityBefore - expectedDamage));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Resolving));
        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void TryResolveContact_FailedAccuracy_RecordsMiss()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: -6).Success,
            Is.True);

        var result = chainResolver.TryResolveContact(session);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Attack.IsMiss, Is.True);
        Assert.That(result.Attack.CalculatedDamage, Is.Zero);
        Assert.That(result.Attack.EnergySpent, Is.EqualTo(1));
    }

    [TestCase(AttackDefenseReaction.None, 6, 1)]
    [TestCase(AttackDefenseReaction.Block, 6, 1)]
    [TestCase(AttackDefenseReaction.Evade, 6, 0)]
    [TestCase(AttackDefenseReaction.None, -6, 0)]
    public void TryResolveContact_Neteru_FinalizesDeferredPayment(
        AttackDefenseReaction reaction,
        int rollModifier,
        int expectedEnergySpent)
    {
        Initialize(FighterAbilityType.PreserveEnergyOnMiss);

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: rollModifier).Success,
            Is.True);

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(3));

        var result = chainResolver.TryResolveContact(
            session,
            reaction);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Attack.EnergySpent,
            Is.EqualTo(expectedEnergySpent));

        Assert.That(
            attacker.Energy.AvailableEnergy,
            Is.EqualTo(3 - expectedEnergySpent));
    }

    [Test]
    public void TryResolveContact_CombinedDamageModifiers_AreForwarded()
    {
        Initialize(FighterAbilityType.IncreasedDamageAndCost);

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: 6).Success,
            Is.True);

        var result = chainResolver.TryResolveContact(
            session,
            AttackDefenseReaction.Block,
            effectDamageModifier: 5,
            halveDamage: true);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Attack.CalculatedDamage, Is.EqualTo(5));
        Assert.That(result.Attack.EnergySpent, Is.EqualTo(2));
    }

    [Test]
    public void TryResolveContact_InvalidReaction_PreservesAwaitingState()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: -6).Success,
            Is.True);

        var rejected = chainResolver.TryResolveContact(
            session,
            AttackDefenseReaction.Block);

        Assert.That(
            rejected.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidReaction));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.AwaitingContact));

        Assert.That(session.CurrentAttackResult, Is.Null);

        var corrected =
            chainResolver.TryResolveContact(session);

        Assert.That(corrected.Success, Is.True);
        Assert.That(corrected.Attack.IsMiss, Is.True);
    }

    [Test]
    public void TryResolveContact_DuplicateResolution_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: 6).Success,
            Is.True);

        Assert.That(
            chainResolver.TryResolveContact(session).Success,
            Is.True);

        int durabilityAfter =
            defender.Durability.CurrentDurability;

        var duplicate =
            chainResolver.TryResolveContact(session);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidState));

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityAfter));
    }

    [Test]
    public void TryResolveContact_BeforeAttemptBegins_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        var result =
            chainResolver.TryResolveContact(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidState));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Ready));
    }

    [Test]
    public void TryResolveContact_NullSession_IsRejected()
    {
        Initialize();

        var result = CreateChainResolver()
            .TryResolveContact(null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidSession));
    }

    [Test]
    public void TryResolveContact_UnownedSession_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        CreateSession(chainResolver, Register(1));

        var unrelated = new AttackChainResolutionSession(chain);

        var result =
            chainResolver.TryResolveContact(unrelated);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidSession));
    }

    [Test]
    public void TryResolveContact_DeferredCostFailure_InterruptsSequence()
    {
        Initialize(FighterAbilityType.PreserveEnergyOnMiss);

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, cost: 2),
            Register(2));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: 6).Success,
            Is.True);

        Assert.That(
            attacker.ResourceResolver.TrySpendEnergy(3).Success,
            Is.True);

        int durabilityBefore =
            defender.Durability.CurrentDurability;

        var result =
            chainResolver.TryResolveContact(session);

        Assert.That(result.SequenceInterrupted, Is.True);

        Assert.That(
            result.Cleanup.Value.Reason,
            Is.EqualTo(
                AttackSequenceTerminationReason.InsufficientEnergy));

        Assert.That(result.Cleanup.Value.DiscardedCardCount, Is.EqualTo(2));

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityBefore));

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void TryResolveContact_DamageTransactionRejected_TriggersCleanup()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: 6).Success,
            Is.True);

        AttackChainContactResult nested = default;

        defender.ResourceResolver.OnResourceTransactionCommitted += _ =>
        {
            nested = chainResolver.TryResolveContact(session);
        };

        defender.ResourceResolver.TryApplyDamage(1);

        Assert.That(nested.SequenceInterrupted, Is.True);

        Assert.That(
            nested.Resolution.Value.Outcome,
            Is.EqualTo(AttackAttemptResolutionOutcome.DamageRejected));

        Assert.That(
            nested.Cleanup.Value.Reason,
            Is.EqualTo(AttackSequenceTerminationReason.AttemptRejected));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void TryResolveContact_StaleCardAndFailedCleanup_RetainsLock()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(session).Success,
            Is.True);

        Assert.That(
            zones.TryTransferCard(
                1,
                CardZone.Resolving,
                CardZone.Hand),
            Is.True);

        var result =
            chainResolver.TryResolveContact(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainContactOutcome.CleanupFailed));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Failed));

        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void TryResolveContact_ParticipantAlreadyDefeated_TriggersCleanup()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(session).Success,
            Is.True);

        defender.ResourceResolver.TryApplyDamage(
            defender.Durability.CurrentDurability);

        var result =
            chainResolver.TryResolveContact(session);

        Assert.That(result.SequenceInterrupted, Is.True);

        Assert.That(
            result.Cleanup.Value.Reason,
            Is.EqualTo(AttackSequenceTerminationReason.Defeat));

        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.IsActive, Is.True);
    }

    [Test]
    public void TryResolveContact_ReentrantResolution_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: 6).Success,
            Is.True);

        AttackChainContactResult nested = default;

        defender.ResourceResolver.OnResourceTransactionCommitted += _ =>
        {
            nested = chainResolver.TryResolveContact(session);
        };

        Assert.That(
            chainResolver.TryResolveContact(session).Success,
            Is.True);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidState));
    }

    [Test]
    public void TryResolveContact_LethalAttack_AwaitsMandatoryFinalization()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, damage: 1000),
            Register(2));

        Assert.That(
            chainResolver.TryBeginNextAttempt(
                session,
                effectRollModifier: 6).Success,
            Is.True);

        var result =
            chainResolver.TryResolveContact(session);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Attack.DefenderDefeated, Is.True);

        Assert.That(
            session.State,
            Is.EqualTo(
                AttackChainResolutionState.AwaitingFinalization));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Resolving));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.CommittedAttack));

        Assert.That(match.IsActive, Is.True);
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void TryResolveContact_IsNotPublic()
    {
        Assert.That(
            typeof(AttackChainResolver)
                .GetMethod("TryResolveContact"),
            Is.Null);
    }
}