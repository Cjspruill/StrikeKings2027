using NUnit.Framework;
using StrikeKings.Core;

public class AttackCostAuthorizationEvaluatorTests
{
    private static AttackCostAuthorization Authorize(
        int cost = 2,
        int availableEnergy = 3,
        bool attackerActive = true,
        bool preservesEnergyOnMiss = false)
    {
        var evaluation = AttackEnergyCostEvaluator.Evaluate(
            cost,
            availableEnergy);

        return AttackCostAuthorizationEvaluator.Evaluate(
            evaluation,
            attackerActive,
            preservesEnergyOnMiss);
    }

    [TestCase(0, 0)]
    [TestCase(2, 2)]
    [TestCase(2, 3)]
    public void Evaluate_StandardAttack_RequiresPaymentBeforeAccuracy(
        int cost,
        int availableEnergy)
    {
        var authorization = Authorize(
            cost,
            availableEnergy);

        Assert.That(authorization.IsAuthorized, Is.True);

        Assert.That(
            authorization.Outcome,
            Is.EqualTo(
                AttackCostAuthorizationOutcome.AuthorizedBeforeAccuracy));

        Assert.That(
            authorization.RequiresPaymentBeforeAccuracy,
            Is.True);

        Assert.That(
            authorization.RequiresDeferredPayment,
            Is.False);

        Assert.That(
            authorization.AuthorizedCost,
            Is.EqualTo(cost));
    }

    [TestCase(0, 0)]
    [TestCase(2, 2)]
    [TestCase(2, 3)]
    public void Evaluate_Neteru_RequiresDeferredPayment(
        int cost,
        int availableEnergy)
    {
        var authorization = Authorize(
            cost,
            availableEnergy,
            preservesEnergyOnMiss: true);

        Assert.That(authorization.IsAuthorized, Is.True);

        Assert.That(
            authorization.Outcome,
            Is.EqualTo(
                AttackCostAuthorizationOutcome.AuthorizedDeferred));

        Assert.That(
            authorization.RequiresDeferredPayment,
            Is.True);

        Assert.That(
            authorization.RequiresPaymentBeforeAccuracy,
            Is.False);

        Assert.That(
            authorization.AuthorizedCost,
            Is.EqualTo(cost));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Evaluate_InsufficientEnergy_RejectsAuthorization(
        bool preservesEnergyOnMiss)
    {
        var authorization = Authorize(
            cost: 2,
            availableEnergy: 1,
            preservesEnergyOnMiss: preservesEnergyOnMiss);

        Assert.That(authorization.IsAuthorized, Is.False);

        Assert.That(
            authorization.Outcome,
            Is.EqualTo(
                AttackCostAuthorizationOutcome.InsufficientEnergy));

        Assert.That(authorization.AuthorizedCost, Is.Null);
        Assert.That(authorization.RequiresDeferredPayment, Is.False);
        Assert.That(authorization.RequiresPaymentBeforeAccuracy, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Evaluate_InactiveAttacker_RejectsAuthorization(
        bool preservesEnergyOnMiss)
    {
        var authorization = Authorize(
            attackerActive: false,
            preservesEnergyOnMiss: preservesEnergyOnMiss);

        Assert.That(authorization.IsAuthorized, Is.False);

        Assert.That(
            authorization.Outcome,
            Is.EqualTo(
                AttackCostAuthorizationOutcome.AttackerInactive));

        Assert.That(authorization.AuthorizedCost, Is.Null);
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    public void EvaluateDeferredPayment_Contact_RequiresFullPayment(
        AttackContactType contactType)
    {
        var authorization = Authorize(
            preservesEnergyOnMiss: true);

        var payment =
            AttackCostAuthorizationEvaluator.EvaluateDeferredPayment(
                authorization,
                contactType);

        Assert.That(payment.IsValid, Is.True);
        Assert.That(payment.ShouldSpend, Is.True);
        Assert.That(payment.ShouldPreserve, Is.False);
        Assert.That(payment.AmountToSpend, Is.EqualTo(2));

        Assert.That(
            payment.Outcome,
            Is.EqualTo(AttackDeferredCostOutcome.Spend));
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void EvaluateDeferredPayment_Miss_PreservesEnergy(
        AttackContactType contactType)
    {
        var authorization = Authorize(
            preservesEnergyOnMiss: true);

        var payment =
            AttackCostAuthorizationEvaluator.EvaluateDeferredPayment(
                authorization,
                contactType);

        Assert.That(payment.IsValid, Is.True);
        Assert.That(payment.ShouldSpend, Is.False);
        Assert.That(payment.ShouldPreserve, Is.True);
        Assert.That(payment.AmountToSpend, Is.Zero);

        Assert.That(
            payment.Outcome,
            Is.EqualTo(AttackDeferredCostOutcome.Preserve));
    }

    [TestCase(AttackContactType.Contact, false)]
    [TestCase(AttackContactType.Blocked, false)]
    [TestCase(AttackContactType.Miss, true)]
    [TestCase(AttackContactType.ForcedMiss, true)]
    public void EvaluateDeferredPayment_FreeAttack_RequiresZeroEnergy(
        AttackContactType contactType,
        bool shouldPreserve)
    {
        var authorization = Authorize(
            cost: 0,
            availableEnergy: 0,
            preservesEnergyOnMiss: true);

        var payment =
            AttackCostAuthorizationEvaluator.EvaluateDeferredPayment(
                authorization,
                contactType);

        Assert.That(payment.IsValid, Is.True);
        Assert.That(payment.AmountToSpend, Is.Zero);
        Assert.That(payment.ShouldPreserve, Is.EqualTo(shouldPreserve));
    }

    [Test]
    public void EvaluateDeferredPayment_DefaultAuthorization_IsRejected()
    {
        var payment =
            AttackCostAuthorizationEvaluator.EvaluateDeferredPayment(
                default,
                AttackContactType.Contact);

        Assert.That(payment.IsValid, Is.False);
        Assert.That(payment.AmountToSpend, Is.Null);

        Assert.That(
            payment.Outcome,
            Is.EqualTo(AttackDeferredCostOutcome.NotAuthorized));
    }

    [TestCase(false, 3)]
    [TestCase(true, 1)]
    public void EvaluateDeferredPayment_RejectedAuthorization_IsRejected(
        bool attackerActive,
        int availableEnergy)
    {
        var authorization = Authorize(
            availableEnergy: availableEnergy,
            attackerActive: attackerActive,
            preservesEnergyOnMiss: true);

        var payment =
            AttackCostAuthorizationEvaluator.EvaluateDeferredPayment(
                authorization,
                AttackContactType.Contact);

        Assert.That(payment.IsValid, Is.False);
        Assert.That(payment.AmountToSpend, Is.Null);

        Assert.That(
            payment.Outcome,
            Is.EqualTo(AttackDeferredCostOutcome.NotAuthorized));
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void EvaluateDeferredPayment_StandardAttack_IsNotDeferred(
        AttackContactType contactType)
    {
        var authorization = Authorize();

        var payment =
            AttackCostAuthorizationEvaluator.EvaluateDeferredPayment(
                authorization,
                contactType);

        Assert.That(payment.IsValid, Is.False);
        Assert.That(payment.ShouldSpend, Is.False);
        Assert.That(payment.ShouldPreserve, Is.False);

        Assert.That(
            payment.Outcome,
            Is.EqualTo(AttackDeferredCostOutcome.NotDeferred));
    }

    [TestCase(AttackContactType.None)]
    [TestCase((AttackContactType)99)]
    public void EvaluateDeferredPayment_InvalidContact_IsRejected(
        AttackContactType contactType)
    {
        var authorization = Authorize(
            preservesEnergyOnMiss: true);

        var payment =
            AttackCostAuthorizationEvaluator.EvaluateDeferredPayment(
                authorization,
                contactType);

        Assert.That(payment.IsValid, Is.False);
        Assert.That(payment.AmountToSpend, Is.Null);

        Assert.That(
            payment.Outcome,
            Is.EqualTo(AttackDeferredCostOutcome.InvalidContact));
    }
}