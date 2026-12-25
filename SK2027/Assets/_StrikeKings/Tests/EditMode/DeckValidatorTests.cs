using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class DeckValidatorTests
{
    private readonly List<CardData> createdCards = new();

    private EnergyCardData energyCard;
    private AttackCardData attackCard;
    private SpecialCardData specialCard;
    private NowOrNeverCardData nowOrNeverCard;

    private DeckCompositionRules rules;
    private DeckValidator validator;

    [SetUp]
    public void SetUp()
    {
        energyCard =
            CreateCard<EnergyCardData>("energy");

        attackCard =
            CreateCard<AttackCardData>("attack");

        specialCard =
            CreateCard<SpecialCardData>("special");

        nowOrNeverCard =
            CreateCard<NowOrNeverCardData>("now_or_never");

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
                    2),

                new DeckCompositionRule(
                    "special",
                    CardType.Special,
                    1),

                new DeckCompositionRule(
                    "now_or_never",
                    CardType.NowOrNever,
                    1)
            });

        validator = new DeckValidator(rules);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (CardData card in createdCards)
        {
            if (card != null)
            {
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        createdCards.Clear();
    }

    private T CreateCard<T>(string cardId)
        where T : CardData
    {
        T card = ScriptableObject.CreateInstance<T>();

        createdCards.Add(card);

        var serialized =
            new SerializedObject(card);

        serialized.FindProperty("cardId")
            .stringValue = cardId;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return card;
    }

    private List<CardData> CreateValidDeck()
    {
        return new List<CardData>
        {
            energyCard,
            energyCard,
            energyCard,
            energyCard,
            attackCard,
            attackCard,
            specialCard,
            nowOrNeverCard
        };
    }

    private DeckValidationError FindError(
        DeckValidationResult result,
        DeckValidationErrorType type,
        string cardId = null)
    {
        return result.Errors.FirstOrDefault(error =>
            error.ErrorType == type &&
            (cardId == null ||
             error.CardId == cardId));
    }

    #region Constructor Tests

    [Test]
    public void Constructor_NullRules_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckValidator(null));
    }

    [Test]
    public void Constructor_PreservesRules()
    {
        Assert.AreSame(rules, validator.Rules);
    }

    #endregion

    #region Valid Deck Tests

    [Test]
    public void Validate_CorrectComposition_IsValid()
    {
        var result = validator.Validate(
            CreateValidDeck());

        Assert.IsTrue(result.IsValid);
        Assert.AreEqual(0, result.ErrorCount);
        Assert.AreEqual(8, result.TotalCardCount);
    }

    [Test]
    public void Validate_RepeatedDefinition_IsPermitted()
    {
        var result = validator.Validate(
            CreateValidDeck());

        Assert.IsFalse(result.HasError(
            DeckValidationErrorType
                .DuplicateCardDefinition));
    }

    [Test]
    public void Validate_DifferentOrder_IsValid()
    {
        var cards = CreateValidDeck();

        cards.Reverse();

        var result = validator.Validate(cards);

        Assert.IsTrue(result.IsValid);
    }

    [Test]
    public void Validate_ShuffledDeck_IsValid()
    {
        var cards = CreateValidDeck();

        ShuffleUtility.Shuffle(
            cards,
            new System.Random(42));

        var result = validator.Validate(cards);

        Assert.IsTrue(result.IsValid);
    }

    #endregion

    #region Deck Size Tests

    [Test]
    public void Validate_NullCollection_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            validator.Validate(null));
    }

    [Test]
    public void Validate_EmptyDeck_IsInvalid()
    {
        var result = validator.Validate(
            Array.Empty<CardData>());

        Assert.IsFalse(result.IsValid);

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.EmptyDeck));
    }

    [Test]
    public void Validate_EmptyDeck_ReportsSizeMismatch()
    {
        var result = validator.Validate(
            Array.Empty<CardData>());

        var error = FindError(
            result,
            DeckValidationErrorType.InvalidDeckSize);

        Assert.IsNotNull(error);
        Assert.AreEqual(8, error.ExpectedCount);
        Assert.AreEqual(0, error.ActualCount);
    }

    [Test]
    public void Validate_UndersizedDeck_ReportsSize()
    {
        var cards = CreateValidDeck();

        cards.RemoveAt(0);

        var result = validator.Validate(cards);

        var error = FindError(
            result,
            DeckValidationErrorType.InvalidDeckSize);

        Assert.IsNotNull(error);
        Assert.AreEqual(8, error.ExpectedCount);
        Assert.AreEqual(7, error.ActualCount);
    }

    [Test]
    public void Validate_OversizedDeck_ReportsSize()
    {
        var cards = CreateValidDeck();

        cards.Add(energyCard);

        var result = validator.Validate(cards);

        var error = FindError(
            result,
            DeckValidationErrorType.InvalidDeckSize);

        Assert.IsNotNull(error);
        Assert.AreEqual(8, error.ExpectedCount);
        Assert.AreEqual(9, error.ActualCount);
    }

    #endregion

    #region Definition Tests

    [Test]
    public void Validate_NullDefinition_IsInvalid()
    {
        var cards = CreateValidDeck();

        cards[0] = null;

        var result = validator.Validate(cards);

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.NullCardDefinition));
    }

    [Test]
    public void Validate_DestroyedDefinition_IsInvalid()
    {
        var cards = CreateValidDeck();

        var destroyedCard =
            CreateCard<EnergyCardData>("destroyed");

        cards[0] = destroyedCard;

        UnityEngine.Object.DestroyImmediate(
            destroyedCard);

        var result = validator.Validate(cards);

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.NullCardDefinition));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("   ")]
    public void Validate_InvalidCardId_IsRejected(
        string invalidId)
    {
        var cards = CreateValidDeck();

        cards[0] =
            CreateCard<EnergyCardData>(invalidId);

        var result = validator.Validate(cards);

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.InvalidCardId));
    }

    [Test]
    public void Validate_DifferentDefinitionsSharingId_AreRejected()
    {
        var cards = CreateValidDeck();

        cards[0] =
            CreateCard<EnergyCardData>("energy");

        var result = validator.Validate(cards);

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType
                .DuplicateCardDefinition));
    }

    [Test]
    public void Validate_DuplicateDefinitionError_ReportedOncePerId()
    {
        var cards = CreateValidDeck();

        cards[0] =
            CreateCard<EnergyCardData>("energy");

        cards[1] =
            CreateCard<EnergyCardData>("energy");

        var result = validator.Validate(cards);

        int duplicateErrors = result.Errors.Count(
            error => error.ErrorType ==
                DeckValidationErrorType
                    .DuplicateCardDefinition);

        Assert.AreEqual(1, duplicateErrors);
    }

    #endregion

    #region Quantity Tests

    [Test]
    public void Validate_MissingRequiredCard_IsReported()
    {
        var cards = CreateValidDeck();

        cards.Remove(specialCard);

        var result = validator.Validate(cards);

        var error = FindError(
            result,
            DeckValidationErrorType.MissingRequiredCard,
            "special");

        Assert.IsNotNull(error);
        Assert.AreEqual(1, error.ExpectedCount);
        Assert.AreEqual(0, error.ActualCount);
    }

    [Test]
    public void Validate_TooFewCopies_IsReported()
    {
        var cards = CreateValidDeck();

        cards.Remove(energyCard);

        var result = validator.Validate(cards);

        var error = FindError(
            result,
            DeckValidationErrorType.InvalidCardQuantity,
            "energy");

        Assert.IsNotNull(error);
        Assert.AreEqual(4, error.ExpectedCount);
        Assert.AreEqual(3, error.ActualCount);
    }

    [Test]
    public void Validate_TooManyCopies_IsReported()
    {
        var cards = CreateValidDeck();

        cards.Add(energyCard);

        var result = validator.Validate(cards);

        var error = FindError(
            result,
            DeckValidationErrorType.InvalidCardQuantity,
            "energy");

        Assert.IsNotNull(error);
        Assert.AreEqual(4, error.ExpectedCount);
        Assert.AreEqual(5, error.ActualCount);
    }

    [Test]
    public void Validate_CorrectSizeWrongComposition_IsInvalid()
    {
        var cards = CreateValidDeck();

        cards.Remove(attackCard);
        cards.Add(energyCard);

        var result = validator.Validate(cards);

        Assert.IsFalse(result.IsValid);

        Assert.IsFalse(result.HasError(
            DeckValidationErrorType.InvalidDeckSize));

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.InvalidCardQuantity));
    }

    [Test]
    public void Validate_MissingCard_DoesNotDuplicateQuantityError()
    {
        var cards = CreateValidDeck();

        cards.Remove(specialCard);

        var result = validator.Validate(cards);

        Assert.IsNotNull(FindError(
            result,
            DeckValidationErrorType.MissingRequiredCard,
            "special"));

        Assert.IsNull(FindError(
            result,
            DeckValidationErrorType.InvalidCardQuantity,
            "special"));
    }

    [Test]
    public void Validate_EmptyDeck_ReportsAllMissingCards()
    {
        var result = validator.Validate(
            Array.Empty<CardData>());

        int missingCards = result.Errors.Count(
            error => error.ErrorType ==
                DeckValidationErrorType.MissingRequiredCard);

        Assert.AreEqual(4, missingCards);
    }

    #endregion

    #region Unexpected Card Tests

    [Test]
    public void Validate_UnexpectedCard_IsRejected()
    {
        var cards = CreateValidDeck();

        cards.Add(
            CreateCard<AttackCardData>("unexpected"));

        var result = validator.Validate(cards);

        var error = FindError(
            result,
            DeckValidationErrorType.UnexpectedCard,
            "unexpected");

        Assert.IsNotNull(error);
        Assert.AreEqual(0, error.ExpectedCount);
        Assert.AreEqual(1, error.ActualCount);
    }

    [Test]
    public void Validate_UnexpectedCopies_AreAggregated()
    {
        var cards = CreateValidDeck();

        var unexpected =
            CreateCard<AttackCardData>("unexpected");

        cards.Add(unexpected);
        cards.Add(unexpected);

        var result = validator.Validate(cards);

        var error = FindError(
            result,
            DeckValidationErrorType.UnexpectedCard,
            "unexpected");

        Assert.IsNotNull(error);
        Assert.AreEqual(2, error.ActualCount);

        Assert.AreEqual(
            1,
            result.Errors.Count(e =>
                e.ErrorType ==
                    DeckValidationErrorType.UnexpectedCard));
    }

    [Test]
    public void Validate_CardIdCaseMismatch_IsRejected()
    {
        var cards = CreateValidDeck();

        cards.Remove(specialCard);

        cards.Add(
            CreateCard<SpecialCardData>("SPECIAL"));

        var result = validator.Validate(cards);

        Assert.IsNotNull(FindError(
            result,
            DeckValidationErrorType.MissingRequiredCard,
            "special"));

        Assert.IsNotNull(FindError(
            result,
            DeckValidationErrorType.UnexpectedCard,
            "SPECIAL"));
    }

    #endregion

    #region Card Type Tests

    [Test]
    public void Validate_IncorrectCardType_IsRejected()
    {
        var cards = CreateValidDeck();

        cards.Remove(specialCard);

        cards.Add(
            CreateCard<EnergyCardData>("special"));

        var result = validator.Validate(cards);

        Assert.IsNotNull(FindError(
            result,
            DeckValidationErrorType.InvalidCardType,
            "special"));
    }

    [Test]
    public void Validate_WrongTypeCorrectQuantity_IsInvalid()
    {
        var cards = CreateValidDeck();

        cards.Remove(specialCard);

        cards.Add(
            CreateCard<AttackCardData>("special"));

        var result = validator.Validate(cards);

        Assert.IsFalse(result.IsValid);

        Assert.IsFalse(result.HasError(
            DeckValidationErrorType.InvalidDeckSize));

        Assert.IsFalse(result.HasError(
            DeckValidationErrorType.InvalidCardQuantity));

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.InvalidCardType));
    }

    [Test]
    public void Validate_RepeatedWrongType_ReportsOncePerId()
    {
        var cards = CreateValidDeck();

        var incorrect =
            CreateCard<AttackCardData>("energy");

        for (int i = 0; i < 4; i++)
        {
            cards[i] = incorrect;
        }

        var result = validator.Validate(cards);

        Assert.AreEqual(
            1,
            result.Errors.Count(error =>
                error.ErrorType ==
                    DeckValidationErrorType.InvalidCardType));
    }

    #endregion

    #region Combined Validation Tests

    [Test]
    public void Validate_MultipleViolations_AreAllReported()
    {
        var cards = CreateValidDeck();

        cards[0] = null;

        cards.Remove(specialCard);

        cards.Add(
            CreateCard<AttackCardData>("unexpected"));

        var result = validator.Validate(cards);

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.NullCardDefinition));

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.InvalidCardQuantity));

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.MissingRequiredCard));

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.UnexpectedCard));
    }

    [Test]
    public void Validate_DoesNotModifySourceCollection()
    {
        var cards = CreateValidDeck();

        var original = cards.ToArray();

        validator.Validate(cards);

        CollectionAssert.AreEqual(original, cards);
    }

    [Test]
    public void Validate_DoesNotModifyCardDefinitions()
    {
        var cards = CreateValidDeck();

        string originalId = energyCard.CardId;

        CardType originalType = energyCard.CardType;

        validator.Validate(cards);

        Assert.AreEqual(
            originalId,
            energyCard.CardId);

        Assert.AreEqual(
            originalType,
            energyCard.CardType);
    }

    [Test]
    public void Validate_PreviousResult_RemainsUnchanged()
    {
        var cards = CreateValidDeck();

        var first = validator.Validate(cards);

        cards.Clear();

        var second = validator.Validate(cards);

        Assert.IsTrue(first.IsValid);
        Assert.AreEqual(8, first.TotalCardCount);

        Assert.IsFalse(second.IsValid);
        Assert.AreEqual(0, second.TotalCardCount);
    }

    [Test]
    public void Validate_InvalidThenValid_DoesNotRetainErrors()
    {
        var first = validator.Validate(
            Array.Empty<CardData>());

        var second = validator.Validate(
            CreateValidDeck());

        Assert.IsFalse(first.IsValid);
        Assert.IsTrue(second.IsValid);
        Assert.AreEqual(0, second.ErrorCount);
    }

    [Test]
    public void Validate_ValidThenInvalid_DoesNotRetainCounts()
    {
        validator.Validate(CreateValidDeck());

        var result = validator.Validate(
            Array.Empty<CardData>());

        Assert.AreEqual(0, result.TotalCardCount);

        Assert.AreEqual(
            4,
            result.Errors.Count(error =>
                error.ErrorType ==
                    DeckValidationErrorType.MissingRequiredCard));
    }

    #endregion
}