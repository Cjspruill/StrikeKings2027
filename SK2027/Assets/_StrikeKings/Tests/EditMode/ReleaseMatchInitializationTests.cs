using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

public sealed class ReleaseMatchInitializationTests
{
    private const string Folder = "Assets/_StrikeKings/Data/ReleaseCatalog";

    private static ReleaseMatchContent LoadContent()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(Folder + "/ReleaseMatchContent.asset");
        Assert.That(content, Is.Not.Null);
        return content;
    }

    private static MatchController Create(ReleaseMatchContent content, int seed = 123)
        => content.CreateController(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
            AIDifficulty.Easy, seed, "fighter_abraxas", "fighter_bones");

    private static int[] DeckIds(PlayerState player)
        => player.Cards.Deck.GetOrderedCards().Select(card => card.InstanceId).ToArray();

    private static int[] HandIds(PlayerState player)
        => player.GetCardsInZone(CardZone.Hand).Select(card => card.InstanceId).ToArray();

    private static void AssertPlayer(MatchController controller, PlayerState player, FighterData fighter)
    {
        Assert.That(player.Fighter.Definition, Is.SameAs(fighter));
        Assert.That(player.IsActive, Is.True);
        Assert.That(player.Durability.CurrentDurability, Is.EqualTo(fighter.StartingDurability));
        Assert.That(player.Durability.MaxDurability, Is.EqualTo(fighter.MaxDurability));
        Assert.That(player.Energy.AvailableEnergy, Is.Zero);
        Assert.That(player.HandCount, Is.EqualTo(5));
        Assert.That(player.DeckCount, Is.EqualTo(120));
        Assert.That(player.DiscardCount, Is.Zero);
        var cards = Enum.GetValues(typeof(CardZone)).Cast<CardZone>()
            .Where(zone => zone != CardZone.None)
            .SelectMany(zone => player.GetCardsInZone(zone)).ToArray();
        Assert.That(cards.Length, Is.EqualTo(125));
        Assert.That(cards.Select(card => card.InstanceId).Distinct().Count(), Is.EqualTo(125));
        foreach (var rule in StrikeKingsDeckManifest.CreateRules().Rules)
            Assert.That(cards.Count(card => card.CardId == rule.CardId),
                Is.EqualTo(rule.RequiredCount), rule.CardId);
        foreach (var card in cards)
        {
            Assert.That(card.OwnerId, Is.EqualTo(player.PlayerId));
            Assert.That(card.Definition, Is.SameAs(controller.Settings.CardDatabase.GetCard(card.CardId)));
            Assert.That(controller.ZoneManager.GetCard(card.InstanceId), Is.SameAs(card));
        }
    }

    [Test]
    public void ContentAsset_ReferencesExactReleaseCatalogsAndFighters()
    {
        var content = LoadContent();
        Assert.That(content.CardDatabase, Is.SameAs(AssetDatabase.LoadAssetAtPath<CardDatabase>(
            Folder + "/ReleaseCardDatabase.asset")));
        Assert.That(content.EffectCatalog, Is.SameAs(AssetDatabase.LoadAssetAtPath<EffectDefinitionCatalog>(
            Folder + "/Effects/ReleaseEffectDefinitionCatalog.asset")));
        Assert.That(content.Fighters.Count, Is.EqualTo(8));
        Assert.That(content.Fighters.All(fighter => fighter != null), Is.True);
        Assert.That(content.Fighters.Select(fighter => fighter.FighterId).Distinct().Count(), Is.EqualTo(8));
        Assert.That(content.CardDatabase.ActiveCardCount, Is.EqualTo(46));
        Assert.That(content.EffectCatalog.CreateLookup().DefinitionCount, Is.EqualTo(23));
    }

    [TestCase("fighter_abraxas", "Abraxas", 55, 7)]
    [TestCase("fighter_bones", "Bones", 60, 5)]
    [TestCase("fighter_creature", "Creature", 50, 5)]
    [TestCase("fighter_cyrus", "Cyrus", 55, 5)]
    [TestCase("fighter_gigatross", "Gigatross", 55, 5)]
    [TestCase("fighter_greg", "Greg", 60, 5)]
    [TestCase("fighter_neteru", "Neteru", 50, 5)]
    [TestCase("fighter_titan", "Titan", 55, 5)]
    public void MirrorMatch_UsesExactFighterAssetAndIndependentRuntimeState(
        string fighterId, string name, int durability, int handLimit)
    {
        var content = LoadContent();
        var fighter = AssetDatabase.LoadAssetAtPath<FighterData>(
            $"Assets/_StrikeKings/Data/Fighters/Fighter_{name}.asset");
        Assert.That(fighter, Is.Not.Null);
        using var controller = content.CreateController(MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 123, fighterId, fighterId);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        AssertPlayer(controller, controller.PlayerOne, fighter);
        AssertPlayer(controller, controller.PlayerTwo, fighter);
        Assert.That(controller.PlayerOne.Durability.MaxDurability, Is.EqualTo(durability));
        Assert.That(controller.PlayerTwo.Durability.MaxDurability, Is.EqualTo(durability));
        Assert.That(controller.PlayerOne.HandLimit, Is.EqualTo(handLimit));
        Assert.That(controller.PlayerTwo.HandLimit, Is.EqualTo(handLimit));
        Assert.That(controller.PlayerOne.Fighter, Is.Not.SameAs(controller.PlayerTwo.Fighter));
        Assert.That(controller.PlayerOne.Durability, Is.Not.SameAs(controller.PlayerTwo.Durability));
        Assert.That(controller.PlayerOne.Energy, Is.Not.SameAs(controller.PlayerTwo.Energy));
        Assert.That(controller.ZoneManager.RegisteredCardCount, Is.EqualTo(250));
        Assert.That(controller.AbortMatch().Success, Is.True);
    }

    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, AIDifficulty.Easy)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, AIDifficulty.Medium)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, AIDifficulty.Hard)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.Gamepad, AIDifficulty.Easy)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.Gamepad, AIDifficulty.Medium)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.Gamepad, AIDifficulty.Hard)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads, AIDifficulty.None)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.MixedKeyboardMouseAndGamepad, AIDifficulty.None)]
    public void ReleaseStartup_SupportsAllApprovedModeConfigurations(
        MatchMode mode, MatchInputScheme input, AIDifficulty difficulty)
    {
        var content = LoadContent();
        using var controller = content.CreateController(mode, input, difficulty,
            456, "fighter_abraxas", "fighter_bones");
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.NotStarted));
        Assert.That(controller.Settings.CardDatabase, Is.SameAs(content.CardDatabase));
        Assert.That(controller.Settings.EffectDefinitionCatalog, Is.SameAs(content.EffectCatalog));
        Assert.That(controller.Settings.Mode, Is.EqualTo(mode));
        Assert.That(controller.Settings.InputScheme, Is.EqualTo(input));
        Assert.That(controller.Settings.Difficulty, Is.EqualTo(difficulty));
        Assert.That(controller.Settings.ReactionClaimDurationSeconds, Is.EqualTo(3f));
        Assert.That(controller.HasEffectDefinitions, Is.True);
        Assert.That(controller.EffectDefinitions.DefinitionCount, Is.EqualTo(23));
        var result = controller.InitializeMatch();
        Assert.That(result.Success, Is.True, result.ErrorMessage);
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(controller.TurnNumber, Is.EqualTo(1));
        Assert.That(controller.RoundNumber, Is.EqualTo(1));
        Assert.That(controller.OpeningPlayer, Is.SameAs(controller.ActivePlayer));
        Assert.That(controller.ZoneManager.RegisteredCardCount, Is.EqualTo(250));
        Assert.That(controller.ParticipantCommands.MatchId, Is.EqualTo(controller.MatchId));
        var events = controller.CreateGameplayHistorySnapshot().Events;
        Assert.That(events.Count(e => e.EventType == GameplayEventType.MatchStarted), Is.EqualTo(1));
        Assert.That(controller.AbortMatch().Success, Is.True);
    }

    [TestCase(0)]
    [TestCase(123)]
    [TestCase(456)]
    public void ReleaseStartup_SameSeedReproducesBothDecksAndHands(int seed)
    {
        var content = LoadContent();
        using var first = Create(content, seed);
        using var second = Create(content, seed);
        Assert.That(first.InitializeMatch().Success, Is.True);
        Assert.That(second.InitializeMatch().Success, Is.True);
        Assert.That(first.MatchId, Is.Not.EqualTo(second.MatchId));
        Assert.That(first.OpeningPlayer.PlayerId, Is.EqualTo(second.OpeningPlayer.PlayerId));
        Assert.That(DeckIds(first.PlayerOne), Is.EqualTo(DeckIds(second.PlayerOne)));
        Assert.That(DeckIds(first.PlayerTwo), Is.EqualTo(DeckIds(second.PlayerTwo)));
        Assert.That(HandIds(first.PlayerOne), Is.EqualTo(HandIds(second.PlayerOne)));
        Assert.That(HandIds(first.PlayerTwo), Is.EqualTo(HandIds(second.PlayerTwo)));
        for (int i = 1; i <= 250; i++)
        {
            Assert.That(first.ZoneManager.GetCard(i), Is.Not.SameAs(second.ZoneManager.GetCard(i)));
            Assert.That(first.ZoneManager.GetCard(i).Definition,
                Is.SameAs(second.ZoneManager.GetCard(i).Definition));
        }
        Assert.That(first.AbortMatch().Success, Is.True);
        Assert.That(second.AbortMatch().Success, Is.True);
    }

    [Test]
    public void ReleaseStartup_AbortOneMatchDoesNotChangeOtherMatch()
    {
        var content = LoadContent();
        using var first = Create(content);
        using var second = Create(content);
        Assert.That(first.InitializeMatch().Success, Is.True);
        Assert.That(second.InitializeMatch().Success, Is.True);
        var deck = DeckIds(second.PlayerOne);
        var hand = HandIds(second.PlayerOne);
        var events = second.GameplayEventCount;
        Assert.That(first.AbortMatch().Success, Is.True);
        Assert.That(first.Status, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(second.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(second.GameplayEventCount, Is.EqualTo(events));
        Assert.That(DeckIds(second.PlayerOne), Is.EqualTo(deck));
        Assert.That(HandIds(second.PlayerOne), Is.EqualTo(hand));
        Assert.That(second.AbortMatch().Success, Is.True);
    }

    [TestCase("unknown_fighter", "fighter_bones")]
    [TestCase("fighter_abraxas", null)]
    public void Content_RejectsUnknownFighterSelections(string first, string second)
    {
        var content = LoadContent();
        Assert.Throws<ArgumentException>(() => content.CreateSettings(MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 123, first, second));
    }

    [Test]
    public void ReleaseStartup_DuplicateInitializationDoesNotRepublishOrChangeDeck()
    {
        using var controller = Create(LoadContent());
        Assert.That(controller.InitializeMatch().Success, Is.True);
        int events = controller.GameplayEventCount;
        var deck = DeckIds(controller.PlayerOne);
        Assert.That(controller.InitializeMatch().Outcome, Is.EqualTo(MatchInitializationOutcome.InvalidContext));
        Assert.That(controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(DeckIds(controller.PlayerOne), Is.EqualTo(deck));
        Assert.That(controller.AbortMatch().Success, Is.True);
    }
}
