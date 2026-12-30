using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // One planned match, not an executed match or a persisted capture.
    // Match identity will be assigned by the actual MatchController.
    public sealed class AnalyticsBatchMatchPlan
    {
        public int MatchIndex { get; }
        public int PairIndex { get; }
        public int RepetitionIndex { get; }
        public bool IsSeatReversed { get; }
        public string PlayerOneFighterId { get; }
        public string PlayerTwoFighterId { get; }
        public AIDifficulty Difficulty { get; }
        public int Seed { get; }
        public int OpeningPlayerIndex { get; }

        internal AnalyticsBatchMatchPlan(int index, int pair, int repetition, bool reversed,
            string first, string second, AIDifficulty difficulty, int seed, int opener)
        {
            MatchIndex = index;
            PairIndex = pair;
            RepetitionIndex = repetition;
            IsSeatReversed = reversed;
            PlayerOneFighterId = first;
            PlayerTwoFighterId = second;
            Difficulty = difficulty;
            Seed = seed;
            OpeningPlayerIndex = opener;
        }
    }

    // Development experiment specification. This is deliberately data-only:
    // no controller, input, presentation, mutable RNG handle, recorder, or
    // file-system side effects. Build once outside gameplay publication.
    public sealed class AnalyticsBatchPlan
    {
        public const int CurrentPlanVersion = 1;
        public const int MaximumFighters = 8;
        public const int MaximumMatches = 10000;
        private const int SeedSearchLimit = 256;
        public int PlanVersion => CurrentPlanVersion;
        public int BaseSeed { get; }
        public string GameVersion { get; }
        public string RulesVersion { get; }
        public string ContentRevision { get; }
        public int RepetitionsPerCell { get; }
        public int UnorderedPairCount => FighterIds.Count * (FighterIds.Count + 1) / 2;
        public int MatchCount => Matches.Count;
        public IReadOnlyList<string> FighterIds { get; }
        public IReadOnlyList<AIDifficulty> Difficulties { get; }
        public IReadOnlyList<AnalyticsBatchMatchPlan> Matches { get; }

        private AnalyticsBatchPlan(int baseSeed, string gameVersion, string rulesVersion, int repetitions,
            string[] fighters, AIDifficulty[] difficulties, AnalyticsBatchMatchPlan[] matches, string contentRevision)
        {
            BaseSeed = baseSeed;
            GameVersion = gameVersion;
            RulesVersion = rulesVersion;
            ContentRevision = contentRevision;
            RepetitionsPerCell = repetitions;
            FighterIds = Array.AsReadOnly(fighters);
            Difficulties = Array.AsReadOnly(difficulties);
            Matches = Array.AsReadOnly(matches);
        }

        public static AnalyticsBatchPlan Create(IEnumerable<string> fighterIds,
            IEnumerable<AIDifficulty> difficulties, int repetitionsPerCell, int baseSeed,
            string gameVersion, string rulesVersion) => Create(fighterIds, difficulties, repetitionsPerCell, baseSeed, gameVersion, rulesVersion, null);

        public static AnalyticsBatchPlan Create(IEnumerable<string> fighterIds,
            IEnumerable<AIDifficulty> difficulties, int repetitionsPerCell, int baseSeed,
            string gameVersion, string rulesVersion, string contentRevision)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (fighterIds == null) throw new ArgumentNullException(nameof(fighterIds));
            if (difficulties == null) throw new ArgumentNullException(nameof(difficulties));
            if (repetitionsPerCell <= 0) throw new ArgumentOutOfRangeException(nameof(repetitionsPerCell));
            ValidateVersion(gameVersion, nameof(gameVersion));
            ValidateVersion(rulesVersion, nameof(rulesVersion));
            contentRevision = AnalyticsMatchStartInfo.ValidateContentRevision(contentRevision);

            // Bound input enumeration as well as the resulting plan.
            var fighters = fighterIds.Take(MaximumFighters + 1).ToArray();
            if (fighters.Length == 0 || fighters.Length > MaximumFighters ||
                fighters.Any(x => string.IsNullOrWhiteSpace(x) || x == "__missing_fighter_id__" ||
                    !string.Equals(x, x.Trim(), StringComparison.Ordinal)) ||
                fighters.Distinct(StringComparer.Ordinal).Count() != fighters.Length)
                throw new ArgumentException("Provide one to eight distinct authoritative fighter IDs.", nameof(fighterIds));
            Array.Sort(fighters, StringComparer.Ordinal);

            var profiles = difficulties.Take(4).ToArray();
            if (profiles.Length == 0 || profiles.Length > 3 ||
                profiles.Any(x => x != AIDifficulty.Easy && x != AIDifficulty.Medium && x != AIDifficulty.Hard) ||
                profiles.Distinct().Count() != profiles.Length)
                throw new ArgumentException("Provide distinct Easy, Medium, or Hard difficulties.", nameof(difficulties));
            Array.Sort(profiles);

            // Ordered fighter seats x both opening positions x each difficulty
            // x repetitions. Mirror matchups have no duplicate reversed leg.
            long count = 2L * fighters.Length * fighters.Length * profiles.Length * repetitionsPerCell;
            if (count > MaximumMatches)
                throw new ArgumentOutOfRangeException(nameof(repetitionsPerCell), "The batch exceeds the match limit.");

            var matches = new List<AnalyticsBatchMatchPlan>((int)count);
            int pair = 0;
            uint state = unchecked((uint)baseSeed);
            for (int first = 0; first < fighters.Length; first++)
            {
                for (int second = first; second < fighters.Length; second++, pair++)
                {
                    foreach (var difficulty in profiles)
                    {
                        for (int repetition = 0; repetition < repetitionsPerCell; repetition++)
                        {
                            for (int opener = 0; opener < 2; opener++)
                            {
                                int seed = FindSeed(ref state, opener);
                                matches.Add(new AnalyticsBatchMatchPlan(matches.Count, pair, repetition, false,
                                    fighters[first], fighters[second], difficulty, seed, opener));
                                if (first != second)
                                    matches.Add(new AnalyticsBatchMatchPlan(matches.Count, pair, repetition, true,
                                        fighters[second], fighters[first], difficulty, seed, opener));
                            }
                        }
                    }
                }
            }

            return new AnalyticsBatchPlan(baseSeed, gameVersion, rulesVersion, repetitionsPerCell,
                fighters, profiles, matches.ToArray(), contentRevision);
        }

        private static void ValidateVersion(string version, string parameter)
        {
            if (string.IsNullOrWhiteSpace(version) ||
                string.Equals(version.Trim(), AnalyticsRecorder.UnspecifiedVersion, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(version, version.Trim(), StringComparison.Ordinal))
                throw new ArgumentException("An explicit game/rules version is required.", parameter);
        }

        private static int FindSeed(ref uint state, int openingPlayerIndex)
        {
            // Full-period 32-bit candidate generator, separate from all
            // actual match randomness. Skip negative seeds (System.Random
            // aliases signs) and int.MaxValue (legacy seed alias of zero).
            // Under the bounded search/match limits, no candidate repeats.
            for (int attempt = 0; attempt < SeedSearchLimit; attempt++)
            {
                state = unchecked(state * 1664525u + 1013904223u);
                if (state >= int.MaxValue) continue;
                int seed = (int)state;
                // Ask the existing authoritative seed implementation rather
                // than copying the opening selection formula or altering it.
                if (new RandomService(seed).OpeningPlayerIndex == openingPlayerIndex)
                    return seed;
            }
            throw new InvalidOperationException("Unable to find a seed for the planned opening position.");
        }

        // The future execution host verifies actual committed startup before
        // its first tick. This method cannot turn a planned fixture into an
        // authoritative outcome or modify a recorder.
        public bool MatchesStartup(AnalyticsBatchMatchPlan match, AnalyticsMatchStartInfo start,
            AnalyticsMatchMetadata metadata)
        {
            if (match == null || match.MatchIndex < 0 || match.MatchIndex >= Matches.Count ||
                !ReferenceEquals(Matches[match.MatchIndex], match) || start == null || metadata == null ||
                !metadata.IsAutomatedPlaytest || start.MatchId == Guid.Empty ||
                start.DevelopmentScenarioId != null ||
                start.MatchMode != MatchMode.PlayerVsAI.ToString() ||
                start.Seed != match.Seed || start.OpeningPlayerIndex != match.OpeningPlayerIndex ||
                start.GameVersion != GameVersion || start.RulesVersion != RulesVersion ||
                start.ContentRevision != ContentRevision ||
                metadata.GameVersion != GameVersion || metadata.RulesVersion != RulesVersion ||
                metadata.StartedAtUtc != start.StartedAtUtc ||
                start.PlayerOneFighterId != match.PlayerOneFighterId ||
                start.PlayerTwoFighterId != match.PlayerTwoFighterId)
                return false;

            return MatchesSeat(metadata.PlayerOne, 0, match.PlayerOneFighterId, match.Difficulty,
                    start.PlayerOneStartingDurability) &&
                MatchesSeat(metadata.PlayerTwo, 1, match.PlayerTwoFighterId, match.Difficulty,
                    start.PlayerTwoStartingDurability);
        }

        private static bool MatchesSeat(AnalyticsParticipantRecord participant, int seat, string fighter,
            AIDifficulty difficulty, int startingDurability) =>
            participant != null && participant.PlayerIndex == seat &&
            participant.FighterId == fighter && participant.ControllerType == "AI" &&
            participant.AIDifficulty == difficulty.ToString() &&
            startingDurability > 0 && participant.StartingDurability == startingDurability;
    }
}
