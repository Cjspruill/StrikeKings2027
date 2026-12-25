using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class DeckCompositionRulesTests
{
    private DeckCompositionRule CreateRule(
        string id = "energy",
        int count = 2)
    {
        return new DeckCompositionRule(
            id,
            CardType.Energy,
            count);
    }

    #region Individual Rule Tests

    [Test]
    public void Rule_PreservesProvidedValues()
    {
        var rule = CreateRule("energy", 3);

        Assert.AreEqual("energy", rule.CardId);
        Assert.AreEqual(CardType.Energy, rule.CardType);
        Assert.AreEqual(3, rule.RequiredCount);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Rule_InvalidCardId_Throws(string id)
    {
        Assert.Throws<ArgumentException>(() =>
            CreateRule(id));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Rule_InvalidQuantity_Throws(int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreateRule(count: count));
    }

    [Test]
    public void Rule_InvalidCardType_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DeckCompositionRule(
                "invalid",
                (CardType)999,
                1));
    }

    #endregion

    #region Collection Validation Tests

    [Test]
    public void Rules_NullCollection_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckCompositionRules(null));
    }

    [Test]
    public void Rules_EmptyCollection_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new DeckCompositionRules(
                Array.Empty<DeckCompositionRule>()));
    }

    [Test]
    public void Rules_NullEntry_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new DeckCompositionRules(
                new DeckCompositionRule[]
                {
                    CreateRule(),
                    null
                }));
    }

    [Test]
    public void Rules_DuplicateCardId_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new DeckCompositionRules(
                new[]
                {
                    CreateRule("energy", 2),
                    CreateRule("energy", 3)
                }));
    }

    [Test]
    public void Rules_QuantityOverflow_Throws()
    {
        Assert.Throws<OverflowException>(() =>
            new DeckCompositionRules(
                new[]
                {
                    CreateRule("first", int.MaxValue),
                    CreateRule("second", 1)
                }));
    }

    #endregion

    #region Composition Tests

    [Test]
    public void Rules_RequiredDeckSize_SumsQuantities()
    {
        var rules = new DeckCompositionRules(
            new[]
            {
                CreateRule("first", 3),
                CreateRule("second", 5),
                CreateRule("third", 2)
            });

        Assert.AreEqual(10, rules.RequiredDeckSize);
    }

    [Test]
    public void Rules_UniqueCardCount_CountsRules()
    {
        var rules = new DeckCompositionRules(
            new[]
            {
                CreateRule("first", 3),
                CreateRule("second", 5)
            });

        Assert.AreEqual(2, rules.UniqueCardCount);
    }

    [Test]
    public void Rules_ContainsCard_RecognizesKnownId()
    {
        var rules = new DeckCompositionRules(
            new[] { CreateRule() });

        Assert.IsTrue(rules.ContainsCard("energy"));
    }

    [Test]
    public void Rules_ContainsCard_RejectsUnknownId()
    {
        var rules = new DeckCompositionRules(
            new[] { CreateRule() });

        Assert.IsFalse(rules.ContainsCard("unknown"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Rules_ContainsCard_RejectsInvalidId(
        string id)
    {
        var rules = new DeckCompositionRules(
            new[] { CreateRule() });

        Assert.IsFalse(rules.ContainsCard(id));
    }

    [Test]
    public void Rules_TryGetRule_ReturnsOriginalRule()
    {
        var original = CreateRule();

        var rules = new DeckCompositionRules(
            new[] { original });

        Assert.IsTrue(
            rules.TryGetRule("energy", out var result));

        Assert.AreSame(original, result);
    }

    [Test]
    public void Rules_TryGetRule_UnknownId_ReturnsFalse()
    {
        var rules = new DeckCompositionRules(
            new[] { CreateRule() });

        Assert.IsFalse(
            rules.TryGetRule("unknown", out var result));

        Assert.IsNull(result);
    }

    [Test]
    public void Rules_GetRequiredCount_ReturnsQuantity()
    {
        var rules = new DeckCompositionRules(
            new[] { CreateRule("energy", 4) });

        Assert.AreEqual(
            4,
            rules.GetRequiredCount("energy"));
    }

    [Test]
    public void Rules_GetRequiredCount_UnknownId_ReturnsZero()
    {
        var rules = new DeckCompositionRules(
            new[] { CreateRule() });

        Assert.AreEqual(
            0,
            rules.GetRequiredCount("unknown"));
    }

    [Test]
    public void Rules_GetRequiredCount_ByType_SumsQuantities()
    {
        var rules = new DeckCompositionRules(
            new[]
            {
                CreateRule("first", 3),
                CreateRule("second", 5)
            });

        Assert.AreEqual(
            8,
            rules.GetRequiredCount(CardType.Energy));
    }

    [Test]
    public void Rules_GetRequiredCount_AbsentType_ReturnsZero()
    {
        var rules = new DeckCompositionRules(
            new[] { CreateRule() });

        Assert.AreEqual(
            0,
            rules.GetRequiredCount((CardType)999));
    }

    [Test]
    public void Rules_CardIds_AreCaseSensitive()
    {
        var rules = new DeckCompositionRules(
            new[] { CreateRule("energy") });

        Assert.IsFalse(rules.ContainsCard("ENERGY"));
    }

    #endregion

    #region Snapshot Tests

    [Test]
    public void Rules_SourceChanges_DoNotModifyRules()
    {
        var source = new List<DeckCompositionRule>
        {
            CreateRule("first", 2)
        };

        var rules = new DeckCompositionRules(source);

        source.Add(CreateRule("second", 5));
        source.Clear();

        Assert.AreEqual(1, rules.UniqueCardCount);
        Assert.AreEqual(2, rules.RequiredDeckSize);
    }

    [Test]
    public void Rules_Collection_IsReadOnly()
    {
        var rules = new DeckCompositionRules(
            new[] { CreateRule() });

        var collection =
            (IList<DeckCompositionRule>)rules.Rules;

        Assert.Throws<NotSupportedException>(() =>
            collection.Clear());
    }

    #endregion
}