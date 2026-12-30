using System;
using System.Globalization;
using System.Text;

namespace StrikeKings.Analytics
{
    // Explicit allowlisted normalized CSV schema. All text cells are quoted;
    // spreadsheet formula-like strings are prefixed with an apostrophe.
    // JSON remains the lossless representation of unmodified string values.
    internal static class AnalyticsCsvExportProjection
    {
        internal static AnalyticsExportFile[] Build(AnalyticsStorageWire.Envelope[] rows, AnalyticsDiscoveryReport report)
        {
            var budget = new ByteBudget();
            var manifest = new Table(budget, "manifest.csv", "ExportVersion", "StorageVersion", "RecordCount", "CandidateFileCount",
                "ValidRecordCount", "DiscoveryIssueCount", "SkippedInvalidRecords");
            manifest.Add(AnalyticsExportBuilder.CurrentExportVersion, AnalyticsStorageCodec.CurrentStorageVersion,
                rows.Length, report.CandidateFileCount, report.ValidRecordCount, report.Issues.Count, report.Issues.Count != 0);
            var matches = new Table(budget, "matches.csv",
                "StorageVersion", "Kind", "MatchId", "Seed", "Reason", "LastSequenceNumber", "LastFullyProcessedSequence", "HasProcessingFault", "LastObservedTurn", "LastObservedRound", "HasStarted", "HasTerminalEvent", "CaptureClosedAtUtc", "CapturedElapsedTicks", "HasStartInfo", "HasMetadata", "HasFinalizedMatch", "HasPlayerOneStatistics", "HasPlayerTwoStatistics", "HasCardStatistics", "HasEffectStatistics", "HasEffectAttributions", "HasReactionStatistics", "HasReactionObservations", "HasEventTally", "ActiveGameplayTicks");
            var starts = new Table(budget, "match_start.csv",
                "MatchId", "Seed", "MatchMode", "OpeningPlayerIndex", "GameVersion", "RulesVersion", "StartedAtUtc", "PlayerOneFighterId", "PlayerTwoFighterId", "PlayerOneStartingDurability", "PlayerTwoStartingDurability", "ContentRevision", "InputScheme", "ReactionClaimDurationSeconds", "DevelopmentScenarioId", "CardDatabaseRevision", "ContentFingerprint");
            var metadata = new Table(budget, "match_metadata.csv",
                "MatchId", "GameVersion", "RulesVersion", "StartedAtUtc", "IsAutomatedPlaytest");
            var participants = new Table(budget, "participants.csv",
                "MatchId", "PlayerIndex", "FighterId", "ControllerType", "AIDifficulty", "StartingDurability");
            var terminal = new Table(budget, "match_terminal.csv",
                "MatchId", "TerminalSequenceNumber", "Status", "TotalTurns", "TotalRounds", "AbortReason", "WinnerPlayerIndex", "VictoryReason", "EndedAtUtc", "ObservedEndedAtUtc", "ElapsedTicks", "RecordAvailability", "RecordSchemaVersion", "HasOutcome");
            var outcomes = new Table(budget, "match_outcome.csv",
                "MatchId", "WinnerPlayerIndex", "VictoryReason", "TotalTurns", "TotalRounds", "CompletedAtUtc");
            var participantStats = new Table(budget, "participant_statistics.csv",
                "MatchId", "PlayerIndex", "FinalDurability", "FinalEnergy", "AttacksAttempted", "AttacksLanded", "AttacksMissed", "DamageDealt", "DamageReceived", "EnergyGained", "EnergySpent", "CardsDrawn", "CardsDiscarded", "DeckRefreshes");
            var cards = new Table(budget, "card_statistics.csv",
                "MatchId", "PlayerIndex", "CardId", "TimesDrawn", "TimesPlayed", "TimesDiscarded", "TimesResolved", "AttacksAttempted", "AttacksLanded", "AttacksMissed", "DamageDealt", "EnergySpent");
            var effects = new Table(budget, "effect_statistics.csv",
                "MatchId", "PlayerIndex", "EffectId", "TimesApplied", "TimesRefreshed", "TimesTriggered", "TimesConsumed", "TimesExpired", "TimesRemoved");
            var attributions = new Table(budget, "effect_attributions.csv",
                "MatchId", "SourcePlayerIndex", "SourceCardId", "TargetPlayerIndex", "EffectId", "TimesApplied", "TimesRefreshed", "TimesTriggered", "TimesConsumed", "TimesExpired", "TimesRemoved");
            var reactions = new Table(budget, "reaction_statistics.csv",
                "MatchId", "PlayerIndex", "WindowsOffered", "WindowsClaimed", "WindowsDeclined", "WindowsTimedOut", "WindowsCanceled", "ReactionsSubmitted", "ReactionsResolved");
            var observations = new Table(budget, "reaction_observations.csv",
                "MatchId", "PlayerIndex", "WindowsOffered", "WindowsClaimed", "WindowsDeclined", "WindowsTimedOut", "WindowsCanceled", "ReactionsSubmitted", "ReactionsResolved", "ObservedWindowsOffered", "DeclinedAfterClaim", "CanceledAfterClaim", "WindowsWithAdditionalSelections", "AdditionalReactionsSubmitted", "AdditionalReactionsResolved", "ClaimDurationSampleCount", "AverageClaimSeconds", "SelectionDurationSampleCount", "AverageSelectionSeconds", "PreClaimDeclineDurationSampleCount", "AveragePreClaimDeclineSeconds", "PostClaimDeclineDurationSampleCount", "AveragePostClaimDeclineSeconds", "TimeoutDurationSampleCount", "AverageTimeoutSeconds");
            var tally = new Table(budget, "event_tally.csv",
                "MatchId", "EventType", "PlayerOneSource", "PlayerTwoSource", "UnattributedSource");

            foreach (var r in rows)
            {
                matches.Add(r.StorageVersion, r.Kind, r.MatchId, r.Seed, r.Reason, r.LastSequenceNumber, r.LastFullyProcessedSequence, r.HasProcessingFault, r.LastObservedTurn, r.LastObservedRound, r.HasStarted, r.HasTerminalEvent, r.CaptureClosedAtUtc, r.CapturedElapsedTicks, r.StartInfo != null, r.Metadata != null, r.FinalizedMatch != null, r.PlayerOneStatistics != null, r.PlayerTwoStatistics != null, r.CardStatistics != null, r.EffectStatistics != null, r.EffectAttributions != null, r.ReactionStatistics != null, r.ReactionObservations != null, r.EventTally != null, r.ActiveGameplayTicks);
                if (r.StartInfo != null)
                    starts.Add(r.StartInfo.MatchId, r.StartInfo.Seed, r.StartInfo.MatchMode, r.StartInfo.OpeningPlayerIndex, r.StartInfo.GameVersion, r.StartInfo.RulesVersion, r.StartInfo.StartedAtUtc, r.StartInfo.PlayerOneFighterId, r.StartInfo.PlayerTwoFighterId, r.StartInfo.PlayerOneStartingDurability, r.StartInfo.PlayerTwoStartingDurability, r.StartInfo.ContentRevision, r.StartInfo.InputScheme, r.StartInfo.ReactionClaimDurationSeconds, r.StartInfo.DevelopmentScenarioId, r.StartInfo.CardDatabaseRevision, r.StartInfo.ContentFingerprint);
                if (r.Metadata != null)
                    metadata.Add(r.MatchId, r.Metadata.GameVersion, r.Metadata.RulesVersion, r.Metadata.StartedAtUtc, r.Metadata.IsAutomatedPlaytest);
                if (r.Metadata != null) foreach (var x in new[] { r.Metadata.PlayerOne, r.Metadata.PlayerTwo })
                    participants.Add(r.MatchId, x.PlayerIndex, x.FighterId, x.ControllerType, x.AIDifficulty, x.StartingDurability);
                if (r.FinalizedMatch != null)
                    terminal.Add(r.MatchId, r.FinalizedMatch.TerminalSequenceNumber, r.FinalizedMatch.Status, r.FinalizedMatch.TotalTurns, r.FinalizedMatch.TotalRounds, r.FinalizedMatch.AbortReason, r.FinalizedMatch.WinnerPlayerIndex, r.FinalizedMatch.VictoryReason, r.FinalizedMatch.EndedAtUtc, r.FinalizedMatch.ObservedEndedAtUtc, r.FinalizedMatch.ElapsedTicks, r.FinalizedMatch.RecordAvailability, r.FinalizedMatch.RecordSchemaVersion, r.FinalizedMatch.Outcome != null);
                if (r.FinalizedMatch?.Outcome != null)
                    outcomes.Add(r.MatchId, r.FinalizedMatch.Outcome.WinnerPlayerIndex, r.FinalizedMatch.Outcome.VictoryReason, r.FinalizedMatch.Outcome.TotalTurns, r.FinalizedMatch.Outcome.TotalRounds, r.FinalizedMatch.Outcome.CompletedAtUtc);
                foreach (var x in new[] { r.PlayerOneStatistics, r.PlayerTwoStatistics }) if (x != null)
                    participantStats.Add(r.MatchId, x.PlayerIndex, x.FinalDurability, x.FinalEnergy, x.AttacksAttempted, x.AttacksLanded, x.AttacksMissed, x.DamageDealt, x.DamageReceived, x.EnergyGained, x.EnergySpent, x.CardsDrawn, x.CardsDiscarded, x.DeckRefreshes);
                if (r.CardStatistics != null) foreach (var x in r.CardStatistics)
                    cards.Add(r.MatchId, x.PlayerIndex, x.CardId, x.TimesDrawn, x.TimesPlayed, x.TimesDiscarded, x.TimesResolved, x.AttacksAttempted, x.AttacksLanded, x.AttacksMissed, x.DamageDealt, x.EnergySpent);
                if (r.EffectStatistics != null) foreach (var x in r.EffectStatistics)
                    effects.Add(r.MatchId, x.PlayerIndex, x.EffectId, x.TimesApplied, x.TimesRefreshed, x.TimesTriggered, x.TimesConsumed, x.TimesExpired, x.TimesRemoved);
                if (r.EffectAttributions != null) foreach (var x in r.EffectAttributions)
                    attributions.Add(r.MatchId, x.SourcePlayerIndex, x.SourceCardId, x.Statistics.PlayerIndex, x.Statistics.EffectId, x.Statistics.TimesApplied, x.Statistics.TimesRefreshed, x.Statistics.TimesTriggered, x.Statistics.TimesConsumed, x.Statistics.TimesExpired, x.Statistics.TimesRemoved);
                if (r.ReactionStatistics != null) foreach (var x in r.ReactionStatistics)
                    reactions.Add(r.MatchId, x.PlayerIndex, x.WindowsOffered, x.WindowsClaimed, x.WindowsDeclined, x.WindowsTimedOut, x.WindowsCanceled, x.ReactionsSubmitted, x.ReactionsResolved);
                if (r.ReactionObservations != null) foreach (var x in r.ReactionObservations)
                    observations.Add(r.MatchId, x.Statistics.PlayerIndex, x.Statistics.WindowsOffered, x.Statistics.WindowsClaimed, x.Statistics.WindowsDeclined, x.Statistics.WindowsTimedOut, x.Statistics.WindowsCanceled, x.Statistics.ReactionsSubmitted, x.Statistics.ReactionsResolved, x.ObservedWindowsOffered, x.DeclinedAfterClaim, x.CanceledAfterClaim, x.WindowsWithAdditionalSelections, x.AdditionalReactionsSubmitted, x.AdditionalReactionsResolved, x.ClaimDurationSampleCount, x.AverageClaimSeconds, x.SelectionDurationSampleCount, x.AverageSelectionSeconds, x.PreClaimDeclineDurationSampleCount, x.AveragePreClaimDeclineSeconds, x.PostClaimDeclineDurationSampleCount, x.AveragePostClaimDeclineSeconds, x.TimeoutDurationSampleCount, x.AverageTimeoutSeconds);
                if (r.EventTally != null) foreach (var x in r.EventTally)
                    tally.Add(r.MatchId, x.EventType, x.PlayerOneSource, x.PlayerTwoSource, x.UnattributedSource);
            }
            return new[] { manifest.Finish(), matches.Finish(), starts.Finish(), metadata.Finish(), participants.Finish(), terminal.Finish(), outcomes.Finish(), participantStats.Finish(), cards.Finish(), effects.Finish(), attributions.Finish(), reactions.Finish(), observations.Finish(), tally.Finish() };
        }

        private sealed class ByteBudget
        {
            private int total;
            internal void Add(int bytes)
            {
                if (bytes > AnalyticsExportBuilder.MaximumExportBytes - total)
                    throw new AnalyticsExportBuilder.ExportLimitException();
                total += bytes;
            }
        }

        private sealed class Table
        {
            private readonly ByteBudget budget;
            private readonly string name;
            private readonly int columns;
            private readonly StringBuilder text = new StringBuilder();
            private int bytes;

            internal Table(ByteBudget budget, string name, params string[] headers)
            {
                this.budget = budget;
                this.name = name;
                columns = headers.Length;
                Append(string.Join(",", headers) + "\r\n");
            }

            private void Append(string line)
            {
                int size = AnalyticsExportBuilder.Utf8.GetByteCount(line);
                budget.Add(size);
                bytes += size;
                text.Append(line);
            }

            internal void Add(params object[] values)
            {
                if (values.Length != columns)
                    throw new InvalidOperationException("CSV column count mismatch.");
                var row = new StringBuilder();
                for (int i = 0; i < values.Length; i++)
                {
                    if (i != 0) row.Append(',');
                    row.Append(Format(values[i]));
                }
                row.Append("\r\n");
                Append(row.ToString());
            }

            internal AnalyticsExportFile Finish() => new AnalyticsExportFile(name, text.ToString(), bytes);
        }

        private static bool IsFormulaPrefix(char value) =>
            value == '=' || value == '+' || value == '-' || value == '@' ||
            value == '\uFF1D' || value == '\uFF0B' || value == '\uFF0D' || value == '\uFF20';

        internal static string Format(object value)
        {
            if (value == null) return string.Empty;
            if (value is bool boolean) return boolean ? "true" : "false";
            if (value is string str)
            {
                // Quoting alone does not prevent spreadsheet formula
                // interpretation. Inspect both leading control/format
                // characters and the first non-whitespace character.
                bool prefix = false;
                int i = 0;
                while (i < str.Length &&
                    (char.IsWhiteSpace(str[i]) || char.IsControl(str[i]) ||
                     char.GetUnicodeCategory(str[i]) == UnicodeCategory.Format))
                {
                    // Some importers discard leading spaces or format marks.
                    // Protect tab/line breaks anywhere in the leading run,
                    // not just at position zero.
                    if (str[i] == '\t' || str[i] == '\r' || str[i] == '\n')
                        prefix = true;
                    i++;
                }
                // Also cover fullwidth equivalents recognized by some
                // spreadsheet/locale normalization paths.
                if (i < str.Length && IsFormulaPrefix(str[i]))
                    prefix = true;
                if (prefix) str = "'" + str;
                return "\"" + str.Replace("\"", "\"\"") + "\"";
            }
            if (value is double number) return number.ToString("R", CultureInfo.InvariantCulture);
            if (value is IFormattable formattable) return formattable.ToString(null, CultureInfo.InvariantCulture);
            throw new InvalidOperationException("Unexpected CSV cell type.");
        }
    }
}
