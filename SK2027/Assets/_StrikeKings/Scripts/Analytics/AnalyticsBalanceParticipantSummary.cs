using System;
using System.Collections.Generic;

namespace StrikeKings.Analytics
{
    // One sample is one participant appearance in a validated completed
    // capture with that seat's statistics present. A zero is measured;
    // a missing row is never substituted with zeros in a mean or ratio.
    public sealed class AnalyticsBalanceParticipantMetrics
    {
        public long CaptureAppearances { get; }
        public long CompletedAppearances { get; }
        public long AbortedAppearances { get; }
        public long PartialAppearances { get; }
        public long Wins { get; }
        public long Losses { get; }
        public long WinRateDenominator => Wins + Losses;
        public double? WinRate => Divide(Wins, WinRateDenominator);
        public long StatisticsSampleCount { get; }
        public long MissingStatisticsCount => CompletedAppearances - StatisticsSampleCount;
        public long WinnerStatisticsSampleCount { get; }
        public long LoserStatisticsSampleCount { get; }

        public long TotalFinalDurability { get; }
        public long TotalFinalEnergy { get; }
        public long AttacksAttempted { get; }
        public long AttacksLanded { get; }
        public long AttacksMissed { get; }
        public long DamageDealt { get; }
        public long DamageReceived { get; }
        public long EnergyGained { get; }
        public long EnergySpent { get; }
        public long CardsDrawn { get; }
        public long CardsDiscarded { get; }
        public long DeckRefreshes { get; }
        public long WinnerFinalDurabilityTotal { get; }
        public long LoserFinalDurabilityTotal { get; }

        // Ratio of summed landings to summed resolved attempts, not average
        // of individual match percentages. Includes blocked contact per PS.
        public long ContactRateDenominator => AttacksAttempted;
        public double? ContactRate => Divide(AttacksLanded, ContactRateDenominator);
        public double? MissRate => Divide(AttacksMissed, ContactRateDenominator);
        public double? AverageFinalDurability => Divide(TotalFinalDurability, StatisticsSampleCount);
        public double? AverageFinalEnergy => Divide(TotalFinalEnergy, StatisticsSampleCount);
        public double? AverageAttacksAttempted => Divide(AttacksAttempted, StatisticsSampleCount);
        public double? AverageAttacksLanded => Divide(AttacksLanded, StatisticsSampleCount);
        public double? AverageAttacksMissed => Divide(AttacksMissed, StatisticsSampleCount);
        public double? AverageDamageDealt => Divide(DamageDealt, StatisticsSampleCount);
        public double? AverageDamageReceived => Divide(DamageReceived, StatisticsSampleCount);
        public double? AverageEnergyGained => Divide(EnergyGained, StatisticsSampleCount);
        public double? AverageEnergySpent => Divide(EnergySpent, StatisticsSampleCount);
        public double? AverageCardsDrawn => Divide(CardsDrawn, StatisticsSampleCount);
        public double? AverageCardsDiscarded => Divide(CardsDiscarded, StatisticsSampleCount);
        public double? AverageDeckRefreshes => Divide(DeckRefreshes, StatisticsSampleCount);
        public double? AverageWinnerFinalDurability => Divide(WinnerFinalDurabilityTotal, WinnerStatisticsSampleCount);
        public double? AverageLoserFinalDurability => Divide(LoserFinalDurabilityTotal, LoserStatisticsSampleCount);

        internal AnalyticsBalanceParticipantMetrics(AnalyticsParticipantBalanceAccumulator a)
        {
            CaptureAppearances = a.Captures;
            CompletedAppearances = a.Completed;
            AbortedAppearances = a.Aborted;
            PartialAppearances = a.Partial;
            Wins = a.Wins;
            Losses = a.Losses;
            StatisticsSampleCount = a.Samples;
            WinnerStatisticsSampleCount = a.WinnerSamples;
            LoserStatisticsSampleCount = a.LoserSamples;
            TotalFinalDurability = a.Durability;
            TotalFinalEnergy = a.Energy;
            AttacksAttempted = a.Attempted;
            AttacksLanded = a.Landed;
            AttacksMissed = a.Missed;
            DamageDealt = a.Dealt;
            DamageReceived = a.Received;
            EnergyGained = a.Gained;
            EnergySpent = a.Spent;
            CardsDrawn = a.Drawn;
            CardsDiscarded = a.Discarded;
            DeckRefreshes = a.Refreshes;
            WinnerFinalDurabilityTotal = a.WinnerDurability;
            LoserFinalDurabilityTotal = a.LoserDurability;
        }

        private static double? Divide(long numerator, long denominator) =>
            denominator == 0 ? (double?)null : (double)numerator / denominator;
    }

    // Ordered seat: even a mirror matchup has two participant rows.
    public sealed class AnalyticsBalanceParticipantSummary
    {
        public int PlayerIndex { get; }
        public bool IsOpeningSeat { get; }
        public string FighterId { get; }
        public string ControllerType { get; }
        public string AIDifficulty { get; }
        public int StartingDurability { get; }
        public AnalyticsBalanceParticipantMetrics Metrics { get; }

        internal AnalyticsBalanceParticipantSummary(AnalyticsBalanceCohortKey key, int seat,
            AnalyticsParticipantBalanceAccumulator accumulator)
        {
            PlayerIndex = seat;
            IsOpeningSeat = key.OpeningPlayerIndex == seat;
            FighterId = seat == 0 ? key.PlayerOneFighterId : key.PlayerTwoFighterId;
            ControllerType = seat == 0 ? key.PlayerOneControllerType : key.PlayerTwoControllerType;
            AIDifficulty = seat == 0 ? key.PlayerOneAIDifficulty : key.PlayerTwoAIDifficulty;
            StartingDurability = seat == 0 ? key.PlayerOneStartingDurability : key.PlayerTwoStartingDurability;
            Metrics = new AnalyticsBalanceParticipantMetrics(accumulator);
        }
    }

    // Fighter appearance roll-up within ONE comparable cohort only. Equal
    // fighter/controller/difficulty/start durability may pool both seats;
    // opening-side analysis remains in the ordered participant rows.
    public sealed class AnalyticsBalanceFighterSummary
    {
        public string FighterId { get; }
        public string ControllerType { get; }
        public string AIDifficulty { get; }
        public int StartingDurability { get; }
        public IReadOnlyList<int> PlayerIndices { get; }
        public AnalyticsBalanceParticipantMetrics Metrics { get; }

        internal AnalyticsBalanceFighterSummary(AnalyticsBalanceParticipantSummary seat,
            int[] indices, AnalyticsParticipantBalanceAccumulator accumulator)
        {
            FighterId = seat.FighterId;
            ControllerType = seat.ControllerType;
            AIDifficulty = seat.AIDifficulty;
            StartingDurability = seat.StartingDurability;
            PlayerIndices = Array.AsReadOnly(indices);
            Metrics = new AnalyticsBalanceParticipantMetrics(accumulator);
        }
    }

    // Only called by the DA04 accumulator using the same validated discovery
    // snapshot as outcome aggregation. All counters are 64-bit; no live
    // objects, raw histories, or cross-cohort aggregation.
    internal sealed class AnalyticsParticipantBalanceAccumulator
    {
        internal long Captures, Completed, Aborted, Partial, Wins, Losses;
        internal long Samples, WinnerSamples, LoserSamples;
        internal long Durability, Energy, Attempted, Landed, Missed, Dealt, Received,
            Gained, Spent, Drawn, Discarded, Refreshes, WinnerDurability, LoserDurability;

        internal void Add(AnalyticsStoredCapture record, int seat)
        {
            Captures++;
            if (record.Kind == AnalyticsStoredCaptureKind.Aborted) { Aborted++; return; }
            if (record.Kind == AnalyticsStoredCaptureKind.Partial) { Partial++; return; }
            if (record.Kind != AnalyticsStoredCaptureKind.Completed) return;

            Completed++;
            int? winner = record.Capture.FinalizedMatch?.WinnerPlayerIndex;
            bool won = winner == seat;
            bool lost = winner == 1 - seat;
            if (won) Wins++;
            else if (lost) Losses++;

            // Terminal evidence and participant rows have independent
            // availability. Do NOT require the legacy complete record if
            // this specific validated seat's terminal statistics survived.
            var statistics = seat == 0 ? record.Capture.PlayerOneStatistics :
                record.Capture.PlayerTwoStatistics;
            if (statistics == null || statistics.PlayerIndex != seat ||
                record.Capture.HasProcessingFault) return;

            Samples++;
            Durability += statistics.FinalDurability;
            Energy += statistics.FinalEnergy;
            Attempted += statistics.AttacksAttempted;
            Landed += statistics.AttacksLanded;
            Missed += statistics.AttacksMissed;
            Dealt += statistics.DamageDealt;
            Received += statistics.DamageReceived;
            Gained += statistics.EnergyGained;
            Spent += statistics.EnergySpent;
            Drawn += statistics.CardsDrawn;
            Discarded += statistics.CardsDiscarded;
            Refreshes += statistics.DeckRefreshes;
            if (won) { WinnerSamples++; WinnerDurability += statistics.FinalDurability; }
            if (lost) { LoserSamples++; LoserDurability += statistics.FinalDurability; }
        }

        internal void Merge(AnalyticsParticipantBalanceAccumulator a)
        {
            Captures += a.Captures;
            Completed += a.Completed;
            Aborted += a.Aborted;
            Partial += a.Partial;
            Wins += a.Wins;
            Losses += a.Losses;
            Samples += a.Samples;
            WinnerSamples += a.WinnerSamples;
            LoserSamples += a.LoserSamples;
            Durability += a.Durability;
            Energy += a.Energy;
            Attempted += a.Attempted;
            Landed += a.Landed;
            Missed += a.Missed;
            Dealt += a.Dealt;
            Received += a.Received;
            Gained += a.Gained;
            Spent += a.Spent;
            Drawn += a.Drawn;
            Discarded += a.Discarded;
            Refreshes += a.Refreshes;
            WinnerDurability += a.WinnerDurability;
            LoserDurability += a.LoserDurability;
        }

        internal static AnalyticsBalanceFighterSummary[] FreezeFighters(
            AnalyticsBalanceParticipantSummary first, AnalyticsBalanceParticipantSummary second,
            AnalyticsParticipantBalanceAccumulator a, AnalyticsParticipantBalanceAccumulator b)
        {
            if (string.Equals(first.FighterId, second.FighterId, StringComparison.Ordinal) &&
                string.Equals(first.ControllerType, second.ControllerType, StringComparison.Ordinal) &&
                string.Equals(first.AIDifficulty, second.AIDifficulty, StringComparison.Ordinal) &&
                first.StartingDurability == second.StartingDurability)
            {
                var combined = new AnalyticsParticipantBalanceAccumulator();
                combined.Merge(a);
                combined.Merge(b);
                return new[] { new AnalyticsBalanceFighterSummary(first, new[] { 0, 1 }, combined) };
            }
            // Stable seat order, no accidental pooling of differing roles.
            return new[] {
                new AnalyticsBalanceFighterSummary(first, new[] { 0 }, a),
                new AnalyticsBalanceFighterSummary(second, new[] { 1 }, b) };
        }
    }
}
