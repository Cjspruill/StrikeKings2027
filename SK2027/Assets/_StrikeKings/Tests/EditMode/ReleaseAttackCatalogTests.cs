using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

// Phase 12.1.1 — verify release data against Master Rules & Mechanics v1.1.
public sealed class ReleaseAttackCatalogTests
{
    private const string Folder = "Assets/_StrikeKings/Data/ReleaseCatalog/Attacks";

    [TestCase("front_kick", "Front Kick", 1, 1, 3, 5, 4, AttackClassification.Kick, FinisherType.None)]
    [TestCase("pendulum_kick", "Pendulum Kick", 1, 0, 2, 5, 3, AttackClassification.Kick, FinisherType.None)]
    [TestCase("back_fist", "Back Fist", 1, 0, 2, 5, 3, AttackClassification.Punch, FinisherType.None)]
    [TestCase("hook_kick", "Hook Kick", 1, 1, 3, 5, 4, AttackClassification.Kick, FinisherType.None)]
    [TestCase("side_kick", "Side Kick", 1, 1, 3, 5, 4, AttackClassification.Kick, FinisherType.None)]
    [TestCase("jab", "Jab", 3, 0, 2, 5, 4, AttackClassification.Punch, FinisherType.None)]
    [TestCase("lead_hook", "Lead Hook", 3, 1, 3, 5, 4, AttackClassification.Punch, FinisherType.None)]
    [TestCase("lead_uppercut", "Lead Uppercut", 5, 1, 4, 5, 4, AttackClassification.Punch, FinisherType.None)]
    [TestCase("push_kick", "Push Kick", 5, 1, 4, 10, 3, AttackClassification.Kick, FinisherType.None)]
    [TestCase("lead_elbow", "Lead Elbow", 7, 1, 5, 15, 2, AttackClassification.Elbow, FinisherType.None)]
    [TestCase("cross", "Cross", 7, 1, 3, 5, 3, AttackClassification.Punch, FinisherType.None)]
    [TestCase("lead_hammer_fist", "Lead Hammer Fist", 2, 1, 3, 10, 2, AttackClassification.Punch, FinisherType.None)]
    [TestCase("round_kick", "Round Kick", 2, 2, 2, 10, 2, AttackClassification.Kick, FinisherType.None)]
    [TestCase("teep", "Teep", 2, 1, 3, 5, 2, AttackClassification.Kick, FinisherType.None)]
    [TestCase("superman_punch", "Superman Punch", 2, 2, 4, 10, 2, AttackClassification.Punch, FinisherType.None)]
    [TestCase("axe_kick", "Axe Kick", 2, 2, 3, 10, 2, AttackClassification.Kick, FinisherType.None)]
    [TestCase("rear_hook", "Rear Hook", 2, 2, 3, 10, 1, AttackClassification.Punch, FinisherType.None)]
    [TestCase("rear_uppercut", "Rear Uppercut", 2, 2, 4, 10, 2, AttackClassification.Punch, FinisherType.None)]
    [TestCase("switch_round_kick", "Switch Round Kick", 2, 2, 4, 15, 2, AttackClassification.Kick, FinisherType.None)]
    [TestCase("rear_hammer_fist", "Rear Hammer Fist", 2, 2, 2, 10, 1, AttackClassification.Punch, FinisherType.None)]
    [TestCase("overhand_right", "Overhand Right", 6, 2, 4, 15, 2, AttackClassification.Punch, FinisherType.None)]
    [TestCase("rear_elbow", "Rear Elbow", 6, 1, 4, 10, 2, AttackClassification.Elbow, FinisherType.None)]
    [TestCase("wheel_kick", "Wheel Kick", 4, 3, 4, 10, 1, AttackClassification.Kick, FinisherType.Staggered)]
    [TestCase("tornado_kick", "Tornado Kick", 4, 3, 5, 15, 1, AttackClassification.Kick, FinisherType.Confused)]
    [TestCase("haymaker", "Haymaker", 4, 2, 3, 15, 1, AttackClassification.Punch, FinisherType.Dazed)]
    [TestCase("flying_knee", "Flying Knee", 4, 3, 4, 15, 1, AttackClassification.Knee, FinisherType.Drained)]
    [TestCase("turning_side_kick", "Turning Side Kick", 4, 3, 4, 15, 1, AttackClassification.Kick, FinisherType.Paralyzed)]
    [TestCase("spinning_hook_kick", "Spinning Hook Kick", 4, 3, 4, 15, 1, AttackClassification.Kick, FinisherType.Rocked)]
    [TestCase("liver_blow", "Liver Blow", 4, 2, 3, 10, 1, AttackClassification.Punch, FinisherType.Winded)]
    [TestCase("question_mark_kick", "Question Mark Kick", 4, 2, 5, 10, 1, AttackClassification.Kick, FinisherType.Stunned)]
    public void AttackAsset_MatchesApprovedDefinition(string id, string displayName, int tiers,
        int energy, int accuracy, int damage, int copies, AttackClassification classification,
        FinisherType finisher)
    {
        var card = AssetDatabase.LoadAssetAtPath<AttackCardData>($"{Folder}/Attack_{id}.asset");
        Assert.That(card, Is.Not.Null, id);
        Assert.That(card.CardId, Is.EqualTo(id));
        Assert.That(card.DisplayName, Is.EqualTo(displayName));
        Assert.That(card.CardType, Is.EqualTo(CardType.Attack));
        // Unity's flags inspector can serialize "Everything" as -1.
        // Accept only that alternative encoding for the three defined tiers.
        const AttackTier allTiers = AttackTier.Tier1 | AttackTier.Tier2 | AttackTier.Tier3;
        var actualTiers = card.EligibleTiers == (AttackTier)(-1)
            ? allTiers
            : card.EligibleTiers;
        Assert.That(actualTiers, Is.EqualTo((AttackTier)tiers));

        // Verify gameplay-facing eligibility rather than raw serialization alone.
        foreach (var tier in new[] { AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3 })
            Assert.That(card.IsEligibleForTier(tier), Is.EqualTo(((AttackTier)tiers & tier) != 0), tier.ToString());
        Assert.That(card.IsEligibleForTier(AttackTier.None), Is.False);
        Assert.That(card.IsEligibleForTier(allTiers), Is.False);
        Assert.That(card.EnergyCost, Is.EqualTo(energy));
        Assert.That(card.Accuracy, Is.EqualTo(accuracy));
        Assert.That(card.Damage, Is.EqualTo(damage));
        Assert.That(card.Classification, Is.EqualTo(classification));
        Assert.That(card.IsKick, Is.EqualTo(classification == AttackClassification.Kick));
        Assert.That(card.FinisherType, Is.EqualTo(finisher));
        Assert.That(card.HasFinisher, Is.EqualTo(finisher != FinisherType.None));
        var rule = StrikeKingsDeckManifest.CreateRules().Rules.Single(r => r.CardId == id);
        Assert.That(rule.CardType, Is.EqualTo(CardType.Attack));
        Assert.That(rule.RequiredCount, Is.EqualTo(copies));
    }

    [Test]
    public void AttackCatalog_CoversManifestExactly()
    {
        var rules = StrikeKingsDeckManifest.CreateRules().Rules
            .Where(rule => rule.CardType == CardType.Attack).ToArray();
        var paths = AssetDatabase.FindAssets("t:AttackCardData", new[] { Folder })
            .Select(AssetDatabase.GUIDToAssetPath).ToArray();
        var cards = paths.Select(path => AssetDatabase.LoadAssetAtPath<AttackCardData>(path)).ToArray();

        Assert.That(cards.Length, Is.EqualTo(30));
        Assert.That(cards.All(card => card != null), Is.True);
        Assert.That(cards.Select(card => card.CardId), Is.EquivalentTo(rules.Select(rule => rule.CardId)));
        Assert.That(cards.Count(card => card.IsKick), Is.EqualTo(14));
        Assert.That(cards.Count(card => card.HasFinisher), Is.EqualTo(8));
        Assert.That(rules.Sum(rule => rule.RequiredCount), Is.EqualTo(66));
    }
}
