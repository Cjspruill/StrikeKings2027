using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class DeckValidationResultTests
{
    private DeckValidationError CreateError(
        DeckValidationErrorType type =
            DeckValidationErrorType.InvalidCardQuantity)
    {
        return new DeckValidationError(
            type,
            "Test validation error.",
            "test_card",
            2,
            3);
    }

    #region Error Tests

    [Test]
    public void Error_PreservesProvidedValues()
    {
        var error = CreateError();

        Assert.AreEqual(
            DeckValidationErrorType.InvalidCardQuantity,
            error.ErrorType);

        Assert.AreEqual(
            "Test validation error.",
            error.Message);

        Assert.AreEqual("test_card", error.CardId);
        Assert.AreEqual(2, error.ExpectedCount);
        Assert.AreEqual(3, error.ActualCount);
    }

    [Test]
    public void Error_OptionalValues_DefaultToNull()
    {
        var error = new DeckValidationError(
            DeckValidationErrorType.EmptyDeck,
            "Deck is empty.");

        Assert.IsNull(error.CardId);
        Assert.IsNull(error.ExpectedCount);
        Assert.IsNull(error.ActualCount);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Error_InvalidMessage_Throws(
        string message)
    {
        Assert.Throws<ArgumentException>(() =>
            new DeckValidationError(
                DeckValidationErrorType.EmptyDeck,
                message));
    }

    #endregion

    #region Result Tests

    [Test]
    public void Result_NoErrors_IsValid()
    {
        var result = new DeckValidationResult(
            10,
            Array.Empty<DeckValidationError>());

        Assert.IsTrue(result.IsValid);
        Assert.AreEqual(0, result.ErrorCount);
        Assert.AreEqual(10, result.TotalCardCount);
    }

    [Test]
    public void Result_WithErrors_IsInvalid()
    {
        var result = new DeckValidationResult(
            10,
            new[] { CreateError() });

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual(1, result.ErrorCount);
    }

    [Test]
    public void Result_MultipleErrors_ArePreserved()
    {
        var result = new DeckValidationResult(
            10,
            new[]
            {
                CreateError(),
                CreateError(
                    DeckValidationErrorType.InvalidDeckSize)
            });

        Assert.AreEqual(2, result.ErrorCount);
    }

    [Test]
    public void Result_HasError_RecognizesErrorType()
    {
        var result = new DeckValidationResult(
            10,
            new[] { CreateError() });

        Assert.IsTrue(result.HasError(
            DeckValidationErrorType.InvalidCardQuantity));
    }

    [Test]
    public void Result_HasError_RejectsAbsentType()
    {
        var result = new DeckValidationResult(
            10,
            new[] { CreateError() });

        Assert.IsFalse(result.HasError(
            DeckValidationErrorType.EmptyDeck));
    }

    [Test]
    public void Result_NegativeCardCount_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DeckValidationResult(
                -1,
                Array.Empty<DeckValidationError>()));
    }

    [Test]
    public void Result_NullErrors_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckValidationResult(10, null));
    }

    [Test]
    public void Result_NullErrorEntry_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new DeckValidationResult(
                10,
                new DeckValidationError[] { null }));
    }

    [Test]
    public void Result_SourceChanges_DoNotModifyResult()
    {
        var source = new List<DeckValidationError>
        {
            CreateError()
        };

        var result = new DeckValidationResult(
            10,
            source);

        source.Clear();

        Assert.AreEqual(1, result.ErrorCount);
        Assert.IsFalse(result.IsValid);
    }

    [Test]
    public void Result_Errors_AreReadOnly()
    {
        var result = new DeckValidationResult(
            10,
            new[] { CreateError() });

        var errors =
            (IList<DeckValidationError>)result.Errors;

        Assert.Throws<NotSupportedException>(() =>
            errors.Clear());
    }

    #endregion
}