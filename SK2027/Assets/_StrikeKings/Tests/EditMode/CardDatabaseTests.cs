using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class CardDatabaseTests
{
    private CardDatabase database;
    private EnergyCardData firstCard;
    private EnergyCardData secondCard;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        firstCard =
            ScriptableObject.CreateInstance<EnergyCardData>();

        secondCard =
            ScriptableObject.CreateInstance<EnergyCardData>();

        SetCardId(firstCard, "energy_first");
        SetCardId(secondCard, "energy_second");
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(firstCard);
        UnityEngine.Object.DestroyImmediate(secondCard);
    }

    [Test]
    public void Initialize_RegistersActiveCards()
    {
        SetCards("activeCards", firstCard, secondCard);

        database.Initialize();

        Assert.IsTrue(database.IsInitialized);
        Assert.AreEqual(2, database.ActiveCardCount);
        Assert.AreSame(
            firstCard,
            database.GetCard("energy_first"));
    }

    [Test]
    public void TryGetCard_ReturnsFalseForUnknownId()
    {
        SetCards("activeCards", firstCard);

        Assert.IsFalse(
            database.TryGetCard("unknown", out _));
    }

    [Test]
    public void GetCard_ThrowsForUnknownId()
    {
        SetCards("activeCards", firstCard);

        Assert.Throws<KeyNotFoundException>(() =>
            database.GetCard("unknown"));
    }

    [Test]
    public void Initialize_RejectsDuplicateIds()
    {
        SetCardId(secondCard, "energy_first");

        SetCards("activeCards", firstCard, secondCard);

        Assert.Throws<InvalidOperationException>(() =>
            database.Initialize());

        Assert.IsFalse(database.IsInitialized);
    }

    [Test]
    public void Initialize_RejectsEmptyCardId()
    {
        SetCardId(firstCard, "");

        SetCards("activeCards", firstCard);

        Assert.Throws<InvalidOperationException>(() =>
            database.Initialize());
    }

    [Test]
    public void Initialize_RejectsNullDefinition()
    {
        SetCards("activeCards", (CardData)null);

        Assert.Throws<InvalidOperationException>(() =>
            database.Initialize());
    }

    [Test]
    public void ExcludedCards_AreNotAvailableInLookup()
    {
        SetCards("activeCards", firstCard);
        SetCards("excludedCards", secondCard);

        database.Initialize();

        Assert.IsTrue(database.ContainsCard("energy_first"));
        Assert.IsFalse(database.ContainsCard("energy_second"));
        Assert.AreEqual(1, database.ExcludedCards.Count);
    }

    [Test]
    public void Initialize_RejectsDuplicateAcrossCatalogs()
    {
        SetCardId(secondCard, "energy_first");

        SetCards("activeCards", firstCard);
        SetCards("excludedCards", secondCard);

        Assert.Throws<InvalidOperationException>(() =>
            database.Initialize());
    }

    private static void SetCardId(
        CardData card,
        string id)
    {
        var serialized = new SerializedObject(card);

        serialized.FindProperty("cardId").stringValue = id;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private void SetCards(
        string propertyName,
        params CardData[] cards)
    {
        var serialized = new SerializedObject(database);

        SerializedProperty property =
            serialized.FindProperty(propertyName);

        property.arraySize = cards.Length;

        for (int i = 0; i < cards.Length; i++)
        {
            property.GetArrayElementAtIndex(i)
                .objectReferenceValue = cards[i];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}