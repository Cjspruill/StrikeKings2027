using System;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public sealed partial class AnalyticsRecorder
    {
        public const string UnspecifiedVersion = "Unspecified";

        public string GameVersion { get; }
        public string RulesVersion { get; }
        public string ContentRevision { get; }
        public AnalyticsMatchStartInfo StartInfo { get; private set; }
        public AnalyticsMatchMetadata Metadata { get; private set; }
        public bool HasInitializedMetadata => Metadata != null;

        private void CaptureCommittedStart(MatchController controller, GameplayEvent entry)
        {
            if (StartInfo != null || Metadata != null ||
                entry.Payload is not MatchStartedGameplayEventPayload payload ||
                controller.Status != MatchStatus.Active ||
                entry.SequenceNumber != 1 || entry.TurnNumber != 0 || entry.RoundNumber != 0)
                return;

            // MatchStarted supplies the immutable event identity, seed, mode,
            // opening seat and fighter identities. The remaining startup
            // values are read from the same committed match, during delivery.
            int opener = ReferenceEquals(controller.OpeningPlayer, controller.PlayerOne) ? 0 :
                ReferenceEquals(controller.OpeningPlayer, controller.PlayerTwo) ? 1 : -1;
            if (opener < 0 || payload.OpeningPlayerIndex != opener ||
                payload.Seed != controller.Settings.Seed ||
                payload.MatchMode != controller.Settings.Mode.ToString() ||
                string.IsNullOrWhiteSpace(payload.PlayerOneFighterId) ||
                string.IsNullOrWhiteSpace(payload.PlayerTwoFighterId) ||
                !StringComparer.Ordinal.Equals(payload.PlayerOneFighterId, PublishedFighterId(controller.PlayerOne)) ||
                !StringComparer.Ordinal.Equals(payload.PlayerTwoFighterId, PublishedFighterId(controller.PlayerTwo)))
                return;

            int firstDurability = controller.PlayerOne.Durability.CurrentDurability;
            int secondDurability = controller.PlayerTwo.Durability.CurrentDurability;
            if (firstDurability <= 0 || secondDurability <= 0)
                return;

            // The only wall-clock read in this step. It is observational and
            // must not feed any calculation in the rules or decision engine.
            AnalyticsContentFingerprint.TryRead(controller.Settings, out var content);
            var start = new AnalyticsMatchStartInfo(entry.MatchId, payload.Seed,
                payload.MatchMode, opener, GameVersion, RulesVersion, DateTimeOffset.UtcNow,
                payload.PlayerOneFighterId, payload.PlayerTwoFighterId,
                firstDurability, secondDurability, ContentRevision,
                controller.Settings.InputScheme.ToString(), controller.Settings.ReactionClaimDurationSeconds,
                controller.DevelopmentScenarioId, content?.DatabaseRevision, content?.Fingerprint);

            // Local PvP has two human seats by contract. PvE deliberately
            // does not infer a human seat or automated batch from mode.
            AnalyticsMatchMetadata metadata = null;
            if (controller.Settings.IsLocalPlayerVsPlayer)
                metadata = CreateMetadata(start, false, false, false, string.Empty);

            StartInfo = start;
            Metadata = metadata;
        }

        private static string PublishedFighterId(PlayerState player)
        {
            // Match the authoritative publisher's explicit legacy sentinel.
            string id = player.Fighter.FighterId;
            return string.IsNullOrWhiteSpace(id) ? "__missing_fighter_id__" : id;
        }

        // Trusted composition root calls after the actual decision host has
        // been constructed and before its first tick. The host requires an
        // already initialized match, so this cannot occur during MatchStarted.
        // Never construct a host, command processor, router or AI in analytics.
        // Public S05 bridge to the actual Editor host created by the
        // controlled match wrapper. No caller-provided provenance flag.
        public bool TryInitializeDevelopmentScenario(DebugMatchController scenario)
        {
            if (scenario == null || scenario.Host == null ||
                scenario.Controller.DevelopmentScenarioId == null)
                return false;
            return TryInitializeParticipants(scenario.Host);
        }

        internal bool TryInitializeParticipants(MatchDecisionHost host)
        {
            if (disposed || CaptureClosure != null || captureProcessingFault || !Settings.CollectionEnabled ||
                GameplayObserverMutationGuard.IsActive || host == null ||
                Metadata != null || StartInfo == null || HasTerminalEvent ||
                subscription == null ||
                !subscription.TryGetTarget(out MatchController controller) ||
                controller.IsDisposed || !controller.IsActive ||
                controller.GameplayEventCount != AcceptedEventCount ||
                !controller.Settings.IsPlayerVsAI ||
                host.MatchId != StartInfo.MatchId)
                return false;

            // The host is bound to the same match identity by P10/P12.
            // DevelopmentBatch is the explicit AI/AI composition, not a
            // synonym for PvE. Normal PvE uses actual human enrollment.
            bool automated = host.IsDevelopmentBatch;
            if (StartInfo.DevelopmentScenarioId != null && !automated)
                return false;
            bool firstAI;
            bool secondAI;
            if (automated)
            {
                if (host.HumanPlayerId.HasValue)
                    return false;
                firstAI = true;
                secondAI = true;
            }
            else
            {
                int? human = host.HumanPlayerId;
                if (human == controller.PlayerOne.PlayerId)
                {
                    firstAI = false;
                    secondAI = true;
                }
                else if (human == controller.PlayerTwo.PlayerId)
                {
                    firstAI = true;
                    secondAI = false;
                }
                else
                    return false;
            }

            // All startup evidence, including durability and timestamp, was
            // frozen at MatchStarted. Never sample current resources here.
            Metadata = CreateMetadata(StartInfo, automated, firstAI, secondAI,
                controller.Settings.Difficulty.ToString());
            EnableDevelopmentCardTrace(automated);
            return true;
        }

        private static AnalyticsMatchMetadata CreateMetadata(AnalyticsMatchStartInfo start,
            bool automated, bool firstAI, bool secondAI, string difficulty)
        {
            var first = new AnalyticsParticipantRecord(0, start.PlayerOneFighterId,
                firstAI ? "AI" : "Human", firstAI ? difficulty : string.Empty,
                start.PlayerOneStartingDurability);
            var second = new AnalyticsParticipantRecord(1, start.PlayerTwoFighterId,
                secondAI ? "AI" : "Human", secondAI ? difficulty : string.Empty,
                start.PlayerTwoStartingDurability);
            return new AnalyticsMatchMetadata(start.GameVersion, start.RulesVersion,
                start.StartedAtUtc, automated, first, second);
        }
    }
}
