using System;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private AttackAttemptPreparationResult PrepareFirstOfTwo(
        int damage = 10)
    {
        var committed = commitment.TryCommit(
            4,
            9,
            new AttackSequenceSelection(
                new[]
                {
                    Register(1, damage: damage),

                    Register(
                        2,
                        assignedTier: AttackTier.Tier2)
                }));

        Assert.That(committed.Success, Is.True);

        chain = committed.Chain;

        var prepared = preparationResolver.TryPrepare(chain);

        Assert.That(prepared.Success, Is.True);

        return prepared;
    }

    private AttackResult ResolveForFinalization(
        AttackAttemptPreparationResult preparation,
        AttackDefenseReaction reaction =
            AttackDefenseReaction.None,
        int rollModifier = 6,
        bool authorizedBiteDown = false)
    {
        var execution = BeginSuccessfully(
            preparation,
            rollModifier);

        var resolved = resolver.TryComplete(
            chain,
            execution,
            reaction,
            authorizedBiteDown: authorizedBiteDown);

        Assert.That(resolved.Success, Is.True);

        return resolved.Result;
    }

    private AttackAttemptFinalizationResolver CreateFinalizer()
    {
        return new AttackAttemptFinalizationResolver(match);
    }

    [Test]
    public void TryFinalize_SingleAttack_CompletesSequence()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        int energyAfterResolution =
            attacker.Energy.AvailableEnergy;

        int durabilityAfterResolution =
            defender.Durability.CurrentDurability;

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceCompleted, Is.True);
        Assert.That(result.ResolvedAttemptCount, Is.EqualTo(1));
        Assert.That(result.RemainingAttemptCount, Is.Zero);
        Assert.That(result.ClosedChainId, Is.EqualTo(1));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.DiscardPile));

        Assert.That(
            attacker.Energy.AvailableEnergy,
            Is.EqualTo(energyAfterResolution));

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityAfterResolution));

        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void TryFinalize_ZeroDamageBlock_RecordsContact()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)),
            AttackDefenseReaction.PerfectBlock);

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(attack.CalculatedDamage, Is.Zero);
        Assert.That(chain.TotalContactCount, Is.EqualTo(1));

        Assert.That(
            chain.LastContactType,
            Is.EqualTo(AttackContactType.Blocked));
    }

    [TestCase(AttackDefenseReaction.None)]
    [TestCase(AttackDefenseReaction.Block)]
    public void TryFinalize_Contact_AllowsRemainingLinkedAttack(
        AttackDefenseReaction reaction)
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareFirstOfTwo(),
            reaction);

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.CanContinue, Is.True);
        Assert.That(result.ClosedChain, Is.False);
        Assert.That(result.RemainingAttemptCount, Is.EqualTo(1));

        Assert.That(chain.HasActiveChain, Is.True);
        Assert.That(chain.HasLinkCandidate, Is.True);
        Assert.That(chain.TotalContactCount, Is.EqualTo(1));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.CommittedAttack));
    }

    [TestCase(AttackDefenseReaction.Evade, 6)]
    [TestCase(AttackDefenseReaction.None, -6)]
    public void TryFinalize_Miss_ClosesChainButPreservesSequence(
        AttackDefenseReaction reaction,
        int rollModifier)
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareFirstOfTwo(),
            reaction,
            rollModifier);

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.CanContinue, Is.True);
        Assert.That(result.ClosedChainId, Is.EqualTo(1));
        Assert.That(result.RemainingAttemptCount, Is.EqualTo(1));

        Assert.That(chain.HasActiveChain, Is.False);
        Assert.That(chain.HasBrokenChain, Is.True);
        Assert.That(chain.TotalContactCount, Is.Zero);
    }

    [Test]
    public void TryFinalize_IndependentContinuation_CompletesSequence()
    {
        Initialize();

        var first = ResolveForFinalization(
            PrepareFirstOfTwo(),
            rollModifier: -6);

        var finalizer = CreateFinalizer();

        Assert.That(
            finalizer.TryFinalize(chain, first).Success,
            Is.True);

        var prepared = preparationResolver.TryPrepare(chain);

        Assert.That(prepared.Success, Is.True);
        Assert.That(prepared.Context.IsLinkedAttempt, Is.False);

        var second = ResolveForFinalization(prepared);

        var result = finalizer.TryFinalize(chain, second);

        Assert.That(result.SequenceCompleted, Is.True);
        Assert.That(result.ClosedChain, Is.False);
        Assert.That(chain.TotalContactCount, Is.EqualTo(1));
        Assert.That(chain.HasBrokenChain, Is.True);
    }

    [Test]
    public void TryFinalize_LastLinkedAttack_ClosesCompletedChain()
    {
        Initialize();

        var prepared = PrepareSecond(
            Register(
                2,
                assignedTier: AttackTier.Tier2));

        var attack = ResolveForFinalization(prepared);

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(result.SequenceCompleted, Is.True);
        Assert.That(result.ClosedChainId, Is.EqualTo(1));
        Assert.That(chain.TotalContactCount, Is.EqualTo(2));
        Assert.That(chain.HasActiveChain, Is.False);
    }

    [Test]
    public void TryFinalize_LethalAttack_RequiresRemainingSequenceCleanup()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareFirstOfTwo(damage: 1000));

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.DefenderDefeated, Is.True);
        Assert.That(result.RequiresSequenceTermination, Is.True);
        Assert.That(result.CanContinue, Is.False);

        Assert.That(result.RemainingAttemptCount, Is.EqualTo(1));
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.CommittedAttack));

        Assert.That(match.IsActive, Is.True);
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void TryFinalize_PreventedDefeat_AllowsContinuation()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareFirstOfTwo(damage: 1000),
            authorizedBiteDown: true);

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(attack.DefeatPrevented, Is.True);
        Assert.That(result.RequiresSequenceTermination, Is.False);
        Assert.That(result.CanContinue, Is.True);
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(5));
    }

    [Test]
    public void TryFinalize_DuplicateResult_IsRejected()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        var finalizer = CreateFinalizer();

        Assert.That(
            finalizer.TryFinalize(chain, attack).Success,
            Is.True);

        var duplicate = finalizer.TryFinalize(chain, attack);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackAttemptFinalizationOutcome.StaleAttempt));

        Assert.That(chain.ResolvedAttemptCount, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TryFinalize_InvalidMatchContext_IsRejected(
        bool advancePhase)
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        Assert.That(match.TryEndResolution(), Is.True);

        if (advancePhase)
        {
            Assert.That(
                match.TryAdvancePhase(MatchPhase.Cleanup),
                Is.True);
        }

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackAttemptFinalizationOutcome.InvalidMatchContext));

        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
    }

    [Test]
    public void TryFinalize_NullChain_IsRejected()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        Assert.That(
            CreateFinalizer().TryFinalize(null, attack).Outcome,
            Is.EqualTo(AttackAttemptFinalizationOutcome.StaleAttempt));
    }

    [Test]
    public void TryFinalize_NullAttackResult_IsRejected()
    {
        Initialize();

        Assert.That(
            CreateFinalizer().TryFinalize(null, null).Outcome,
            Is.EqualTo(AttackAttemptFinalizationOutcome.InvalidResult));
    }

    [Test]
    public void TryFinalize_WrongSequenceIdentity_IsRejected()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        var unrelatedChain = new AttackChain(
            2,
            2,
            4,
            9,
            1,
            1,
            chain.Sequence);

        Assert.That(
            CreateFinalizer().TryFinalize(
                unrelatedChain,
                attack).Outcome,
            Is.EqualTo(AttackAttemptFinalizationOutcome.StaleAttempt));
    }

    [Test]
    public void TryFinalize_CardOutsideResolvingZone_IsRejected()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        Assert.That(
            zones.TryTransferCard(
                1,
                CardZone.Resolving,
                CardZone.DiscardPile),
            Is.True);

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackAttemptFinalizationOutcome.CardNotResolving));

        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
    }

    [TestCase(4)]
    [TestCase(9)]
    public void TryFinalize_OtherResolvingCard_IsRejected(int ownerId)
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        zones.RegisterCard(
            new CardInstance(999, ownerId, energyDefinition),
            CardZone.Resolving);

        var result = CreateFinalizer().TryFinalize(chain, attack);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackAttemptFinalizationOutcome.OtherResolutionPending));

        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Resolving));
    }

    [Test]
    public void TryFinalize_RejectedTransfer_DoesNotAdvanceChain()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        var finalizer = CreateFinalizer();

        AttackAttemptFinalizationResult nested = default;

        zones.OnTransactionCommitted += _ =>
        {
            nested = finalizer.TryFinalize(chain, attack);
        };

        zones.RegisterCard(
            new CardInstance(999, 4, energyDefinition),
            CardZone.Hand);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(AttackAttemptFinalizationOutcome.TransferRejected));

        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Resolving));
    }

    [Test]
    public void TryFinalize_Notification_ExposesFinalizedChainState()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        var finalizer = CreateFinalizer();

        bool observedDiscard = false;
        bool observedCompletion = false;

        AttackAttemptFinalizationResult nested = default;

        zones.OnTransactionCommitted += _ =>
        {
            observedDiscard =
                zones.GetZone(1) == CardZone.DiscardPile;

            observedCompletion = chain.IsCompleted;

            nested = finalizer.TryFinalize(chain, attack);
        };

        Assert.That(finalizer.TryFinalize(chain, attack).Success, Is.True);

        Assert.That(observedDiscard, Is.True);
        Assert.That(observedCompletion, Is.True);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(AttackAttemptFinalizationOutcome.StaleAttempt));
    }

    [Test]
    public void FinalizerConstructor_NullMatch_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackAttemptFinalizationResolver(null));
    }

    [Test]
    public void TryFinalize_IsNotPublic()
    {
        Assert.That(
            typeof(AttackAttemptFinalizationResolver)
                .GetMethod("TryFinalize"),
            Is.Null);
    }
}