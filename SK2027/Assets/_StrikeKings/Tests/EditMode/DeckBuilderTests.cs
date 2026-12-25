using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class DeckBuilderTests
{
    private readonly List<CardData> createdCards = new();

    private CardDatabase database;

    private EnergyCardData energy;
    private AttackCardData attack;

    private DeckCompositionRules rules;
    private DeckBuilder builder;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        energy =
            CreateCard<EnergyCardData>("energy");

        attack =
            CreateCard<AttackCardData>("attack");

        SetActiveCards(energy, attack);

        rules = new DeckCompositionRules(
            new[]
            {
                new DeckCompositionRule(
                    "energy",
                    CardType.Energy,
                    4),

                new DeckCompositionRule(
                    "attack",
                    CardType.Attack,
                    2)
            });

        builder = new DeckBuilder(database, rules);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(database);

        foreach (CardData card in createdCards)
        {
            if (card != null)
            {
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        createdCards.Clear();
    }

    private T CreateCard<T>(string id)
        where T : CardData
    {
        T card = ScriptableObject.CreateInstance<T>();

        createdCards.Add(card);

        var serialized = new SerializedObject(card);

        serialized.FindProperty("cardId")
            .stringValue = id;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return card;
    }

    private void SetActiveCards(params CardData[] cards)
    {
        var serialized =
            new SerializedObject(database);

        var property =
            serialized.FindProperty("activeCards");

        property.arraySize = cards.Length;

        for (int i = 0; i < cards.Length; i++)
        {
            property
                .GetArrayElementAtIndex(i)
                .objectReferenceValue = cards[i];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [Test]
    public void Constructor_NullDatabase_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckBuilder(null, rules));
    }

    [Test]
    public void Constructor_NullRules_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckBuilder(database, null));
    }

    [Test]
    public void Build_ReturnsRequiredDeckSize()
    {
        var cards = builder.Build();

        Assert.AreEqual(6, cards.Count);
    }

    [Test]
    public void Build_ReturnsCorrectEnergyQuantity()
    {
        var cards = builder.Build();

        Assert.AreEqual(
            4,
            cards.Count(card => card == energy));
    }

    [Test]
    public void Build_ReturnsCorrectAttackQuantity()
    {
        var cards = builder.Build();

        Assert.AreEqual(
            2,
            cards.Count(card => card == attack));
    }

    [Test]
    public void Build_UsesAuthoritativeDefinitions()
    {
        var cards = builder.Build();

        foreach (CardData card in cards)
        {
            Assert.AreSame(
                database.GetCard(card.CardId),
                card);
        }
    }

    [Test]
    public void Build_MissingRequiredDefinition_Throws()
    {
        SetActiveCards(energy);

        Assert.Throws<InvalidOperationException>(() =>
            builder.Build());
    }

    [Test]
    public void Build_IncorrectCardType_Throws()
    {
        var incorrect =
            CreateCard<EnergyCardData>("attack");

        SetActiveCards(energy, incorrect);

        Assert.Throws<InvalidOperationException>(() =>
            builder.Build());
    }

    [Test]
    public void Build_InvalidCatalog_Throws()
    {
        SetActiveCards(energy, energy);

        Assert.Throws<InvalidOperationException>(() =>
            builder.Build());
    }

    [Test]
    public void Build_ExtraCatalogDefinition_IsNotIncluded()
    {
        var extra =
            CreateCard<SpecialCardData>("extra");

        SetActiveCards(energy, attack, extra);

        var cards = builder.Build();

        Assert.AreEqual(6, cards.Count);
        Assert.IsFalse(cards.Contains(extra));
    }

    [Test]
    public void Build_ResultPassesCatalogValidation()
    {
        var cards = builder.Build();

        var validator = new CatalogDeckValidator(
            database,
            rules);

        Assert.IsTrue(
            validator.Validate(cards).IsValid);
    }

    [Test]
    public void Build_SeparateCalls_ReturnIndependentCollections()
    {
        var first = builder.Build();
        var second = builder.Build();

        Assert.AreNotSame(first, second);

        CollectionAssert.AreEqual(first, second);
    }

    [Test]
    public void Build_ResultCollection_IsReadOnly()
    {
        var cards =
            (IList<CardData>)builder.Build();

        Assert.Throws<NotSupportedException>(() =>
            cards.Clear());
    }

    [Test]
    public void Build_DoesNotModifyCatalog()
    {
        var original =
            database.ActiveCards.ToArray();

        builder.Build();

        CollectionAssert.AreEqual(
            original,
            database.ActiveCards);
    }

    [Test]
    public void Build_PreservesCompositionRuleOrder()
    {
        var cards = builder.Build();

        CollectionAssert.AreEqual(
            new CardData[]
            {
                energy,
                energy,
                energy,
                energy,
                attack,
                attack
            },
            cards);
    }
}