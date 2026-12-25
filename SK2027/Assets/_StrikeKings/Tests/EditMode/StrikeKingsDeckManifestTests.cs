using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public class StrikeKingsDeckManifestTests
{
    private DeckCompositionRules rules;

    [SetUp]
    public void SetUp()
    {
        rules = StrikeKingsDeckManifest.CreateRules();
    }

    #region Inventory Tests

    [Test]
    public void Manifest_Contains125Cards()
    {
        Assert.AreEqual(
            125,
            rules.RequiredDeckSize);
    }

    [Test]
    public void Manifest_Contains46UniqueDefinitions()
    {
        Assert.AreEqual(
            46,
            rules.UniqueCardCount);
    }

    [TestCase(CardType.Attack, 66)]
    [TestCase(CardType.Energy, 40)]
    [TestCase(CardType.Special, 14)]
    [TestCase(CardType.NowOrNever, 5)]
    public void Manifest_CategoryQuantity_IsCorrect(
        CardType type,
        int expected)
    {
        Assert.AreEqual(
            expected,
            rules.GetRequiredCount(type));
    }

    [TestCase(CardType.Attack, 30)]
    [TestCase(CardType.Energy, 1)]
    [TestCase(CardType.Special, 14)]
    [TestCase(CardType.NowOrNever, 1)]
    public void Manifest_UniqueCategoryCount_IsCorrect(
        CardType type,
        int expected)
    {
        Assert.AreEqual(
            expected,
            rules.Rules.Count(
                rule => rule.CardType == type));
    }

    #endregion

    #region Individual Attack Quantities

    [TestCase("front_kick", 4)]
    [TestCase("pendulum_kick", 3)]
    [TestCase("back_fist", 3)]
    [TestCase("hook_kick", 4)]
    [TestCase("side_kick", 4)]
    [TestCase("jab", 4)]
    [TestCase("lead_hook", 4)]
    [TestCase("lead_uppercut", 4)]
    [TestCase("push_kick", 3)]
    [TestCase("lead_elbow", 2)]
    [TestCase("cross", 3)]
    [TestCase("lead_hammer_fist", 2)]
    [TestCase("round_kick", 2)]
    [TestCase("teep", 2)]
    [TestCase("superman_punch", 2)]
    [TestCase("axe_kick", 2)]
    [TestCase("rear_hook", 1)]
    [TestCase("rear_uppercut", 2)]
    [TestCase("switch_round_kick", 2)]
    [TestCase("rear_hammer_fist", 1)]
    [TestCase("overhand_right", 2)]
    [TestCase("rear_elbow", 2)]
    [TestCase("wheel_kick", 1)]
    [TestCase("tornado_kick", 1)]
    [TestCase("haymaker", 1)]
    [TestCase("flying_knee", 1)]
    [TestCase("turning_side_kick", 1)]
    [TestCase("spinning_hook_kick", 1)]
    [TestCase("liver_blow", 1)]
    [TestCase("question_mark_kick", 1)]
    public void Manifest_AttackQuantity_IsCorrect(
        string cardId,
        int expected)
    {
        Assert.IsTrue(
            rules.TryGetRule(cardId, out var rule));

        Assert.AreEqual(
            CardType.Attack,
            rule.CardType);

        Assert.AreEqual(
            expected,
            rule.RequiredCount);
    }

    #endregion

    #region Individual Special Quantities

    [TestCase("bite_down")]
    [TestCase("evade")]
    [TestCase("block")]
    [TestCase("dig_deep")]
    [TestCase("deep_breath")]
    [TestCase("perfect_block")]
    [TestCase("intimidate")]
    [TestCase("fight_or_flight")]
    [TestCase("side_step")]
    [TestCase("flow")]
    [TestCase("calculate")]
    [TestCase("adrenaline_rush")]
    [TestCase("burn_out")]
    [TestCase("second_wind")]
    public void Manifest_Special_HasExactlyOneCopy(
        string cardId)
    {
        Assert.IsTrue(
            rules.TryGetRule(cardId, out var rule));

        Assert.AreEqual(
            CardType.Special,
            rule.CardType);

        Assert.AreEqual(
            1,
            rule.RequiredCount);
    }

    #endregion

    #region Energy and Now or Never

    [Test]
    public void Manifest_EnergyDefinition_IsCorrect()
    {
        Assert.IsTrue(
            rules.TryGetRule("energy", out var rule));

        Assert.AreEqual(
            CardType.Energy,
            rule.CardType);

        Assert.AreEqual(
            40,
            rule.RequiredCount);
    }

    [Test]
    public void Manifest_NowOrNeverDefinition_IsCorrect()
    {
        Assert.IsTrue(
            rules.TryGetRule(
                "now_or_never",
                out var rule));

        Assert.AreEqual(
            CardType.NowOrNever,
            rule.CardType);

        Assert.AreEqual(
            5,
            rule.RequiredCount);
    }

    #endregion

    #region Exclusions

    [TestCase("taunt")]
    [TestCase("abraxas")]
    [TestCase("titan")]
    [TestCase("greg")]
    [TestCase("bones")]
    [TestCase("cyrus")]
    [TestCase("creature")]
    [TestCase("gigatross")]
    [TestCase("neteru")]
    public void Manifest_ExcludedDefinition_IsAbsent(
        string cardId)
    {
        Assert.IsFalse(
            rules.ContainsCard(cardId));
    }

    #endregion

    #region Integrity Tests

    [Test]
    public void Manifest_AllIdentifiers_AreUnique()
    {
        int uniqueCount = rules.Rules
            .Select(rule => rule.CardId)
            .Distinct()
            .Count();

        Assert.AreEqual(
            rules.UniqueCardCount,
            uniqueCount);
    }

    [Test]
    public void Manifest_AllQuantities_ArePositive()
    {
        Assert.IsTrue(
            rules.Rules.All(
                rule => rule.RequiredCount > 0));
    }

    [Test]
    public void Manifest_AllIdentifiers_UseSnakeCase()
    {
        Assert.IsTrue(
            rules.Rules.All(rule =>
                System.Text.RegularExpressions.Regex
                    .IsMatch(
                        rule.CardId,
                        "^[a-z0-9]+(_[a-z0-9]+)*$")));
    }

    [Test]
    public void Manifest_SeparateCalls_AreIndependent()
    {
        var second =
            StrikeKingsDeckManifest.CreateRules();

        Assert.AreNotSame(
            rules,
            second);

        Assert.AreNotSame(
            rules.Rules,
            second.Rules);
    }

    [Test]
    public void Manifest_SeparateCalls_HaveIdenticalComposition()
    {
        var second =
            StrikeKingsDeckManifest.CreateRules();

        CollectionAssert.AreEqual(
            rules.Rules.Select(
                rule => rule.CardId).ToArray(),

            second.Rules.Select(
                rule => rule.CardId).ToArray());

        CollectionAssert.AreEqual(
            rules.Rules.Select(
                rule => rule.RequiredCount).ToArray(),

            second.Rules.Select(
                rule => rule.RequiredCount).ToArray());
    }

    [Test]
    public void Manifest_Constants_MatchComposition()
    {
        Assert.AreEqual(
            StrikeKingsDeckManifest.RequiredDeckSize,
            rules.RequiredDeckSize);

        Assert.AreEqual(
            StrikeKingsDeckManifest.RequiredUniqueCards,
            rules.UniqueCardCount);

        Assert.AreEqual(
            StrikeKingsDeckManifest.RequiredAttackCards,
            rules.GetRequiredCount(CardType.Attack));

        Assert.AreEqual(
            StrikeKingsDeckManifest.RequiredEnergyCards,
            rules.GetRequiredCount(CardType.Energy));

        Assert.AreEqual(
            StrikeKingsDeckManifest.RequiredSpecialCards,
            rules.GetRequiredCount(CardType.Special));

        Assert.AreEqual(
            StrikeKingsDeckManifest.RequiredNowOrNeverCards,
            rules.GetRequiredCount(CardType.NowOrNever));
    }

    #endregion
}