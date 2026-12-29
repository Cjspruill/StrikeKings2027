using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private SpecialCardCommitmentResult CommitLiveSpecial(
        SpecialCardResolver resolver,
        CardInstance card,
        SpecialActivationTiming timing,
        AttackChainResolutionSession session,
        int expectedAttemptIndex,
        AttackAttemptExecution execution = null,
        AttackResult attack = null)
    {
        return resolver.TryCommitLiveAttackSpecial(
            card.OwnerId,
            card.InstanceId,
            match.TurnNumber,
            match.RoundNumber,
            timing,
            session,
            expectedAttemptIndex,
            execution,
            attack);
    }

    [TestCase(
        SpecialActivationTiming.BeforeOwnAttackAttempt,
        SpecialType.Calculate)]
    [TestCase(
        SpecialActivationTiming.IncomingAttackBeforeDamage,
        SpecialType.Block)]
    [TestCase(
        SpecialActivationTiming.AfterIncomingAttackDamage,
        SpecialType.SecondWind)]
    public void LiveCommitment_PreservesAttackResolution(
        SpecialActivationTiming timing,
        SpecialType special)
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        PlayerState owner =
            timing ==
                SpecialActivationTiming.BeforeOwnAttackAttempt
                    ? attacker
                    : defender;

        CardInstance card =
            RegisterSpecialTimingCard(
                owner,
                special);

        var session =
            DeclareControllerSequence(
                controller,
                Register(
                    1,
                    accuracy: 0,
                    damage: 1));

        AttackAttemptExecution execution = null;
        AttackResult attack = null;

        if (timing !=
            SpecialActivationTiming.BeforeOwnAttackAttempt)
        {
            var begun =
                controller.TryBeginNextAttempt(
                    session,
                    0);

            Assert.IsTrue(begun.Success);

            execution = begun.Execution;

            if (timing ==
                SpecialActivationTiming.AfterIncomingAttackDamage)
            {
                var resolved =
                    controller.TryResolveContact(
                        session,
                        execution);

                Assert.IsTrue(resolved.Success);

                attack = resolved.Attack;
            }
        }

        AttackChainResolutionState previousState =
            session.State;

        var result =
            CommitLiveSpecial(
                resolver,
                card,
                timing,
                session,
                0,
                execution,
                attack);

        Assert.IsTrue(result.Success);

        Assert.IsFalse(
            result.Commitment.OwnsMatchResolution);

        Assert.AreSame(
            session,
            result.Commitment.Session);

        Assert.AreEqual(
            previousState,
            session.State);

        Assert.IsTrue(match.IsResolving);

        Assert.IsTrue(
            match.HasCommittedOrdinaryAttackThisTurn);

        Assert.AreEqual(
            CardZone.Resolving,
            zones.GetZone(card.InstanceId));

        Assert.IsTrue(
            resolver.Allowances.TryGetAllowance(
                owner.PlayerId,
                out _,
                out int uses));

        Assert.AreEqual(1, uses);
    }

    [Test]
    public void LiveCommitment_PreviousExecution_IsRejected()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                defender,
                SpecialType.Block);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0),
                Register(
                    2,
                    accuracy: 0,
                    assignedTier: AttackTier.Tier2));

        var first =
            controller.TryBeginNextAttempt(
                session,
                0);

        Assert.IsTrue(first.Success);

        var resolved =
            controller.TryResolveContact(
                session,
                first.Execution);

        Assert.IsTrue(resolved.Success);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                resolved.Attack).CanContinue);

        var second =
            controller.TryBeginNextAttempt(
                session,
                1);

        Assert.IsTrue(second.Success);

        var result =
            CommitLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                1,
                first.Execution);

        Assert.AreEqual(
            SpecialCardCommitmentOutcome
                .ValidationRejected,
            result.Outcome);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));

        Assert.IsTrue(match.IsResolving);

        Assert.AreSame(
            second.Execution,
            session.CurrentExecution);
    }

    [Test]
    public void LiveCommitment_UnexpectedResolvingCard_IsRejected()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance selected =
            RegisterSpecialTimingCard(
                defender,
                SpecialType.Block);

        CardInstance unrelated =
            RegisterSpecialTimingCard(
                defender,
                SpecialType.Evade);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0));

        var begun =
            controller.TryBeginNextAttempt(
                session,
                0);

        Assert.IsTrue(begun.Success);

        Assert.IsTrue(
            zones.TryTransferCard(
                unrelated.InstanceId,
                CardZone.Hand,
                CardZone.Resolving));

        var result =
            CommitLiveSpecial(
                resolver,
                selected,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                0,
                begun.Execution);

        Assert.AreEqual(
            SpecialCardCommitmentOutcome
                .OtherResolutionPending,
            result.Outcome);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(selected.InstanceId));

        Assert.IsTrue(match.IsResolving);

        Assert.IsNull(resolver.ActiveCommitment);
    }

    [Test]
    public void LiveCommitment_InvalidTiming_PreservesAttack()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                defender,
                SpecialType.Intimidate);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0));

        var begun =
            controller.TryBeginNextAttempt(
                session,
                0);

        Assert.IsTrue(begun.Success);

        var result =
            CommitLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                0,
                begun.Execution);

        Assert.AreEqual(
            SpecialCardCommitmentOutcome
                .ValidationRejected,
            result.Outcome);

        Assert.IsTrue(match.IsResolving);

        Assert.AreEqual(
            AttackChainResolutionState.AwaitingContact,
            session.State);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));

        Assert.IsTrue(
            resolver.Allowances.TryGetAllowance(
                defender.PlayerId,
                out _,
                out int uses));

        Assert.AreEqual(0, uses);
    }
}