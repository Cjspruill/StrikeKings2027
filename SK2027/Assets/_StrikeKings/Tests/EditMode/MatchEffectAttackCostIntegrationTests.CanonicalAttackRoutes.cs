using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Input;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static AttackTier AllCompositionTiers =>
        AttackTier.Tier1 | AttackTier.Tier2 | AttackTier.Tier3;

    [TestCase(AIDifficulty.Easy, 1, 3)]
    [TestCase(AIDifficulty.Medium, 2, 9)]
    [TestCase(AIDifficulty.Hard, 3, 15)]
    public void CanonicalRoutes_AIOnlyScoresReachableAssignmentsWithinDifficultyCap(
        AIDifficulty difficulty, int cap, int expectedCount)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: difficulty);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        foreach (var selection in sequence.Selections)
            ConfigureEnumerationAttack(controller, selection.CardInstanceId, AllCompositionTiers);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var full = snapshot.LegalActions.Commands;
        var profile = AIDifficultyProfile.GetDefault(difficulty);
        var composition = snapshot.AttackComposition;
        Assert.That(composition, Is.Not.Null);
        Assert.That(snapshot.AttackComposition, Is.SameAs(composition));
        var reachable = composition.ReachableActionIndices();
        Assert.That(reachable.Count, Is.EqualTo(15));
        Assert.That(composition.ReachableActionIndices(), Is.SameAs(reachable));

        // Independently derive expected canonical payloads for three fully
        // flexible cards: chronology determines card order; tiers 1, 2, 3
        // are assigned to the occupied slots.
        var tiers = new[] { AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3 };
        var attacks = EnumerationAttacks(snapshot.LegalActions);
        var expected = attacks.Where(c => c.AttackSequence.Count <= cap &&
            c.AttackSequence.Selections.Select(s => s.AssignedTier)
                .SequenceEqual(tiers.Take(c.AttackSequence.Count))).ToArray();
        Assert.That(expected.Length, Is.EqualTo(expectedCount));
        Assert.That(attacks.Length, Is.GreaterThan(15));
        Assert.That(AIAttackPlanner.Evaluate(snapshot, profile).Select(x => x.Command),
            Is.EqualTo(expected));
        var scored = new AIDecisionEngine().Evaluate(snapshot, profile, full);
        Assert.That(scored.Where(x => x.Command.Type == GameCommandType.DeclareAttackSequence)
            .Select(x => x.Command), Is.EqualTo(expected));
        Assert.That(scored.Any(x => x.Command.Type == GameCommandType.CompleteAttackPhase), Is.True);

        var ai = new AIPlayerController(owner.PlayerId, processor.MatchId, profile);
        var selected = ai.SelectCommand(snapshot);
        Assert.That(selected, Is.Not.Null);
        Assert.That(expected.Contains(selected), Is.True);
        Assert.That(EnumerationAttacks(snapshot.LegalActions), Is.EqualTo(attacks));
        Assert.That(owner.HandCount, Is.EqualTo(3));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void CanonicalRoutes_CustomPolicyAndCustomScorerCannotReturnUnreachableRawOffer()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1);
        int id = sequence.Selections[0].CardInstanceId;
        ConfigureEnumerationAttack(controller, id, AllCompositionTiers);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var original = snapshot.LegalActions.Commands;
        var attacks = EnumerationAttacks(snapshot.LegalActions);
        Assert.That(attacks.Length, Is.EqualTo(3));
        var unreachable = attacks.Single(c => c.AttackSequence.Selections[0].AssignedTier == AttackTier.Tier3);
        var canonical = attacks.Single(c => c.AttackSequence.Selections[0].AssignedTier == AttackTier.Tier1);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        int calls = 0;
        var custom = new AIDecisionEngine((s, p, c) =>
        {
            calls++;
            Assert.That(c, Is.Not.SameAs(unreachable));
            return new AIDecisionScore(1000);
        });
        Assert.That(custom.Evaluate(snapshot, profile, new[] { unreachable }), Is.Empty);
        Assert.That(calls, Is.Zero);
        Assert.That(custom.Select(snapshot, profile, new[] { unreachable, canonical }), Is.SameAs(canonical));
        Assert.That(calls, Is.EqualTo(1));

        var bypass = new AIPlayerController(owner.PlayerId, processor.MatchId, profile,
            (d, p, offered) =>
            {
                Assert.That(offered.Where(c => c.Type == GameCommandType.DeclareAttackSequence),
                    Is.EqualTo(new[] { canonical }));
                Assert.That(offered.Any(c => c.Type == GameCommandType.CompleteAttackPhase), Is.True);
                return unreachable;
            });
        Assert.That(bypass.SelectCommand(snapshot), Is.Null);
        // The authority's raw exact-offer set is intentionally preserved.
        Assert.That(snapshot.LegalActions.Commands, Is.SameAs(original));
        Assert.That(original.Contains(unreachable), Is.True);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void CanonicalRoutes_HumanQueueRejectsUnreachableButKeepsExactCanonicalIntent()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1);
        int id = sequence.Selections[0].CardInstanceId;
        ConfigureEnumerationAttack(controller, id, AllCompositionTiers);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var attacks = EnumerationAttacks(snapshot.LegalActions);
        var invalid = attacks.Single(c => c.AttackSequence.Selections[0].AssignedTier == AttackTier.Tier2);
        var valid = attacks.Single(c => c.AttackSequence.Selections[0].AssignedTier == AttackTier.Tier1);
        var human = new HumanPlayerController(owner.PlayerId, processor.MatchId);
        Assert.That(human.SelectCommand(snapshot), Is.Null);
        Assert.That(human.TryQueueAction(invalid), Is.False);
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(human.TryQueueAction(valid), Is.True);
        Assert.That(human.SelectCommand(snapshot), Is.SameAs(valid));
        Assert.That(human.SelectCommand(snapshot), Is.Null);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void CanonicalRoutes_LocalAdapterAndRouterRejectNoncanonicalExactOffer(MatchInputScheme scheme)
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, scheme);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, sequence.Selections[0].CardInstanceId, AllCompositionTiers);

        var devices = RouterDevices(scheme);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        using var adapter = new UnityLocalInputAdapter(router, hardware.Assign(devices));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var source = RouterDeviceFor(controller, owner.PlayerId, devices);
        var snapshot = RouterCapture(router, source);
        var attacks = EnumerationAttacks(snapshot.LegalActions);
        var invalid = attacks.Single(c => c.AttackSequence.Selections[0].AssignedTier == AttackTier.Tier3);
        var valid = attacks.Single(c => c.AttackSequence.Selections[0].AssignedTier == AttackTier.Tier1);
        Assert.That(router.TrySubmitAction(source, snapshot, invalid, 102d, out var rejected), Is.False);
        Assert.That(rejected, Is.Null);
        Assert.That(adapter.TryPresent(source, snapshot, invalid), Is.False);
        Assert.That(adapter.HasPendingInput, Is.False);
        Assert.That(adapter.TryPresent(source, snapshot, valid), Is.True);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }
}
