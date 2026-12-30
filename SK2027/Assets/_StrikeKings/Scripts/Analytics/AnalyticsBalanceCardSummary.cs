using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeKings.Analytics
{
    // One exact card definition in one ordered seat of one comparable
    // cohort. No catalog census, inferred opportunities, or cross-seat
    // pooling. Counter totals are persisted, event-derived observations.
    public sealed class AnalyticsBalanceCardSummary
    {
        public string CardId { get; }
        public int PlayerIndex { get; }
        public string FighterId { get; }
        public string ControllerType { get; }
        public string AIDifficulty { get; }
        public bool IsOpeningSeat { get; }

        // Each present terminal collection represents both seats, even if
        // empty. Missing collections and partial/aborted captures are not
        // denominator samples. Absent rows in present collections contribute
        // no recorded events; they do NOT prove deck inclusion or eligibility.
        public int AvailableMatchCount { get; }
        public int ObservedMatchCount { get; }
        public int DrawnMatchCount { get; }
        public int PlayedMatchCount { get; }
        public int DiscardedMatchCount { get; }
        public int ResolvedMatchCount { get; }
        public int AttemptedMatchCount { get; }
        public int WinsWhenPlayed { get; }
        public int LossesWhenPlayed { get; }
        public int PlayedWinRateDenominator => WinsWhenPlayed + LossesWhenPlayed;
        public double? PlayedWinRate => Divide(WinsWhenPlayed, PlayedWinRateDenominator);

        public long TimesDrawn { get; }
        public long TimesPlayed { get; }
        public long TimesDiscarded { get; }
        public long TimesResolved { get; }
        public long AttacksAttempted { get; }
        public long AttacksLanded { get; }
        public long AttacksMissed { get; }
        public long DamageDealt { get; }
        public long EnergySpent { get; }

        public double? DrawnMatchRate => Divide(DrawnMatchCount, AvailableMatchCount);
        public double? PlayedMatchRate => Divide(PlayedMatchCount, AvailableMatchCount);
        public double? ResolvedMatchRate => Divide(ResolvedMatchCount, AvailableMatchCount);
        public double? AverageDrawsPerAvailableMatch => Divide(TimesDrawn, AvailableMatchCount);
        public double? AveragePlaysPerAvailableMatch => Divide(TimesPlayed, AvailableMatchCount);
        public double? AverageDiscardsPerAvailableMatch => Divide(TimesDiscarded, AvailableMatchCount);
        public double? AverageResolutionsPerAvailableMatch => Divide(TimesResolved, AvailableMatchCount);
        public double? AverageDamagePerAvailableMatch => Divide(DamageDealt, AvailableMatchCount);
        public double? AverageEnergyPerAvailableMatch => Divide(EnergySpent, AvailableMatchCount);

        // Ratios of lifecycle counts, not probabilities or opportunity
        // conversion. Retrieval/recycling can make plays exceed draws.
        public double? PlaysPerDraw => Divide(TimesPlayed, TimesDrawn);
        public double? ResolutionsPerPlay => Divide(TimesResolved, TimesPlayed);
        public long ContactRateDenominator => AttacksAttempted;
        public double? ContactRate => Divide(AttacksLanded, ContactRateDenominator);
        public double? MissRate => Divide(AttacksMissed, ContactRateDenominator);
        // These are descriptive ratios of independent observed totals:
        // paid canceled attempts may retain damage or spending, and
        // Now-or-Never may spend energy with no ordinary attack attempt.
        public double? AverageDamagePerRecordedAttempt => Divide(DamageDealt, AttacksAttempted);
        public double? AverageDamagePerRecordedContact => Divide(DamageDealt, AttacksLanded);
        public double? DamagePerEnergySpent => Divide(DamageDealt, EnergySpent);

        internal AnalyticsBalanceCardSummary(AnalyticsBalanceCohortKey key, int seat, string cardId,
            int available, AnalyticsCardBalanceAccumulator.Counters c)
        {
            CardId = cardId;
            PlayerIndex = seat;
            FighterId = seat == 0 ? key.PlayerOneFighterId : key.PlayerTwoFighterId;
            ControllerType = seat == 0 ? key.PlayerOneControllerType : key.PlayerTwoControllerType;
            AIDifficulty = seat == 0 ? key.PlayerOneAIDifficulty : key.PlayerTwoAIDifficulty;
            IsOpeningSeat = seat == key.OpeningPlayerIndex;
            AvailableMatchCount = available;
            ObservedMatchCount = c.Observed;
            DrawnMatchCount = c.DrawnMatches;
            PlayedMatchCount = c.PlayedMatches;
            DiscardedMatchCount = c.DiscardedMatches;
            ResolvedMatchCount = c.ResolvedMatches;
            AttemptedMatchCount = c.AttemptedMatches;
            WinsWhenPlayed = c.PlayedWins;
            LossesWhenPlayed = c.PlayedLosses;
            TimesDrawn = c.Drawn;
            TimesPlayed = c.Played;
            TimesDiscarded = c.Discarded;
            TimesResolved = c.Resolved;
            AttacksAttempted = c.Attempted;
            AttacksLanded = c.Landed;
            AttacksMissed = c.Missed;
            DamageDealt = c.Damage;
            EnergySpent = c.Energy;
        }

        private static double? Divide(long numerator, long denominator) =>
            denominator == 0 ? (double?)null : (double)numerator / denominator;
    }

    // Only one call per validated discovery record, in the same pass as
    // outcomes and participants. DA03 rejects duplicate match identities,
    // and the storage collection rejects duplicate (seat, card) rows.
    internal sealed class AnalyticsCardBalanceAccumulator
    {
        internal sealed class Counters
        {
            internal int Observed, DrawnMatches, PlayedMatches, DiscardedMatches,
                ResolvedMatches, AttemptedMatches, PlayedWins, PlayedLosses;
            internal long Drawn, Played, Discarded, Resolved, Attempted, Landed, Missed, Damage, Energy;
        }

        private readonly Dictionary<(int seat, string cardId), Counters> rows =
            new Dictionary<(int seat, string cardId), Counters>();
        internal int AvailableMatchCount { get; private set; }

        internal void Add(AnalyticsStoredCapture record)
        {
            if (record.Kind != AnalyticsStoredCaptureKind.Completed ||
                record.Capture.HasProcessingFault || record.Capture.CardStatistics == null)
                return;

            AvailableMatchCount++;
            int? winner = record.Capture.FinalizedMatch?.WinnerPlayerIndex;
            foreach (var card in record.Capture.CardStatistics.Records)
            {
                var key = (card.PlayerIndex, card.CardId);
                if (!rows.TryGetValue(key, out var c))
                {
                    c = new Counters();
                    rows.Add(key, c);
                }

                c.Observed++;
                if (card.TimesDrawn > 0) c.DrawnMatches++;
                if (card.TimesPlayed > 0)
                {
                    c.PlayedMatches++;
                    if (winner == card.PlayerIndex) c.PlayedWins++;
                    else if (winner == 1 - card.PlayerIndex) c.PlayedLosses++;
                }
                if (card.TimesDiscarded > 0) c.DiscardedMatches++;
                if (card.TimesResolved > 0) c.ResolvedMatches++;
                if (card.AttacksAttempted > 0) c.AttemptedMatches++;
                c.Drawn += card.TimesDrawn;
                c.Played += card.TimesPlayed;
                c.Discarded += card.TimesDiscarded;
                c.Resolved += card.TimesResolved;
                c.Attempted += card.AttacksAttempted;
                c.Landed += card.AttacksLanded;
                c.Missed += card.AttacksMissed;
                c.Damage += card.DamageDealt;
                c.Energy += card.EnergySpent;
            }
        }

        internal AnalyticsBalanceCardSummary[] Freeze(AnalyticsBalanceCohortKey key) =>
            rows.OrderBy(x => x.Key.seat).ThenBy(x => x.Key.cardId, StringComparer.Ordinal)
                .Select(x => new AnalyticsBalanceCardSummary(key, x.Key.seat, x.Key.cardId,
                    AvailableMatchCount, x.Value)).ToArray();
    }
}
