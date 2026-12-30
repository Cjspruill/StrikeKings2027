using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class DevelopmentScenarioIntegrationTests : MatchFoundationIntegrationFixture
{
    private string EnergyId => DeckRules.Rules.First(x => x.CardType == CardType.Energy).CardId;
    private string AttackId => DeckRules.Rules.First(x => x.CardType == CardType.Attack).CardId;
    private string NowOrNeverId => DeckRules.Rules.First(x => x.CardType == CardType.NowOrNever).CardId;
    private string[] OpeningCards() => new[] { EnergyId, AttackId, EnergyId, NowOrNeverId, EnergyId };

    private MatchSettings ScenarioSettings(EffectDefinitionCatalog catalog, int seed = 321,
        MatchMode mode = MatchMode.PlayerVsAI, string first = "Abraxas", string second = "Bones")
    {
        var original = CreateSettings(first, second, mode, seed);
        return new MatchSettings(original.Mode, MatchInputScheme.KeyboardMouse, AIDifficulty.Easy,
            original.Seed, original.CardDatabase, original.PlayerOneFighter, original.PlayerTwoFighter,
            original.ReactionClaimDurationSeconds, catalog);
    }

    private static AnalyticsSettings Policy(bool hidden = false) =>
        new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true,
            localExportEnabled: true, developmentHiddenHandDetailsRequested: hidden);

    private static void AssertLegalDeck(PlayerState player)
    {
        var all = player.GetCardsInZone(CardZone.Hand).Concat(player.GetCardsInZone(CardZone.DrawPile)).ToArray();
        Assert.That(player.GetCardsInZone(CardZone.Hand).Count, Is.EqualTo(StartingHandInitializer.StartingHandSize));
        Assert.That(player.GetCardsInZone(CardZone.DrawPile).Count, Is.EqualTo(120));
        Assert.That(all.Select(x => x.InstanceId).Distinct().Count(), Is.EqualTo(125));
        Assert.That(all.All(x => x.OwnerId == player.PlayerId), Is.True);
        foreach (var rule in StrikeKingsDeckManifest.CreateRules().Rules)
            Assert.That(all.Count(x => x.CardId == rule.CardId), Is.EqualTo(rule.RequiredCount));
    }

    private static int[] ExpectedRemaining(IEnumerable<CardInstance> original, IEnumerable<string> requested)
    {
        var remaining = original.ToList();
        foreach (var id in requested)
        {
            int index = remaining.FindIndex(c => c.CardId == id);
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            remaining.RemoveAt(index);
        }
        return remaining.Select(x => x.InstanceId).ToArray();
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Scenario_PredefinedSeatUsesLegalInstancesAndOtherSeatIsSeeded(int controlledSeat)
    {
        using var catalog = new EffectCatalogTestFixture();
        var settings = ScenarioSettings(catalog.Catalog);
        var cards = OpeningCards();
        var scenario = new DevelopmentMatchScenario("opening-fixture",
            controlledSeat == 0 ? cards : null, controlledSeat == 1 ? cards : null);
        using var baseline = MatchController.CreateReactionAware(settings);
        using var debug = DebugMatchController.Create(settings, scenario);
        var ordinary = baseline.InitializeMatch();
        var controlled = debug.InitializeMatch();
        Assert.That(ordinary.Success && controlled.Success, Is.True);
        var c = debug.Controller;
        var configured = controlledSeat == 0 ? c.PlayerOne : c.PlayerTwo;
        var seeded = controlledSeat == 0 ? c.PlayerTwo : c.PlayerOne;
        var originalConfigured = controlledSeat == 0 ? baseline.PlayerOne : baseline.PlayerTwo;
        var originalSeeded = controlledSeat == 0 ? baseline.PlayerTwo : baseline.PlayerOne;
        var actualHand = controlledSeat == 0 ? controlled.PlayerOneHandResult : controlled.PlayerTwoHandResult;
        var seededHand = controlledSeat == 0 ? controlled.PlayerTwoHandResult : controlled.PlayerOneHandResult;
        var originalConfiguredHand = controlledSeat == 0 ? ordinary.PlayerOneHandResult : ordinary.PlayerTwoHandResult;
        var originalSeededHand = controlledSeat == 0 ? ordinary.PlayerTwoHandResult : ordinary.PlayerOneHandResult;

        Assert.That(actualHand.DrawnCards.Select(x => x.CardId), Is.EqualTo(cards));
        Assert.That(seededHand.DrawnCards.Select(x => x.InstanceId),
            Is.EqualTo(originalSeededHand.DrawnCards.Select(x => x.InstanceId)));
        Assert.That(seeded.Cards.Deck.GetOrderedCards().Select(x => x.InstanceId),
            Is.EqualTo(originalSeeded.Cards.Deck.GetOrderedCards().Select(x => x.InstanceId)));
        var fullOriginal = originalConfiguredHand.DrawnCards.Concat(originalConfigured.Cards.Deck.GetOrderedCards());
        Assert.That(configured.Cards.Deck.GetOrderedCards().Select(x => x.InstanceId),
            Is.EqualTo(ExpectedRemaining(fullOriginal, cards)));
        Assert.That(controlled.OpeningPlayerId, Is.EqualTo(ordinary.OpeningPlayerId));
        Assert.That(c.ZoneManager.RegisteredCardCount, Is.EqualTo(250));
        AssertLegalDeck(c.PlayerOne);
        AssertLegalDeck(c.PlayerTwo);
        Assert.That(c.DevelopmentScenarioId, Is.EqualTo("opening-fixture"));
        Assert.That(baseline.DevelopmentScenarioId, Is.Null);
        Assert.That(c.CreateGameplayHistorySnapshot().Events.Select(x => x.EventType),
            Is.EqualTo(baseline.CreateGameplayHistorySnapshot().Events.Select(x => x.EventType)));
    }

    [Test]
    public void Scenario_BothHandsDeterministicAcrossIndependentMatches()
    {
        using var catalog = new EffectCatalogTestFixture();
        var settings = ScenarioSettings(catalog.Catalog);
        var one = OpeningCards();
        var two = Enumerable.Repeat(EnergyId, 5).ToArray();
        var scenario = new DevelopmentMatchScenario("both-seats", one, two);
        using var first = DebugMatchController.Create(settings, scenario);
        using var second = DebugMatchController.Create(settings, scenario);
        var a = first.InitializeMatch();
        var b = second.InitializeMatch();
        Assert.That(a.Success && b.Success, Is.True);
        Assert.That(a.PlayerOneHandResult.DrawnCards.Select(x => x.CardId), Is.EqualTo(one));
        Assert.That(a.PlayerTwoHandResult.DrawnCards.Select(x => x.CardId), Is.EqualTo(two));
        Assert.That(a.PlayerOneHandResult.DrawnCards.Select(x => x.InstanceId),
            Is.EqualTo(b.PlayerOneHandResult.DrawnCards.Select(x => x.InstanceId)));
        Assert.That(a.PlayerTwoHandResult.DrawnCards.Select(x => x.InstanceId),
            Is.EqualTo(b.PlayerTwoHandResult.DrawnCards.Select(x => x.InstanceId)));
        Assert.That(first.Controller.PlayerOne.Cards.Deck.GetOrderedCards().Select(x => x.InstanceId),
            Is.EqualTo(second.Controller.PlayerOne.Cards.Deck.GetOrderedCards().Select(x => x.InstanceId)));
        Assert.That(first.Controller.PlayerTwo.Cards.Deck.GetOrderedCards().Select(x => x.InstanceId),
            Is.EqualTo(second.Controller.PlayerTwo.Cards.Deck.GetOrderedCards().Select(x => x.InstanceId)));
        Assert.That(a.OpeningPlayerId, Is.EqualTo(b.OpeningPlayerId));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("bad id")]
    [TestCase("bad/id")]
    [TestCase("bad\nlabel")]
    public void Scenario_InvalidLabelRejected(string label)
    {
        Assert.Throws<ArgumentException>(() => new DevelopmentMatchScenario(label, OpeningCards()));
    }

    [TestCase(1)]
    [TestCase(4)]
    [TestCase(6)]
    public void Scenario_InvalidHandSizeRejected(int size)
    {
        Assert.Throws<ArgumentException>(() =>
            new DevelopmentMatchScenario("invalid-size", Enumerable.Repeat(EnergyId, size)));
    }

    [Test]
    public void Scenario_UnknownExcludedOrOverQuantityCardRejected()
    {
        var unknown = OpeningCards();
        unknown[0] = "__not_in_manifest__";
        Assert.Throws<ArgumentException>(() => new DevelopmentMatchScenario("unknown", unknown));
        var scarce = DeckRules.Rules.First(x => x.RequiredCount < 5);
        Assert.Throws<ArgumentException>(() =>
            new DevelopmentMatchScenario("quantity", Enumerable.Repeat(scarce.CardId, 5)));
        Assert.Throws<ArgumentException>(() => new DevelopmentMatchScenario("empty", null, null));
    }

    [Test]
    public void Scenario_HandInputsAreCopiedAndCannotBeChanged()
    {
        var cards = OpeningCards();
        var scenario = new DevelopmentMatchScenario("immutable", cards);
        var original = cards[0];
        cards[0] = "__changed__";
        Assert.That(scenario.PlayerOneOpeningCards[0], Is.EqualTo(original));
        Assert.Throws<NotSupportedException>(() =>
            ((IList<string>)scenario.PlayerOneOpeningCards)[0] = "__changed__");
    }

    [Test]
    public void Scenario_RejectsOrdinaryHumanModeAndActiveDeckMutation()
    {
        using var catalog = new EffectCatalogTestFixture();
        var scenario = new DevelopmentMatchScenario("guard", OpeningCards());
        Assert.Throws<ArgumentException>(() =>
            DebugMatchController.Create(ScenarioSettings(catalog.Catalog, mode: MatchMode.LocalPlayerVsPlayer), scenario));
        using var debug = DebugMatchController.Create(ScenarioSettings(catalog.Catalog), scenario);
        Assert.That(debug.InitializeMatch().Success, Is.True);
        var c = debug.Controller;
        var before = c.PlayerOne.Cards.Deck.GetOrderedCards().Select(x => x.InstanceId).ToArray();
        Assert.That(c.PlayerOne.Cards.Deck.TryPrioritizeDevelopmentOpeningCards(c, OpeningCards()), Is.False);
        Assert.Throws<InvalidOperationException>(() => c.ConfigureDevelopmentScenario(scenario));
        Assert.That(c.PlayerOne.Cards.Deck.GetOrderedCards().Select(x => x.InstanceId), Is.EqualTo(before));
    }

    [Test]
    public void Scenario_RejectsConfigurationOnOrdinaryControllerAndForeignHost()
    {
        using var catalog = new EffectCatalogTestFixture();
        var scenario = new DevelopmentMatchScenario("bound-host", OpeningCards());
        var settings = ScenarioSettings(catalog.Catalog);
        using var ordinary = MatchController.Create(settings);
        Assert.Throws<InvalidOperationException>(() => ordinary.ConfigureDevelopmentScenario(scenario));
        using var first = DebugMatchController.Create(settings, scenario);
        using var second = DebugMatchController.Create(settings, scenario);
        using var recorder = new AnalyticsRecorder(Policy(), "game", "rules");
        Assert.That(recorder.TryAttach(first.Controller), Is.True);
        Assert.That(first.InitializeMatch().Success, Is.True);
        Assert.That(second.InitializeMatch().Success, Is.True);
        Assert.That(recorder.TryInitializeDevelopmentScenario(second), Is.False);
        Assert.That(recorder.TryInitializeDevelopmentScenario(first), Is.True);
        Assert.That(recorder.TryInitializeDevelopmentScenario(first), Is.False);
    }

    [Test]
    public void Scenario_TrustedTickRecordsDrawAndKeepsPrivateIdentityOutOfOrdinaryTimeline()
    {
        using var catalog = new EffectCatalogTestFixture();
        var scenario = new DevelopmentMatchScenario("draw-fixture", OpeningCards());
        using var debug = DebugMatchController.Create(ScenarioSettings(catalog.Catalog), scenario);
        using var recorder = new AnalyticsRecorder(Policy(hidden: true), "game", "rules");
        var c = debug.Controller;
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(debug.InitializeMatch().Success, Is.True);
        Assert.That(recorder.TryInitializeDevelopmentScenario(debug), Is.True);
        Assert.That(recorder.StartInfo.DevelopmentScenarioId, Is.EqualTo(scenario.ScenarioId));
        long before = c.GameplayEventCount;
        bool drew = false;
        for (int i = 0; i < 1024 && c.IsActive; i++)
        {
            debug.Tick(i * AnalyticsBatchMatchRunner.SyntheticTickSeconds);
            drew = drew || c.CreateGameplayHistorySnapshot().Events.Any(x =>
                x.SequenceNumber > before && x.EventType == GameplayEventType.CardDrawn);
            if (drew && c.CanAbortMatch()) break;
        }
        Assert.That(drew && c.CanAbortMatch(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        var rows = recorder.CaptureClosure.EventTimeline.Events.Where(x =>
            x.EventType == GameplayEventType.CardDrawn.ToString()).ToArray();
        Assert.That(rows, Is.Not.Empty);
        Assert.That(rows.All(x => x.PlayedCardId == null && x.PlayedCardInstance == null), Is.True);
        Assert.That(recorder.TryBuildDevelopmentCardTrace(Policy(hidden: true), out var trace), Is.True);
        Assert.That(trace, Does.Contain("CardDrawn").And.Contain("CardInstanceId"));
        Assert.That(AnalyticsStorageCodec.TrySerialize(recorder.Settings, recorder.CaptureClosure, out var raw), Is.True);
        Assert.That(raw, Does.Not.Contain("FirstEligibleSequence").And.Not.Contain("PlayerOneOpeningCards"));
    }

    [Test]
    public void Scenario_StoredProvenanceRoundTripsButIsExcludedFromBalance()
    {
        string path = Path.Combine(Path.GetTempPath(), "SK-Scenario-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var catalog = new EffectCatalogTestFixture();
            var scenario = new DevelopmentMatchScenario("controlled-balance", OpeningCards());
            using var debug = DebugMatchController.Create(ScenarioSettings(catalog.Catalog), scenario);
            using var recorder = new AnalyticsRecorder(Policy(), "game", "rules");
            Assert.That(recorder.TryAttach(debug.Controller), Is.True);
            Assert.That(debug.InitializeMatch().Success, Is.True);
            Assert.That(recorder.TryInitializeDevelopmentScenario(debug), Is.True);
            Assert.That(debug.Controller.AbortMatch().Success, Is.True);
            var capture = recorder.CaptureClosure;
            var decoded = AnalyticsStorageIntegrationTests.RoundTrip(capture).Capture;
            Assert.That(decoded.StartInfo.DevelopmentScenarioId, Is.EqualTo(scenario.ScenarioId));
            Assert.That(decoded.Metadata.IsAutomatedPlaytest, Is.True);
            var storage = new AnalyticsLocalStorage(path, Policy());
            Assert.That(storage.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
            var analysis = new AnalyticsBalanceAnalyzer(storage).Analyze();
            Assert.That(analysis.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            Assert.That(analysis.Cohorts, Is.Empty);
            Assert.That(analysis.ExcludedCaptures.Single().Reason,
                Is.EqualTo(AnalyticsBalanceExclusionReason.ControlledDevelopmentScenario));
            var csv = new AnalyticsExportBuilder(storage).Build(AnalyticsExportFormat.Csv);
            Assert.That(csv.Status, Is.EqualTo(AnalyticsExportStatus.Success));
            Assert.That(csv.Files.Single(x => x.FileName == "match_start.csv").Content,
                Does.Contain("DevelopmentScenarioId").And.Contain(scenario.ScenarioId));
            Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), capture, out var json), Is.True);
            Assert.That(AnalyticsStorageCodec.TryDeserialize(json.Replace("controlled-balance", "invalid label"), out _), Is.False);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    }

    [Test]
    public void Scenario_OrdinaryBatchPlanCannotAcceptControlledMatchEvenWithMatchingSettings()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Abraxas");
        var plan = AnalyticsBatchPlan.Create(new[] { fighter.FighterId }, new[] { AIDifficulty.Easy }, 1, 123, "game", "rules");
        var entry = plan.Matches[0];
        var settings = ScenarioSettings(catalog.Catalog, entry.Seed, first: "Abraxas", second: "Abraxas");
        using var debug = DebugMatchController.Create(settings, new DevelopmentMatchScenario("batch-exclusion", OpeningCards()));
        using var controlled = new AnalyticsRecorder(Policy(), plan.GameVersion, plan.RulesVersion);
        using var ordinary = MatchController.CreateReactionAware(settings);
        using var control = new AnalyticsRecorder(Policy(), plan.GameVersion, plan.RulesVersion);
        Assert.That(controlled.TryAttach(debug.Controller), Is.True);
        Assert.That(control.TryAttach(ordinary), Is.True);
        Assert.That(debug.InitializeMatch().Success, Is.True);
        Assert.That(ordinary.InitializeMatch().Success, Is.True);
        Assert.That(controlled.TryInitializeDevelopmentScenario(debug), Is.True);
        Assert.That(control.TryInitializeParticipants(MatchDecisionHost.CreateDevelopmentBatch(ordinary)), Is.True);
        Assert.That(plan.MatchesStartup(entry, control.StartInfo, control.Metadata), Is.True);
        Assert.That(plan.MatchesStartup(entry, controlled.StartInfo, controlled.Metadata), Is.False);
    }
}
