using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // P10/P12 human-input main-thread front door. Pairings are established by
    // the trusted host, not a command payload. P11/P07 retain authority.
    // This owns no clock, physical input bindings, live card references,
    // reaction state or automatic resolution. Host refreshes P07 first.
    internal sealed class LocalInputRouter
    {
        private readonly CommandProcessor processor;
        private readonly HumanPlayerController one;
        private readonly HumanPlayerController two;
        private LocalInputDevice oneDevice;
        private LocalInputDevice twoDevice;
        private bool oneConnected = true;
        private bool twoConnected = true;
        private PlayerDecisionSnapshot displayed;
        private LocalInputDevice displayedDevice;
        private bool routing;

        internal Guid MatchId => processor.MatchId;
        internal MatchInputScheme Scheme { get; }
        internal bool IsPlayerVsAI { get; }
        internal int? HumanPlayerId => IsPlayerVsAI
            ? (int?)(one != null ? one.PlayerId : two.PlayerId) : null;
        internal LocalInputDevice PlayerOneDevice => oneDevice;
        internal LocalInputDevice PlayerTwoDevice => twoDevice;

        // Trusted host observes these values for device-status presentation.
        // Connectivity alone never conveys gameplay decision authority.
        internal bool IsDeviceConnected(LocalInputDevice source)
        {
            if (!source.IsValid) return false;
            return (source == oneDevice && oneConnected) ||
                   (source == twoDevice && twoConnected);
        }

        // Initial pairings are presumed connected (backwards-compatible).
        // Actual connection transitions are explicit trusted adapter reports.
        // Unknown sources cannot alter an active view. Shared keyboard/mouse
        // is a single source: both participant slots change together.
        internal bool TrySetDeviceConnected(LocalInputDevice source, bool connected)
        {
            if (routing || processor.IsProcessing || !source.IsValid ||
                (source != oneDevice && source != twoDevice))
                return false;

            bool changed = (source == oneDevice && oneConnected != connected) ||
                           (source == twoDevice && twoConnected != connected);
            if (!changed) return true;

            if (source == oneDevice) oneConnected = connected;
            if (source == twoDevice) twoConnected = connected;
            ClearDecision();
            return true;
        }

        // Atomic full assignment transaction, never sequential slot edits.
        // Player identities and match input scheme remain fixed. A source
        // already paired retains its connection status even if moved to the
        // other slot. A new/reintroduced source must be confirmed connected
        // by the trusted host before it may capture or submit.
        internal bool TryReassignDevices(LocalInputDevice first, LocalInputDevice second)
        {
            if (routing || processor.IsProcessing || IsPlayerVsAI ||
                !IsValidAssignment(Scheme, first, second))
                return false;

            if (first == oneDevice && second == twoDevice)
                return true;

            bool firstConnected = IsDeviceConnected(first);
            bool secondConnected = IsDeviceConnected(second);
            oneDevice = first;
            twoDevice = second;
            oneConnected = firstConnected;
            twoConnected = secondConnected;
            ClearDecision();
            return true;
        }

        internal LocalInputRouter(MatchController controller,
            LocalInputDevice playerOneDevice, LocalInputDevice playerTwoDevice)
        {
            if (controller == null) throw new ArgumentNullException(nameof(controller));
            if (controller.IsDisposed || !controller.Settings.IsLocalPlayerVsPlayer)
                throw new ArgumentException("A live local PvP match is required.", nameof(controller));

            Scheme = controller.Settings.InputScheme;
            if (!IsValidAssignment(Scheme, playerOneDevice, playerTwoDevice))
                throw new ArgumentException("Device pairings do not match the local input scheme.");

            processor = controller.ParticipantCommands;
            one = new HumanPlayerController(controller.PlayerOne.PlayerId, processor.MatchId);
            two = new HumanPlayerController(controller.PlayerTwo.PlayerId, processor.MatchId);
            oneDevice = playerOneDevice;
            twoDevice = playerTwoDevice;
        }

        // PvE enrollment is explicit trusted match setup, never inferred
        // from the active turn or incoming device events. The AI seat has
        // neither a HumanPlayerController nor a valid logical source.
        internal LocalInputRouter(MatchController controller,
            int humanPlayerId, LocalInputDevice humanDevice)
        {
            if (controller == null) throw new ArgumentNullException(nameof(controller));
            if (controller.IsDisposed || !controller.Settings.IsPlayerVsAI)
                throw new ArgumentException("A live PvE match is required.", nameof(controller));

            Scheme = controller.Settings.InputScheme;
            IsPlayerVsAI = true;
            if (!IsValidHumanAssignment(Scheme, humanDevice))
                throw new ArgumentException("Device does not match the PvE input scheme.");
            if (humanPlayerId != controller.PlayerOne.PlayerId &&
                humanPlayerId != controller.PlayerTwo.PlayerId)
                throw new ArgumentException("Human identity must be a match participant.", nameof(humanPlayerId));

            processor = controller.ParticipantCommands;
            if (humanPlayerId == controller.PlayerOne.PlayerId)
            {
                one = new HumanPlayerController(humanPlayerId, processor.MatchId);
                oneDevice = humanDevice;
                twoConnected = false;
            }
            else
            {
                two = new HumanPlayerController(humanPlayerId, processor.MatchId);
                twoDevice = humanDevice;
                oneConnected = false;
            }
        }

        internal static bool IsValidHumanAssignment(MatchInputScheme scheme, LocalInputDevice device)
        {
            if (!device.IsValid) return false;
            return (scheme == MatchInputScheme.KeyboardMouse && device == LocalInputDevice.KeyboardMouse) ||
                   (scheme == MatchInputScheme.Gamepad && device.Kind == LocalInputDeviceKind.Gamepad);
        }

        // Replacing a PvE source does not replace the human identity or
        // promote AI to human. The new pairing must reconnect explicitly.
        internal bool TryReassignHumanDevice(LocalInputDevice device)
        {
            if (!IsPlayerVsAI || routing || processor.IsProcessing ||
                !IsValidHumanAssignment(Scheme, device))
                return false;

            if (one != null)
            {
                if (oneDevice == device) return true;
                oneDevice = device;
                oneConnected = false;
            }
            else
            {
                if (twoDevice == device) return true;
                twoDevice = device;
                twoConnected = false;
            }
            ClearDecision();
            return true;
        }

        internal static bool IsValidAssignment(MatchInputScheme scheme,
            LocalInputDevice first, LocalInputDevice second)
        {
            if (!first.IsValid || !second.IsValid) return false;
            switch (scheme)
            {
                case MatchInputScheme.SharedKeyboardMouse:
                    return first == LocalInputDevice.KeyboardMouse && second == first;
                case MatchInputScheme.TwoGamepads:
                    return first.Kind == LocalInputDeviceKind.Gamepad &&
                        second.Kind == LocalInputDeviceKind.Gamepad && first != second;
                case MatchInputScheme.MixedKeyboardMouseAndGamepad:
                    return (first.Kind == LocalInputDeviceKind.KeyboardMouse &&
                            second.Kind == LocalInputDeviceKind.Gamepad) ||
                           (second.Kind == LocalInputDeviceKind.KeyboardMouse &&
                            first.Kind == LocalInputDeviceKind.Gamepad);
                default:
                    return false;
            }
        }

        // Does not advance time. Shared input follows the current DECISION
        // owner, which can be the off-turn reacting participant.
        internal bool TryResolveParticipant(LocalInputDevice source, out int playerId)
        {
            playerId = default;
            if (routing || !IsDeviceConnected(source)) return false;
            var owner = processor.DecisionOwnerId;
            if (!owner.HasValue) return false;
            if (one != null && owner.Value == one.PlayerId && source == oneDevice)
            {
                playerId = one.PlayerId;
                return true;
            }
            if (two != null && owner.Value == two.PlayerId && source == twoDevice)
            {
                playerId = two.PlayerId;
                return true;
            }
            return false;
        }

        // New capture replaces the previous displayed snapshot, even if
        // P07 reused its context. The UI should discard the old view.
        // An unrelated device cannot invalidate a valid owner's view.
        internal bool TryCaptureDecision(LocalInputDevice source,
            out PlayerDecisionSnapshot snapshot)
        {
            snapshot = null;
            if (routing) return false;
            ClearIfOwnerChanged();
            if (!TryResolveParticipant(source, out int playerId)) return false;
            ClearDecision();
            if (!processor.TryGetDecisionSnapshot(playerId, out var fresh)) return false;
            var human = HumanFor(playerId);
            // No pending selection can survive ClearDecision.
            human.SelectCommand(fresh);
            if (!ReferenceEquals(human.CurrentDecision, fresh)) return false;
            displayed = fresh;
            displayedDevice = source;
            snapshot = fresh;
            return true;
        }

        // Only exact displayed candidates are accepted; caller-created
        // IDs or payloads cannot claim routing authority.
        // True means forwarded to P07, NOT necessarily gameplay success.
        // Inspect result.Outcome (e.g. PendingReaction versus Completed).
        internal bool TrySubmitAction(LocalInputDevice source,
            PlayerDecisionSnapshot expectedView, GameCommand selection,
            double trustedNowSeconds, out CommandProcessingResult result)
        {
            result = null;
            if (!TryValidateView(source, expectedView, out var human) ||
                selection == null) return false;
            bool offered = false;
            foreach (var candidate in expectedView.LegalActions.Commands)
                if (ReferenceEquals(candidate, selection))
                {
                    offered = true;
                    break;
                }
            if (!offered || !human.TryQueueAction(selection)) return false;
            return Forward(human, expectedView, trustedNowSeconds, out result);
        }

        // Explicit ordered compact cleanup, including required zero.
        internal bool TrySubmitMandatoryCleanup(LocalInputDevice source,
            PlayerDecisionSnapshot expectedView, IReadOnlyList<int> selectedIds,
            double trustedNowSeconds, out CommandProcessingResult result)
        {
            result = null;
            if (!TryValidateView(source, expectedView, out var human) ||
                !human.TryQueueMandatoryCleanup(expectedView.Context, selectedIds))
                return false;
            return Forward(human, expectedView, trustedNowSeconds, out result);
        }

        // Host calls on UI teardown, hotplug/reassignment or cancellation.
        // Previously delivered immutable snapshots cannot be erased, so
        // the presentation layer must discard them on view invalidation.
        internal void ClearDecision()
        {
            if (routing) return;
            displayed = null;
            displayedDevice = default;
            one?.ClearDecision();
            two?.ClearDecision();
        }

        private HumanPlayerController HumanFor(int playerId) =>
            one != null && playerId == one.PlayerId ? one : two;

        private void ClearIfOwnerChanged()
        {
            if (displayed != null && processor.DecisionOwnerId != displayed.PlayerId)
                ClearDecision();
        }

        // Trusted presentation check; does not capture or renew a decision.
        internal bool IsCurrentDecision(LocalInputDevice source, PlayerDecisionSnapshot view)
            => TryValidateView(source, view, out _, requireLiveActions: false);

        private bool TryValidateView(LocalInputDevice source,
            PlayerDecisionSnapshot view, out HumanPlayerController human, bool requireLiveActions = true)
        {
            human = null;
            if (routing) return false;
            ClearIfOwnerChanged();
            if (view == null || !ReferenceEquals(view, displayed) ||
                source != displayedDevice ||
                !TryResolveParticipant(source, out int playerId) ||
                playerId != view.PlayerId)
                return false;

            // Continuous rendering needs only the authoritative issued stamp,
            // not a fresh combinatorial list of every possible attack chain.
            // The exact captured view, device, owner and context still gate
            // every read. No stale or foreign decision can pass.
            if (!view.LegalActions.HasActions ||
                !processor.IsIssuedDecisionCurrent(playerId, view.Context))
            {
                ClearDecision();
                return false;
            }
            human = HumanFor(playerId);
            if (human == null || !ReferenceEquals(human.CurrentDecision, view))
                return false;

            // Submission retains the previous complete live-action query.
            // Exact offered-command identity and P07's live IsLegal checks
            // at dispatch remain unchanged.
            if (requireLiveActions)
            {
                var current = processor.GetLegalActions(playerId);
                if (!current.HasActions || current.Context != view.Context)
                {
                    ClearDecision();
                    human = null;
                    return false;
                }
            }
            return true;
        }

        private bool Forward(HumanPlayerController human, PlayerDecisionSnapshot view,
            double now, out CommandProcessingResult result)
        {
            result = null;
            routing = true;
            try
            {
                var command = human.SelectCommand(view);
                if (command == null) return false;

                // Participant comes from trusted pairings and P11, never from
                // a command or arbitrary caller-provided player identifier.
                result = processor.Submit(human.PlayerId, command, now);
                return true;
            }
            finally
            {
                routing = false;
                ClearDecision();
            }
        }
    }
}
