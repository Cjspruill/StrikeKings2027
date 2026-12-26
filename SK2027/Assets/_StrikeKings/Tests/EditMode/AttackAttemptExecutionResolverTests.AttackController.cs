using System;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private AttackController CreateAttackController()
    {
        return new AttackController(
            commitment,
            CreateChainResolver());
    }

    [Test]
    public void AttackController_NullCommitment_Throws()
    {
        Initialize();

        Assert.Throws<ArgumentNullException>(
            () => new AttackController(
                null,
                CreateChainResolver()));
    }

    [Test]
    public void AttackController_NullChainResolver_Throws()
    {
        Initialize();

        Assert.Throws<ArgumentNullException>(
            () => new AttackController(
                commitment,
                null));
    }

    [Test]
    public void AttackController_InitialState_IsInactive()
    {
        Initialize();

        var controller = CreateAttackController();

        Assert.That(controller.Match, Is.SameAs(match));
        Assert.That(controller.ActiveSession, Is.Null);
        Assert.That(controller.HasActiveSequence, Is.False);
        Assert.That(controller.IsDeclaringSequence, Is.False);
        Assert.That(controller.LatestSequenceResult, Is.Null);
    }

    [Test]
    public void AttackController_ValidateDeclaration_DoesNotMutate()
    {
        Initialize();

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[] { Register(1) });

        int energyBefore =
            attacker.ResourceResolver.AvailableEnergy;

        var validation = controller.ValidateDeclaration(
            4,
            9,
            sequence);

        Assert.That(validation.IsValid, Is.True);

        Assert.That(
            attacker.ResourceResolver.AvailableEnergy,
            Is.EqualTo(energyBefore));

        Assert.That(
            zones.GetZone(1),
            Is.EqualTo(CardZone.Hand));

        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.ActiveSession, Is.Null);
    }

    [Test]
    public void AttackController_ValidateInvalidTarget_DoesNotMutate()
    {
        Initialize();

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[] { Register(1) });

        var validation = controller.ValidateDeclaration(
            4,
            999,
            sequence);

        Assert.That(
            validation.Outcome,
            Is.EqualTo(AttackValidationOutcome.UnknownDefender));

        Assert.That(controller.ActiveSession, Is.Null);
        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);

        Assert.That(
            zones.GetZone(1),
            Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void AttackController_DeclareSingleAttack_CreatesSession()
    {
        Initialize();

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[] { Register(1) });

        var result = controller.TryDeclareSequence(
            4,
            9,
            sequence);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasCommitted, Is.True);
        Assert.That(result.RequiresIntegrityRecovery, Is.False);

        Assert.That(result.Session, Is.Not.Null);
        Assert.That(controller.ActiveSession, Is.SameAs(result.Session));
        Assert.That(controller.HasActiveSequence, Is.True);
        Assert.That(controller.IsDeclaringSequence, Is.False);

        Assert.That(
            result.Session.State,
            Is.EqualTo(AttackChainResolutionState.Ready));

        Assert.That(
            zones.GetZone(1),
            Is.EqualTo(CardZone.CommittedAttack));

        Assert.That(match.IsResolving, Is.True);
        Assert.That(match.HasCommittedAttackThisTurn, Is.True);
    }

    [Test]
    public void AttackController_DeclareThreeAttacks_CommitsEntireSequence()
    {
        Initialize();

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[]
            {
                Register(1, assignedTier: AttackTier.Tier1),
                Register(2, assignedTier: AttackTier.Tier2),
                Register(3, assignedTier: AttackTier.Tier3)
            });

        var result = controller.TryDeclareSequence(
            4,
            9,
            sequence);

        Assert.That(result.Success, Is.True);

        Assert.That(
            attacker.GetZoneCount(CardZone.CommittedAttack),
            Is.EqualTo(3));

        Assert.That(
            attacker.GetZoneCount(CardZone.Resolving),
            Is.Zero);

        Assert.That(
            result.Session.Chain.RemainingAttemptCount,
            Is.EqualTo(3));

        Assert.That(
            result.Session.Chain.ResolvedAttemptCount,
            Is.Zero);

        Assert.That(result.Session.FinalizedAttacks.Count, Is.Zero);
        Assert.That(result.Session.SequenceResult, Is.Null);
    }

    [Test]
    public void AttackController_UnknownCard_RejectsDeclaration()
    {
        Initialize();

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(99, AttackTier.Tier1)
            });

        var result = controller.TryDeclareSequence(
            4,
            9,
            sequence);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackDeclarationOutcome.CommitmentRejected));

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.UnknownCard));

        Assert.That(result.WasCommitted, Is.False);
        Assert.That(controller.ActiveSession, Is.Null);
        Assert.That(controller.IsDeclaringSequence, Is.False);
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void AttackController_NullSelection_RejectsDeclaration()
    {
        Initialize();

        var controller = CreateAttackController();

        var result = controller.TryDeclareSequence(
            4,
            9,
            null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackDeclarationOutcome.CommitmentRejected));

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.MissingSequence));

        Assert.That(result.WasCommitted, Is.False);
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void AttackController_InsufficientEnergy_RejectsDeclaration()
    {
        Initialize(availableEnergy: 0);

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[] { Register(1, cost: 1) });

        var result = controller.TryDeclareSequence(
            4,
            9,
            sequence);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.InsufficientInitialEnergy));

        Assert.That(
            zones.GetZone(1),
            Is.EqualTo(CardZone.Hand));

        Assert.That(controller.ActiveSession, Is.Null);
        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void AttackController_InactiveAttackingPlayer_IsRejected()
    {
        Initialize();

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[] { Register(1) });

        var result = controller.TryDeclareSequence(
            9,
            4,
            sequence);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.AttackerNotActivePlayer));

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void AttackController_SelfTarget_IsRejected()
    {
        Initialize();

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[] { Register(1) });

        var result = controller.TryDeclareSequence(
            4,
            4,
            sequence);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.SelfTarget));

        Assert.That(match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void AttackController_ActiveSequence_PreventsSecondDeclaration()
    {
        Initialize();

        var controller = CreateAttackController();

        var firstSequence = new AttackSequenceSelection(
            new[] { Register(1) });

        var secondSequence = new AttackSequenceSelection(
            new[] { Register(2) });

        var first = controller.TryDeclareSequence(
            4,
            9,
            firstSequence);

        Assert.That(first.Success, Is.True);

        var second = controller.TryDeclareSequence(
            4,
            9,
            secondSequence);

        Assert.That(
            second.Outcome,
            Is.EqualTo(AttackDeclarationOutcome.SequenceInProgress));

        Assert.That(second.WasCommitted, Is.False);

        Assert.That(
            controller.ActiveSession,
            Is.SameAs(first.Session));

        Assert.That(
            zones.GetZone(2),
            Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void AttackController_InterruptedSequence_PreventsSameTurnRedeclaration()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var controller = new AttackController(
            commitment,
            chainResolver);

        var firstSequence = new AttackSequenceSelection(
            new[] { Register(1) });

        var secondSequence = new AttackSequenceSelection(
            new[] { Register(2) });

        var first = controller.TryDeclareSequence(
            4,
            9,
            firstSequence);

        Assert.That(first.Success, Is.True);

        Assert.That(
            chainResolver.TryInterruptSequence(first.Session).Success,
            Is.True);

        Assert.That(controller.HasActiveSequence, Is.False);
        Assert.That(controller.LatestSequenceResult, Is.Not.Null);

        var second = controller.TryDeclareSequence(
            4,
            9,
            secondSequence);

        Assert.That(second.Success, Is.False);

        Assert.That(
            second.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.AttackAlreadyCommitted));

        Assert.That(
            zones.GetZone(2),
            Is.EqualTo(CardZone.Hand));

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void AttackController_InitialCostReduction_PermitsDeclaration()
    {
        Initialize(availableEnergy: 0);

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[] { Register(1, cost: 1) });

        var result = controller.TryDeclareSequence(
            4,
            9,
            sequence,
            effectCostModifier: -1);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Validation.Value.InitialCost.Value.EffectiveCost,
            Is.Zero);

        Assert.That(
            attacker.ResourceResolver.AvailableEnergy,
            Is.Zero);

        Assert.That(
            zones.GetZone(1),
            Is.EqualTo(CardZone.CommittedAttack));
    }

    [Test]
    public void AttackController_Declaration_DoesNotResolveAttack()
    {
        Initialize();

        var controller = CreateAttackController();

        var sequence = new AttackSequenceSelection(
            new[] { Register(1, accuracy: 3) });

        int energyBefore =
            attacker.ResourceResolver.AvailableEnergy;

        int durabilityBefore =
            defender.ResourceResolver.CurrentDurability;

        var result = controller.TryDeclareSequence(
            4,
            9,
            sequence);

        Assert.That(result.Success, Is.True);

        Assert.That(
            attacker.ResourceResolver.AvailableEnergy,
            Is.EqualTo(energyBefore));

        Assert.That(
            defender.ResourceResolver.CurrentDurability,
            Is.EqualTo(durabilityBefore));

        Assert.That(result.Session.CurrentPreparation, Is.Null);
        Assert.That(result.Session.CurrentExecution, Is.Null);
        Assert.That(result.Session.CurrentAttackResult, Is.Null);

        Assert.That(
            dice.RollD6().FirstDie,
            Is.EqualTo(referenceDice.RollD6().FirstDie));
    }

    [Test]
    public void AttackController_RejectedDeclaration_AllowsCorrectedSelection()
    {
        Initialize();

        var controller = CreateAttackController();

        var invalidSequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(99, AttackTier.Tier1)
            });

        var rejected = controller.TryDeclareSequence(
            4,
            9,
            invalidSequence);

        Assert.That(rejected.Success, Is.False);
        Assert.That(controller.IsDeclaringSequence, Is.False);

        var validSequence = new AttackSequenceSelection(
            new[] { Register(1) });

        var accepted = controller.TryDeclareSequence(
            4,
            9,
            validSequence);

        Assert.That(accepted.Success, Is.True);
        Assert.That(controller.HasActiveSequence, Is.True);
    }

    [TestCase("TryDeclareSequence")]
    [TestCase("ValidateDeclaration")]
    public void AttackController_MethodIsRestrictedToCoreAssembly(
        string methodName)
    {
        MethodInfo method = typeof(AttackController).GetMethod(
            methodName,
            BindingFlags.Instance |
            BindingFlags.Public |
            BindingFlags.NonPublic);

        Assert.That(method, Is.Not.Null);
        Assert.That(method.IsPublic, Is.False);
        Assert.That(method.IsAssembly, Is.True);
    }
}