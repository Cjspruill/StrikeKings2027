using System;
using System.Globalization;
using System.Text;

namespace StrikeKings.Analytics
{
    // Version 2 explicit scalar projection. No reflection or serialization
    // of runtime objects: JSON and normalized CSV share identical columns.
    // CohortIndex/FighterIndex are deterministic report-local join keys.
    internal static class AnalyticsBalanceReportProjection
    {
        internal static AnalyticsExportFile[] Build(AnalyticsBalanceAnalysisResult a,
            AnalyticsExportFormat format, AnalyticsRecordQuery query, bool skipInvalid, int maximumBytes)
        {
            bool json = format == AnalyticsExportFormat.Json;
            var budget = new ByteBudget(maximumBytes);
            var manifest = new Table(budget, json, "Manifest", "balance_manifest.csv",
                "ReportVersion", "AnalysisVersion", "CandidateFileCount", "ValidRecordCount",
                "MatchedRecordCount", "CompletedCaptureCount", "AbortedCaptureCount", "PartialCaptureCount",
                "GroupedCaptureCount", "ExcludedCaptureCount", "CohortCount", "DiscoveryIssueCount",
                "SkipInvalidRecordsRequested", "SkippedInvalidRecords", "KindFilter", "FighterIdFilter",
                "MatchModeFilter", "AIDifficultyFilter", "FromInclusiveUtc", "ToExclusiveUtc", "DateBasis");
            var cohorts = new Table(budget, json, "Cohorts", "balance_cohorts.csv",
                "CohortIndex", "StorageVersion", "GameVersion", "RulesVersion", "MatchMode",
                "IsAutomatedPlaytest", "OpeningPlayerIndex", "PlayerOneFighterId", "PlayerTwoFighterId",
                "PlayerOneControllerType", "PlayerTwoControllerType", "PlayerOneAIDifficulty",
                "PlayerTwoAIDifficulty", "PlayerOneStartingDurability", "PlayerTwoStartingDurability",
                "CaptureCount", "CompletedCount", "AbortedCount", "PartialCount",
                "CompletedWithFullRecordCount", "CompletedWithoutFullRecordCount", "ProcessingFaultCount",
                "PlayerOneWins", "PlayerTwoWins", "OpeningSeatWins", "NonOpeningSeatWins",
                "WinRateDenominator", "PlayerOneWinRate", "PlayerTwoWinRate", "OpeningSeatWinRate",
                "CardStatisticsSampleCount", "MissingCardStatisticsCount", "EffectStatisticsSampleCount",
                "MissingEffectStatisticsCount", "EffectAttributionSampleCount",
                "InconsistentEffectAttributionCount", "MissingEffectAttributionCount",
                "CompletedLengthSampleCount", "TotalTurns", "TotalRounds", "AverageTurns", "AverageRounds",
                "WallClockSampleCount", "MissingWallClockCount", "AdjustedWallClockCount",
                "TotalWallClockSeconds", "AverageWallClockSeconds", "ElapsedSampleCount", "MissingElapsedCount",
                "TotalElapsedSeconds", "AverageElapsedSeconds", "ActiveDurationSampleCount", "AverageActiveSeconds",
                "ContentRevision", "InputScheme", "ReactionClaimDurationSeconds", "CardDatabaseRevision", "ContentFingerprint");
            var matches = new Table(budget, json, "MatchIds", "balance_match_ids.csv",
                "CohortIndex", "MatchId");
            var participants = new Table(budget, json, "ParticipantSummaries", "balance_participants.csv",
                "CohortIndex", "PlayerIndex", "IsOpeningSeat", "FighterId", "ControllerType", "AIDifficulty",
                "StartingDurability", "CaptureAppearances", "CompletedAppearances", "AbortedAppearances",
                "PartialAppearances", "Wins", "Losses", "WinRateDenominator", "WinRate",
                "StatisticsSampleCount", "MissingStatisticsCount", "WinnerStatisticsSampleCount",
                "LoserStatisticsSampleCount", "TotalFinalDurability", "TotalFinalEnergy", "AttacksAttempted",
                "AttacksLanded", "AttacksMissed", "DamageDealt", "DamageReceived", "EnergyGained",
                "EnergySpent", "CardsDrawn", "CardsDiscarded", "DeckRefreshes", "WinnerFinalDurabilityTotal",
                "LoserFinalDurabilityTotal", "ContactRateDenominator", "ContactRate", "MissRate",
                "AverageFinalDurability", "AverageFinalEnergy", "AverageAttacksAttempted",
                "AverageAttacksLanded", "AverageAttacksMissed", "AverageDamageDealt", "AverageDamageReceived",
                "AverageEnergyGained", "AverageEnergySpent", "AverageCardsDrawn", "AverageCardsDiscarded",
                "AverageDeckRefreshes", "AverageWinnerFinalDurability", "AverageLoserFinalDurability");
            var fighters = new Table(budget, json, "FighterSummaries", "balance_fighters.csv",
                "CohortIndex", "FighterIndex", "FighterId", "ControllerType", "AIDifficulty",
                "StartingDurability", "CaptureAppearances", "CompletedAppearances", "AbortedAppearances",
                "PartialAppearances", "Wins", "Losses", "WinRateDenominator", "WinRate",
                "StatisticsSampleCount", "MissingStatisticsCount", "WinnerStatisticsSampleCount",
                "LoserStatisticsSampleCount", "TotalFinalDurability", "TotalFinalEnergy", "AttacksAttempted",
                "AttacksLanded", "AttacksMissed", "DamageDealt", "DamageReceived", "EnergyGained",
                "EnergySpent", "CardsDrawn", "CardsDiscarded", "DeckRefreshes", "WinnerFinalDurabilityTotal",
                "LoserFinalDurabilityTotal", "ContactRateDenominator", "ContactRate", "MissRate",
                "AverageFinalDurability", "AverageFinalEnergy", "AverageAttacksAttempted",
                "AverageAttacksLanded", "AverageAttacksMissed", "AverageDamageDealt", "AverageDamageReceived",
                "AverageEnergyGained", "AverageEnergySpent", "AverageCardsDrawn", "AverageCardsDiscarded",
                "AverageDeckRefreshes", "AverageWinnerFinalDurability", "AverageLoserFinalDurability");
            var fighterSeats = new Table(budget, json, "FighterSeats", "balance_fighter_seats.csv",
                "CohortIndex", "FighterIndex", "PlayerIndex");
            var cards = new Table(budget, json, "CardSummaries", "balance_cards.csv",
                "CohortIndex", "CardId", "PlayerIndex", "FighterId", "ControllerType", "AIDifficulty",
                "IsOpeningSeat", "AvailableMatchCount", "ObservedMatchCount", "DrawnMatchCount",
                "PlayedMatchCount", "DiscardedMatchCount", "ResolvedMatchCount", "AttemptedMatchCount",
                "WinsWhenPlayed", "LossesWhenPlayed", "PlayedWinRateDenominator", "PlayedWinRate",
                "TimesDrawn", "TimesPlayed", "TimesDiscarded", "TimesResolved", "AttacksAttempted",
                "AttacksLanded", "AttacksMissed", "DamageDealt", "EnergySpent", "DrawnMatchRate",
                "PlayedMatchRate", "ResolvedMatchRate", "AverageDrawsPerAvailableMatch",
                "AveragePlaysPerAvailableMatch", "AverageDiscardsPerAvailableMatch",
                "AverageResolutionsPerAvailableMatch", "AverageDamagePerAvailableMatch",
                "AverageEnergyPerAvailableMatch", "PlaysPerDraw", "ResolutionsPerPlay",
                "ContactRateDenominator", "ContactRate", "MissRate", "AverageDamagePerRecordedAttempt",
                "AverageDamagePerRecordedContact", "DamagePerEnergySpent");
            var effects = new Table(budget, json, "EffectSummaries", "balance_effects.csv",
                "CohortIndex", "TargetPlayerIndex", "EffectId", "TargetFighterId", "TargetControllerType",
                "TargetAIDifficulty", "IsTargetOpeningSeat", "AvailableMatchCount", "ObservedMatchCount",
                "AppliedMatchCount", "RefreshedMatchCount", "ActivatedMatchCount", "TriggeredMatchCount",
                "ConsumedMatchCount", "ExpiredMatchCount", "RemovedMatchCount", "WinsWhenTriggered",
                "LossesWhenTriggered", "TriggeredWinRateDenominator", "TriggeredWinRate", "TimesApplied",
                "TimesRefreshed", "TimesTriggered", "TimesConsumed", "TimesExpired", "TimesRemoved",
                "TotalActivations", "AppliedMatchRate", "ActivatedMatchRate", "TriggeredMatchRate",
                "AverageApplicationsPerAvailableMatch", "AverageRefreshesPerAvailableMatch",
                "AverageTriggersPerAvailableMatch", "AverageConsumptionsPerAvailableMatch",
                "AverageExpirationsPerAvailableMatch", "AverageRemovalsPerAvailableMatch",
                "RefreshShareOfActivations", "TriggersPerActivation", "ConsumptionsPerActivation",
                "ExpirationsPerActivation", "RemovalsPerActivation");
            var attributions = new Table(budget, json, "EffectAttributionSummaries", "balance_effect_attributions.csv",
                "CohortIndex", "SourcePlayerIndex", "TargetPlayerIndex", "EffectId", "SourceCardId",
                "HasSourceCard", "SourceFighterId", "TargetFighterId", "SourceControllerType",
                "SourceAIDifficulty", "IsSourceOpeningSeat", "AvailableMatchCount", "ObservedMatchCount",
                "AppliedMatchCount", "RefreshedMatchCount", "ActivatedMatchCount", "TriggeredMatchCount",
                "ConsumedMatchCount", "ExpiredMatchCount", "RemovedMatchCount", "WinsWhenTriggered",
                "LossesWhenTriggered", "TriggeredWinRateDenominator", "TriggeredWinRate", "TimesApplied",
                "TimesRefreshed", "TimesTriggered", "TimesConsumed", "TimesExpired", "TimesRemoved",
                "TotalActivations", "AppliedMatchRate", "ActivatedMatchRate", "TriggeredMatchRate",
                "AverageApplicationsPerAvailableMatch", "AverageRefreshesPerAvailableMatch",
                "AverageTriggersPerAvailableMatch", "AverageConsumptionsPerAvailableMatch",
                "AverageExpirationsPerAvailableMatch", "AverageRemovalsPerAvailableMatch",
                "RefreshShareOfActivations", "TriggersPerActivation", "ConsumptionsPerActivation",
                "ExpirationsPerActivation", "RemovalsPerActivation");
            var reactions = new Table(budget, json, "ReactionSummaries", "balance_reactions.csv",
                "CohortIndex", "PlayerIndex", "FighterId", "ControllerType", "AIDifficulty", "IsOpeningSeat",
                "CompletedMatchCount", "StatisticsSampleCount", "MissingStatisticsCount",
                "ObservationSampleCount", "InconsistentObservationCount", "MissingObservationCount",
                "MatchesWithClassifiedWindows", "MatchesWithClaims", "MatchesWithSubmissions",
                "WindowsOffered", "WindowsClaimed", "WindowsDeclined", "WindowsTimedOut", "WindowsCanceled",
                "ReactionsSubmitted", "ReactionsResolved", "ClaimRateDenominator", "ResolutionRateDenominator",
                "ClaimRate", "DeclineRate", "TimeoutRate", "CancellationRate", "ReactionResolutionRate",
                "ReactionsSubmittedPerClaim", "AverageClassifiedWindowsPerMatch", "AverageClaimsPerMatch",
                "AverageSubmissionsPerMatch", "ObservedWindowsOffered", "ObservedClassifiedWindows",
                "PendingUnclassifiedWindows", "ObservedWindowsClaimed", "ObservedReactionsSubmitted",
                "ObservedReactionsResolved", "DeclinedAfterClaim", "CanceledAfterClaim",
                "WindowsWithAdditionalSelections", "AdditionalReactionsSubmitted",
                "AdditionalReactionsResolved", "ObservedClaimRate", "ClassificationRate",
                "PostClaimDeclineRate", "PostClaimCancellationRate", "AdditionalSelectionWindowRate",
                "AdditionalReactionResolutionRate", "ClaimDurationSampleCount", "AverageClaimSeconds",
                "ClaimTimingCoverage", "SelectionDurationSampleCount", "AverageSelectionSeconds", "PreClaimDeclineDurationSampleCount", "AveragePreClaimDeclineSeconds", "PostClaimDeclineDurationSampleCount", "AveragePostClaimDeclineSeconds", "TimeoutDurationSampleCount", "AverageTimeoutSeconds");
            var exits = new Table(budget, json, "ExitReasons", "balance_exit_reasons.csv",
                "CohortIndex", "Kind", "Reason", "CaptureCount");
            var excluded = new Table(budget, json, "ExcludedCaptures", "balance_excluded_captures.csv",
                "MatchId", "Kind", "Reason");
            var issues = new Table(budget, json, "Issues", "balance_issues.csv",
                "Kind", "MatchId", "Category", "FileName");
            manifest.Add(
                AnalyticsBalanceReportBuilder.CurrentReportVersion, a.AnalysisVersion, a.CandidateFileCount,
                a.ValidRecordCount, a.MatchedRecordCount, a.CompletedCaptureCount, a.AbortedCaptureCount,
                a.PartialCaptureCount, a.GroupedCaptureCount, a.ExcludedCaptureCount, a.Cohorts.Count,
                a.Issues.Count, skipInvalid, a.SkippedInvalidRecords, query.Kind?.ToString(), query.FighterId,
                query.MatchMode, query.AIDifficulty, Date(query.FromInclusiveUtc), Date(query.ToExclusiveUtc),
                query.DateBasis.ToString());
            for (int i = 0; i < a.Cohorts.Count; i++)
            {
                var c = a.Cohorts[i];
                cohorts.Add(
                    i, c.Key.StorageVersion, c.Key.GameVersion, c.Key.RulesVersion, c.Key.MatchMode,
                    c.Key.IsAutomatedPlaytest, c.Key.OpeningPlayerIndex, c.Key.PlayerOneFighterId,
                    c.Key.PlayerTwoFighterId, c.Key.PlayerOneControllerType, c.Key.PlayerTwoControllerType,
                    c.Key.PlayerOneAIDifficulty, c.Key.PlayerTwoAIDifficulty,
                    c.Key.PlayerOneStartingDurability, c.Key.PlayerTwoStartingDurability, c.CaptureCount,
                    c.CompletedCount, c.AbortedCount, c.PartialCount, c.CompletedWithFullRecordCount,
                    c.CompletedWithoutFullRecordCount, c.ProcessingFaultCount, c.PlayerOneWins,
                    c.PlayerTwoWins, c.OpeningSeatWins, c.NonOpeningSeatWins, c.WinRateDenominator,
                    c.PlayerOneWinRate, c.PlayerTwoWinRate, c.OpeningSeatWinRate, c.CardStatisticsSampleCount,
                    c.MissingCardStatisticsCount, c.EffectStatisticsSampleCount,
                    c.MissingEffectStatisticsCount, c.EffectAttributionSampleCount,
                    c.InconsistentEffectAttributionCount, c.MissingEffectAttributionCount,
                    c.MatchMetrics.CompletedLengthSampleCount, c.MatchMetrics.TotalTurns, c.MatchMetrics.TotalRounds,
                    c.MatchMetrics.AverageTurns, c.MatchMetrics.AverageRounds,
                    c.MatchMetrics.WallClockSampleCount, c.MatchMetrics.MissingWallClockCount,
                    c.MatchMetrics.AdjustedWallClockCount, c.MatchMetrics.TotalWallClockSeconds,
                    c.MatchMetrics.AverageWallClockSeconds, c.MatchMetrics.ElapsedSampleCount,
                    c.MatchMetrics.MissingElapsedCount, c.MatchMetrics.TotalElapsedSeconds,
                    c.MatchMetrics.AverageElapsedSeconds, c.MatchMetrics.ActiveDurationSampleCount,
                    c.MatchMetrics.AverageActiveSeconds, c.Key.ContentRevision, c.Key.InputScheme,
                    c.Key.ReactionClaimDurationSeconds, c.Key.CardDatabaseRevision, c.Key.ContentFingerprint);
                foreach (var x in c.ExitReasons)
                    exits.Add(i, x.Kind, x.Reason, x.CaptureCount);
                foreach (var id in c.MatchIds) matches.Add(i, id.ToString("D"));
                foreach (var p in c.ParticipantSummaries)
                    participants.Add(
                        i, p.PlayerIndex, p.IsOpeningSeat, p.FighterId, p.ControllerType, p.AIDifficulty,
                        p.StartingDurability, p.Metrics.CaptureAppearances, p.Metrics.CompletedAppearances,
                        p.Metrics.AbortedAppearances, p.Metrics.PartialAppearances, p.Metrics.Wins,
                        p.Metrics.Losses, p.Metrics.WinRateDenominator, p.Metrics.WinRate,
                        p.Metrics.StatisticsSampleCount, p.Metrics.MissingStatisticsCount,
                        p.Metrics.WinnerStatisticsSampleCount, p.Metrics.LoserStatisticsSampleCount,
                        p.Metrics.TotalFinalDurability, p.Metrics.TotalFinalEnergy, p.Metrics.AttacksAttempted,
                        p.Metrics.AttacksLanded, p.Metrics.AttacksMissed, p.Metrics.DamageDealt,
                        p.Metrics.DamageReceived, p.Metrics.EnergyGained, p.Metrics.EnergySpent,
                        p.Metrics.CardsDrawn, p.Metrics.CardsDiscarded, p.Metrics.DeckRefreshes,
                        p.Metrics.WinnerFinalDurabilityTotal, p.Metrics.LoserFinalDurabilityTotal,
                        p.Metrics.ContactRateDenominator, p.Metrics.ContactRate, p.Metrics.MissRate,
                        p.Metrics.AverageFinalDurability, p.Metrics.AverageFinalEnergy,
                        p.Metrics.AverageAttacksAttempted, p.Metrics.AverageAttacksLanded,
                        p.Metrics.AverageAttacksMissed, p.Metrics.AverageDamageDealt,
                        p.Metrics.AverageDamageReceived, p.Metrics.AverageEnergyGained,
                        p.Metrics.AverageEnergySpent, p.Metrics.AverageCardsDrawn,
                        p.Metrics.AverageCardsDiscarded, p.Metrics.AverageDeckRefreshes,
                        p.Metrics.AverageWinnerFinalDurability, p.Metrics.AverageLoserFinalDurability);
                for (int j = 0; j < c.FighterSummaries.Count; j++)
                {
                    var f = c.FighterSummaries[j];
                    fighters.Add(
                        i, j, f.FighterId, f.ControllerType, f.AIDifficulty, f.StartingDurability,
                        f.Metrics.CaptureAppearances, f.Metrics.CompletedAppearances,
                        f.Metrics.AbortedAppearances, f.Metrics.PartialAppearances, f.Metrics.Wins,
                        f.Metrics.Losses, f.Metrics.WinRateDenominator, f.Metrics.WinRate,
                        f.Metrics.StatisticsSampleCount, f.Metrics.MissingStatisticsCount,
                        f.Metrics.WinnerStatisticsSampleCount, f.Metrics.LoserStatisticsSampleCount,
                        f.Metrics.TotalFinalDurability, f.Metrics.TotalFinalEnergy, f.Metrics.AttacksAttempted,
                        f.Metrics.AttacksLanded, f.Metrics.AttacksMissed, f.Metrics.DamageDealt,
                        f.Metrics.DamageReceived, f.Metrics.EnergyGained, f.Metrics.EnergySpent,
                        f.Metrics.CardsDrawn, f.Metrics.CardsDiscarded, f.Metrics.DeckRefreshes,
                        f.Metrics.WinnerFinalDurabilityTotal, f.Metrics.LoserFinalDurabilityTotal,
                        f.Metrics.ContactRateDenominator, f.Metrics.ContactRate, f.Metrics.MissRate,
                        f.Metrics.AverageFinalDurability, f.Metrics.AverageFinalEnergy,
                        f.Metrics.AverageAttacksAttempted, f.Metrics.AverageAttacksLanded,
                        f.Metrics.AverageAttacksMissed, f.Metrics.AverageDamageDealt,
                        f.Metrics.AverageDamageReceived, f.Metrics.AverageEnergyGained,
                        f.Metrics.AverageEnergySpent, f.Metrics.AverageCardsDrawn,
                        f.Metrics.AverageCardsDiscarded, f.Metrics.AverageDeckRefreshes,
                        f.Metrics.AverageWinnerFinalDurability, f.Metrics.AverageLoserFinalDurability);
                    foreach (var seat in f.PlayerIndices) fighterSeats.Add(i, j, seat);
                }
                foreach (var x in c.CardSummaries)
                    cards.Add(
                        i, x.CardId, x.PlayerIndex, x.FighterId, x.ControllerType, x.AIDifficulty,
                        x.IsOpeningSeat, x.AvailableMatchCount, x.ObservedMatchCount, x.DrawnMatchCount,
                        x.PlayedMatchCount, x.DiscardedMatchCount, x.ResolvedMatchCount, x.AttemptedMatchCount,
                        x.WinsWhenPlayed, x.LossesWhenPlayed, x.PlayedWinRateDenominator, x.PlayedWinRate,
                        x.TimesDrawn, x.TimesPlayed, x.TimesDiscarded, x.TimesResolved, x.AttacksAttempted,
                        x.AttacksLanded, x.AttacksMissed, x.DamageDealt, x.EnergySpent, x.DrawnMatchRate,
                        x.PlayedMatchRate, x.ResolvedMatchRate, x.AverageDrawsPerAvailableMatch,
                        x.AveragePlaysPerAvailableMatch, x.AverageDiscardsPerAvailableMatch,
                        x.AverageResolutionsPerAvailableMatch, x.AverageDamagePerAvailableMatch,
                        x.AverageEnergyPerAvailableMatch, x.PlaysPerDraw, x.ResolutionsPerPlay,
                        x.ContactRateDenominator, x.ContactRate, x.MissRate, x.AverageDamagePerRecordedAttempt,
                        x.AverageDamagePerRecordedContact, x.DamagePerEnergySpent);
                foreach (var x in c.EffectSummaries)
                    effects.Add(
                        i, x.TargetPlayerIndex, x.EffectId, x.TargetFighterId, x.TargetControllerType,
                        x.TargetAIDifficulty, x.IsTargetOpeningSeat, x.Metrics.AvailableMatchCount,
                        x.Metrics.ObservedMatchCount, x.Metrics.AppliedMatchCount,
                        x.Metrics.RefreshedMatchCount, x.Metrics.ActivatedMatchCount,
                        x.Metrics.TriggeredMatchCount, x.Metrics.ConsumedMatchCount,
                        x.Metrics.ExpiredMatchCount, x.Metrics.RemovedMatchCount, x.Metrics.WinsWhenTriggered,
                        x.Metrics.LossesWhenTriggered, x.Metrics.TriggeredWinRateDenominator,
                        x.Metrics.TriggeredWinRate, x.Metrics.TimesApplied, x.Metrics.TimesRefreshed,
                        x.Metrics.TimesTriggered, x.Metrics.TimesConsumed, x.Metrics.TimesExpired,
                        x.Metrics.TimesRemoved, x.Metrics.TotalActivations, x.Metrics.AppliedMatchRate,
                        x.Metrics.ActivatedMatchRate, x.Metrics.TriggeredMatchRate,
                        x.Metrics.AverageApplicationsPerAvailableMatch,
                        x.Metrics.AverageRefreshesPerAvailableMatch,
                        x.Metrics.AverageTriggersPerAvailableMatch,
                        x.Metrics.AverageConsumptionsPerAvailableMatch,
                        x.Metrics.AverageExpirationsPerAvailableMatch,
                        x.Metrics.AverageRemovalsPerAvailableMatch, x.Metrics.RefreshShareOfActivations,
                        x.Metrics.TriggersPerActivation, x.Metrics.ConsumptionsPerActivation,
                        x.Metrics.ExpirationsPerActivation, x.Metrics.RemovalsPerActivation);
                foreach (var x in c.EffectAttributionSummaries)
                    attributions.Add(
                        i, x.SourcePlayerIndex, x.TargetPlayerIndex, x.EffectId, x.SourceCardId,
                        x.HasSourceCard, x.SourceFighterId, x.TargetFighterId, x.SourceControllerType,
                        x.SourceAIDifficulty, x.IsSourceOpeningSeat, x.Metrics.AvailableMatchCount,
                        x.Metrics.ObservedMatchCount, x.Metrics.AppliedMatchCount,
                        x.Metrics.RefreshedMatchCount, x.Metrics.ActivatedMatchCount,
                        x.Metrics.TriggeredMatchCount, x.Metrics.ConsumedMatchCount,
                        x.Metrics.ExpiredMatchCount, x.Metrics.RemovedMatchCount, x.Metrics.WinsWhenTriggered,
                        x.Metrics.LossesWhenTriggered, x.Metrics.TriggeredWinRateDenominator,
                        x.Metrics.TriggeredWinRate, x.Metrics.TimesApplied, x.Metrics.TimesRefreshed,
                        x.Metrics.TimesTriggered, x.Metrics.TimesConsumed, x.Metrics.TimesExpired,
                        x.Metrics.TimesRemoved, x.Metrics.TotalActivations, x.Metrics.AppliedMatchRate,
                        x.Metrics.ActivatedMatchRate, x.Metrics.TriggeredMatchRate,
                        x.Metrics.AverageApplicationsPerAvailableMatch,
                        x.Metrics.AverageRefreshesPerAvailableMatch,
                        x.Metrics.AverageTriggersPerAvailableMatch,
                        x.Metrics.AverageConsumptionsPerAvailableMatch,
                        x.Metrics.AverageExpirationsPerAvailableMatch,
                        x.Metrics.AverageRemovalsPerAvailableMatch, x.Metrics.RefreshShareOfActivations,
                        x.Metrics.TriggersPerActivation, x.Metrics.ConsumptionsPerActivation,
                        x.Metrics.ExpirationsPerActivation, x.Metrics.RemovalsPerActivation);
                foreach (var x in c.ReactionSummaries)
                    reactions.Add(
                        i, x.PlayerIndex, x.FighterId, x.ControllerType, x.AIDifficulty, x.IsOpeningSeat,
                        x.CompletedMatchCount, x.StatisticsSampleCount, x.MissingStatisticsCount,
                        x.ObservationSampleCount, x.InconsistentObservationCount, x.MissingObservationCount,
                        x.MatchesWithClassifiedWindows, x.MatchesWithClaims, x.MatchesWithSubmissions,
                        x.WindowsOffered, x.WindowsClaimed, x.WindowsDeclined, x.WindowsTimedOut,
                        x.WindowsCanceled, x.ReactionsSubmitted, x.ReactionsResolved, x.ClaimRateDenominator,
                        x.ResolutionRateDenominator, x.ClaimRate, x.DeclineRate, x.TimeoutRate,
                        x.CancellationRate, x.ReactionResolutionRate, x.ReactionsSubmittedPerClaim,
                        x.AverageClassifiedWindowsPerMatch, x.AverageClaimsPerMatch,
                        x.AverageSubmissionsPerMatch, x.ObservedWindowsOffered, x.ObservedClassifiedWindows,
                        x.PendingUnclassifiedWindows, x.ObservedWindowsClaimed, x.ObservedReactionsSubmitted,
                        x.ObservedReactionsResolved, x.DeclinedAfterClaim, x.CanceledAfterClaim,
                        x.WindowsWithAdditionalSelections, x.AdditionalReactionsSubmitted,
                        x.AdditionalReactionsResolved, x.ObservedClaimRate, x.ClassificationRate,
                        x.PostClaimDeclineRate, x.PostClaimCancellationRate, x.AdditionalSelectionWindowRate,
                        x.AdditionalReactionResolutionRate, x.ClaimDurationSampleCount, x.AverageClaimSeconds,
                        x.ClaimTimingCoverage, x.SelectionDurationSampleCount, x.AverageSelectionSeconds, x.PreClaimDeclineDurationSampleCount, x.AveragePreClaimDeclineSeconds, x.PostClaimDeclineDurationSampleCount, x.AveragePostClaimDeclineSeconds, x.TimeoutDurationSampleCount, x.AverageTimeoutSeconds);
            }
            foreach (var x in a.ExcludedCaptures) excluded.Add(x.MatchId.ToString("D"), x.Kind.ToString(), x.Reason.ToString());
            foreach (var x in a.Issues) issues.Add(x.Kind.ToString(), x.MatchId?.ToString("D"),
                x.Category?.ToString(), x.FileName);
            var tables = new[] { manifest, cohorts, matches, participants, fighters, fighterSeats, cards, effects, attributions, reactions, excluded, issues, exits };
            if (!json)
            {
                var files = new AnalyticsExportFile[tables.Length];
                for (int i = 0; i < tables.Length; i++) files[i] = tables[i].FinishCsv();
                return files;
            }

            const string open = "{";
            const string close = "}";
            budget.Add(open);
            budget.Add(close);
            var combined = new StringBuilder(open);
            for (int i = 0; i < tables.Length; i++)
            {
                if (i > 0) { budget.Add(","); combined.Append(','); }
                combined.Append(tables[i].FinishJson());
            }
            combined.Append(close);
            return new[] { new AnalyticsExportFile("balance_report.json", combined.ToString(), budget.Total) };
        }

        private static string Date(DateTimeOffset? value) =>
            value.HasValue ? value.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) : null;

        private sealed class ByteBudget
        {
            private readonly int maximum;
            internal int Total { get; private set; }
            internal ByteBudget(int maximum)
            {
                if (maximum < 0) throw new ArgumentOutOfRangeException(nameof(maximum));
                this.maximum = maximum;
            }
            internal int Add(string text)
            {
                int size = AnalyticsExportBuilder.Utf8.GetByteCount(text);
                if (size > maximum - Total) throw new AnalyticsExportBuilder.ExportLimitException();
                Total += size;
                return size;
            }
        }

        private sealed class Table
        {
            private readonly ByteBudget budget;
            private readonly bool json;
            private readonly string fileName;
            private readonly string[] headers;
            private readonly StringBuilder text = new StringBuilder();
            private int bytes;
            private bool hasRows;

            internal Table(ByteBudget budget, bool json, string jsonName, string fileName, params string[] headers)
            {
                this.budget = budget;
                this.json = json;
                this.fileName = fileName;
                this.headers = headers;
                Append(json ? Quote(jsonName) + ":[" : string.Join(",", headers) + "\r\n");
            }

            private void Append(string value)
            {
                bytes += budget.Add(value);
                text.Append(value);
            }

            internal void Add(params object[] cells)
            {
                if (cells.Length != headers.Length)
                    throw new InvalidOperationException("Balance report column count mismatch.");
                var row = new StringBuilder();
                if (json)
                {
                    if (hasRows) row.Append(',');
                    row.Append('{');
                }
                for (int i = 0; i < cells.Length; i++)
                {
                    if (i != 0) row.Append(',');
                    if (json)
                    {
                        row.Append(Quote(headers[i])).Append(':').Append(JsonValue(cells[i]));
                    }
                    else row.Append(AnalyticsCsvExportProjection.Format(cells[i]));
                }
                row.Append(json ? "}" : "\r\n");
                Append(row.ToString());
                hasRows = true;
            }

            internal AnalyticsExportFile FinishCsv() => new AnalyticsExportFile(fileName, text.ToString(), bytes);
            internal string FinishJson()
            {
                Append("]");
                return text.ToString();
            }
        }

        private static string JsonValue(object value)
        {
            if (value == null) return "null";
            if (value is string str) return Quote(str);
            if (value is bool boolean) return boolean ? "true" : "false";
            if (value is double number)
            {
                if (double.IsNaN(number) || double.IsInfinity(number))
                    throw new InvalidOperationException("Non-finite balance metric.");
                return number.ToString("R", CultureInfo.InvariantCulture);
            }
            if (value is int i) return i.ToString(CultureInfo.InvariantCulture);
            if (value is long l) return l.ToString(CultureInfo.InvariantCulture);
            throw new InvalidOperationException("Unexpected balance report cell type.");
        }

        // RFC 8259 JSON strings; leave valid Unicode unchanged, with strict
        // UTF-8 validation in the byte budget (invalid surrogate rejected).
        private static string Quote(string value)
        {
            var result = new StringBuilder();
            result.Append('"');
            foreach (char ch in value)
            {
                if (ch == '"' || ch == '\\') result.Append('\\').Append(ch);
                else if (ch < 32) result.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                else result.Append(ch);
            }
            return result.Append('"').ToString();
        }
    }
}
