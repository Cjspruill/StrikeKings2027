using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

public sealed class ReleaseNonAttackCatalogTests
{
    private const string CatalogFolder = "Assets/_StrikeKings/Data/ReleaseCatalog";
    private const string Folder = CatalogFolder + "/NonAttacks";

    [TestCase("bite_down", "Bite Down", SpecialType.BiteDown, SpecialTrigger.OwnTurn | SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeDamage)]
    [TestCase("evade", "Evade", SpecialType.Evade, SpecialTrigger.BeforeDamage)]
    [TestCase("block", "Block", SpecialType.Block, SpecialTrigger.BeforeDamage)]
    [TestCase("dig_deep", "Dig Deep", SpecialType.DigDeep, SpecialTrigger.OwnTurn)]
    [TestCase("deep_breath", "Deep Breath", SpecialType.DeepBreath, SpecialTrigger.OwnTurn)]
    [TestCase("perfect_block", "Perfect Block", SpecialType.PerfectBlock, SpecialTrigger.BeforeDamage)]
    [TestCase("intimidate", "Intimidate", SpecialType.Intimidate, SpecialTrigger.OwnTurn | SpecialTrigger.AttackDeclared)]
    [TestCase("fight_or_flight", "Fight or Flight", SpecialType.FightOrFlight, SpecialTrigger.OwnTurn | SpecialTrigger.BeforeAttackResolution)]
    [TestCase("side_step", "Side Step", SpecialType.SideStep, SpecialTrigger.BeforeDamage)]
    [TestCase("flow", "Flow", SpecialType.Flow, SpecialTrigger.OwnTurn | SpecialTrigger.BeforeAttackResolution)]
    [TestCase("calculate", "Calculate", SpecialType.Calculate, SpecialTrigger.OwnTurn | SpecialTrigger.BeforeAttackResolution)]
    [TestCase("adrenaline_rush", "Adrenaline Rush", SpecialType.AdrenalineRush, SpecialTrigger.OwnTurn | SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution | SpecialTrigger.BeforeDamage | SpecialTrigger.AfterDamage)]
    [TestCase("burn_out", "Burn Out", SpecialType.BurnOut, SpecialTrigger.OwnTurn | SpecialTrigger.BeforeAttackResolution)]
    [TestCase("second_wind", "Second Wind", SpecialType.SecondWind, SpecialTrigger.OwnTurn | SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution | SpecialTrigger.BeforeDamage | SpecialTrigger.AfterDamage)]
    public void SpecialAsset_MatchesApprovedDefinition(string id, string displayName,
        SpecialType special, SpecialTrigger triggers)
    {
        var card = AssetDatabase.LoadAssetAtPath<SpecialCardData>($"{Folder}/Special_{id}.asset");
        Assert.That(card, Is.Not.Null, id);
        Assert.That(card.CardId, Is.EqualTo(id));
        Assert.That(card.DisplayName, Is.EqualTo(displayName));
        Assert.That(card.CardType, Is.EqualTo(CardType.Special));
        Assert.That(card.SpecialType, Is.EqualTo(special));
        Assert.That(card.Triggers, Is.EqualTo(triggers));
        Assert.That(card.EnergyCost, Is.Zero);
        Assert.That(card.HasEnergyCost, Is.False);
        Assert.That(card.SupportsTrigger(SpecialTrigger.None), Is.False);
        var rule = StrikeKingsDeckManifest.CreateRules().Rules.Single(r => r.CardId == id);
        Assert.That(rule.CardType, Is.EqualTo(CardType.Special));
        Assert.That(rule.RequiredCount, Is.EqualTo(1));
    }

    [Test]
    public void EnergyAsset_MatchesApprovedDefinition()
    {
        var card = AssetDatabase.LoadAssetAtPath<EnergyCardData>($"{Folder}/Energy_energy.asset");
        Assert.That(card, Is.Not.Null);
        Assert.That(card.CardId, Is.EqualTo("energy"));
        Assert.That(card.DisplayName, Is.EqualTo("Energy"));
        Assert.That(card.CardType, Is.EqualTo(CardType.Energy));
        Assert.That(card.EnergyValue, Is.EqualTo(1));
        var rule = StrikeKingsDeckManifest.CreateRules().Rules.Single(r => r.CardId == "energy");
        Assert.That(rule.CardType, Is.EqualTo(CardType.Energy));
        Assert.That(rule.RequiredCount, Is.EqualTo(40));
    }

    [Test]
    public void NowOrNeverAsset_MatchesApprovedDefinition()
    {
        var card = AssetDatabase.LoadAssetAtPath<NowOrNeverCardData>($"{Folder}/NowOrNever_now_or_never.asset");
        Assert.That(card, Is.Not.Null);
        Assert.That(card.CardId, Is.EqualTo("now_or_never"));
        Assert.That(card.DisplayName, Is.EqualTo("Now or Never"));
        Assert.That(card.CardType, Is.EqualTo(CardType.NowOrNever));
        Assert.That(card.MinimumEnergy, Is.EqualTo(2));
        Assert.That(card.ConsumesAllEnergy, Is.True);
        var rule = StrikeKingsDeckManifest.CreateRules().Rules.Single(r => r.CardId == "now_or_never");
        Assert.That(rule.CardType, Is.EqualTo(CardType.NowOrNever));
        Assert.That(rule.RequiredCount, Is.EqualTo(5));
    }

    [Test]
    public void ReleaseCards_CoverCompleteApprovedDeckManifest()
    {
        var rules = StrikeKingsDeckManifest.CreateRules().Rules.ToArray();
        var guids = new[] { "AttackCardData", "SpecialCardData", "EnergyCardData", "NowOrNeverCardData" }
            .SelectMany(type => AssetDatabase.FindAssets("t:" + type, new[] { CatalogFolder }))
            .Distinct().ToArray();
        var cards = guids.Select(guid =>
            AssetDatabase.LoadAssetAtPath<CardData>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();

        Assert.That(cards.Length, Is.EqualTo(46));
        Assert.That(cards.All(card => card != null), Is.True);
        Assert.That(cards.Select(card => card.CardId), Is.EquivalentTo(rules.Select(rule => rule.CardId)));
        Assert.That(cards.Count(card => card.CardType == CardType.Attack), Is.EqualTo(30));
        Assert.That(cards.Count(card => card.CardType == CardType.Special), Is.EqualTo(14));
        Assert.That(cards.Count(card => card.CardType == CardType.Energy), Is.EqualTo(1));
        Assert.That(cards.Count(card => card.CardType == CardType.NowOrNever), Is.EqualTo(1));
        Assert.That(cards.Select(card => card.CardId), Does.Not.Contain("taunt"));
        foreach (var card in cards)
            Assert.That(card.CardType, Is.EqualTo(rules.Single(r => r.CardId == card.CardId).CardType), card.CardId);
        Assert.That(rules.Sum(rule => rule.RequiredCount), Is.EqualTo(125));
    }
}
