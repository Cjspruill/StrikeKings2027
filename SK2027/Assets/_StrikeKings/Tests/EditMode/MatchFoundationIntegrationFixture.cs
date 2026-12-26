using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public abstract class MatchFoundationIntegrationFixture
{
    protected static readonly string[] FighterNames =
    {
        "Abraxas",
        "Bones",
        "Creature",
        "Cyrus",
        "Gigatross",
        "Greg",
        "Neteru",
        "Titan"
    };

    protected CardDatabase Database { get; private set; }

    protected DeckCompositionRules DeckRules
    {
        get;
        private set;
    }

    protected readonly List<CardData> CatalogDefinitions =
        new List<CardData>();

    private readonly List<CardData> createdDefinitions =
        new List<CardData>();

    private readonly List<MatchController> controllers =
        new List<MatchController>();

    [SetUp]
    public void BuildIntegrationFixture()
    {
        Database =
            ScriptableObject.CreateInstance<CardDatabase>();

        DeckRules =
            StrikeKingsDeckManifest.CreateRules();

        foreach (DeckCompositionRule rule in DeckRules.Rules)
        {
            CardData definition = CreateDefinition(
                rule.CardType,
                rule.CardId);

            CatalogDefinitions.Add(definition);
        }

        ApplyCatalog(CatalogDefinitions);
    }

    [TearDown]
    public void DestroyIntegrationFixture()
    {
        for (int i = controllers.Count - 1; i >= 0; i--)
        {
            controllers[i].Dispose();
        }

        controllers.Clear();

        foreach (CardData definition in createdDefinitions)
        {
            UnityEngine.Object.DestroyImmediate(definition);
        }

        createdDefinitions.Clear();
        CatalogDefinitions.Clear();

        UnityEngine.Object.DestroyImmediate(Database);
    }

    protected FighterData LoadFighter(string fighterName)
    {
        string path =
            $"Assets/_StrikeKings/Data/Fighters/" +
            $"Fighter_{fighterName}.asset";

        FighterData fighter =
            AssetDatabase.LoadAssetAtPath<FighterData>(path);

        Assert.IsNotNull(
            fighter,
            $"Unable to load fighter asset: {path}");

        return fighter;
    }

    protected CardData CreateDefinition(
        CardType cardType,
        string cardId)
    {
        CardData definition;

        switch (cardType)
        {
            case CardType.Attack:
                definition = ScriptableObject
                    .CreateInstance<AttackCardData>();
                break;

            case CardType.Energy:
                definition = ScriptableObject
                    .CreateInstance<EnergyCardData>();
                break;

            case CardType.Special:
                definition = ScriptableObject
                    .CreateInstance<SpecialCardData>();
                break;

            case CardType.NowOrNever:
                definition = ScriptableObject
                    .CreateInstance<NowOrNeverCardData>();
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(cardType));
        }

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("cardId")
            .stringValue = cardId;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        createdDefinitions.Add(definition);

        return definition;
    }

    protected void ApplyCatalog(
        IReadOnlyList<CardData> definitions)
    {
        var serialized =
            new SerializedObject(Database);

        SerializedProperty activeCards =
            serialized.FindProperty("activeCards");

        activeCards.arraySize = definitions.Count;

        for (int i = 0; i < definitions.Count; i++)
        {
            activeCards.GetArrayElementAtIndex(i)
                .objectReferenceValue = definitions[i];
        }

        serialized.FindProperty("excludedCards")
            .arraySize = 0;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    protected MatchSettings CreateSettings(
        string fighterOne,
        string fighterTwo,
        MatchMode mode,
        int seed)
    {
        FighterData first = LoadFighter(fighterOne);
        FighterData second = LoadFighter(fighterTwo);

        var inputSchemes =
            Enum.GetValues(typeof(MatchInputScheme))
                .Cast<MatchInputScheme>()
                .Where(value => value.ToString() != "None");

        var difficulties =
            Enum.GetValues(typeof(AIDifficulty))
                .Cast<AIDifficulty>()
                .Where(value =>
                    mode != MatchMode.PlayerVsAI ||
                    value.ToString() != "None")
                .OrderBy(value =>
                    value.ToString() == "None" ? 0 : 1);

        ArgumentException lastRejection = null;

        // Select an accepted input configuration.
        // Input compatibility itself is covered by the
        // existing MatchSettings unit tests.
        foreach (MatchInputScheme inputScheme in inputSchemes)
        {
            foreach (AIDifficulty difficulty in difficulties)
            {
                try
                {
                    return new MatchSettings(
                        mode,
                        inputScheme,
                        difficulty,
                        seed,
                        Database,
                        first,
                        second);
                }
                catch (ArgumentException exception)
                {
                    lastRejection = exception;
                }
            }
        }

        throw new InvalidOperationException(
            $"No valid configuration found for {mode}.",
            lastRejection);
    }

    protected MatchController CreateMatch(
        string fighterOne = "Abraxas",
        string fighterTwo = "Bones",
        MatchMode mode = MatchMode.PlayerVsAI,
        int seed = 123)
    {
        MatchSettings settings = CreateSettings(
            fighterOne,
            fighterTwo,
            mode,
            seed);

        MatchController controller =
            MatchController.Create(settings);

        controllers.Add(controller);

        return controller;
    }

    protected MatchController StartMatch(
        string fighterOne = "Abraxas",
        string fighterTwo = "Bones",
        MatchMode mode = MatchMode.PlayerVsAI,
        int seed = 123)
    {
        MatchController controller = CreateMatch(
            fighterOne,
            fighterTwo,
            mode,
            seed);

        MatchInitializationResult result =
            controller.InitializeMatch();

        Assert.IsTrue(
            result.Success,
            result.ErrorMessage);

        return controller;
    }

    protected IReadOnlyList<CardInstance> GetOwnedCards(
        PlayerState player)
    {
        var cards = new List<CardInstance>();

        foreach (CardZone zone in
            Enum.GetValues(typeof(CardZone)))
        {
            if (zone == CardZone.None)
                continue;

            cards.AddRange(
                player.GetCardsInZone(zone));
        }

        return cards.AsReadOnly();
    }

    protected int[] GetOrderedDeckIds(PlayerState player)
    {
        return player.Cards.Deck.GetOrderedCards()
            .Select(card => card.InstanceId)
            .ToArray();
    }

    protected int[] GetHandIds(PlayerState player)
    {
        return player.GetCardsInZone(CardZone.Hand)
            .Select(card => card.InstanceId)
            .OrderBy(id => id)
            .ToArray();
    }

    protected void AssertManifestComposition(
        PlayerState player)
    {
        IReadOnlyList<CardInstance> cards =
            GetOwnedCards(player);

        Assert.AreEqual(125, cards.Count);

        Assert.AreEqual(
            66,
            cards.Count(card =>
                card.CardType == CardType.Attack));

        Assert.AreEqual(
            40,
            cards.Count(card =>
                card.CardType == CardType.Energy));

        Assert.AreEqual(
            14,
            cards.Count(card =>
                card.CardType == CardType.Special));

        Assert.AreEqual(
            5,
            cards.Count(card =>
                card.CardType == CardType.NowOrNever));

        Assert.AreEqual(
            46,
            cards.Select(card => card.CardId)
                .Distinct()
                .Count());

        foreach (DeckCompositionRule rule in DeckRules.Rules)
        {
            Assert.AreEqual(
                rule.RequiredCount,
                cards.Count(card =>
                    card.CardId == rule.CardId),
                $"Incorrect quantity for {rule.CardId}");
        }

        foreach (CardInstance card in cards)
        {
            Assert.AreEqual(
                player.PlayerId,
                card.OwnerId);

            Assert.AreSame(
                Database.GetCard(card.CardId),
                card.Definition);
        }
    }

    protected void AssertCardRegistryIntegrity(
        MatchController controller)
    {
        var allCards =
            GetOwnedCards(controller.PlayerOne)
                .Concat(GetOwnedCards(controller.PlayerTwo))
                .ToArray();

        Assert.AreEqual(250, allCards.Length);

        Assert.AreEqual(
            250,
            controller.ZoneManager.RegisteredCardCount);

        Assert.AreEqual(
            250,
            allCards.Select(card => card.InstanceId)
                .Distinct()
                .Count());

        CollectionAssert.AreEqual(
            Enumerable.Range(1, 250),
            allCards.Select(card => card.InstanceId)
                .OrderBy(id => id));

        foreach (CardInstance card in allCards)
        {
            Assert.IsTrue(
                controller.ZoneManager.IsRegistered(
                    card.InstanceId));

            Assert.AreSame(
                card,
                controller.ZoneManager.GetCard(
                    card.InstanceId));
        }
    }
}