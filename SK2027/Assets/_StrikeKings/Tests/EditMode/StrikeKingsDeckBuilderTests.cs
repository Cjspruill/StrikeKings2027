using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class StrikeKingsDeckBuilderTests
{
    private readonly List<CardData> createdCards = new();

    private CardDatabase database;
    private DeckCompositionRules rules;
    private DeckBuilder builder;
    private CatalogDeckValidator validator;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        rules =
            StrikeKingsDeckManifest.CreateRules();

        foreach (var rule in rules.Rules)
        {
            createdCards.Add(CreateDefinition(rule));
        }

        SetActiveCards(createdCards);

        builder = new DeckBuilder(
            database,
            rules);

        validator = new CatalogDeckValidator(
            database,
            rules);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(database);

        foreach (var card in createdCards)
        {
            if (card != null)
            {
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        createdCards.Clear();
    }

    private CardData CreateDefinition(
        DeckCompositionRule rule)
    {
        CardData card;

        switch (rule.CardType)
        {
            case CardType.Attack:
                card = ScriptableObject
                    .CreateInstance<AttackCardData>();
                break;

            case CardType.Energy:
                card = ScriptableObject
                    .CreateInstance<EnergyCardData>();
                break;

            case CardType.Special:
                card = ScriptableObject
                    .CreateInstance<SpecialCardData>();
                break;

            case CardType.NowOrNever:
                card = ScriptableObject
                    .CreateInstance<NowOrNeverCardData>();
                break;

            default:
                throw new InvalidOperationException(
                    $"Unsupported type: {rule.CardType}");
        }

        var serialized = new SerializedObject(card);

        serialized.FindProperty("cardId")
            .stringValue = rule.CardId;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return card;
    }

    private void SetActiveCards(
        IReadOnlyList<CardData> cards)
    {
        var serialized =
            new SerializedObject(database);

        var property =
            serialized.FindProperty("activeCards");

        property.arraySize = cards.Count;

        for (int i = 0; i < cards.Count; i++)
        {
            property
                .GetArrayElementAtIndex(i)
                .objectReferenceValue = cards[i];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [Test]
    public void Build_OfficialDeck_Contains125Cards()
    {
        var deck = builder.Build();

        Assert.AreEqual(125, deck.Count);
    }

    [Test]
    public void Build_OfficialDeck_Contains46Definitions()
    {
        var deck = builder.Build();

        Assert.AreEqual(
            46,
            deck.Select(card => card.CardId)
                .Distinct()
                .Count());
    }

    [Test]
    public void Build_OfficialDeck_PassesValidation()
    {
        var deck = builder.Build();

        var result = validator.Validate(deck);

        Assert.IsTrue(result.IsValid);
        Assert.AreEqual(0, result.ErrorCount);
    }

    [TestCase(CardType.Attack, 66)]
    [TestCase(CardType.Energy, 40)]
    [TestCase(CardType.Special, 14)]
    [TestCase(CardType.NowOrNever, 5)]
    public void Build_OfficialDeck_CategoryCountIsCorrect(
        CardType type,
        int expected)
    {
        var deck = builder.Build();

        Assert.AreEqual(
            expected,
            deck.Count(card =>
                card.CardType == type));
    }

    [Test]
    public void Build_AllCards_AreAuthoritative()
    {
        var deck = builder.Build();

        foreach (var card in deck)
        {
            Assert.AreSame(
                database.GetCard(card.CardId),
                card);
        }
    }

    [Test]
    public void Build_AllIndividualQuantities_AreCorrect()
    {
        var deck = builder.Build();

        foreach (var rule in rules.Rules)
        {
            int actualCount = deck.Count(
                card => card.CardId == rule.CardId);

            Assert.AreEqual(
                rule.RequiredCount,
                actualCount,
                $"Incorrect quantity for {rule.CardId}");
        }
    }

    [Test]
    public void Build_TwoDecks_HaveIdenticalComposition()
    {
        var first = builder.Build();
        var second = builder.Build();

        Assert.AreNotSame(first, second);

        CollectionAssert.AreEqual(
            first,
            second);
    }

    [Test]
    public void Build_CombinedDecks_Contain250Cards()
    {
        var first = builder.Build();
        var second = builder.Build();

        Assert.AreEqual(
            250,
            first.Count + second.Count);
    }

    [Test]
    public void Build_MissingRequiredCard_Throws()
    {
        var incomplete = createdCards
            .Where(card =>
                card.CardId != "energy")
            .ToList();

        SetActiveCards(incomplete);

        Assert.Throws<InvalidOperationException>(() =>
            builder.Build());
    }

    [Test]
    public void Build_ExtraCatalogCard_IsNotIncluded()
    {
        var extraRule = new DeckCompositionRule(
            "taunt",
            CardType.Special,
            1);

        var extraCard =
            CreateDefinition(extraRule);

        createdCards.Add(extraCard);

        SetActiveCards(createdCards);

        var deck = builder.Build();

        Assert.AreEqual(125, deck.Count);

        Assert.IsFalse(
            deck.Any(card =>
                card.CardId == "taunt"));
    }

    [Test]
    public void Validate_RemovedCard_IsRejected()
    {
        var deck = builder.Build().ToList();

        deck.RemoveAt(0);

        var result = validator.Validate(deck);

        Assert.IsFalse(result.IsValid);

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.InvalidDeckSize));
    }

    [Test]
    public void Validate_AdditionalCard_IsRejected()
    {
        var deck = builder.Build().ToList();

        deck.Add(database.GetCard("energy"));

        var result = validator.Validate(deck);

        Assert.IsFalse(result.IsValid);

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.InvalidCardQuantity));
    }

    [Test]
    public void Validate_ShuffledOfficialDeck_IsValid()
    {
        var deck = builder.Build().ToList();

        ShuffleUtility.Shuffle(
            deck,
            new System.Random(42));

        Assert.IsTrue(
            validator.Validate(deck).IsValid);
    }
}