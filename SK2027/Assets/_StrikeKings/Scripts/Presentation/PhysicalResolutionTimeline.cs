using System;
using System.Collections.Generic;
using StrikeKings.Core;
using StrikeKings.Infrastructure;

namespace StrikeKings.Presentation
{
    public enum ResolutionCapture { Invalid, Baseline, Unchanged, Advanced }

    // Solely a projection of the already sanitized event stream.
    // A missed capture or new generation establishes a new baseline.
    public sealed class PhysicalResolutionTimeline
    {
        private readonly List<ReleaseSceneEventSignal> recent = new List<ReleaseSceneEventSignal>();
        private PresentationLifetimeToken generation;
        public long LastSequenceNumber { get; private set; }
        public ReleaseSceneEventSignal LastRoll { get; private set; }
        public IReadOnlyList<ReleaseSceneEventSignal> Recent => recent.AsReadOnly();

        public void Clear()
        {
            generation = null;
            LastSequenceNumber = 0;
            recent.Clear();
            LastRoll = null;
        }

        private ResolutionCapture Baseline(PresentationLifetimeToken token, long sequence)
        {
            Clear();
            generation = token;
            LastSequenceNumber = sequence;
            return ResolutionCapture.Baseline;
        }

        public ResolutionCapture Apply(PresentationLifetimeToken token, ReleaseSceneEventBatch batch,
            bool requiresResync = false)
        {
            if (token == null || batch == null || token.MatchId != batch.MatchId)
            {
                Clear();
                return ResolutionCapture.Invalid;
            }
            long end = batch.LastSequenceNumber;
            if (!ReferenceEquals(generation, token) || requiresResync || batch.RequiresBoardResync ||
                end < LastSequenceNumber)
                return Baseline(token, end);
            if (end == LastSequenceNumber) return ResolutionCapture.Unchanged;
            if (end - LastSequenceNumber != batch.Signals.Count)
                return Baseline(token, end);
            for (int i = 0; i < batch.Signals.Count; i++)
            {
                var signal = batch.Signals[i];
                if (signal.MatchId != batch.MatchId ||
                    signal.SequenceNumber != LastSequenceNumber + i + 1)
                    return Baseline(token, end);
            }
            foreach (var signal in batch.Signals)
            {
                switch (signal.PublicEventType)
                {
                    case GameplayEventType.AttackAttempted:
                    case GameplayEventType.AttackCanceled:
                    case GameplayEventType.AttackSequenceDeclared:
                    case GameplayEventType.NowOrNeverAttempted:
                        LastRoll = null;
                        break;
                    case GameplayEventType.AttackLanded:
                    case GameplayEventType.AttackMissed:
                    case GameplayEventType.NowOrNeverSucceeded:
                    case GameplayEventType.NowOrNeverFailed:
                        LastRoll = signal.FirstDie.HasValue || signal.SecondDie.HasValue ? signal : null;
                        break;
                }
                // Never present redacted reaction/effect/ability details as outcomes.
                if (Describe(signal) == null) continue;
                recent.Add(signal);
                if (recent.Count > 6) recent.RemoveAt(0);
            }
            LastSequenceNumber = end;
            return ResolutionCapture.Advanced;
        }

        public static string Describe(ReleaseSceneEventSignal signal)
        {
            if (signal == null) return null;
            string source = Seat(signal.SourceSeatIndex);
            string target = Seat(signal.TargetSeatIndex);
            switch (signal.PublicEventType)
            {
                case GameplayEventType.AttackSequenceDeclared: return source + "attack sequence";
                case GameplayEventType.AttackAttempted: return source + "attack attempted";
                case GameplayEventType.AttackCanceled: return source + "attack canceled";
                case GameplayEventType.AttackLanded: return source + "attack landed";
                case GameplayEventType.AttackMissed: return source + "attack missed";
                case GameplayEventType.AttackSequenceCompleted: return "Sequence completed";
                case GameplayEventType.AttackSequenceInterrupted: return "Sequence interrupted";
                case GameplayEventType.DamageApplied:
                    return target + "damage: " + signal.ActualDurabilityLost;
                case GameplayEventType.EnergyGained:
                case GameplayEventType.EnergySpent:
                    return source + "energy: " + signal.PreviousValue + " > " + signal.CurrentValue;
                case GameplayEventType.DurabilityLost:
                case GameplayEventType.DurabilityGained:
                    return source + "durability: " + signal.PreviousValue + " > " + signal.CurrentValue;
                case GameplayEventType.NowOrNeverAttempted: return source + "Now or Never";
                case GameplayEventType.NowOrNeverSucceeded: return "Now or Never succeeded";
                case GameplayEventType.NowOrNeverFailed: return "Now or Never failed";
                case GameplayEventType.MatchCompleted: return "Match completed";
                case GameplayEventType.MatchAborted: return "Match aborted";
                default: return null;
            }
        }

        private static string Seat(int? seat) => seat == 0 ? "P1 " : seat == 1 ? "P2 " : "";
    }
}
