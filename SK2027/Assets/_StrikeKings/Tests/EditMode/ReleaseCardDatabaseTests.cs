using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public sealed class ReleaseCardDatabaseTests
{
    private const string Folder = "Assets/_StrikeKings/Data/ReleaseCatalog";

    private static CardDatabase LoadDatabase()
    {
        var database = AssetDatabase.LoadAssetAtPath<CardDatabase>(Folder + "/ReleaseCardDatabase.asset");
        Assert.That(database, Is.Not.Null);
        return database;
    }

    private static EffectDefinitionCatalog LoadEffects()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<EffectDefinitionCatalog>(
            Folder + "/Effects/ReleaseEffectDefinitionCatalog.asset");
        Assert.That(catalog, Is.Not.Null);
        return catalog;
    }

    [Test]
    public void ReleaseDatabase_ContainsExactlyTheApprovedAssets()
    {
        var database = LoadDatabase();
        var assets = new[] { "AttackCardData", "SpecialCardData", "EnergyCardData", "NowOrNeverCardData" }
            .SelectMany(type => AssetDatabase.FindAssets("t:" + type, new[] { Folder }))
            .Distinct()
            .Select(guid => AssetDatabase.LoadAssetAtPath<CardData>(
                AssetDatabase.GUIDToAssetPath(guid))).ToArray();

        Assert.That(database.DataRevision, Is.EqualTo("1.1.0"));
        Assert.That(assets.Length, Is.EqualTo(46));
        Assert.That(assets.All(card => card != null), Is.True);
        Assert.That(database.ActiveCardCount, Is.EqualTo(46));
        Assert.That(database.ActiveCards, Is.EquivalentTo(assets));
        Assert.That(database.ExcludedCards, Is.Empty);
        Assert.That(database.ActiveCards.Select(card => card.CardId).Distinct().Count(), Is.EqualTo(46));
    }

    [Test]
    public void ReleaseDatabase_LookupResolvesEveryManifestDefinition()
    {
        var database = LoadDatabase();
        database.Initialize();
        Assert.That(database.IsInitialized, Is.True);
        var rules = StrikeKingsDeckManifest.CreateRules().Rules;
        Assert.That(database.ActiveCards.Select(card => card.CardId),
            Is.EquivalentTo(rules.Select(rule => rule.CardId)));
        foreach (var rule in rules)
        {
            Assert.That(database.TryGetCard(rule.CardId, out var card), Is.True, rule.CardId);
            Assert.That(card.CardType, Is.EqualTo(rule.CardType), rule.CardId);
            Assert.That(card, Is.SameAs(database.ActiveCards.Single(c => c.CardId == rule.CardId)));
        }
        Assert.That(database.TryGetCard("taunt", out _), Is.False);
        Assert.That(database.TryGetCard("missing_release_card", out _), Is.False);
    }

    [Test]
    public void DeckBuilder_ReleaseDeckHasExactCompositionAndReferences()
    {
        var database = LoadDatabase();
        var rules = StrikeKingsDeckManifest.CreateRules();
        var deck = new DeckBuilder(database, rules).Build();

        Assert.That(deck.Count, Is.EqualTo(125));
        Assert.That(deck.Select(card => card.CardId).Distinct().Count(), Is.EqualTo(46));
        foreach (var rule in rules.Rules)
            Assert.That(deck.Count(card => card.CardId == rule.CardId),
                Is.EqualTo(rule.RequiredCount), rule.CardId);
        foreach (var card in deck)
            Assert.That(card, Is.SameAs(database.GetCard(card.CardId)), card.CardId);
        Assert.That(deck.Any(card => card.CardId == "taunt"), Is.False);
    }

    [TestCase(CardType.Attack, 66)]
    [TestCase(CardType.Special, 14)]
    [TestCase(CardType.Energy, 40)]
    [TestCase(CardType.NowOrNever, 5)]
    public void DeckBuilder_ReleaseDeckCategoryCount(CardType type, int count)
    {
        var deck = new DeckBuilder(LoadDatabase(), StrikeKingsDeckManifest.CreateRules()).Build();
        Assert.That(deck.Count(card => card.CardType == type), Is.EqualTo(count));
    }

    [Test]
    public void CatalogValidator_ReleaseDeckAndShuffledDeckAreValid()
    {
        var database = LoadDatabase();
        var rules = StrikeKingsDeckManifest.CreateRules();
        var deck = new DeckBuilder(database, rules).Build();
        var validator = new CatalogDeckValidator(database, rules);
        var ordered = validator.Validate(deck);
        Assert.That(ordered.IsValid, Is.True);
        Assert.That(ordered.TotalCardCount, Is.EqualTo(125));
        var shuffledDeck = deck.ToList();
        ShuffleUtility.Shuffle(shuffledDeck, new System.Random(42));
        var shuffled = validator.Validate(shuffledDeck);
        Assert.That(shuffled.IsValid, Is.True);
        Assert.That(shuffled.TotalCardCount, Is.EqualTo(125));
    }

    [Test]
    public void DeckBuilder_TwoDecksShareOnlyStaticAuthoritativeDefinitions()
    {
        var builder = new DeckBuilder(LoadDatabase(), StrikeKingsDeckManifest.CreateRules());
        var first = builder.Build();
        var second = builder.Build();
        Assert.That(first, Is.Not.SameAs(second));
        Assert.That(first.Count + second.Count, Is.EqualTo(250));
        for (int i = 0; i < first.Count; i++)
            Assert.That(first[i], Is.SameAs(second[i]));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CatalogValidator_RejectsIncorrectDeckQuantity(bool add)
    {
        var database = LoadDatabase();
        var rules = StrikeKingsDeckManifest.CreateRules();
        var deck = new DeckBuilder(database, rules).Build().ToList();
        if (add)
            deck.Add(database.GetCard("energy"));
        else
            deck.RemoveAt(deck.FindIndex(card => card.CardId == "energy"));
        var result = new CatalogDeckValidator(database, rules).Validate(deck);
        Assert.That(result.IsValid, Is.False);
        Assert.That(result.HasError(DeckValidationErrorType.InvalidDeckSize), Is.True);
    }

    [Test]
    public void CatalogValidator_RejectsClonedDefinitionWithAuthoritativeId()
    {
        var database = LoadDatabase();
        var rules = StrikeKingsDeckManifest.CreateRules();
        var deck = new DeckBuilder(database, rules).Build().ToList();
        var clone = Object.Instantiate(deck[0]);
        try
        {
            deck[0] = clone;
            var result = new CatalogDeckValidator(database, rules).Validate(deck);
            Assert.That(result.IsValid, Is.False);
            Assert.That(result.HasError(DeckValidationErrorType.NonAuthoritativeDefinition), Is.True);
        }
        finally { Object.DestroyImmediate(clone); }
    }

    [Test]
    public void ReleaseDatabase_ResolvesAllSpecialAndFinisherEffectsThroughReleaseCatalog()
    {
        var database = LoadDatabase();
        var lookup = LoadEffects().CreateLookup();
        var specials = database.ActiveCards.OfType<SpecialCardData>().ToArray();
        var finishers = database.ActiveCards.OfType<AttackCardData>().Where(card => card.HasFinisher).ToArray();
        Assert.That(specials.Length, Is.EqualTo(14));
        Assert.That(finishers.Length, Is.EqualTo(8));
        foreach (var card in specials)
        {
            if (card.SpecialType == SpecialType.FightOrFlight)
            {
                Assert.That(lookup.TryGetSpecialDefinition(card.SpecialType,
                    FightOrFlightChoice.Fight, out _), Is.True);
                Assert.That(lookup.TryGetSpecialDefinition(card.SpecialType,
                    FightOrFlightChoice.Flight, out _), Is.True);
            }
            else
                Assert.That(lookup.TryGetSpecialDefinition(card.SpecialType,
                    FightOrFlightChoice.None, out _), Is.True, card.CardId);
        }
        foreach (var card in finishers)
            Assert.That(lookup.TryGetFinisherDefinition(card.FinisherType, out _), Is.True, card.CardId);
    }
}
