using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // Explicit storage-only wire types. Never serialize live gameplay objects.
    internal static class AnalyticsStorageWire
    {
        internal static string FormatDate(DateTimeOffset value) =>
            value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

        internal static DateTimeOffset ReadDate(string value) =>
            DateTimeOffset.ParseExact(value, "O", CultureInfo.InvariantCulture,
                DateTimeStyles.None).ToUniversalTime();

        internal static T ReadEnum<T>(string value) where T : struct
        {
            if (!Enum.TryParse<T>(value, false, out var result) ||
                !Enum.IsDefined(typeof(T), result) || result.ToString() != value)
                throw new SerializationException("Invalid analytics enum: " + value);
            return result;
        }

        internal static void Require(bool condition, string message)
        {
            if (!condition) throw new SerializationException(message);
        }

        internal static TimeSpan? ReadDuration(long? ticks)
        {
            Require(!ticks.HasValue || ticks.Value >= 0, "Negative duration.");
            return ticks.HasValue ? TimeSpan.FromTicks(ticks.Value) : (TimeSpan?)null;
        }

        internal static T[] Map<S, T>(IEnumerable<S> values, Func<S, T> map) where S : class
        {
            if (values == null) return null;
            return values.Select(value =>
            {
                Require(value != null, "Null analytics row.");
                return map(value);
            }).ToArray();
        }

        [DataContract]
        internal sealed class Participant
        {
            [DataMember(Name = "PlayerIndex", IsRequired = true)] public int PlayerIndex;
            [DataMember(Name = "FighterId", IsRequired = true)] public string FighterId;
            [DataMember(Name = "ControllerType", IsRequired = true)] public string ControllerType;
            [DataMember(Name = "AIDifficulty", IsRequired = true)] public string AIDifficulty;
            [DataMember(Name = "StartingDurability", IsRequired = true)] public int StartingDurability;

            internal static Participant From(AnalyticsParticipantRecord value) => value == null ? null : new Participant
            {
                PlayerIndex = value.PlayerIndex,
                FighterId = value.FighterId,
                ControllerType = value.ControllerType,
                AIDifficulty = value.AIDifficulty,
                StartingDurability = value.StartingDurability
            };

            internal AnalyticsParticipantRecord ToContract()
            {
                return new AnalyticsParticipantRecord(PlayerIndex, FighterId, ControllerType, AIDifficulty, StartingDurability);
            }
        }

        [DataContract]
        internal sealed class Metadata
        {
            [DataMember(Name = "GameVersion", IsRequired = true)] public string GameVersion;
            [DataMember(Name = "RulesVersion", IsRequired = true)] public string RulesVersion;
            [DataMember(Name = "StartedAtUtc", IsRequired = true)] public string StartedAtUtc;
            [DataMember(Name = "IsAutomatedPlaytest", IsRequired = true)] public bool IsAutomatedPlaytest;
            [DataMember(Name = "PlayerOne", IsRequired = true)] public Participant PlayerOne;
            [DataMember(Name = "PlayerTwo", IsRequired = true)] public Participant PlayerTwo;

            internal static Metadata From(AnalyticsMatchMetadata value) => value == null ? null : new Metadata
            {
                GameVersion = value.GameVersion,
                RulesVersion = value.RulesVersion,
                StartedAtUtc = FormatDate(value.StartedAtUtc),
                IsAutomatedPlaytest = value.IsAutomatedPlaytest,
                PlayerOne = Participant.From(value.PlayerOne),
                PlayerTwo = Participant.From(value.PlayerTwo)
            };

            internal AnalyticsMatchMetadata ToContract()
            {
                Require(PlayerOne != null && PlayerTwo != null && PlayerOne.PlayerIndex == 0 && PlayerTwo.PlayerIndex == 1, "Invalid metadata participants.");
                return new AnalyticsMatchMetadata(GameVersion, RulesVersion, ReadDate(StartedAtUtc), IsAutomatedPlaytest, PlayerOne.ToContract(), PlayerTwo.ToContract());
            }
        }

        [DataContract]
        internal sealed class Start
        {
            [DataMember(Name = "MatchId", IsRequired = true)] public string MatchId;
            [DataMember(Name = "Seed", IsRequired = true)] public int Seed;
            [DataMember(Name = "MatchMode", IsRequired = true)] public string MatchMode;
            [DataMember(Name = "OpeningPlayerIndex", IsRequired = true)] public int OpeningPlayerIndex;
            [DataMember(Name = "GameVersion", IsRequired = true)] public string GameVersion;
            [DataMember(Name = "RulesVersion", IsRequired = true)] public string RulesVersion;
            [DataMember(Name = "StartedAtUtc", IsRequired = true)] public string StartedAtUtc;
            [DataMember(Name = "PlayerOneFighterId", IsRequired = true)] public string PlayerOneFighterId;
            [DataMember(Name = "PlayerTwoFighterId", IsRequired = true)] public string PlayerTwoFighterId;
            [DataMember(Name = "PlayerOneStartingDurability", IsRequired = true)] public int PlayerOneStartingDurability;
            [DataMember(Name = "PlayerTwoStartingDurability", IsRequired = true)] public int PlayerTwoStartingDurability;
            [DataMember(EmitDefaultValue = false)] public string ContentRevision;
            [DataMember(EmitDefaultValue = false)] public string CardDatabaseRevision;
            [DataMember(EmitDefaultValue = false)] public string ContentFingerprint;
            [DataMember(EmitDefaultValue = false)] public string InputScheme;
            [DataMember(EmitDefaultValue = false)] public double? ReactionClaimDurationSeconds;
            [DataMember(EmitDefaultValue = false)] public string DevelopmentScenarioId;

            internal static Start From(AnalyticsMatchStartInfo value) => value == null ? null : new Start
            {
                MatchId = value.MatchId.ToString("D"),
                Seed = value.Seed,
                MatchMode = value.MatchMode,
                OpeningPlayerIndex = value.OpeningPlayerIndex,
                GameVersion = value.GameVersion,
                RulesVersion = value.RulesVersion,
                StartedAtUtc = FormatDate(value.StartedAtUtc),
                PlayerOneFighterId = value.PlayerOneFighterId,
                PlayerTwoFighterId = value.PlayerTwoFighterId,
                PlayerOneStartingDurability = value.PlayerOneStartingDurability,
                PlayerTwoStartingDurability = value.PlayerTwoStartingDurability,
                ContentRevision = value.ContentRevision, InputScheme = value.InputScheme,
                CardDatabaseRevision = value.CardDatabaseRevision, ContentFingerprint = value.ContentFingerprint,
                ReactionClaimDurationSeconds = value.ReactionClaimDurationSeconds,
                DevelopmentScenarioId = value.DevelopmentScenarioId
            };

            internal AnalyticsMatchStartInfo ToContract()
            {
                if (InputScheme != null) ReadEnum<MatchInputScheme>(InputScheme);
                Require(DevelopmentScenarioId == null || MatchMode == StrikeKings.Core.MatchMode.PlayerVsAI.ToString(),
                    "Controlled scenario has an invalid match mode.");
                Require(!ReactionClaimDurationSeconds.HasValue || (ReactionClaimDurationSeconds.Value > 0 &&
                    !double.IsInfinity(ReactionClaimDurationSeconds.Value) && !double.IsNaN(ReactionClaimDurationSeconds.Value)), "Invalid reaction duration.");
                return new AnalyticsMatchStartInfo(Guid.ParseExact(MatchId, "D"), Seed, MatchMode, OpeningPlayerIndex, GameVersion, RulesVersion, ReadDate(StartedAtUtc), PlayerOneFighterId, PlayerTwoFighterId, PlayerOneStartingDurability, PlayerTwoStartingDurability, ContentRevision, InputScheme, ReactionClaimDurationSeconds, DevelopmentScenarioId, CardDatabaseRevision, ContentFingerprint);
            }
        }

        [DataContract]
        internal sealed class Outcome
        {
            [DataMember(Name = "WinnerPlayerIndex", IsRequired = true)] public int WinnerPlayerIndex;
            [DataMember(Name = "VictoryReason", IsRequired = true)] public string VictoryReason;
            [DataMember(Name = "TotalTurns", IsRequired = true)] public int TotalTurns;
            [DataMember(Name = "TotalRounds", IsRequired = true)] public int TotalRounds;
            [DataMember(Name = "CompletedAtUtc", IsRequired = true)] public string CompletedAtUtc;

            internal static Outcome From(AnalyticsMatchOutcome value) => value == null ? null : new Outcome
            {
                WinnerPlayerIndex = value.WinnerPlayerIndex,
                VictoryReason = value.VictoryReason,
                TotalTurns = value.TotalTurns,
                TotalRounds = value.TotalRounds,
                CompletedAtUtc = FormatDate(value.CompletedAtUtc)
            };

            internal AnalyticsMatchOutcome ToContract()
            {
                return new AnalyticsMatchOutcome(WinnerPlayerIndex, VictoryReason, TotalTurns, TotalRounds, ReadDate(CompletedAtUtc));
            }
        }

        [DataContract]
        internal sealed class ParticipantStats
        {
            [DataMember(Name = "PlayerIndex", IsRequired = true)] public int PlayerIndex;
            [DataMember(Name = "FinalDurability", IsRequired = true)] public int FinalDurability;
            [DataMember(Name = "FinalEnergy", IsRequired = true)] public int FinalEnergy;
            [DataMember(Name = "AttacksAttempted", IsRequired = true)] public int AttacksAttempted;
            [DataMember(Name = "AttacksLanded", IsRequired = true)] public int AttacksLanded;
            [DataMember(Name = "AttacksMissed", IsRequired = true)] public int AttacksMissed;
            [DataMember(Name = "DamageDealt", IsRequired = true)] public int DamageDealt;
            [DataMember(Name = "DamageReceived", IsRequired = true)] public int DamageReceived;
            [DataMember(Name = "EnergyGained", IsRequired = true)] public int EnergyGained;
            [DataMember(Name = "EnergySpent", IsRequired = true)] public int EnergySpent;
            [DataMember(Name = "CardsDrawn", IsRequired = true)] public int CardsDrawn;
            [DataMember(Name = "CardsDiscarded", IsRequired = true)] public int CardsDiscarded;
            [DataMember(Name = "DeckRefreshes", IsRequired = true)] public int DeckRefreshes;

            internal static ParticipantStats From(AnalyticsParticipantStatistics value) => value == null ? null : new ParticipantStats
            {
                PlayerIndex = value.PlayerIndex,
                FinalDurability = value.FinalDurability,
                FinalEnergy = value.FinalEnergy,
                AttacksAttempted = value.AttacksAttempted,
                AttacksLanded = value.AttacksLanded,
                AttacksMissed = value.AttacksMissed,
                DamageDealt = value.DamageDealt,
                DamageReceived = value.DamageReceived,
                EnergyGained = value.EnergyGained,
                EnergySpent = value.EnergySpent,
                CardsDrawn = value.CardsDrawn,
                CardsDiscarded = value.CardsDiscarded,
                DeckRefreshes = value.DeckRefreshes
            };

            internal AnalyticsParticipantStatistics ToContract()
            {
                return new AnalyticsParticipantStatistics(PlayerIndex, FinalDurability, FinalEnergy, AttacksAttempted, AttacksLanded, AttacksMissed, DamageDealt, DamageReceived, EnergyGained, EnergySpent, CardsDrawn, CardsDiscarded, DeckRefreshes);
            }
        }

        [DataContract]
        internal sealed class CardStats
        {
            [DataMember(Name = "PlayerIndex", IsRequired = true)] public int PlayerIndex;
            [DataMember(Name = "CardId", IsRequired = true)] public string CardId;
            [DataMember(Name = "TimesDrawn", IsRequired = true)] public int TimesDrawn;
            [DataMember(Name = "TimesPlayed", IsRequired = true)] public int TimesPlayed;
            [DataMember(Name = "TimesDiscarded", IsRequired = true)] public int TimesDiscarded;
            [DataMember(Name = "TimesResolved", IsRequired = true)] public int TimesResolved;
            [DataMember(Name = "AttacksAttempted", IsRequired = true)] public int AttacksAttempted;
            [DataMember(Name = "AttacksLanded", IsRequired = true)] public int AttacksLanded;
            [DataMember(Name = "AttacksMissed", IsRequired = true)] public int AttacksMissed;
            [DataMember(Name = "DamageDealt", IsRequired = true)] public int DamageDealt;
            [DataMember(Name = "EnergySpent", IsRequired = true)] public int EnergySpent;

            internal static CardStats From(AnalyticsCardStatistics value) => value == null ? null : new CardStats
            {
                PlayerIndex = value.PlayerIndex,
                CardId = value.CardId,
                TimesDrawn = value.TimesDrawn,
                TimesPlayed = value.TimesPlayed,
                TimesDiscarded = value.TimesDiscarded,
                TimesResolved = value.TimesResolved,
                AttacksAttempted = value.AttacksAttempted,
                AttacksLanded = value.AttacksLanded,
                AttacksMissed = value.AttacksMissed,
                DamageDealt = value.DamageDealt,
                EnergySpent = value.EnergySpent
            };

            internal AnalyticsCardStatistics ToContract()
            {
                return new AnalyticsCardStatistics(PlayerIndex, CardId, TimesDrawn, TimesPlayed, TimesDiscarded, TimesResolved, AttacksAttempted, AttacksLanded, AttacksMissed, DamageDealt, EnergySpent);
            }
        }

        [DataContract]
        internal sealed class EffectStats
        {
            [DataMember(Name = "PlayerIndex", IsRequired = true)] public int PlayerIndex;
            [DataMember(Name = "EffectId", IsRequired = true)] public string EffectId;
            [DataMember(Name = "TimesApplied", IsRequired = true)] public int TimesApplied;
            [DataMember(Name = "TimesRefreshed", IsRequired = true)] public int TimesRefreshed;
            [DataMember(Name = "TimesTriggered", IsRequired = true)] public int TimesTriggered;
            [DataMember(Name = "TimesConsumed", IsRequired = true)] public int TimesConsumed;
            [DataMember(Name = "TimesExpired", IsRequired = true)] public int TimesExpired;
            [DataMember(Name = "TimesRemoved", IsRequired = true)] public int TimesRemoved;

            internal static EffectStats From(AnalyticsEffectStatistics value) => value == null ? null : new EffectStats
            {
                PlayerIndex = value.PlayerIndex,
                EffectId = value.EffectId,
                TimesApplied = value.TimesApplied,
                TimesRefreshed = value.TimesRefreshed,
                TimesTriggered = value.TimesTriggered,
                TimesConsumed = value.TimesConsumed,
                TimesExpired = value.TimesExpired,
                TimesRemoved = value.TimesRemoved
            };

            internal AnalyticsEffectStatistics ToContract()
            {
                return new AnalyticsEffectStatistics(PlayerIndex, EffectId, TimesApplied, TimesRefreshed, TimesTriggered, TimesConsumed, TimesExpired, TimesRemoved);
            }
        }

        [DataContract]
        internal sealed class ReactionStats
        {
            [DataMember(Name = "PlayerIndex", IsRequired = true)] public int PlayerIndex;
            [DataMember(Name = "WindowsOffered", IsRequired = true)] public int WindowsOffered;
            [DataMember(Name = "WindowsClaimed", IsRequired = true)] public int WindowsClaimed;
            [DataMember(Name = "WindowsDeclined", IsRequired = true)] public int WindowsDeclined;
            [DataMember(Name = "WindowsTimedOut", IsRequired = true)] public int WindowsTimedOut;
            [DataMember(Name = "WindowsCanceled", IsRequired = true)] public int WindowsCanceled;
            [DataMember(Name = "ReactionsSubmitted", IsRequired = true)] public int ReactionsSubmitted;
            [DataMember(Name = "ReactionsResolved", IsRequired = true)] public int ReactionsResolved;

            internal static ReactionStats From(AnalyticsReactionStatistics value) => value == null ? null : new ReactionStats
            {
                PlayerIndex = value.PlayerIndex,
                WindowsOffered = value.WindowsOffered,
                WindowsClaimed = value.WindowsClaimed,
                WindowsDeclined = value.WindowsDeclined,
                WindowsTimedOut = value.WindowsTimedOut,
                WindowsCanceled = value.WindowsCanceled,
                ReactionsSubmitted = value.ReactionsSubmitted,
                ReactionsResolved = value.ReactionsResolved
            };

            internal AnalyticsReactionStatistics ToContract()
            {
                return new AnalyticsReactionStatistics(PlayerIndex, WindowsOffered, WindowsClaimed, WindowsDeclined, WindowsTimedOut, WindowsCanceled, ReactionsSubmitted, ReactionsResolved);
            }
        }

        [DataContract]
        internal sealed class Attribution
        {
            [DataMember(Name = "SourcePlayerIndex", IsRequired = true)] public int SourcePlayerIndex;
            [DataMember(Name = "SourceCardId", IsRequired = true)] public string SourceCardId;
            [DataMember(Name = "Statistics", IsRequired = true)] public EffectStats Statistics;

            internal static Attribution From(AnalyticsEffectAttributionStatistics value) => value == null ? null : new Attribution
            {
                SourcePlayerIndex = value.SourcePlayerIndex,
                SourceCardId = value.SourceCardId,
                Statistics = EffectStats.From(value.Statistics)
            };

            internal AnalyticsEffectAttributionStatistics ToContract()
            {
                Require((SourcePlayerIndex == 0 || SourcePlayerIndex == 1) && Statistics != null, "Invalid effect attribution.");
                return new AnalyticsEffectAttributionStatistics(SourcePlayerIndex, SourceCardId, Statistics.ToContract());
            }
        }

        [DataContract]
        internal sealed class ReactionObservation
        {
            [DataMember(Name = "Statistics", IsRequired = true)] public ReactionStats Statistics;
            [DataMember(Name = "ObservedWindowsOffered", IsRequired = true)] public int ObservedWindowsOffered;
            [DataMember(Name = "DeclinedAfterClaim", IsRequired = true)] public int DeclinedAfterClaim;
            [DataMember(Name = "CanceledAfterClaim", IsRequired = true)] public int CanceledAfterClaim;
            [DataMember(Name = "WindowsWithAdditionalSelections", IsRequired = true)] public int WindowsWithAdditionalSelections;
            [DataMember(Name = "AdditionalReactionsSubmitted", IsRequired = true)] public int AdditionalReactionsSubmitted;
            [DataMember(Name = "AdditionalReactionsResolved", IsRequired = true)] public int AdditionalReactionsResolved;
            [DataMember(Name = "ClaimDurationSampleCount", IsRequired = true)] public int ClaimDurationSampleCount;
            [DataMember(Name = "AverageClaimSeconds", IsRequired = true)] public double? AverageClaimSeconds;
            [DataMember(EmitDefaultValue = false)] public int SelectionDurationSampleCount;
            [DataMember(EmitDefaultValue = false)] public double? AverageSelectionSeconds;
            [DataMember(EmitDefaultValue = false)] public int PreClaimDeclineDurationSampleCount;
            [DataMember(EmitDefaultValue = false)] public double? AveragePreClaimDeclineSeconds;
            [DataMember(EmitDefaultValue = false)] public int PostClaimDeclineDurationSampleCount;
            [DataMember(EmitDefaultValue = false)] public double? AveragePostClaimDeclineSeconds;
            [DataMember(EmitDefaultValue = false)] public int TimeoutDurationSampleCount;
            [DataMember(EmitDefaultValue = false)] public double? AverageTimeoutSeconds;

            internal static ReactionObservation From(AnalyticsReactionObservationStatistics value) => value == null ? null : new ReactionObservation
            {
                Statistics = ReactionStats.From(value.Statistics),
                ObservedWindowsOffered = value.ObservedWindowsOffered,
                DeclinedAfterClaim = value.DeclinedAfterClaim,
                CanceledAfterClaim = value.CanceledAfterClaim,
                WindowsWithAdditionalSelections = value.WindowsWithAdditionalSelections,
                AdditionalReactionsSubmitted = value.AdditionalReactionsSubmitted,
                AdditionalReactionsResolved = value.AdditionalReactionsResolved,
                ClaimDurationSampleCount = value.ClaimDurationSampleCount,
                AverageClaimSeconds = value.AverageClaimSeconds,
                SelectionDurationSampleCount = value.SelectionDurationSampleCount,
                AverageSelectionSeconds = value.AverageSelectionSeconds,
                PreClaimDeclineDurationSampleCount = value.PreClaimDeclineDurationSampleCount,
                AveragePreClaimDeclineSeconds = value.AveragePreClaimDeclineSeconds,
                PostClaimDeclineDurationSampleCount = value.PostClaimDeclineDurationSampleCount,
                AveragePostClaimDeclineSeconds = value.AveragePostClaimDeclineSeconds,
                TimeoutDurationSampleCount = value.TimeoutDurationSampleCount,
                AverageTimeoutSeconds = value.AverageTimeoutSeconds
            };

            internal AnalyticsReactionObservationStatistics ToContract()
            {
                Require(Statistics != null && ObservedWindowsOffered >= Statistics.WindowsOffered && ClaimDurationSampleCount >= 0 && DeclinedAfterClaim >= 0 && CanceledAfterClaim >= 0 &&
                    WindowsWithAdditionalSelections >= 0 && AdditionalReactionsSubmitted >= 0 &&
                    AdditionalReactionsResolved >= 0, "Invalid reaction observation.");
                Require(AverageClaimSeconds.HasValue == (ClaimDurationSampleCount > 0) && (!AverageClaimSeconds.HasValue || (!double.IsNaN(AverageClaimSeconds.Value) && !double.IsInfinity(AverageClaimSeconds.Value) && AverageClaimSeconds.Value >= 0)), "Invalid reaction timing.");
                Require(AnalyticsReactionObservationStatistics.ValidDuration(SelectionDurationSampleCount, Statistics.ReactionsSubmitted, AverageSelectionSeconds) &&
                    AnalyticsReactionObservationStatistics.ValidDuration(PreClaimDeclineDurationSampleCount, Statistics.WindowsDeclined, AveragePreClaimDeclineSeconds) &&
                    AnalyticsReactionObservationStatistics.ValidDuration(PostClaimDeclineDurationSampleCount, DeclinedAfterClaim, AveragePostClaimDeclineSeconds) &&
                    AnalyticsReactionObservationStatistics.ValidDuration(TimeoutDurationSampleCount, Statistics.WindowsTimedOut, AverageTimeoutSeconds), "Invalid supplemental reaction duration.");
                return new AnalyticsReactionObservationStatistics(Statistics?.ToContract(), ObservedWindowsOffered, DeclinedAfterClaim, CanceledAfterClaim, WindowsWithAdditionalSelections, AdditionalReactionsSubmitted, AdditionalReactionsResolved, ClaimDurationSampleCount, AverageClaimSeconds,
                    SelectionDurationSampleCount, AverageSelectionSeconds,
                    PreClaimDeclineDurationSampleCount, AveragePreClaimDeclineSeconds,
                    PostClaimDeclineDurationSampleCount, AveragePostClaimDeclineSeconds,
                    TimeoutDurationSampleCount, AverageTimeoutSeconds);
            }
        }

        [DataContract]
        internal sealed class EventCount
        {
            [DataMember(Name = "EventType", IsRequired = true)] public string EventType;
            [DataMember(Name = "PlayerOneSource", IsRequired = true)] public long PlayerOneSource;
            [DataMember(Name = "PlayerTwoSource", IsRequired = true)] public long PlayerTwoSource;
            [DataMember(Name = "UnattributedSource", IsRequired = true)] public long UnattributedSource;

            internal static EventCount From(AnalyticsEventCount value) => value == null ? null : new EventCount
            {
                EventType = value.EventType.ToString(),
                PlayerOneSource = value.PlayerOneSource,
                PlayerTwoSource = value.PlayerTwoSource,
                UnattributedSource = value.UnattributedSource
            };

            internal AnalyticsEventCount ToContract()
            {
                Require(PlayerOneSource >= 0 && PlayerTwoSource >= 0 && UnattributedSource >= 0, "Negative event count.");
                checked { _ = PlayerOneSource + PlayerTwoSource + UnattributedSource; }
                return new AnalyticsEventCount(ReadEnum<GameplayEventType>(EventType), PlayerOneSource, PlayerTwoSource, UnattributedSource);
            }
        }

        [DataContract]
        internal sealed class Terminal
        {
            [DataMember(IsRequired = true)] public long TerminalSequenceNumber;
            [DataMember(IsRequired = true)] public string Status;
            [DataMember(IsRequired = true)] public int TotalTurns;
            [DataMember(IsRequired = true)] public int TotalRounds;
            [DataMember(IsRequired = true)] public string AbortReason;
            [DataMember(IsRequired = true)] public int? WinnerPlayerIndex;
            [DataMember(IsRequired = true)] public string VictoryReason;
            [DataMember(IsRequired = true)] public string EndedAtUtc;
            [DataMember(IsRequired = true)] public string ObservedEndedAtUtc;
            [DataMember(IsRequired = true)] public long? ElapsedTicks;
            [DataMember(IsRequired = true)] public Outcome Outcome;
            [DataMember(IsRequired = true)] public string RecordAvailability;
            [DataMember(IsRequired = true)] public int? RecordSchemaVersion;

            internal static Terminal From(AnalyticsFinalizedMatch value) => value == null ? null : new Terminal
            {
                TerminalSequenceNumber = value.TerminalSequenceNumber,
                Status = value.Status.ToString(),
                TotalTurns = value.TotalTurns,
                TotalRounds = value.TotalRounds,
                AbortReason = value.AbortReason,
                WinnerPlayerIndex = value.WinnerPlayerIndex,
                VictoryReason = value.VictoryReason,
                EndedAtUtc = FormatDate(value.EndedAtUtc),
                ObservedEndedAtUtc = FormatDate(value.ObservedEndedAtUtc),
                ElapsedTicks = value.ElapsedDuration?.Ticks,
                Outcome = AnalyticsStorageWire.Outcome.From(value.Outcome),
                RecordAvailability = value.RecordAvailability.ToString(),
                RecordSchemaVersion = value.CompletedRecord?.SchemaVersion
            };
        }

        [DataContract]
        internal sealed class Envelope
        {
            [DataMember(IsRequired = true)] public int StorageVersion;
            [DataMember(IsRequired = true)] public string Kind;
            [DataMember(IsRequired = true)] public string MatchId;
            [DataMember(IsRequired = true)] public int Seed;
            [DataMember(IsRequired = true)] public string Reason;
            [DataMember(IsRequired = true)] public long LastSequenceNumber;
            [DataMember(IsRequired = true)] public long LastFullyProcessedSequence;
            [DataMember(IsRequired = true)] public bool HasProcessingFault;
            [DataMember(IsRequired = true)] public int LastObservedTurn;
            [DataMember(IsRequired = true)] public int LastObservedRound;
            [DataMember(IsRequired = true)] public bool HasStarted;
            [DataMember(IsRequired = true)] public bool HasTerminalEvent;
            [DataMember(IsRequired = true)] public string CaptureClosedAtUtc;
            [DataMember(IsRequired = true)] public long? CapturedElapsedTicks;
            [DataMember(EmitDefaultValue = false)] public long? ActiveGameplayTicks;
            [DataMember(IsRequired = true)] public Start StartInfo;
            [DataMember(IsRequired = true)] public Metadata Metadata;
            [DataMember(IsRequired = true)] public Terminal FinalizedMatch;
            [DataMember(IsRequired = true)] public ParticipantStats PlayerOneStatistics;
            [DataMember(IsRequired = true)] public ParticipantStats PlayerTwoStatistics;
            [DataMember(IsRequired = true)] public CardStats[] CardStatistics;
            [DataMember(IsRequired = true)] public EffectStats[] EffectStatistics;
            [DataMember(IsRequired = true)] public Attribution[] EffectAttributions;
            [DataMember(IsRequired = true)] public ReactionStats[] ReactionStatistics;
            [DataMember(IsRequired = true)] public ReactionObservation[] ReactionObservations;
            [DataMember(IsRequired = true)] public EventCount[] EventTally;
            [DataMember(EmitDefaultValue = false)] internal AnalyticsEventTimeline.Wire EventTimeline { get; set; }

            internal static Envelope From(AnalyticsCaptureClosure value) => new Envelope
            {
                StorageVersion = AnalyticsStorageCodec.CurrentStorageVersion,
                Kind = AnalyticsStorageCodec.Classify(value).ToString(),
                MatchId = value.MatchId.ToString("D"),
                Seed = value.Seed,
                Reason = value.Reason.ToString(),
                LastSequenceNumber = value.LastSequenceNumber,
                LastFullyProcessedSequence = value.LastFullyProcessedSequence,
                HasProcessingFault = value.HasProcessingFault,
                LastObservedTurn = value.LastObservedTurn,
                LastObservedRound = value.LastObservedRound,
                HasStarted = value.HasStarted,
                HasTerminalEvent = value.HasTerminalEvent,
                CaptureClosedAtUtc = FormatDate(value.CaptureClosedAtUtc),
                CapturedElapsedTicks = value.CapturedElapsedDuration?.Ticks,
                ActiveGameplayTicks = value.ActiveGameplayDuration?.Ticks,
                StartInfo = Start.From(value.StartInfo),
                Metadata = AnalyticsStorageWire.Metadata.From(value.Metadata),
                FinalizedMatch = Terminal.From(value.FinalizedMatch),
                PlayerOneStatistics = ParticipantStats.From(value.PlayerOneStatistics),
                PlayerTwoStatistics = ParticipantStats.From(value.PlayerTwoStatistics),
                CardStatistics = Map(value.CardStatistics?.Records, CardStats.From),
                EffectStatistics = Map(value.EffectStatistics?.Records, EffectStats.From),
                EffectAttributions = Map(value.EffectAttributions, Attribution.From),
                ReactionStatistics = Map(value.ReactionStatistics?.Records, ReactionStats.From),
                ReactionObservations = Map(value.ReactionObservations, ReactionObservation.From),
                EventTally = Map(value.EventTally?.Records, EventCount.From),
                EventTimeline = value.EventTimeline?.ToWire()
            };

            internal AnalyticsCaptureClosure ToCapture()
            {
                Require(StorageVersion == AnalyticsStorageCodec.CurrentStorageVersion,
                    "Unsupported analytics storage version.");
                var id = Guid.ParseExact(MatchId, "D");
                Require(id != Guid.Empty && LastSequenceNumber >= 0 &&
                    LastFullyProcessedSequence >= 0 && LastFullyProcessedSequence <= LastSequenceNumber &&
                    LastObservedTurn >= 0 && LastObservedRound >= 0, "Invalid capture identity or sequence.");
                var reason = ReadEnum<AnalyticsCaptureCloseReason>(Reason);
                var kind = ReadEnum<AnalyticsStoredCaptureKind>(Kind);
                var start = StartInfo?.ToContract();
                var metadata = Metadata?.ToContract();
                Require(start == null || HasStarted, "Inconsistent start evidence.");
                Require(!HasStarted || start != null || HasProcessingFault,
                    "Accepted startup lacks evidence without a processing fault.");
                Require(start == null || (start.MatchId == id && start.Seed == Seed), "Start identity mismatch.");
                Require(metadata == null || (start != null && metadata.GameVersion == start.GameVersion &&
                    metadata.RulesVersion == start.RulesVersion && metadata.StartedAtUtc == start.StartedAtUtc &&
                    metadata.PlayerOne.FighterId == start.PlayerOneFighterId &&
                    metadata.PlayerTwo.FighterId == start.PlayerTwoFighterId &&
                    metadata.PlayerOne.StartingDurability == start.PlayerOneStartingDurability &&
                    metadata.PlayerTwo.StartingDurability == start.PlayerTwoStartingDurability), "Metadata/start mismatch.");
                Require(start?.DevelopmentScenarioId == null || metadata == null || metadata.IsAutomatedPlaytest,
                    "Controlled scenario cannot have human participant provenance.");
                var first = PlayerOneStatistics?.ToContract();
                var second = PlayerTwoStatistics?.ToContract();
                Require((first == null || first.PlayerIndex == 0) &&
                    (second == null || second.PlayerIndex == 1), "Incorrect participant seat.");
                var cards = CardStatistics == null ? null : new AnalyticsCardStatisticsCollection(Map(CardStatistics, x => x.ToContract()));
                var effects = EffectStatistics == null ? null : new AnalyticsEffectStatisticsCollection(Map(EffectStatistics, x => x.ToContract()));
                var reactions = ReactionStatistics == null ? null : new AnalyticsReactionStatisticsCollection(Map(ReactionStatistics, x => x.ToContract()));
                var attributionRows = Map(EffectAttributions, x => x.ToContract());
                var observationRows = Map(ReactionObservations, x => x.ToContract());
                var attributions = attributionRows == null ? null : Array.AsReadOnly(attributionRows);
                var observations = observationRows == null ? null : Array.AsReadOnly(observationRows);
                var eventRows = Map(EventTally, x => x.ToContract());
                AnalyticsEventTally tally = null;
                if (eventRows != null)
                {
                    Require(eventRows.Select(x => x.EventType).Distinct().Count() == eventRows.Length,
                        "Duplicate event tally type.");
                    long total = 0;
                    foreach (var row in eventRows) checked { total += row.Total; }
                    Require(total <= LastSequenceNumber && (total == LastSequenceNumber || HasProcessingFault),
                        "Event tally does not match accepted sequence.");
                    tally = new AnalyticsEventTally(eventRows.ToList());
                }

                AnalyticsFinalizedMatch final = null;
                if (FinalizedMatch != null)
                {
                    var t = FinalizedMatch;
                    var status = ReadEnum<MatchStatus>(t.Status);
                    var availability = ReadEnum<AnalyticsCompletedRecordAvailability>(t.RecordAvailability);
                    bool completed = status == MatchStatus.Completed;
                    Require(tally == null || (tally.GetCount(GameplayEventType.MatchCompleted) == (completed ? 1 : 0) &&
                        tally.GetCount(GameplayEventType.MatchAborted) == (completed ? 0 : 1)), "Terminal event tally mismatch.");
                    Require((completed || status == MatchStatus.Aborted) && HasTerminalEvent &&
                        !HasProcessingFault && LastFullyProcessedSequence == LastSequenceNumber &&
                        t.TerminalSequenceNumber > 0 && t.TerminalSequenceNumber == LastSequenceNumber &&
                        t.TotalTurns == LastObservedTurn && t.TotalRounds == LastObservedRound,
                        "Invalid terminal evidence.");
                    Require(completed ? kind == AnalyticsStoredCaptureKind.Completed && reason == AnalyticsCaptureCloseReason.Completed
                        : kind == AnalyticsStoredCaptureKind.Aborted && reason == AnalyticsCaptureCloseReason.Aborted,
                        "Terminal category mismatch.");
                    var end = ReadDate(t.EndedAtUtc);
                    var observed = ReadDate(t.ObservedEndedAtUtc);
                    var expectedEnd = start != null && observed < start.StartedAtUtc
                        ? start.StartedAtUtc : observed;
                    Require(end == expectedEnd && ReadDate(CaptureClosedAtUtc) == observed &&
                        CapturedElapsedTicks == t.ElapsedTicks, "Terminal capture timing mismatch.");
                    var outcome = t.Outcome?.ToContract();
                    Require(completed ? (t.WinnerPlayerIndex == 0 || t.WinnerPlayerIndex == 1) &&
                        t.AbortReason == null && start != null && ReadEnum<VictoryReason>(t.VictoryReason) != VictoryReason.None
                        : !t.WinnerPlayerIndex.HasValue && t.VictoryReason == null && outcome == null &&
                          !string.IsNullOrWhiteSpace(t.AbortReason) &&
                          availability == AnalyticsCompletedRecordAvailability.Aborted,
                        "Invalid terminal outcome.");
                    Require(!completed || availability != AnalyticsCompletedRecordAvailability.Aborted,
                        "Completed capture marked aborted.");
                    if (outcome != null)
                        Require(outcome.WinnerPlayerIndex == t.WinnerPlayerIndex &&
                            outcome.VictoryReason == t.VictoryReason && outcome.TotalTurns == t.TotalTurns &&
                            outcome.TotalRounds == t.TotalRounds && outcome.CompletedAtUtc == end,
                            "Mismatched completed outcome.");
                    AnalyticsMatchRecord record = null;
                    Require(t.RecordSchemaVersion.HasValue == (availability == AnalyticsCompletedRecordAvailability.Available),
                        "Record availability mismatch.");
                    if (t.RecordSchemaVersion.HasValue)
                    {
                        Require(completed && metadata != null && outcome != null && first != null &&
                            second != null && cards != null && effects != null && reactions != null,
                            "Incomplete completed record.");
                        record = new AnalyticsMatchRecord(id, Seed, metadata, outcome, first, second, cards, effects, reactions);
                        Require(record.SchemaVersion == t.RecordSchemaVersion.Value, "Unsupported match record schema.");
                    }
                    final = new AnalyticsFinalizedMatch(id, Seed, t.TerminalSequenceNumber, status,
                        t.TotalTurns, t.TotalRounds, t.AbortReason, t.WinnerPlayerIndex, t.VictoryReason,
                        end, observed, ReadDuration(t.ElapsedTicks), start, metadata, outcome, first, second,
                        cards, effects, attributions, reactions, observations, record, availability, tally);
                }
                else
                    Require(kind == AnalyticsStoredCaptureKind.Partial &&
                        reason != AnalyticsCaptureCloseReason.Completed && reason != AnalyticsCaptureCloseReason.Aborted,
                        "Partial capture claims terminal classification.");

                return new AnalyticsCaptureClosure(id, Seed, reason, LastSequenceNumber,
                    LastFullyProcessedSequence, HasProcessingFault, LastObservedTurn, LastObservedRound,
                    HasStarted, HasTerminalEvent, ReadDate(CaptureClosedAtUtc), ReadDuration(CapturedElapsedTicks),
                    start, metadata, final, first, second, cards, effects, attributions, reactions, observations, tally,
                    EventTimeline?.ToContract(LastSequenceNumber, HasStarted, HasTerminalEvent, tally),
                    ReadDuration(ActiveGameplayTicks));
            }
        }
    }
}
