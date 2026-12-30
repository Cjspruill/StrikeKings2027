using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.IO;
using System.Text;
using System.Linq;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public sealed partial class AnalyticsRecorder
    {
        public const int CurrentDevelopmentTraceVersion = 2;
        public const int MaximumDevelopmentTraceBytes = 8 * 1024 * 1024;
        // Bound duplicated hand identities, independently of the event-row cap.
        public const int MaximumDevelopmentHandEvidenceCards = 32768;

        private List<AnalyticsObservedEvent> timelineRows;
        private bool timelineStopped;

        private void ObserveTimeline(GameplayEvent entry, MatchController controller)
        {
            if (!timelineStopped && timelineRows != null)
            {
                try
                {
                    if (timelineRows.Count >= AnalyticsEventTimeline.MaximumRows)
                        timelineStopped = true;
                    else
                    {
                        var row = AnalyticsObservedEvent.From(entry);
                        row.Validate(entry.SequenceNumber);
                        timelineRows.Add(row);
                    }
                }
                catch
                {
                    // Optional diagnostics cannot interrupt authoritative counters.
                    timelineStopped = true;
                }
            }
            ObserveDevelopmentCardTrace(entry, controller);
        }

        private void ObserveTimelineReactionTiming(GameplayEvent entry, double? elapsed, AnalyticsReactionTimingEvidence timing)
        {
            if (timelineRows != null && timelineRows.Count > 0 &&
                timelineRows[timelineRows.Count - 1].SequenceNumber == entry.SequenceNumber)
                {
                timelineRows[timelineRows.Count - 1].ObserveClaimElapsed(elapsed);
                timelineRows[timelineRows.Count - 1].ObserveReactionTiming(timing);
            }
        }

        private AnalyticsEventTimeline FreezeTimeline() =>
            timelineRows == null ? null : new AnalyticsEventTimeline(LastSequenceNumber, timelineRows);

#if UNITY_EDITOR
        [DataContract]
        private sealed class DevelopmentHandCard
        {
            [DataMember] public string CardId;
            [DataMember] public long CardInstanceId;
        }

        [DataContract]
        private sealed class DevelopmentHand
        {
            [DataMember] public int PlayerIndex;
            [DataMember] public DevelopmentHandCard[] Cards;
        }

        [DataContract]
        private sealed class DevelopmentCardRow
        {
            [DataMember] public long SequenceNumber;
            [DataMember] public string EventType;
            [DataMember] public int? PlayerIndex;
            [DataMember] public string CardId;
            [DataMember] public long CardInstanceId;
            // Observation of the committed state during publication. For a
            // multi-card atomic transfer, multiple events may see the same state.
            [DataMember] public DevelopmentHand[] HandsAfterPublication;
        }

        [DataContract]
        private sealed class DevelopmentCardBundle
        {
            [DataMember] public int TraceVersion;
            [DataMember] public string MatchId;
            [DataMember] public long FirstEligibleSequence;
            [DataMember] public long LastAcceptedSequence;
            [DataMember] public bool IsTruncated;
            [DataMember] public bool OpeningHandsAvailable;
            [DataMember] public DevelopmentHand[] OpeningHands;
            [DataMember] public DevelopmentCardRow[] Cards;
        }

        private List<DevelopmentCardRow> developmentCards;
        private DevelopmentHand[] developmentOpeningHands;
        private long developmentTraceFirstEligible;
        private int developmentHandEvidenceCount;
        private bool developmentTraceStopped;

        private static DevelopmentHand CopyHand(int seat, int ownerId, IReadOnlyList<CardInstance> source,
            bool preserveOrder)
        {
            if (source == null || source.Count > StrikeKingsDeckManifest.RequiredDeckSize)
                throw new InvalidOperationException("Invalid private hand size.");
            IEnumerable<CardInstance> ordered = preserveOrder ? (IEnumerable<CardInstance>)source : source.OrderBy(x => x.InstanceId);
            var cards = new List<DevelopmentHandCard>(source.Count);
            var seen = new HashSet<int>();
            foreach (var card in ordered)
            {
                if (card == null || card.OwnerId != ownerId || card.InstanceId <= 0 ||
                    string.IsNullOrEmpty(card.CardId) || card.CardId.Length > 256 ||
                    !seen.Add(card.InstanceId))
                    throw new InvalidOperationException("Invalid private hand identity.");
                cards.Add(new DevelopmentHandCard { CardId = card.CardId, CardInstanceId = card.InstanceId });
            }
            return new DevelopmentHand { PlayerIndex = seat, Cards = cards.ToArray() };
        }

        private void RecordDevelopmentOpeningEvidence(MatchController controller,
            StartingHandInitializationResult one, StartingHandInitializationResult two)
        {
            // This callback runs under the engine mutation guard and only
            // on an explicitly marked development composition. These are
            // provisional scalars until the same match's actual host enrolls.
            if (disposed || CaptureClosure != null || !Settings.CanPersistHiddenHandDetails(true) ||
                !GameplayObserverMutationGuard.IsActive || subscription == null ||
                !subscription.TryGetTarget(out var bound) || !ReferenceEquals(bound, controller) ||
                !controller.IsDevelopmentComposition || !controller.IsInitializingMatch ||
                one?.Success != true || two?.Success != true ||
                one.DrawnCards.Count != StartingHandInitializer.StartingHandSize ||
                two.DrawnCards.Count != StartingHandInitializer.StartingHandSize)
                return;
            try
            {
                developmentOpeningHands = new[] {
                    CopyHand(0, controller.PlayerOne.PlayerId, one.DrawnCards, true),
                    CopyHand(1, controller.PlayerTwo.PlayerId, two.DrawnCards, true)
                };
            }
            catch { developmentOpeningHands = null; }
        }
#endif

        private void RegisterDevelopmentOpeningEvidence(MatchController controller)
        {
#if UNITY_EDITOR
            if (Settings.CanPersistHiddenHandDetails(true) && controller.IsDevelopmentComposition)
                controller.TryRegisterDevelopmentOpeningEvidence(RecordDevelopmentOpeningEvidence);
#endif
        }

        private void UnregisterDevelopmentOpeningEvidence(MatchController controller)
        {
#if UNITY_EDITOR
            controller.UnregisterDevelopmentOpeningEvidence(RecordDevelopmentOpeningEvidence);
#endif
        }

        private void EnableDevelopmentCardTrace(bool trustedBatch)
        {
#if UNITY_EDITOR
            // Called only after the same match's actual development host is validated.
            if (trustedBatch && Settings.CanPersistHiddenHandDetails(true))
            {
                developmentCards = new List<DevelopmentCardRow>();
                developmentTraceFirstEligible = LastSequenceNumber + 1;
                developmentHandEvidenceCount = developmentOpeningHands == null ? 0 :
                    developmentOpeningHands.Sum(x => x.Cards.Length);
            }
            else ClearDevelopmentCardTrace();
#endif
        }

        private void ObserveDevelopmentCardTrace(GameplayEvent entry, MatchController controller)
        {
#if UNITY_EDITOR
            if (developmentCards == null || developmentTraceStopped ||
                !(entry.Payload is CardGameplayEventPayload card)) return;
            try
            {
                if (developmentCards.Count >= AnalyticsEventTimeline.MaximumRows ||
                    string.IsNullOrEmpty(card.CardId) || card.CardId.Length > 256)
                { developmentTraceStopped = true; return; }

                var one = controller.PlayerOne.GetCardsInZone(CardZone.Hand);
                var two = controller.PlayerTwo.GetCardsInZone(CardZone.Hand);
                int added = one.Count + two.Count;
                if (added > MaximumDevelopmentHandEvidenceCards - developmentHandEvidenceCount)
                { developmentTraceStopped = true; return; }
                var hands = new[] { CopyHand(0, controller.PlayerOne.PlayerId, one, false),
                    CopyHand(1, controller.PlayerTwo.PlayerId, two, false) };
                developmentCards.Add(new DevelopmentCardRow { SequenceNumber = entry.SequenceNumber,
                    EventType = entry.EventType.ToString(), PlayerIndex = entry.SourcePlayerIndex,
                    CardId = card.CardId, CardInstanceId = card.CardInstanceId,
                    HandsAfterPublication = hands });
                developmentHandEvidenceCount += added;
            }
            catch { developmentTraceStopped = true; }
#endif
        }

        private void ClearDevelopmentCardTrace()
        {
#if UNITY_EDITOR
            developmentCards = null;
            developmentOpeningHands = null;
            developmentHandEvidenceCount = 0;
#endif
        }

        // Explicit editor diagnostic, never part of DA03 ordinary match
        // storage or normal DA05 export. Requires actual enrolled
        // development host provenance, both original capture/persistence
        // and current export permissions. Legacy hosts without the
        // pre-initialization hook report OpeningHandsAvailable=false.
        public bool TryBuildDevelopmentCardTrace(AnalyticsSettings exportSettings, out string json)
        {
            json = null;
#if UNITY_EDITOR
            if (GameplayObserverMutationGuard.IsActive || CaptureClosure == null ||
                disposed || developmentCards == null || exportSettings == null ||
                !Settings.CanPersistHiddenHandDetails(true) ||
                !exportSettings.CanExportHiddenHandDetails(true, true)) return false;
            try
            {
                var bundle = new DevelopmentCardBundle { TraceVersion = CurrentDevelopmentTraceVersion,
                    MatchId = CaptureClosure.MatchId.ToString("D"),
                    FirstEligibleSequence = developmentTraceFirstEligible,
                    LastAcceptedSequence = CaptureClosure.LastSequenceNumber,
                    IsTruncated = developmentTraceStopped,
                    OpeningHandsAvailable = developmentOpeningHands != null,
                    OpeningHands = developmentOpeningHands,
                    Cards = developmentCards.ToArray() };
                using (var stream = new MemoryStream())
                {
                    var serializer = new DataContractJsonSerializer(typeof(DevelopmentCardBundle),
                        new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 262144 });
                    serializer.WriteObject(stream, bundle);
                    if (stream.Length > MaximumDevelopmentTraceBytes) return false;
                    json = Encoding.UTF8.GetString(stream.ToArray());
                    return true;
                }
            }
            catch { json = null; return false; }
#else
            return false;
#endif
        }
    }
}
