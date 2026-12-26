using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private AttackAttemptExecution BeginSuccessfully(
        AttackAttemptPreparationResult preparation,
        int rollModifier = 6)
    {
        var result = resolver.TryBegin(
            chain,
            preparation,
            effectRollModifier: rollModifier);

        Assert.That(result.Success, Is.True);

        return result.Execution;
    }

    private AttackAttemptPreparationResult PrepareThird(
        AttackSelection third)
    {
        var committed = commitment.TryCommit(
            4,
            9,
            new AttackSequenceSelection(
                new[]
                {
                    Register(1, cost: 0),

                    Register(
                        2,
                        cost: 0,
                        assignedTier: AttackTier.Tier2),

                    third
                }));

        Assert.That(committed.Success, Is.True);

        chain = committed.Chain;

        for (int i = 0; i < 2; i++)
        {
            var prepared = preparationResolver.TryPrepare(chain);

            Assert.That(prepared.Success, Is.True);

            int cardId = prepared.Context.Card.InstanceId;

            Assert.That(
                chain.TryRecordAttempt(
                    cardId,
                    AttackContactType.Contact,
                    i > 0),
                Is.True);

            Assert.That(
                zones.TryTransferCard(
                    cardId,
                    CardZone.Resolving,
                    CardZone.DiscardPile),
                Is.True);
        }

        var result = preparationResolver.TryPrepare(chain);

        Assert.That(result.Success, Is.True);

        return result;
    }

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
    public void TryComplete_StandardAttack_RecordsResolvedOutcome(
        AttackDefenseReaction reaction,
        AttackContactType expectedContact,
        int expectedDamage)
    {
        Initialize();

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1)));

        int durabilityBefore =
            defender.Durability.CurrentDurability;

        var resolved = resolver.TryComplete(
            chain,
            execution,
            reaction);

        Assert.That(resolved.Success, Is.True);
        Assert.That(resolved.Result, Is.Not.Null);

        Assert.That(
            resolved.Result.ContactType,
            Is.EqualTo(expectedContact));

        Assert.That(
            resolved.Result.CalculatedDamage,
            Is.EqualTo(expectedDamage));

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityBefore - expectedDamage));

        Assert.That(resolved.Result.EnergySpent, Is.EqualTo(1));
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));

        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Resolving));
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void TryComplete_FailedAccuracy_ProducesMissWithoutDamage()
    {
        Initialize();

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1)),
            rollModifier: -6);

        var result = resolver.TryComplete(chain, execution);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Result.ContactType,
            Is.EqualTo(AttackContactType.Miss));

        Assert.That(result.Result.CalculatedDamage, Is.Zero);
        Assert.That(result.Result.EnergySpent, Is.EqualTo(1));
    }

    [TestCase(AttackDefenseReaction.None, true, 0, 0)]
    [TestCase(AttackDefenseReaction.Evade, false, 0, 0)]
    [TestCase(AttackDefenseReaction.SideStep, false, 0, 0)]
    [TestCase(AttackDefenseReaction.Block, false, 1, 5)]
    [TestCase(AttackDefenseReaction.PerfectBlock, false, 1, 0)]
    [TestCase(AttackDefenseReaction.None, false, 1, 10)]
    public void TryComplete_Neteru_SettlesCostFromFinalContact(
        AttackDefenseReaction reaction,
        bool failedAccuracy,
        int expectedEnergySpent,
        int expectedDamage)
    {
        Initialize(FighterAbilityType.PreserveEnergyOnMiss);

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1)),
            rollModifier: failedAccuracy ? -6 : 6);

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(3));

        var result = resolver.TryComplete(
            chain,
            execution,
            reaction);

        Assert.That(result.Success, Is.True);
        Assert.That(execution.IsPaymentFinalized, Is.True);

        Assert.That(
            result.Result.EnergySpent,
            Is.EqualTo(expectedEnergySpent));

        Assert.That(
            result.Result.CalculatedDamage,
            Is.EqualTo(expectedDamage));

        Assert.That(
            result.Result.EnergyPreserved,
            Is.EqualTo(expectedEnergySpent == 0));

        Assert.That(
            attacker.Energy.AvailableEnergy,
            Is.EqualTo(3 - expectedEnergySpent));
    }

    [Test]
    public void TryComplete_TitanAndEffects_UseCorrectDamageOrder()
    {
        Initialize(FighterAbilityType.IncreasedDamageAndCost);

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1)));

        var result = resolver.TryComplete(
            chain,
            execution,
            AttackDefenseReaction.Block,
            effectDamageModifier: 5,
            halveDamage: true);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Result.EnergySpent, Is.EqualTo(2));

        Assert.That(
            result.Result.Damage.Evaluation.Magnitude
                .DamageAfterFlatModifiers,
            Is.EqualTo(20));

        Assert.That(result.Result.CalculatedDamage, Is.EqualTo(5));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TryComplete_LethalDamage_RespectsBiteDownAuthorization(
        bool authorizedBiteDown)
    {
        Initialize();

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1, damage: 1000)));

        var result = resolver.TryComplete(
            chain,
            execution,
            authorizedBiteDown: authorizedBiteDown);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Result.DefeatPrevented,
            Is.EqualTo(authorizedBiteDown));

        Assert.That(
            result.Result.DefenderDefeated,
            Is.EqualTo(!authorizedBiteDown));

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(authorizedBiteDown ? 5 : 0));

        Assert.That(match.IsActive, Is.True);
        Assert.That(match.IsResolving, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TryComplete_CreatureFinisher_RequiresContact(
        bool forcedMiss)
    {
        Initialize(FighterAbilityType.AttackTierSubstitution);

        var prepared = PrepareSecond(
            Register(
                2,
                assignedTier: AttackTier.Tier2,
                eligibleTier: AttackTier.Tier3,
                requestSubstitution: true,
                finisherType: FinisherType.Staggered));

        var execution = BeginSuccessfully(prepared);

        var result = resolver.TryComplete(
            chain,
            execution,
            forcedMiss
                ? AttackDefenseReaction.Evade
                : AttackDefenseReaction.None);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Result.IsFinisherQualified,
            Is.EqualTo(!forcedMiss));

        Assert.That(attacker.Fighter.TurnAbilityUses, Is.EqualTo(1));
    }

    [TestCase(10, false)]
    [TestCase(1000, true)]
    public void TryComplete_StandardFinisher_PreservesQualificationEvidence(
        int damage,
        bool expectedDefeat)
    {
        Initialize();

        var prepared = PrepareThird(
            Register(
                3,
                assignedTier: AttackTier.Tier3,
                damage: damage,
                finisherType: FinisherType.Staggered));

        var execution = BeginSuccessfully(prepared);

        var result = resolver.TryComplete(chain, execution);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Result.IsFinisherQualified, Is.True);

        Assert.That(
            result.Result.FinisherQualification.Outcome,
            Is.EqualTo(
                FinisherQualificationOutcome.StandardQualified));

        Assert.That(
            result.Result.DefenderDefeated,
            Is.EqualTo(expectedDefeat));
    }

    [Test]
    public void TryComplete_BurnOut_AllowsLinkedFinisherAfterAnyTier()
    {
        Initialize();

        var prepared = PrepareSecond(
            Register(
                2,
                assignedTier: AttackTier.Tier3,
                finisherType: FinisherType.Staggered),
            burnOutActive: true);

        var execution = BeginSuccessfully(prepared);

        var result = resolver.TryComplete(chain, execution);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Result.IsFinisherQualified, Is.True);

        Assert.That(
            result.Result.FinisherQualification.Outcome,
            Is.EqualTo(FinisherQualificationOutcome.BurnOutQualified));
    }

    [Test]
    public void TryComplete_NeteruCannotPayContact_DoesNotApplyDamage()
    {
        Initialize(FighterAbilityType.PreserveEnergyOnMiss);

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1, cost: 2)));

        int durabilityBefore =
            defender.Durability.CurrentDurability;

        Assert.That(
            attacker.ResourceResolver.TrySpendEnergy(3).Success,
            Is.True);

        var result = resolver.TryComplete(chain, execution);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackAttemptResolutionOutcome.CostRejected));

        Assert.That(result.Result, Is.Null);

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityBefore));
    }

    [Test]
    public void TryComplete_InvalidReaction_DoesNotConsumeCompletion()
    {
        Initialize();

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1)),
            rollModifier: -6);

        var invalid = resolver.TryComplete(
            chain,
            execution,
            AttackDefenseReaction.Block);

        Assert.That(
            invalid.Outcome,
            Is.EqualTo(AttackAttemptResolutionOutcome.InvalidReaction));

        Assert.That(execution.CompletionClaimed, Is.False);

        var corrected = resolver.TryComplete(chain, execution);

        Assert.That(corrected.Success, Is.True);
        Assert.That(corrected.Result.IsMiss, Is.True);
    }

    [Test]
    public void TryComplete_RejectedDamageTransaction_IsReported()
    {
        Initialize();

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1)));

        AttackAttemptResolutionResult nested = default;

        defender.ResourceResolver.OnResourceTransactionCommitted += _ =>
        {
            nested = resolver.TryComplete(chain, execution);
        };

        int durabilityBefore =
            defender.Durability.CurrentDurability;

        defender.ResourceResolver.TryApplyDamage(1);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(AttackAttemptResolutionOutcome.DamageRejected));

        Assert.That(nested.Result, Is.Null);

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityBefore - 1));
    }

    [Test]
    public void TryComplete_DuplicateCompletion_DoesNotApplyDamageTwice()
    {
        Initialize();

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1)));

        Assert.That(
            resolver.TryComplete(chain, execution).Success,
            Is.True);

        int durabilityAfter =
            defender.Durability.CurrentDurability;

        var duplicate = resolver.TryComplete(chain, execution);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(
                AttackAttemptResolutionOutcome.CompletionAlreadyClaimed));

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityAfter));
    }

    [Test]
    public void TryComplete_ReentrantCompletion_IsRejected()
    {
        Initialize();

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1)));

        AttackAttemptResolutionResult nested = default;

        defender.ResourceResolver.OnResourceTransactionCommitted += _ =>
        {
            nested = resolver.TryComplete(chain, execution);
        };

        Assert.That(
            resolver.TryComplete(chain, execution).Success,
            Is.True);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(
                AttackAttemptResolutionOutcome.CompletionAlreadyClaimed));
    }

    [Test]
    public void TryComplete_StaleExecution_IsRejected()
    {
        Initialize();

        var execution = BeginSuccessfully(
            PrepareSingle(Register(1)));

        Assert.That(
            zones.TryTransferCard(
                1,
                CardZone.Resolving,
                CardZone.DiscardPile),
            Is.True);

        var result = resolver.TryComplete(chain, execution);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackAttemptResolutionOutcome.StaleExecution));
    }

    [Test]
    public void TryComplete_NullExecution_IsRejected()
    {
        Initialize();

        var result = resolver.TryComplete(null, null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackAttemptResolutionOutcome.InvalidExecution));
    }

    [Test]
    public void TryComplete_IsNotPublic()
    {
        Assert.That(
            typeof(AttackAttemptExecutionResolver)
                .GetMethod("TryComplete"),
            Is.Null);
    }
}