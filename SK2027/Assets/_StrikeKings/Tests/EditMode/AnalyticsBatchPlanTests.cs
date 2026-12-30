using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsBatchPlanTests
{
    private static AnalyticsBatchPlan Plan(string[] ids = null, AIDifficulty[] difficulties = null,
        int repetitions = 1, int seed = 123, string game = "game-test", string rules = "rules-test") =>
        AnalyticsBatchPlan.Create(ids ?? new[] { "fighter_a", "fighter_b" },
            difficulties ?? new[] { AIDifficulty.Easy }, repetitions, seed, game, rules);

    private static string[] Describe(AnalyticsBatchPlan plan) => plan.Matches.Select(x =>
        $"{x.MatchIndex}|{x.PairIndex}|{x.RepetitionIndex}|{x.IsSeatReversed}|{x.PlayerOneFighterId}|" +
        $"{x.PlayerTwoFighterId}|{x.Difficulty}|{x.Seed}|{x.OpeningPlayerIndex}").ToArray();

    [Test]
    public void BatchPlan_EightFightersAllDifficultiesHaveEveryOrderedOpeningCell()
    {
        var ids = Enumerable.Range(0, 8).Select(x => "fighter_" + x).ToArray();
        var difficulties = new[] { AIDifficulty.Easy, AIDifficulty.Medium, AIDifficulty.Hard };
        var plan = Plan(ids, difficulties, 2);
        Assert.That(plan.PlanVersion, Is.EqualTo(1));
        Assert.That(plan.UnorderedPairCount, Is.EqualTo(36));
        Assert.That(plan.MatchCount, Is.EqualTo(768));
        Assert.That(plan.Matches.Where(x => x.PlayerOneFighterId == x.PlayerTwoFighterId)
            .Select(x => x.PairIndex).Distinct().Count(), Is.EqualTo(8));
        Assert.That(plan.Matches.Where(x => x.PlayerOneFighterId != x.PlayerTwoFighterId)
            .Select(x => x.PairIndex).Distinct().Count(), Is.EqualTo(28));
        foreach (string one in ids)
        foreach (string two in ids)
        foreach (var difficulty in difficulties)
        for (int opener = 0; opener < 2; opener++)
        {
            Assert.That(plan.Matches.Count(x => x.PlayerOneFighterId == one &&
                x.PlayerTwoFighterId == two && x.Difficulty == difficulty &&
                x.OpeningPlayerIndex == opener), Is.EqualTo(2));
        }
        Assert.That(plan.Matches.Select(x => x.MatchIndex), Is.EqualTo(Enumerable.Range(0, 768)));
    }

    [Test]
    public void BatchPlan_SeatSwapReusesOnlyItsPairedSeedAndMirrorHasNoDuplicate()
    {
        var plan = Plan(new[] { "fighter_c", "fighter_a", "fighter_b" },
            new[] { AIDifficulty.Hard, AIDifficulty.Easy }, 3);
        var bySeed = plan.Matches.GroupBy(x => x.Seed).ToArray();
        Assert.That(bySeed.Length, Is.EqualTo(plan.UnorderedPairCount * 2 * 2 * 3));
        foreach (var group in bySeed)
        {
            var forward = group.Single(x => !x.IsSeatReversed);
            var reverse = group.Where(x => x.IsSeatReversed).ToArray();
            Assert.That(forward.Seed, Is.InRange(0, int.MaxValue - 1));
            Assert.That(new RandomService(forward.Seed).OpeningPlayerIndex, Is.EqualTo(forward.OpeningPlayerIndex));
            if (forward.PlayerOneFighterId == forward.PlayerTwoFighterId)
                Assert.That(reverse, Is.Empty);
            else
            {
                var other = reverse.Single();
                Assert.That(other.PlayerOneFighterId, Is.EqualTo(forward.PlayerTwoFighterId));
                Assert.That(other.PlayerTwoFighterId, Is.EqualTo(forward.PlayerOneFighterId));
                Assert.That(other.PairIndex, Is.EqualTo(forward.PairIndex));
                Assert.That(other.Difficulty, Is.EqualTo(forward.Difficulty));
                Assert.That(other.RepetitionIndex, Is.EqualTo(forward.RepetitionIndex));
                Assert.That(other.OpeningPlayerIndex, Is.EqualTo(forward.OpeningPlayerIndex));
            }
        }
    }

    [TestCase(0)]
    [TestCase(123)]
    [TestCase(-123)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void BatchPlan_ReplayAndInputOrderingAreDeterministic(int seed)
    {
        var ids = new[] { "fighter_a", "fighter_b", "fighter_c" };
        var profiles = new[] { AIDifficulty.Easy, AIDifficulty.Hard };
        var a = Plan(ids, profiles, 3, seed);
        var b = Plan(ids.Reverse().ToArray(), profiles.Reverse().ToArray(), 3, seed);
        Assert.That(a.BaseSeed, Is.EqualTo(seed));
        Assert.That(a.GameVersion, Is.EqualTo("game-test"));
        Assert.That(a.RulesVersion, Is.EqualTo("rules-test"));
        Assert.That(Describe(a), Is.EqualTo(Describe(b)));
        Assert.That(Describe(a), Is.Not.EqualTo(Describe(Plan(ids, profiles, 3, unchecked(seed + 1)))));
    }

    [Test]
    public void BatchPlan_SingleFighterMirrorHasBothOpeningPositions()
    {
        var plan = Plan(new[] { "fighter_x" });
        Assert.That(plan.UnorderedPairCount, Is.EqualTo(1));
        Assert.That(plan.MatchCount, Is.EqualTo(2));
        Assert.That(plan.Matches.Select(x => x.OpeningPlayerIndex), Is.EqualTo(new[] { 0, 1 }));
        Assert.That(plan.Matches.All(x => !x.IsSeatReversed), Is.True);
        Assert.That(plan.Matches.Select(x => x.Seed).Distinct().Count(), Is.EqualTo(2));
    }

    [Test]
    public void BatchPlan_CopiesInputAndDoesNotExposeWritableCollections()
    {
        var ids = new[] { "fighter_b", "fighter_a" };
        var profiles = new[] { AIDifficulty.Medium };
        var plan = Plan(ids, profiles);
        ids[0] = "changed";
        profiles[0] = AIDifficulty.Hard;
        Assert.That(plan.FighterIds, Is.EqualTo(new[] { "fighter_a", "fighter_b" }));
        Assert.That(plan.Difficulties, Is.EqualTo(new[] { AIDifficulty.Medium }));
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)plan.FighterIds).Clear());
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)plan.Difficulties).Clear());
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)plan.Matches).Clear());
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase(" fighter_b")]
    [TestCase("fighter_b ")]
    [TestCase("__missing_fighter_id__")]
    [TestCase(null)]
    public void BatchPlan_InvalidFighterIdentityRejected(string id)
    {
        Assert.Throws<ArgumentException>(() => Plan(new[] { "fighter_a", id }));
    }

    [Test]
    public void BatchPlan_RejectsMissingDuplicateOrOversizedRoster()
    {
        Assert.Throws<ArgumentNullException>(() => AnalyticsBatchPlan.Create(null,
            new[] { AIDifficulty.Easy }, 1, 1, "game", "rules"));
        Assert.Throws<ArgumentException>(() => Plan(Array.Empty<string>()));
        Assert.Throws<ArgumentException>(() => Plan(new[] { "fighter_a", "fighter_a" }));
        Assert.Throws<ArgumentException>(() => Plan(Enumerable.Range(0, 9).Select(x => "fighter_" + x).ToArray()));
    }

    [Test]
    public void BatchPlan_ExactCaseIsPreservedRatherThanNormalized()
    {
        var plan = Plan(new[] { "fighter_A", "fighter_a" });
        Assert.That(plan.FighterIds, Is.EqualTo(new[] { "fighter_A", "fighter_a" }));
        Assert.That(plan.MatchCount, Is.EqualTo(8));
    }

    [Test]
    public void BatchPlan_OnlySupportedDistinctAIDifficultiesAreAccepted()
    {
        Assert.Throws<ArgumentNullException>(() => AnalyticsBatchPlan.Create(new[] { "fighter_a" },
            null, 1, 1, "game", "rules"));
        Assert.Throws<ArgumentException>(() => Plan(difficulties: Array.Empty<AIDifficulty>()));
        Assert.Throws<ArgumentException>(() => Plan(difficulties: new[] { AIDifficulty.None }));
        Assert.Throws<ArgumentException>(() => Plan(difficulties: new[] { (AIDifficulty)99 }));
        Assert.Throws<ArgumentException>(() => Plan(difficulties: new[] { AIDifficulty.Easy, AIDifficulty.Easy }));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("Unspecified")]
    [TestCase("unspecified")]
    [TestCase(" game")]
    [TestCase(null)]
    public void BatchPlan_RequiresExplicitVersions(string version)
    {
        Assert.Throws<ArgumentException>(() => Plan(game: version));
        Assert.Throws<ArgumentException>(() => Plan(rules: version));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(int.MaxValue)]
    public void BatchPlan_InvalidOrOversizedRepetitionCountRejected(int repetitions)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Plan(repetitions: repetitions));
    }

    [Test]
    public void BatchPlan_MatchLimitIsCheckedBeforeSeedSearch()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Plan(new[] { "fighter_a" }, repetitions: AnalyticsBatchPlan.MaximumMatches / 2 + 1));
        var plan = Plan(new[] { "fighter_a" }, repetitions: AnalyticsBatchPlan.MaximumMatches / 2);
        Assert.That(plan.MatchCount, Is.EqualTo(AnalyticsBatchPlan.MaximumMatches));
        Assert.That(plan.Matches.Select(x => x.Seed).Distinct().Count(), Is.EqualTo(plan.MatchCount));
    }
    [Test]
    public void BatchPlan_DoesNotAdvanceExistingMatchRandomStreams()
    {
        var actual = new RandomService(412);
        var control = new RandomService(412);
        Assert.That(actual.NextGameplay(0, 10000), Is.EqualTo(control.NextGameplay(0, 10000)));
        Plan(new[] { "fighter_a", "fighter_b", "fighter_c" },
            new[] { AIDifficulty.Easy, AIDifficulty.Hard }, 4);
        for (int i = 0; i < 8; i++)
        {
            Assert.That(actual.NextGameplay(0, 10000), Is.EqualTo(control.NextGameplay(0, 10000)));
            Assert.That(actual.NextPlanning(0, 10000), Is.EqualTo(control.NextPlanning(0, 10000)));
            Assert.That(actual.NextNonGameplay(0, 10000), Is.EqualTo(control.NextNonGameplay(0, 10000)));
            Assert.That(actual.GetDeckRandom(0).Next(), Is.EqualTo(control.GetDeckRandom(0).Next()));
            Assert.That(actual.GetDeckRandom(1).Next(), Is.EqualTo(control.GetDeckRandom(1).Next()));
        }
    }

}
