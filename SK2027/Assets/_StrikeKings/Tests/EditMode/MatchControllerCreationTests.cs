using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class MatchControllerCreationTests
{
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private CardDatabase database;

    private readonly List<CardData> definitions =
        new List<CardData>();

    [SetUp]
    public void SetUp()
    {
        fighterOne = CreateFighter(55);
        fighterTwo = CreateFighter(60);

        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        CreateOfficialCatalog();
    }

    [TearDown]
    public void TearDown()
    {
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

    private FighterData CreateFighter(int durability)
    {
        var fighter =
            ScriptableObject.CreateInstance<FighterData>();

        var serialized =
            new SerializedObject(fighter);

        serialized.FindProperty("startingDurability")
            .intValue = durability;

        serialized.FindProperty("abilityType")
            .intValue = (int)FighterAbilityType.None;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return fighter;
    }

    private MatchSettings CreateSettings(int seed = 123)
    {
        MatchInputScheme inputScheme =
            Enum.GetValues(typeof(MatchInputScheme))
                .Cast<MatchInputScheme>()
                .First(value => value.ToString() != "None");

        AIDifficulty difficulty =
            Enum.GetValues(typeof(AIDifficulty))
                .Cast<AIDifficulty>()
                .First(value => value.ToString() != "None");

        return new MatchSettings(
            MatchMode.PlayerVsAI,
            inputScheme,
            difficulty,
            seed,
            database,
            fighterOne,
            fighterTwo);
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

        var databaseSerialized =
            new SerializedObject(database);

        var activeCards =
            databaseSerialized.FindProperty("activeCards");

        activeCards.arraySize = definitions.Count;

        for (int i = 0; i < definitions.Count; i++)
        {
            activeCards.GetArrayElementAtIndex(i)
                .objectReferenceValue = definitions[i];
        }

        databaseSerialized.FindProperty("excludedCards")
            .arraySize = 0;

        databaseSerialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private string[] GetDeckOrder(PlayerState player)
    {
        return player.Cards.Deck.GetOrderedCards()
            .Select(card => card.CardId)
            .ToArray();
    }

    private string[] GetStartingHandOrder(
        StartingHandInitializationResult result)
    {
        return result.DrawnCards
            .Select(card => card.CardId)
            .ToArray();
    }

    private void EnterAttack(MatchController controller)
    {
        Assert.IsTrue(
            controller.InitializeMatch().Success);

        int playerId =
            controller.ActivePlayer.PlayerId;

        Assert.IsTrue(
            controller.PhaseManager
                .ResolveBeginDraw(playerId).Success);

        Assert.IsTrue(
            controller.PhaseManager
                .TryCompleteEnergyPhase(playerId));
    }

    #endregion

    #region Match Creation

    [Test]
    public void Create_NullSettings_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            MatchController.Create(null));
    }

    [Test]
    public void Create_ConstructsCorrectParticipants()
    {
        var settings = CreateSettings();

        using var controller =
            MatchController.Create(settings);

        Assert.AreSame(settings, controller.Settings);

        Assert.AreEqual(
            MatchController.DefaultPlayerOneId,
            controller.PlayerOne.PlayerId);

        Assert.AreEqual(
            MatchController.DefaultPlayerTwoId,
            controller.PlayerTwo.PlayerId);

        Assert.AreSame(
            fighterOne,
            controller.PlayerOne.Fighter.Definition);

        Assert.AreSame(
            fighterTwo,
            controller.PlayerTwo.Fighter.Definition);

        Assert.AreSame(
            controller.ZoneManager,
            controller.PlayerOne.ZoneManager);

        Assert.AreSame(
            controller.ZoneManager,
            controller.PlayerTwo.ZoneManager);

        Assert.AreEqual(
            55,
            controller.PlayerOne.Durability.CurrentDurability);

        Assert.AreEqual(
            60,
            controller.PlayerTwo.Durability.CurrentDurability);

        Assert.IsTrue(controller.OwnsParticipants);
        Assert.IsFalse(controller.IsDisposed);
    }

    [Test]
    public void Create_DoesNotInitializeOrStartMatch()
    {
        using var controller =
            MatchController.Create(CreateSettings());

        Assert.AreEqual(
            MatchStatus.NotStarted,
            controller.Status);

        Assert.AreEqual(
            MatchPhase.None,
            controller.CurrentPhase);

        Assert.AreEqual(
            0,
            controller.ZoneManager.RegisteredCardCount);

        Assert.IsNull(controller.ActivePlayer);

        Assert.IsFalse(
            controller.PlayerOne.Cards.IsStartingHandInitialized);

        Assert.IsFalse(
            controller.PlayerTwo.Cards.IsStartingHandInitialized);
    }

    [Test]
    public void Create_SameSettings_CreatesIndependentRuntime()
    {
        var settings = CreateSettings();

        using var first =
            MatchController.Create(settings);

        using var second =
            MatchController.Create(settings);

        Assert.AreNotSame(first.Match, second.Match);

        Assert.AreNotSame(
            first.ZoneManager,
            second.ZoneManager);

        Assert.AreNotSame(
            first.PlayerOne,
            second.PlayerOne);

        Assert.AreNotSame(
            first.PlayerTwo,
            second.PlayerTwo);

        Assert.IsTrue(first.InitializeMatch().Success);

        Assert.AreEqual(
            250,
            first.ZoneManager.RegisteredCardCount);

        Assert.AreEqual(
            0,
            second.ZoneManager.RegisteredCardCount);

        Assert.AreEqual(
            MatchStatus.NotStarted,
            second.Status);
    }

    #endregion

    #region Deterministic Randomness

    [TestCase(0)]
    [TestCase(123)]
    [TestCase(456)]
    public void SameSeed_ReproducesOpeningPlayerAndDecks(
        int seed)
    {
        using var first =
            MatchController.Create(CreateSettings(seed));

        using var second =
            MatchController.Create(CreateSettings(seed));

        var firstResult = first.InitializeMatch();
        var secondResult = second.InitializeMatch();

        Assert.IsTrue(firstResult.Success);
        Assert.IsTrue(secondResult.Success);

        Assert.AreEqual(
            firstResult.OpeningPlayerId,
            secondResult.OpeningPlayerId);

        int expectedOpeningPlayer =
            new System.Random(seed).Next(0, 2) == 0
                ? first.PlayerOne.PlayerId
                : first.PlayerTwo.PlayerId;

        Assert.AreEqual(
            expectedOpeningPlayer,
            firstResult.OpeningPlayerId);

        CollectionAssert.AreEqual(
            GetDeckOrder(first.PlayerOne),
            GetDeckOrder(second.PlayerOne));

        CollectionAssert.AreEqual(
            GetDeckOrder(first.PlayerTwo),
            GetDeckOrder(second.PlayerTwo));

        CollectionAssert.AreEqual(
            GetStartingHandOrder(firstResult.PlayerOneHandResult),
            GetStartingHandOrder(secondResult.PlayerOneHandResult));

        CollectionAssert.AreEqual(
            GetStartingHandOrder(firstResult.PlayerTwoHandResult),
            GetStartingHandOrder(secondResult.PlayerTwoHandResult));
    }

    [Test]
    public void DifferentSeeds_ProduceDifferentDeckOrders()
    {
        using var first =
            MatchController.Create(CreateSettings(123));

        using var second =
            MatchController.Create(CreateSettings(456));

        Assert.IsTrue(first.InitializeMatch().Success);
        Assert.IsTrue(second.InitializeMatch().Success);

        Assert.IsFalse(
            GetDeckOrder(first.PlayerOne)
                .SequenceEqual(GetDeckOrder(second.PlayerOne)));

        Assert.IsFalse(
            GetDeckOrder(first.PlayerTwo)
                .SequenceEqual(GetDeckOrder(second.PlayerTwo)));
    }

    [Test]
    public void PlayerShuffleStreams_AreIndependent()
    {
        using var first =
            MatchController.Create(CreateSettings(123));

        using var second =
            MatchController.Create(CreateSettings(123));

        Assert.IsTrue(first.InitializeMatch().Success);
        Assert.IsTrue(second.InitializeMatch().Success);

        first.PlayerOne.Cards.Deck.Shuffle();

        first.PlayerTwo.Cards.Deck.Shuffle();
        second.PlayerTwo.Cards.Deck.Shuffle();

        CollectionAssert.AreEqual(
            GetDeckOrder(first.PlayerTwo),
            GetDeckOrder(second.PlayerTwo));
    }

    [Test]
    public void PlayersWithinMatch_HaveDifferentDeckOrders()
    {
        using var controller =
            MatchController.Create(CreateSettings());

        Assert.IsTrue(
            controller.InitializeMatch().Success);

        Assert.IsFalse(
            GetDeckOrder(controller.PlayerOne)
                .SequenceEqual(
                    GetDeckOrder(controller.PlayerTwo)));
    }

    #endregion

    #region Owned Participant Disposal

    [Test]
    public void Dispose_BeforeStartup_DisposesOwnedPlayers()
    {
        using var controller =
            MatchController.Create(CreateSettings());

        controller.Dispose();

        Assert.IsTrue(controller.IsDisposed);

        Assert.IsTrue(controller.PlayerOne.IsDisposed);
        Assert.IsTrue(controller.PlayerTwo.IsDisposed);

        Assert.AreEqual(
            MatchStatus.NotStarted,
            controller.Status);
    }

    [Test]
    public void Dispose_ActiveMatch_AbortsAndDisposesPlayers()
    {
        using var controller =
            MatchController.Create(CreateSettings());

        Assert.IsTrue(controller.InitializeMatch().Success);

        controller.Dispose();

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);

        Assert.IsTrue(controller.IsTerminal);
        Assert.IsTrue(controller.IsDisposed);

        Assert.IsTrue(controller.PlayerOne.IsDisposed);
        Assert.IsTrue(controller.PlayerTwo.IsDisposed);

        Assert.IsNull(controller.Winner);
    }

    [Test]
    public void Dispose_CompletedMatch_PreservesVictory()
    {
        using var controller =
            MatchController.Create(CreateSettings());

        EnterAttack(controller);

        PlayerState winner = controller.ActivePlayer;

        PlayerState loser =
            controller.Match.GetOpponent(winner.PlayerId);

        var damage =
            loser.ResourceResolver.TryApplyDamage(
                loser.Durability.CurrentDurability);

        Assert.IsTrue(
            controller.VictoryResolver
                .ResolveResourceVictory(loser, damage).Success);

        controller.Dispose();

        Assert.AreEqual(
            MatchStatus.Completed,
            controller.Status);

        Assert.AreSame(winner, controller.Winner);

        Assert.AreEqual(
            VictoryReason.DurabilityDepleted,
            controller.VictoryReason);

        Assert.IsTrue(controller.IsDisposed);

        Assert.IsTrue(controller.PlayerOne.IsDisposed);
        Assert.IsTrue(controller.PlayerTwo.IsDisposed);
    }

    [Test]
    public void Dispose_AbortedMatch_PreservesStatus()
    {
        using var controller =
            MatchController.Create(CreateSettings());

        Assert.IsTrue(controller.InitializeMatch().Success);

        Assert.IsTrue(controller.Match.TryAbortMatch());

        controller.Dispose();

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);

        Assert.IsTrue(controller.IsDisposed);
        Assert.IsNull(controller.Winner);
    }

    [Test]
    public void Dispose_MultipleCalls_AreSafe()
    {
        using var controller =
            MatchController.Create(CreateSettings());

        Assert.DoesNotThrow(() =>
        {
            controller.Dispose();
            controller.Dispose();
            controller.Dispose();
        });

        Assert.IsTrue(controller.IsDisposed);
    }

    #endregion

    #region Borrowed Participant Disposal

    [Test]
    public void Dispose_BorrowedParticipants_AreNotDisposed()
    {
        var zones = new CardZoneManager();

        using var playerOne = new PlayerState(
            4,
            fighterOne,
            zones,
            new System.Random(100));

        using var playerTwo = new PlayerState(
            9,
            fighterTwo,
            zones,
            new System.Random(200));

        using var controller = new MatchController(
            CreateSettings(),
            playerOne,
            playerTwo);

        Assert.IsFalse(controller.OwnsParticipants);

        controller.Dispose();

        Assert.IsTrue(controller.IsDisposed);

        Assert.IsFalse(playerOne.IsDisposed);
        Assert.IsFalse(playerTwo.IsDisposed);
    }

    [Test]
    public void Dispose_ActiveBorrowedMatch_AbortsWithoutDisposingPlayers()
    {
        var zones = new CardZoneManager();

        using var playerOne = new PlayerState(
            4,
            fighterOne,
            zones,
            new System.Random(100));

        using var playerTwo = new PlayerState(
            9,
            fighterTwo,
            zones,
            new System.Random(200));

        using var controller = new MatchController(
            CreateSettings(),
            playerOne,
            playerTwo);

        Assert.IsTrue(controller.InitializeMatch().Success);

        controller.Dispose();

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);

        Assert.IsFalse(playerOne.IsDisposed);
        Assert.IsFalse(playerTwo.IsDisposed);
    }

    #endregion

    #region Disposal Boundaries

    [Test]
    public void Dispose_DuringResolution_IsRejected()
    {
        using var controller =
            MatchController.Create(CreateSettings());

        Assert.IsTrue(controller.InitializeMatch().Success);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        try
        {
            Assert.Throws<InvalidOperationException>(() =>
                controller.Dispose());

            Assert.IsFalse(controller.IsDisposed);
            Assert.IsTrue(controller.IsActive);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }

        controller.Dispose();

        Assert.IsTrue(controller.IsDisposed);
    }

    [Test]
    public void Dispose_DuringInitialization_IsRejected()
    {
        using var controller =
            MatchController.Create(CreateSettings());

        bool disposalRejected = false;

        controller.ZoneManager.OnTransactionCommitted += changes =>
        {
            try
            {
                controller.Dispose();
            }
            catch (InvalidOperationException)
            {
                disposalRejected = true;
            }
        };

        var result = controller.InitializeMatch();

        Assert.IsTrue(result.Success);

        Assert.IsTrue(disposalRejected);

        Assert.IsFalse(controller.IsDisposed);

        Assert.IsFalse(controller.PlayerOne.IsDisposed);
        Assert.IsFalse(controller.PlayerTwo.IsDisposed);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DisposedController_CannotInitialize(
        bool ownsParticipants)
    {
        var zones = new CardZoneManager();

        using var playerOne = new PlayerState(
            4,
            fighterOne,
            zones,
            new System.Random(100));

        using var playerTwo = new PlayerState(
            9,
            fighterTwo,
            zones,
            new System.Random(200));

        using var controller = ownsParticipants
            ? MatchController.Create(CreateSettings())
            : new MatchController(
                CreateSettings(),
                playerOne,
                playerTwo);

        controller.Dispose();

        var result = controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidContext,
            result.Outcome);

        Assert.AreEqual(
            0,
            controller.ZoneManager.RegisteredCardCount);
    }

    [Test]
    public void Dispose_DoesNotAffectSeparateMatch()
    {
        using var first =
            MatchController.Create(CreateSettings());

        using var second =
            MatchController.Create(CreateSettings());

        Assert.IsTrue(first.InitializeMatch().Success);
        Assert.IsTrue(second.InitializeMatch().Success);

        first.Dispose();

        Assert.IsTrue(first.IsDisposed);

        Assert.IsFalse(second.IsDisposed);
        Assert.IsTrue(second.IsActive);

        Assert.IsFalse(second.PlayerOne.IsDisposed);
        Assert.IsFalse(second.PlayerTwo.IsDisposed);

        Assert.IsTrue(
            second.PhaseManager.ResolveBeginDraw(
                second.ActivePlayer.PlayerId).Success);
    }

    #endregion
}