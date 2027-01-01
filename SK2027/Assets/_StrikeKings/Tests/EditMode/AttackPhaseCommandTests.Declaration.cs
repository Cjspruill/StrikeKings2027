using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private AttackSequenceSelection CreateDeclarationSelection(
        PlayerState player,
        int cost = 1)
    {
        var serialized = new SerializedObject(attackDefinition);

        serialized.FindProperty("energyCost").intValue = cost;
        serialized.FindProperty("accuracy").intValue = 3;
        serialized.FindProperty("damage").intValue = 5;

        serialized.FindProperty("eligibleTiers").intValue =
            (int)AttackTier.Tier1;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        CardInstance card = RegisterCard(
            player,
            CardZone.Hand,
            attackDefinition);

        return new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(
                    card.InstanceId,
                    AttackTier.Tier1)
            });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void CanDeclareAttackSequence_ValidContext_DoesNotMutate(
        bool playerOneStarts)
    {
        PlayerState attacker = playerOneStarts
            ? playerOne
            : playerTwo;

        PlayerState defender = playerOneStarts
            ? playerTwo
            : playerOne;

        EnterAttack(attacker);

        RegisterCard(attacker, CardZone.Energy);

        var selection = CreateDeclarationSelection(attacker);

        int instanceId = selection.Selections[0].CardInstanceId;
        int handBefore = attacker.HandCount;
        int energyBefore = attacker.Energy.AvailableEnergy;

        Assert.That(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                selection),
            Is.True);

        Assert.That(attacker.HandCount, Is.EqualTo(handBefore));
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(energyBefore));
        Assert.That(zones.GetZone(instanceId), Is.EqualTo(CardZone.Hand));

        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.IsExecutingCommand, Is.False);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.Attacks.ActiveSession, Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DeclareAttackSequence_ValidDeclaration_CreatesSession(
        bool playerOneStarts)
    {
        PlayerState attacker = playerOneStarts
            ? playerOne
            : playerTwo;

        PlayerState defender = playerOneStarts
            ? playerTwo
            : playerOne;

        EnterAttack(attacker);

        RegisterCard(attacker, CardZone.Energy);

        var selection = CreateDeclarationSelection(attacker);

        int instanceId = selection.Selections[0].CardInstanceId;
        int energyBefore = attacker.Energy.AvailableEnergy;
        int durabilityBefore = defender.Durability.CurrentDurability;

        var result = controller.DeclareAttackSequence(
            attacker.PlayerId,
            defender.PlayerId,
            selection);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasCommitted, Is.True);
        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.Completed));

        Assert.That(result.AttackerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(result.DefenderId, Is.EqualTo(defender.PlayerId));

        Assert.That(result.PhaseBefore, Is.EqualTo(MatchPhase.Attack));
        Assert.That(result.PhaseAfter, Is.EqualTo(MatchPhase.Attack));

        Assert.That(
            result.Session,
            Is.SameAs(controller.Attacks.ActiveSession));

        Assert.That(
            result.Session.State,
            Is.EqualTo(AttackChainResolutionState.Ready));

        Assert.That(
            zones.GetZone(instanceId),
            Is.EqualTo(CardZone.CommittedAttack));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(energyBefore));

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityBefore));

        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.True);
        Assert.That(controller.IsResolving, Is.True);
        Assert.That(controller.IsExecutingCommand, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DeclareAttackSequence_DescendingTiersRejectedWithoutMutation(bool burnOut)
    {
        EnterAttack(playerOne);
        RegisterCard(playerOne, CardZone.Energy);
        var a = CreateDeclarationSelection(playerOne, cost: 0).Selections[0];
        var b = CreateDeclarationSelection(playerOne, cost: 0).Selections[0];
        var definition = new SerializedObject(attackDefinition);
        definition.FindProperty("eligibleTiers").intValue =
            (int)(AttackTier.Tier1 | AttackTier.Tier3);
        definition.ApplyModifiedPropertiesWithoutUndo();
        var sequence = new AttackSequenceSelection(new[]
        {
            new AttackSelection(a.CardInstanceId, AttackTier.Tier3),
            new AttackSelection(b.CardInstanceId, AttackTier.Tier1)
        });
        int energy = playerOne.Energy.AvailableEnergy;
        int hand = playerOne.HandCount;
        Assert.That(controller.CanDeclareAttackSequence(playerOne.PlayerId,
            playerTwo.PlayerId, sequence, burnOutActive: burnOut), Is.False);
        var result = controller.DeclareAttackSequence(playerOne.PlayerId,
            playerTwo.PlayerId, sequence, burnOutActive: burnOut);
        Assert.That(result.Success, Is.False);
        Assert.That(result.WasCommitted, Is.False);
        Assert.That(result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.DescendingAttackTier));
        Assert.That(result.Validation.Value.RejectedSelectionIndex, Is.EqualTo(1));
        Assert.That(result.Validation.Value.RejectedCardInstanceId, Is.EqualTo(b.CardInstanceId));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.IsExecutingCommand, Is.False);
        Assert.That(controller.Attacks.ActiveSession, Is.Null);
        Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(playerOne.HandCount, Is.EqualTo(hand));
        Assert.That(zones.GetZone(a.CardInstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(zones.GetZone(b.CardInstanceId), Is.EqualTo(CardZone.Hand));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DeclareAttackSequence_BeforeAttackPhase_IsRejected(
        bool enterEnergyPlacement)
    {
        Activate(playerOne);

        if (enterEnergyPlacement)
        {
            RegisterCard(playerOne, CardZone.DrawPile);
            RegisterCard(playerOne, CardZone.DrawPile);

            Assert.That(
                controller.ResolveBeginDraw(playerOne.PlayerId).Success,
                Is.True);
        }

        var selection = CreateDeclarationSelection(playerOne);
        var phaseBefore = controller.CurrentPhase;

        Assert.That(
            controller.CanDeclareAttackSequence(
                playerOne.PlayerId,
                playerTwo.PlayerId,
                selection),
            Is.False);

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));
        Assert.That(result.WasCommitted, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(phaseBefore));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void DeclareAttackSequence_MissingTurnDraw_IsRejected()
    {
        Activate(playerOne);

        Assert.That(
            controller.TurnManager.TryInitializeCurrentTurn(),
            Is.True);

        // Deliberately bypass the normal phase command pipeline.
        Assert.That(
            controller.Match.TryAdvancePhase(MatchPhase.EnergyPlacement),
            Is.True);

        Assert.That(
            controller.Match.TryAdvancePhase(MatchPhase.Attack),
            Is.True);

        RegisterCard(playerOne, CardZone.Energy);

        var selection = CreateDeclarationSelection(playerOne);

        Assert.That(
            playerOne.CardOperations.LastResolvedTurnNumber,
            Is.Not.EqualTo(controller.TurnNumber));

        Assert.That(
            controller.CanDeclareAttackSequence(
                playerOne.PlayerId,
                playerTwo.PlayerId,
                selection),
            Is.False);

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));
        Assert.That(result.WasCommitted, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void DeclareAttackSequence_WrongActivePlayer_IsRejected()
    {
        EnterAttack(playerOne);

        RegisterCard(playerTwo, CardZone.Energy);

        var selection = CreateDeclarationSelection(playerTwo);

        var result = controller.DeclareAttackSequence(
            playerTwo.PlayerId,
            playerOne.PlayerId,
            selection);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));
        Assert.That(result.WasCommitted, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void DeclareAttackSequence_UnknownDefender_PreservesValidation()
    {
        EnterAttack(playerOne);

        RegisterCard(playerOne, CardZone.Energy);

        var selection = CreateDeclarationSelection(playerOne);

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            999,
            selection);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));
        Assert.That(result.Validation.HasValue, Is.True);

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.UnknownDefender));

        Assert.That(result.WasCommitted, Is.False);
        Assert.That(controller.IsExecutingCommand, Is.False);
    }

    [Test]
    public void DeclareAttackSequence_MissingSelection_PreservesValidation()
    {
        EnterAttack(playerOne);

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            null);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.MissingSequence));

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void DeclareAttackSequence_InsufficientEnergy_RejectsCommitment()
    {
        EnterAttack(playerOne);

        var selection = CreateDeclarationSelection(
            playerOne,
            cost: 1);

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.InsufficientInitialEnergy));

        Assert.That(
            zones.GetZone(selection.Selections[0].CardInstanceId),
            Is.EqualTo(CardZone.Hand));

        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void DeclareAttackSequence_UnstartedMatch_IsRejected()
    {
        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            null);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.InvalidContext));
        Assert.That(result.Declaration, Is.Null);
    }

    [Test]
    public void DeclareAttackSequence_DisposedController_IsRejected()
    {
        controller.Dispose();

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            null);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.InvalidContext));
        Assert.That(result.WasCommitted, Is.False);
    }

    [Test]
    public void DeclareAttackSequence_ResolutionLock_IsRejected()
    {
        EnterAttack(playerOne);

        RegisterCard(playerOne, CardZone.Energy);

        var selection = CreateDeclarationSelection(playerOne);

        Assert.That(controller.Match.TryBeginResolution(), Is.True);

        try
        {
            Assert.That(
                controller.CanDeclareAttackSequence(
                    playerOne.PlayerId,
                    playerTwo.PlayerId,
                    selection),
                Is.False);

            var result = controller.DeclareAttackSequence(
                playerOne.PlayerId,
                playerTwo.PlayerId,
                selection);

            Assert.That(
                result.Outcome,
                Is.EqualTo(MatchCommandOutcome.ResolutionInProgress));

            Assert.That(result.Declaration, Is.Null);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }
    }

    [Test]
    public void DeclareAttackSequence_PendingVictory_IsRejected()
    {
        Activate(playerOne);

        RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        playerOne.Durability.ApplyDamage(50);

        var draw = controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.That(
            draw.Outcome,
            Is.EqualTo(MatchCommandOutcome.VictoryResolutionRejected));

        Assert.That(controller.HasPendingBeginDrawVictory, Is.True);

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingVictory));

        Assert.That(result.WasCommitted, Is.False);
    }

    [Test]
    public void DeclareAttackSequence_CompletedMatch_IsRejected()
    {
        Activate(playerOne);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        playerOne.Durability.ApplyDamage(50);

        Assert.That(
            controller.ResolveBeginDraw(playerOne.PlayerId)
                .IsMatchCompleted,
            Is.True);

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            null);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.InvalidContext));
        Assert.That(controller.Winner, Is.SameAs(playerTwo));
    }

    [Test]
    public void DeclareAttackSequence_ReentrantDeclaration_IsRejected()
    {
        EnterAttack(playerOne);

        RegisterCard(playerOne, CardZone.Energy);

        var selection = CreateDeclarationSelection(playerOne);

        AttackDeclarationCommandResult nested = null;
        PhaseCompletionCommandResult nestedCompletion = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested = controller.DeclareAttackSequence(
                playerOne.PlayerId,
                playerTwo.PlayerId,
                selection);

            nestedCompletion = controller.CompleteAttackPhase(
                playerOne.PlayerId);
        };

        var outer = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection);

        Assert.That(outer.Success, Is.True);
        Assert.That(nested, Is.Not.Null);
        Assert.That(nestedCompletion, Is.Not.Null);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(MatchCommandOutcome.CommandInProgress));

        Assert.That(
            nestedCompletion.Outcome,
            Is.EqualTo(MatchCommandOutcome.CommandInProgress));

        Assert.That(controller.IsExecutingCommand, Is.False);
        Assert.That(controller.IsResolving, Is.True);
    }

    [Test]
    public void DeclareAttackSequence_ActiveSequence_BlocksSecondDeclaration()
    {
        EnterAttack(playerOne);

        RegisterCard(playerOne, CardZone.Energy);

        var firstSelection = CreateDeclarationSelection(playerOne);
        var secondSelection = CreateDeclarationSelection(playerOne);

        var first = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            firstSelection);

        Assert.That(first.Success, Is.True);

        var second = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            secondSelection);

        Assert.That(
            second.Outcome,
            Is.EqualTo(MatchCommandOutcome.ResolutionInProgress));

        Assert.That(
            zones.GetZone(secondSelection.Selections[0].CardInstanceId),
            Is.EqualTo(CardZone.Hand));

        Assert.That(
            controller.Attacks.ActiveSession,
            Is.SameAs(first.Session));
    }

    [Test]
    public void DeclareAttackSequence_InterruptedSequence_BlocksSameTurnRedeclaration()
    {
        EnterAttack(playerOne);

        RegisterCard(playerOne, CardZone.Energy);

        var firstSelection = CreateDeclarationSelection(playerOne);
        var secondSelection = CreateDeclarationSelection(playerOne);

        var first = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            firstSelection);

        Assert.That(first.Success, Is.True);

        Assert.That(
            controller.Attacks.TryInterruptSequence(
                first.Session,
                0).Success,
            Is.True);

        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.True);

        var second = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            secondSelection);

        Assert.That(second.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(
            second.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.AttackAlreadyCommitted));

        Assert.That(second.WasCommitted, Is.False);
    }

    [Test]
    public void DeclareAttackSequence_TrustedCostReduction_PermitsCommitment()
    {
        EnterAttack(playerOne);

        var selection = CreateDeclarationSelection(
            playerOne,
            cost: 1);

        Assert.That(
            controller.CanDeclareAttackSequence(
                playerOne.PlayerId,
                playerTwo.PlayerId,
                selection,
                effectCostModifier: -1),
            Is.True);

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection,
            effectCostModifier: -1);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Validation.Value.InitialCost.Value.EffectiveCost,
            Is.Zero);

        Assert.That(playerOne.Energy.AvailableEnergy, Is.Zero);
    }

    [TestCase("CanDeclareAttackSequence")]
    [TestCase("DeclareAttackSequence")]
    public void AttackDeclarationCommand_IsRestrictedToCoreAssembly(
        string methodName)
    {
        MethodInfo method = typeof(MatchController).GetMethod(
            methodName,
            BindingFlags.Instance |
            BindingFlags.Public |
            BindingFlags.NonPublic);

        Assert.That(method, Is.Not.Null);
        Assert.That(method.IsPublic, Is.False);
        Assert.That(method.IsAssembly, Is.True);
    }
}
