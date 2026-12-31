using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using StrikeKings.Analytics;
using StrikeKings.Core;

namespace StrikeKings.Infrastructure
{
    // Descriptive release diagnostics. Only coordinator-admitted successful
    // matches contribute to win and length metrics. No inferred victories,
    // cross-difficulty pooling, balance thresholds or gameplay mutations.
    public sealed class ReleaseBalanceDiagnostics
    {
        public const int ReportVersion = 1;
        public Guid BatchId { get; }
        public string ProfileCsv { get; }
        public string FighterCsv { get; }
        public string MatchupCsv { get; }

        private sealed class Sample
        {
            internal AnalyticsBatchMatchPlan Match;
            internal int Winner;
            internal int Turns;
            internal int Rounds;
            internal bool Mirror => Match.PlayerOneFighterId == Match.PlayerTwoFighterId;
            internal string WinnerId => Winner == 0 ? Match.PlayerOneFighterId : Match.PlayerTwoFighterId;
            internal string OpeningId => Match.OpeningPlayerIndex == 0 ? Match.PlayerOneFighterId : Match.PlayerTwoFighterId;
            internal bool Contains(string id) => Match.PlayerOneFighterId == id || Match.PlayerTwoFighterId == id;
        }

        private ReleaseBalanceDiagnostics(Guid id, string profile, string fighter, string matchup)
        {
            BatchId = id;
            ProfileCsv = profile;
            FighterCsv = fighter;
            MatchupCsv = matchup;
        }

        public static ReleaseBalanceDiagnostics Build(AnalyticsBatchExecutionSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (!snapshot.IsTerminal || snapshot.PendingCount != 0)
                throw new InvalidOperationException("Diagnostics require a terminal batch with no pending cleanup.");
            var samples = new List<Sample>();
            foreach (var row in snapshot.Entries)
            {
                if (row.Status != AnalyticsBatchEntryStatus.Succeeded) continue;
                var capture = row.AcceptedCapture;
                var final = capture?.FinalizedMatch;
                if (row.RunResult?.Success != true || final?.CompletedRecord == null ||
                    !final.IsCompleted || !capture.HasTerminalEvent || capture.HasProcessingFault ||
                    capture.LastSequenceNumber != capture.LastFullyProcessedSequence ||
                    (final.WinnerPlayerIndex != 0 && final.WinnerPlayerIndex != 1))
                    throw new InvalidOperationException("Successful entry lacks authoritative completion evidence.");
                samples.Add(new Sample { Match = row.Match, Winner = final.WinnerPlayerIndex.Value,
                    Turns = final.TotalTurns, Rounds = final.TotalRounds });
            }
            if (samples.Count != snapshot.SuccessfulCount)
                throw new InvalidOperationException("Successful fixture count does not match admitted outcomes.");

            var profile = new StringBuilder();
            var fighters = new StringBuilder();
            var matchups = new StringBuilder();
            Row(profile, "report_version", "batch_id", "batch_status", "difficulty", "planned",
                "attempted", "successful", "failed", "not_attempted", "mirror_matches", "opening_wins",
                "opening_win_rate", "seat_one_wins", "seat_one_win_rate", "mean_turns", "mean_rounds");
            Row(fighters, "report_version", "batch_id", "difficulty", "fighter_id", "non_mirror_games",
                "wins", "losses", "win_rate", "mirror_matches", "opening_games", "opening_wins",
                "opening_win_rate", "non_opening_games", "non_opening_wins", "non_opening_win_rate");
            Row(matchups, "report_version", "batch_id", "difficulty", "fighter_a", "fighter_b",
                "non_mirror_games", "fighter_a_wins", "fighter_b_wins", "fighter_a_win_rate",
                "fighter_b_win_rate");

            string id = snapshot.BatchId.ToString("N");
            foreach (var difficulty in snapshot.Plan.Difficulties)
            {
                var entries = snapshot.Entries.Where(e => e.Match.Difficulty == difficulty).ToArray();
                var games = samples.Where(s => s.Match.Difficulty == difficulty).ToArray();
                var nonMirror = games.Where(s => !s.Mirror).ToArray();
                int planned = snapshot.Plan.Matches.Count(m => m.Difficulty == difficulty);
                int opening = games.Count(s => s.Winner == s.Match.OpeningPlayerIndex);
                int one = games.Count(s => s.Winner == 0);
                Row(profile, ReportVersion, id, snapshot.Status, difficulty, planned, entries.Length,
                    games.Length, entries.Length - games.Length, planned - entries.Length,
                    games.Count(s => s.Mirror), opening, Ratio(opening, games.Length),
                    one, Ratio(one, games.Length), Ratio(games.Sum(s => (long)s.Turns), games.Length),
                    Ratio(games.Sum(s => (long)s.Rounds), games.Length));

                foreach (string fighter in snapshot.Plan.FighterIds)
                {
                    var played = nonMirror.Where(s => s.Contains(fighter)).ToArray();
                    int wins = played.Count(s => s.WinnerId == fighter);
                    int openingGames = played.Count(s => s.OpeningId == fighter);
                    int openingWins = played.Count(s => s.OpeningId == fighter && s.WinnerId == fighter);
                    int otherGames = played.Length - openingGames;
                    int otherWins = wins - openingWins;
                    Row(fighters, ReportVersion, id, difficulty, fighter, played.Length, wins,
                        played.Length - wins, Ratio(wins, played.Length),
                        games.Count(s => s.Mirror && s.Contains(fighter)), openingGames, openingWins,
                        Ratio(openingWins, openingGames), otherGames, otherWins, Ratio(otherWins, otherGames));
                }

                for (int i = 0; i < snapshot.Plan.FighterIds.Count; i++)
                for (int j = i + 1; j < snapshot.Plan.FighterIds.Count; j++)
                {
                    var a = snapshot.Plan.FighterIds[i];
                    var b = snapshot.Plan.FighterIds[j];
                    var played = nonMirror.Where(s => s.Contains(a) && s.Contains(b)).ToArray();
                    int winsA = played.Count(s => s.WinnerId == a);
                    int winsB = played.Length - winsA;
                    Row(matchups, ReportVersion, id, difficulty, a, b, played.Length, winsA, winsB,
                        Ratio(winsA, played.Length), Ratio(winsB, played.Length));
                }
            }

            return new ReleaseBalanceDiagnostics(snapshot.BatchId, profile.ToString(),
                fighters.ToString(), matchups.ToString());
        }

        // Empty denominators are unavailable, never represented as a 0% rate.
        private static string Ratio(long numerator, int denominator) => denominator == 0
            ? string.Empty : ((double)numerator / denominator).ToString("0.######", CultureInfo.InvariantCulture);

        private static void Row(StringBuilder target, params object[] cells)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (i != 0) target.Append(',');
                string value = Convert.ToString(cells[i], CultureInfo.InvariantCulture) ?? string.Empty;
                // Prevent formula interpretation in spreadsheet applications
                // for data-derived identifiers, while preserving normal numbers.
                if (cells[i] is string && value.Length > 0 &&
                    (value[0] == '=' || value[0] == '+' || value[0] == '-' || value[0] == '@' ||
                     value[0] == '\t' || value[0] == '\r' || value[0] == '\n'))
                    value = "'" + value;
                if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
                    target.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
                else target.Append(value);
            }
            target.Append('\n');
        }
    }
}
