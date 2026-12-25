using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class CatalogDeckValidatorTests
{
    private readonly List<CardData> createdCards = new();

    private CardDatabase database;

    private EnergyCardData energy;
    private AttackCardData attack;
    private SpecialCardData excluded;

    private DeckCompositionRules rules;
    private CatalogDeckValidator validator;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        energy =
            CreateCard<EnergyCardData>("energy");

        attack =
            CreateCard<AttackCardData>("attack");

        excluded =
            CreateCard<SpecialCardData>("excluded");

        SetCatalog(
            new CardData[] { energy, attack },
            new CardData[] { excluded });

        rules = new DeckCompositionRules(
            new[]
            {
                new DeckCompositionRule(
                    "energy",
                    CardType.Energy,
                    2),

                new DeckCompositionRule(
                    "attack",
                    CardType.Attack,
                    1)
            });

        validator = new CatalogDeckValidator(
            database,
            rules);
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

    private void SetCatalog(
        CardData[] active,
        CardData[] excludedCards)
    {
        var serialized =
            new SerializedObject(database);

        var activeProperty =
            serialized.FindProperty("activeCards");

        activeProperty.arraySize = active.Length;

        for (int i = 0; i < active.Length; i++)
        {
            activeProperty
                .GetArrayElementAtIndex(i)
                .objectReferenceValue = active[i];
        }

        var excludedProperty =
            serialized.FindProperty("excludedCards");

        excludedProperty.arraySize =
            excludedCards.Length;

        for (int i = 0; i < excludedCards.Length; i++)
        {
            excludedProperty
                .GetArrayElementAtIndex(i)
                .objectReferenceValue = excludedCards[i];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private CardData[] CreateValidDeck()
    {
        return new CardData[]
        {
            energy,
            energy,
            attack
        };
    }

    [Test]
    public void Constructor_NullDatabase_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new CatalogDeckValidator(null, rules));
    }

    [Test]
    public void Constructor_NullRules_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new CatalogDeckValidator(database, null));
    }

    [Test]
    public void Constructor_PreservesRules()
    {
        Assert.AreSame(rules, validator.Rules);
    }

    [Test]
    public void DataRevision_MatchesDatabase()
    {
        Assert.AreEqual(
            database.DataRevision,
            validator.DataRevision);
    }

    [Test]
    public void Validate_NullDeck_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            validator.Validate(null));
    }

    [Test]
    public void Validate_AuthoritativeDeck_IsValid()
    {
        var result = validator.Validate(
            CreateValidDeck());

        Assert.IsTrue(result.IsValid);
        Assert.AreEqual(3, result.TotalCardCount);
    }

    [Test]
    public void Validate_InitializesDatabase()
    {
        validator.Validate(CreateValidDeck());

        Assert.IsTrue(database.IsInitialized);
    }

    [Test]
    public void Validate_CompositionErrors_ArePreserved()
    {
        var result = validator.Validate(
            new CardData[] { energy });

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.InvalidDeckSize));

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.MissingRequiredCard));
    }

    [Test]
    public void Validate_ExcludedCard_IsRejected()
    {
        var result = validator.Validate(
            new CardData[]
            {
                energy,
                energy,
                excluded
            });

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.CardNotInActiveCatalog));
    }

    [Test]
    public void Validate_UnknownCard_IsRejected()
    {
        var unknown =
            CreateCard<AttackCardData>("unknown");

        var result = validator.Validate(
            new CardData[]
            {
                energy,
                energy,
                unknown
            });

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.CardNotInActiveCatalog));
    }

    [Test]
    public void Validate_SubstituteDefinition_IsRejected()
    {
        var substitute =
            CreateCard<EnergyCardData>("energy");

        var result = validator.Validate(
            new CardData[]
            {
                substitute,
                substitute,
                attack
            });

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.NonAuthoritativeDefinition));
    }

    [Test]
    public void Validate_SubstituteError_ReportedOncePerId()
    {
        var substitute =
            CreateCard<EnergyCardData>("energy");

        var result = validator.Validate(
            new CardData[]
            {
                substitute,
                substitute,
                attack
            });

        Assert.AreEqual(
            1,
            result.Errors.Count(error =>
                error.ErrorType ==
                DeckValidationErrorType
                    .NonAuthoritativeDefinition));
    }

    [Test]
    public void Validate_MissingCatalogError_ReportedOncePerId()
    {
        var unknown =
            CreateCard<EnergyCardData>("unknown");

        var result = validator.Validate(
            new CardData[]
            {
                unknown,
                unknown,
                attack
            });

        Assert.AreEqual(
            1,
            result.Errors.Count(error =>
                error.ErrorType ==
                DeckValidationErrorType
                    .CardNotInActiveCatalog));
    }

    [Test]
    public void Validate_NullCard_PreservesCompositionError()
    {
        var result = validator.Validate(
            new CardData[]
            {
                null,
                energy,
                attack
            });

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.NullCardDefinition));
    }

    [Test]
    public void Validate_InvalidId_PreservesCompositionError()
    {
        var invalid =
            CreateCard<EnergyCardData>("");

        var result = validator.Validate(
            new CardData[]
            {
                invalid,
                energy,
                attack
            });

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.InvalidCardId));

        Assert.IsFalse(result.HasError(
            DeckValidationErrorType.CardNotInActiveCatalog));
    }

    [Test]
    public void Validate_ActiveButUnexpectedCard_IsRejected()
    {
        var extra =
            CreateCard<SpecialCardData>("extra");

        SetCatalog(
            new CardData[] { energy, attack, extra },
            new CardData[] { excluded });

        var result = validator.Validate(
            new CardData[]
            {
                energy,
                energy,
                extra
            });

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.UnexpectedCard));

        Assert.IsFalse(result.HasError(
            DeckValidationErrorType.CardNotInActiveCatalog));
    }

    [Test]
    public void Validate_InvalidCatalog_Throws()
    {
        SetCatalog(
            new CardData[] { energy, energy },
            Array.Empty<CardData>());

        Assert.Throws<InvalidOperationException>(() =>
            validator.Validate(CreateValidDeck()));
    }

    [Test]
    public void Validate_DoesNotModifyDeck()
    {
        var cards = CreateValidDeck();

        var original = cards.ToArray();

        validator.Validate(cards);

        CollectionAssert.AreEqual(original, cards);
    }

    [Test]
    public void Validate_PreviousResult_RemainsIndependent()
    {
        var first = validator.Validate(
            CreateValidDeck());

        var second = validator.Validate(
            Array.Empty<CardData>());

        Assert.IsTrue(first.IsValid);
        Assert.IsFalse(second.IsValid);
    }

    [Test]
    public void Validate_CatalogChanges_AreRecognized()
    {
        var first = validator.Validate(
            CreateValidDeck());

        Assert.IsTrue(first.IsValid);

        SetCatalog(
            new CardData[] { energy },
            new CardData[] { attack, excluded });

        var second = validator.Validate(
            CreateValidDeck());

        Assert.IsTrue(second.HasError(
            DeckValidationErrorType.CardNotInActiveCatalog));
    }
}