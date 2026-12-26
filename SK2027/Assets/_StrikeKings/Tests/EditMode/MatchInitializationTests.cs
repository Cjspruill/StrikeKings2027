using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class MatchInitializationTests
{
    private CardZoneManager zones;

    private FighterData fighterOne;
    private FighterData fighterTwo;

    private CardDatabase database;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchController controller;

    private readonly List<CardData> definitions =
        new List<CardData>();

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        CreateOfficialCatalog();
    }

    [TearDown]
    public void TearDown()
    {
        playerOne?.Dispose();
        playerTwo?.Dispose();

        foreach (CardData definition in definitions)
        {
            UnityEngine.Object.DestroyImmediate(definition);
        }

        definitions.Clear();

        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(database);
    }

    #region Helpers

    private void ConfigureFighter(
        FighterData fighter,
        FighterAbilityType ability)
    {
        var serialized = new SerializedObject(fighter);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private void CreateController(
        int seed = 123,
        FighterAbilityType abilityOne =
            FighterAbilityType.None,
        FighterAbilityType abilityTwo =
            FighterAbilityType.None)
    {
        ConfigureFighter(fighterOne, abilityOne);
        ConfigureFighter(fighterTwo, abilityTwo);

        playerOne = new PlayerState(
            4,
            fighterOne,
            zones,
            new System.Random(100));

        playerTwo = new PlayerState(
            9,
            fighterTwo,
            zones,
            new System.Random(200));

        MatchInputScheme inputScheme =
            Enum.GetValues(typeof(MatchInputScheme))
                .Cast<MatchInputScheme>()
                .First(value => value.ToString() != "None");

        AIDifficulty difficulty =
            Enum.GetValues(typeof(AIDifficulty))
                .Cast<AIDifficulty>()
                .First(value => value.ToString() != "None");

        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            inputScheme,
            difficulty,
            seed,
            database,
            fighterOne,
            fighterTwo);

        controller = new MatchController(
            settings,
            playerOne,
            playerTwo);
    }

    private void CreateOfficialCatalog()
    {
        foreach (DeckCompositionRule rule in
            StrikeKingsDeckManifest.CreateRules().Rules)
        {
            CardData definition;

            switch (rule.CardType)
            {
                case CardType.Attack:
                    definition =
                        ScriptableObject.CreateInstance<AttackCardData>();
                    break;

                case CardType.Energy:
                    definition =
                        ScriptableObject.CreateInstance<EnergyCardData>();
                    break;

                case CardType.Special:
                    definition =
                        ScriptableObject.CreateInstance<SpecialCardData>();
                    break;

                case CardType.NowOrNever:
                    definition =
                        ScriptableObject
                            .CreateInstance<NowOrNeverCardData>();
                    break;

                default:
                    throw new InvalidOperationException(
                        "Unsupported card type.");
            }

            var serialized =
                new SerializedObject(definition);

            serialized.FindProperty("cardId")
                .stringValue = rule.CardId;

            serialized.ApplyModifiedPropertiesWithoutUndo();

            definitions.Add(definition);
        }

        ApplyCatalog(definitions);
    }

    private void ApplyCatalog(
        IReadOnlyList<CardData> cards)
    {
        var serialized =
            new SerializedObject(database);

        var activeCards =
            serialized.FindProperty("activeCards");

        activeCards.arraySize = cards.Count;

        for (int i = 0; i < cards.Count; i++)
        {
            activeCards.GetArrayElementAtIndex(i)
                .objectReferenceValue = cards[i];
        }

        serialized.FindProperty("excludedCards")
            .arraySize = 0;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private void AssertUnstarted()
    {
        Assert.AreEqual(
            MatchStatus.NotStarted,
            controller.Status);

        Assert.AreEqual(
            MatchPhase.None,
            controller.CurrentPhase);

        Assert.IsNull(controller.ActivePlayer);
        Assert.IsNull(controller.Winner);

        Assert.IsFalse(
            controller.IsInitializingMatch);
    }

    private void AssertAborted()
    {
        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);

        Assert.IsTrue(controller.IsTerminal);
        Assert.IsFalse(controller.IsActive);

        Assert.IsNull(controller.ActivePlayer);
        Assert.IsNull(controller.Winner);

        Assert.IsFalse(
            controller.IsInitializingMatch);
    }

    #endregion

    #region Successful Initialization

    [Test]
    public void Initialize_ValidCatalog_InitializesBothPlayers()
    {
        CreateController();

        var result = controller.InitializeMatch();

        Assert.IsTrue(result.Success);

        Assert.IsTrue(result.PlayerOneDeckResult.Success);
        Assert.IsTrue(result.PlayerTwoDeckResult.Success);

        Assert.IsTrue(result.PlayerOneHandResult.Success);
        Assert.IsTrue(result.PlayerTwoHandResult.Success);

        Assert.AreEqual(
            250,
            zones.RegisteredCardCount);

        foreach (PlayerState player in new[]
        {
            playerOne,
            playerTwo
        })
        {
            Assert.AreEqual(125, player.DeckCount + player.HandCount);
            Assert.AreEqual(120, player.DeckCount);
            Assert.AreEqual(5, player.HandCount);
            Assert.AreEqual(0, player.DiscardCount);
            Assert.AreEqual(0, player.Energy.AvailableEnergy);

            Assert.IsTrue(
                player.Cards.IsStartingHandInitialized);
        }

        Assert.AreEqual(
            MatchStatus.Active,
            controller.Status);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);

        Assert.AreEqual(1, controller.TurnNumber);
        Assert.AreEqual(1, controller.RoundNumber);

        Assert.IsFalse(controller.IsInitializingMatch);
    }

    [Test]
    public void Initialize_CardIdsAreUniqueAcrossBothPlayers()
    {
        CreateController();

        Assert.IsTrue(controller.InitializeMatch().Success);

        var cards = new List<CardInstance>();

        foreach (PlayerState player in new[]
        {
            playerOne,
            playerTwo
        })
        {
            cards.AddRange(
                player.GetCardsInZone(CardZone.DrawPile));

            cards.AddRange(
                player.GetCardsInZone(CardZone.Hand));
        }

        Assert.AreEqual(250, cards.Count);

        Assert.AreEqual(
            250,
            cards.Select(card => card.InstanceId)
                .Distinct()
                .Count());

        CollectionAssert.AreEqual(
            Enumerable.Range(1, 250),
            cards.Select(card => card.InstanceId)
                .OrderBy(id => id));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(123)]
    [TestCase(456)]
    public void Initialize_OpeningPlayerUsesMatchSeed(int seed)
    {
        CreateController(seed);

        int expectedPlayerId =
            new System.Random(seed).Next(0, 2) == 0
                ? playerOne.PlayerId
                : playerTwo.PlayerId;

        var result = controller.InitializeMatch();

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            expectedPlayerId,
            result.OpeningPlayerId);

        Assert.AreEqual(
            expectedPlayerId,
            controller.ActivePlayer.PlayerId);

        Assert.AreEqual(
            expectedPlayerId,
            controller.OpeningPlayer.PlayerId);
    }

    [Test]
    public void Initialize_DoesNotResolveOpeningTurnDraw()
    {
        CreateController();

        Assert.IsTrue(controller.InitializeMatch().Success);

        Assert.IsFalse(
            controller.TurnManager.IsCurrentTurnInitialized);

        Assert.AreEqual(
            -1,
            playerOne.CardOperations.LastResolvedTurnNumber);

        Assert.AreEqual(
            -1,
            playerTwo.CardOperations.LastResolvedTurnNumber);

        Assert.AreEqual(5, playerOne.HandCount);
        Assert.AreEqual(5, playerTwo.HandCount);
    }

    [TestCase(FighterAbilityType.AdditionalTurnDraw)]
    [TestCase(FighterAbilityType.IncreasedHandLimit)]
    public void Initialize_FighterAbilities_DoNotChangeStartingHand(
        FighterAbilityType ability)
    {
        CreateController(abilityOne: ability);

        Assert.IsTrue(controller.InitializeMatch().Success);

        Assert.AreEqual(5, playerOne.HandCount);
        Assert.AreEqual(5, playerTwo.HandCount);
    }

    #endregion

    #region Invalid Context

    [Test]
    public void Initialize_DuplicateInitialization_IsRejected()
    {
        CreateController();

        Assert.IsTrue(controller.InitializeMatch().Success);

        var duplicate = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidContext,
            duplicate.Outcome);

        Assert.AreEqual(250, zones.RegisteredCardCount);
        Assert.AreEqual(5, playerOne.HandCount);
        Assert.AreEqual(5, playerTwo.HandCount);
    }

    [Test]
    public void Initialize_AlreadyInitializing_IsRejected()
    {
        CreateController();

        Assert.IsTrue(
            controller.Match.TryBeginInitialization());

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidContext,
            result.Outcome);

        Assert.AreEqual(0, zones.RegisteredCardCount);
    }

    [Test]
    public void Initialize_AbortedMatch_IsRejected()
    {
        CreateController();

        Assert.IsTrue(
            controller.Match.TryBeginInitialization());

        Assert.IsTrue(
            controller.Match.TryAbortMatch());

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidContext,
            result.Outcome);

        AssertAborted();
    }

    #endregion

    #region Starting State Validation

    [TestCase(4)]
    [TestCase(9)]
    [TestCase(99)]
    public void Initialize_PreexistingCards_AreRejected(
        int ownerId)
    {
        CreateController();

        zones.RegisterCard(
            new CardInstance(
                1,
                ownerId,
                definitions[0]),
            CardZone.DrawPile);

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidStartingState,
            result.Outcome);

        Assert.AreEqual(1, zones.RegisteredCardCount);

        AssertUnstarted();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Initialize_PreinitializedHand_IsRejected(
        bool firstPlayer)
    {
        CreateController();

        PlayerState player =
            firstPlayer ? playerOne : playerTwo;

        player.Cards.MarkStartingHandInitialized();

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidStartingState,
            result.Outcome);

        Assert.AreEqual(0, zones.RegisteredCardCount);

        AssertUnstarted();
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void Initialize_DisposedParticipantSystem_IsRejected(
        int disposition)
    {
        CreateController();

        switch (disposition)
        {
            case 0:
                playerOne.Dispose();
                break;

            case 1:
                playerTwo.Dispose();
                break;

            case 2:
                playerOne.Cards.Dispose();
                break;

            case 3:
                playerTwo.Cards.Deck.Dispose();
                break;
        }

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidStartingState,
            result.Outcome);

        Assert.AreEqual(0, zones.RegisteredCardCount);

        AssertUnstarted();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Initialize_DamagedParticipant_IsRejected(
        bool firstPlayer)
    {
        CreateController();

        PlayerState player =
            firstPlayer ? playerOne : playerTwo;

        player.Durability.ApplyDamage(1);

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidStartingState,
            result.Outcome);

        AssertUnstarted();
    }

    #endregion

    #region Catalog Validation

    [Test]
    public void Initialize_MissingCatalogCard_CanRetryAfterRepair()
    {
        ApplyCatalog(
            definitions.Skip(1).ToArray());

        CreateController();

        var rejected =
            controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidCatalog,
            rejected.Outcome);

        Assert.IsNotEmpty(rejected.ErrorMessage);

        Assert.AreEqual(0, zones.RegisteredCardCount);

        AssertUnstarted();

        ApplyCatalog(definitions);

        var retry = controller.InitializeMatch();

        Assert.IsTrue(retry.Success);
        Assert.AreEqual(250, zones.RegisteredCardCount);
    }

    [Test]
    public void Initialize_DuplicateCatalogId_IsRejected()
    {
        ApplyCatalog(
            definitions.Concat(
                new[] { definitions[0] }).ToArray());

        CreateController();

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidCatalog,
            result.Outcome);

        Assert.AreEqual(0, zones.RegisteredCardCount);

        AssertUnstarted();
    }

    #endregion

    #region Transaction Boundaries

    [Test]
    public void Initialize_ReentrantInitialization_IsRejected()
    {
        CreateController();

        MatchInitializationResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            if (nested == null)
            {
                nested = controller.InitializeMatch();
            }
        };

        var result = controller.InitializeMatch();

        Assert.IsTrue(result.Success);
        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchInitializationOutcome.InitializationInProgress,
            nested.Outcome);

        Assert.AreEqual(250, zones.RegisteredCardCount);
    }

    [Test]
    public void Initialize_SecondDeckFailure_AbortsMatch()
    {
        CreateController();

        zones.OnTransactionCommitted += changes =>
        {
            if (zones.RegisteredCardCount == 125)
            {
                playerTwo.Dispose();
            }
        };

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.DeckInitializationFailed,
            result.Outcome);

        Assert.IsTrue(result.PlayerOneDeckResult.Success);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome.PlayerDisposed,
            result.PlayerTwoDeckResult.Outcome);

        Assert.IsNull(result.PlayerOneHandResult);
        Assert.IsNull(result.PlayerTwoHandResult);

        Assert.AreEqual(125, zones.RegisteredCardCount);

        AssertAborted();
    }

    [Test]
    public void Initialize_StartingHandFailure_AbortsMatch()
    {
        CreateController();

        zones.OnTransactionCommitted += changes =>
        {
            if (zones.RegisteredCardCount == 250)
            {
                playerOne.Dispose();
            }
        };

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome
                .StartingHandInitializationFailed,
            result.Outcome);

        Assert.IsTrue(result.PlayerOneDeckResult.Success);
        Assert.IsTrue(result.PlayerTwoDeckResult.Success);

        Assert.AreEqual(
            StartingHandInitializationOutcome.PlayerDisposed,
            result.PlayerOneHandResult.Outcome);

        AssertAborted();
    }

    [Test]
    public void Initialize_NeverActivatesBeforeTransactionsFinish()
    {
        CreateController();

        bool observedActiveMatch = false;
        int notifications = 0;

        zones.OnTransactionCommitted += changes =>
        {
            notifications++;

            if (controller.IsActive ||
                controller.ActivePlayer != null)
            {
                observedActiveMatch = true;
            }
        };

        var result = controller.InitializeMatch();

        Assert.IsTrue(result.Success);
        Assert.Greater(notifications, 0);

        Assert.IsFalse(observedActiveMatch);
        Assert.IsTrue(controller.IsActive);
    }

    [Test]
    public void Initialize_InterruptedInitialization_StopsStartup()
    {
        CreateController();

        zones.OnTransactionCommitted += changes =>
        {
            if (zones.RegisteredCardCount == 125)
            {
                controller.Match.TryAbortMatch();
            }
        };

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InitializationInterrupted,
            result.Outcome);

        Assert.IsNull(result.PlayerTwoDeckResult);

        Assert.AreEqual(125, zones.RegisteredCardCount);

        AssertAborted();
    }

    #endregion
}