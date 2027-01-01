using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Analytics;
using StrikeKings.Core;

namespace StrikeKings.Infrastructure
{
    // Unity-facing composition only. The existing Editor-gated Analytics runner
    // owns execution, the controller, observer, deterministic clock and cleanup.
    public static class ReleaseBatchFactory
    {
        // Production diagnostics always use the current rules identity.
        // Explicit-version plans remain available for test and analysis tools.
        public static AnalyticsBatchPlan CreateCurrentPlan(ReleaseMatchContent content,
            IEnumerable<AIDifficulty> difficulties, int repetitionsPerCell, int baseSeed,
            string gameVersion) => CreatePlan(content, difficulties, repetitionsPerCell,
                baseSeed, gameVersion, ReleaseRulesIdentity.RulesVersion,
                ReleaseRulesIdentity.ContentRevision);

        public static AnalyticsBatchPlan CreatePlan(ReleaseMatchContent content,
            IEnumerable<AIDifficulty> difficulties, int repetitionsPerCell, int baseSeed,
            string gameVersion, string rulesVersion, string contentRevision)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            var plan = AnalyticsBatchPlan.Create(content.Fighters.Select(f => f == null ? null : f.FighterId),
                difficulties, repetitionsPerCell, baseSeed, gameVersion, rulesVersion, contentRevision);
            // Validate real static content before returning an executable plan.
            CreateSettings(content, plan.Matches[0]);
            return plan;
        }

        public static MatchSettings CreateSettings(ReleaseMatchContent content, AnalyticsBatchMatchPlan match)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            if (match == null) throw new ArgumentNullException(nameof(match));
            return content.CreateSettings(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
                match.Difficulty, match.Seed, match.PlayerOneFighterId, match.PlayerTwoFighterId);
        }

        public static AnalyticsBatchCoordinator CreateCoordinator(ReleaseMatchContent content,
            AnalyticsBatchPlan plan, AnalyticsSettings policy, bool continueOnFailure = false,
            int maximumTicks = AnalyticsBatchMatchRunner.DefaultMaximumTicks,
            int maximumStallTicks = AnalyticsBatchMatchRunner.DefaultStallTicks)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            // A development smoke plan may use a subset, but cannot reference
            // unapproved fighter identities or silently substitute other assets.
            CreateSettings(content, plan.Matches[0]);
            var ids = new HashSet<string>(content.Fighters.Select(f => f.FighterId), StringComparer.Ordinal);
            if (plan.FighterIds.Any(id => !ids.Contains(id)))
                throw new ArgumentException("Batch plan contains a fighter not present in release content.", nameof(plan));
            return new AnalyticsBatchCoordinator(plan, match => CreateSettings(content, match),
                policy, continueOnFailure, maximumTicks, maximumStallTicks);
        }
    }
}
