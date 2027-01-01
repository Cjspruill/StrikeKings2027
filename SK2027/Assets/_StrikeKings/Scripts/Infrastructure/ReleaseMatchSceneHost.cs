using System;
using System.Collections.Generic;
using StrikeKings.Analytics;
using StrikeKings.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StrikeKings.Infrastructure
{
    // Scene composition root: owns the match and its logical input router.
    // The public surface exposes only scalar lifecycle information; physical
    // input and authorized participant views are wired by a later adapter.
    [DisallowMultipleComponent]
    public sealed class ReleaseMatchSceneHost : MonoBehaviour
    {
        [SerializeField] private ReleaseMatchContent releaseContent;
        [SerializeField] private ReleaseSceneLaunchOptions launch = new ReleaseSceneLaunchOptions();
        [SerializeField] private bool startOnStart = true;
        [SerializeField] private bool collectAnalytics;
        [SerializeField] private bool autoEnrollKeyboardMouse = true;

        private AnalyticsReleaseMatchSession owned;
        private ReleaseMatchContent lastLaunchContent;
        private ReleaseSceneLaunchOptions lastLaunchOptions;
        private bool lastLaunchAnalytics;
        private ReleaseSceneDecisionBridge input;
        private bool inputFocused = true;
        private bool pointerUiEnabled;
        // Staged devices are not gameplay-enrolled until the complete set is valid.
        private Keyboard stagedKeyboard;
        private Mouse stagedMouse;
        private Gamepad stagedFirstPad, stagedSecondPad;
        private double? lastFrameSeconds;
        private bool ticking, stopRequested, deferredLifecycleStop;

        public bool HasSession => owned != null;
        public Guid? MatchId => owned?.Session.Controller.MatchId;
        public MatchStatus Status => owned?.Session.Controller.Status ?? MatchStatus.NotStarted;
        public MatchPhase Phase => owned?.Session.Controller.CurrentPhase ?? MatchPhase.None;
        public int TurnNumber => owned?.Session.Controller.TurnNumber ?? 0;
        public int RoundNumber => owned?.Session.Controller.RoundNumber ?? 0;
        public bool IsAwaitingHuman { get; private set; }
        public bool HasPhysicalInput => input != null;
        public long PhysicalEnrollmentRevision { get; private set; }
        // Immutable scalar clock projection. Never samples time or retains authority.
        public TurnClockSnapshot? CurrentTurnClock =>
            owned?.Session.Controller.ParticipantCommands.TurnClock;

        public bool RequiresPassControl => owned?.Session.Controller.Settings.IsLocalPlayerVsPlayer == true;
        public int? WinnerPlayerId => owned?.Session.Controller.Winner?.PlayerId;
        public ReleaseSceneParticipantView PlayerOnePublic => owned == null ? null :
            new ReleaseSceneParticipantView(new PlayerDecisionPublicState(owned.Session.Controller.PlayerOne));
        public ReleaseSceneParticipantView PlayerTwoPublic => owned == null ? null :
            new ReleaseSceneParticipantView(new PlayerDecisionPublicState(owned.Session.Controller.PlayerTwo));
        public ReleaseSceneDecisionView CurrentDecision => Status == MatchStatus.Active && inputFocused && !stopRequested ? input?.Current : null;
        public string LastInputOutcome { get; private set; }
        public bool StopPending => stopRequested && owned != null;
        public string LastError { get; private set; }
        public MatchStatus? LastTerminalStatus { get; private set; }
        public ReleaseSceneMatchResult LastResult { get; private set; }
        public bool CanReplay => isActiveAndEnabled && inputFocused && !ticking && !stopRequested &&
            LastResult != null && lastLaunchContent != null && lastLaunchOptions != null &&
            (owned == null || Status == MatchStatus.Completed || Status == MatchStatus.Aborted);

        private bool CanPair => owned != null && Status == MatchStatus.Active &&
            inputFocused && !stopRequested && !ticking;
        private bool NeedsKeyboardSource => owned != null &&
            (owned.Session.Router.PlayerOneDevice == LocalInputDevice.KeyboardMouse ||
             owned.Session.Router.PlayerTwoDevice == LocalInputDevice.KeyboardMouse);
        private bool NeedsFirstPad => owned != null &&
            owned.Session.Router.PlayerOneDevice.Kind == LocalInputDeviceKind.Gamepad;
        private bool NeedsSecondPad => owned != null &&
            owned.Session.Router.PlayerTwoDevice.Kind == LocalInputDeviceKind.Gamepad;
        private static bool Connected(InputDevice device) => device != null && device.added && device.enabled;
        private static T Live<T>(T staged, T bound) where T : InputDevice
            => Connected(staged) ? staged : Connected(bound) ? bound : null;
        private Keyboard PairKeyboard => Live(stagedKeyboard, input?.BoundKeyboard);
        private Mouse PairMouse => Live(stagedMouse, input?.BoundMouse);
        private Gamepad PairFirst => Live(stagedFirstPad, input?.BoundFirstPad);
        private Gamepad PairSecond => Live(stagedSecondPad, input?.BoundSecondPad);

        // Seat number is for display, not a logical pairing ID or Unity device ID.
        public int? NextGamepadPairingSeat => !CanPair ? null :
            NeedsFirstPad && PairFirst == null ? 1 :
            NeedsSecondPad && PairSecond == null ? 2 : (int?)null;
        public bool NeedsKeyboardMousePairing => CanPair && NeedsKeyboardSource &&
            PairKeyboard == null && PairMouse == null;

        // A connected assigned device cannot claim another seat or displace a
        // live controller. The first missing seat is always filled first.
        public bool TryPairNextGamepad(Gamepad gamepad)
        {
            if (!CanPair || !Connected(gamepad) ||
                ReferenceEquals(gamepad, PairFirst) || ReferenceEquals(gamepad, PairSecond) ||
                ReferenceEquals(gamepad, input?.BoundFirstPad) || ReferenceEquals(gamepad, input?.BoundSecondPad))
                return false;
            var seat = NextGamepadPairingSeat;
            if (seat == 1) stagedFirstPad = gamepad;
            else if (seat == 2) stagedSecondPad = gamepad;
            else return false;
            return TryCommitPairing();
        }

        public bool TryPairKeyboardMouse(Keyboard keyboard, Mouse mouse)
        {
            if (!NeedsKeyboardMousePairing || (!Connected(keyboard) && !Connected(mouse))) return false;
            stagedKeyboard = Connected(keyboard) ? keyboard : null;
            stagedMouse = Connected(mouse) ? mouse : null;
            return TryCommitPairing();
        }

        // Driven by the view once per frame. Start is a pairing-only edge,
        // never a gameplay confirmation. Simultaneous starts are ambiguous.
        public void PollPhysicalPairing()
        {
            if (!CanPair) return;
            if (NextGamepadPairingSeat.HasValue)
            {
                Gamepad candidate = null;
                bool ambiguous = false;
                foreach (var pad in Gamepad.all)
                {
                    if (!Connected(pad) || !pad.startButton.wasPressedThisFrame) continue;
                    if (candidate != null) { ambiguous = true; break; }
                    candidate = pad;
                }
                if (!ambiguous && candidate != null) TryPairNextGamepad(candidate);
            }
            if (NeedsKeyboardMousePairing)
            {
                var keyboard = Keyboard.current;
                var mouse = Mouse.current;
                if ((Connected(keyboard) && keyboard.enterKey.wasPressedThisFrame) ||
                    (Connected(mouse) && mouse.leftButton.wasPressedThisFrame))
                    TryPairKeyboardMouse(keyboard, mouse);
            }
            // An already-enrolled device may reconnect while its partner is
            // staged. Commit that complete pairing without another join edge.
            if ((Connected(stagedKeyboard) || Connected(stagedMouse) || Connected(stagedFirstPad) ||
                Connected(stagedSecondPad)) && !NextGamepadPairingSeat.HasValue && !NeedsKeyboardMousePairing)
                TryCommitPairing();
        }

        private bool TryCommitPairing()
        {
            if (NextGamepadPairingSeat.HasValue || NeedsKeyboardMousePairing) return true;
            bool bound = TryBindPhysicalInput(NeedsKeyboardSource ? PairKeyboard : null,
                NeedsKeyboardSource ? PairMouse : null, NeedsFirstPad ? PairFirst : null,
                NeedsSecondPad ? PairSecond : null);
            // A failed complete enrollment must be explicitly retried rather
            // than trapping the pairing UI in a falsely complete state.
            if (!bound) ClearStagedPairing();
            return bound;
        }

        private void ClearStagedPairing()
        {
            stagedKeyboard = null;
            stagedMouse = null;
            stagedFirstPad = stagedSecondPad = null;
        }

        // Trusted Infrastructure/acceptance-test seam, not a presentation API.
        internal AnalyticsReleaseMatchSession OwnedSession => owned;
        internal AnalyticsCaptureClosure LastCapture { get; private set; }
        internal long FrameTickCount { get; private set; }
        internal long FrameInputDispatchCount { get; private set; }

        private void Start()
        {
            if (startOnStart && !HasSession && !TryStartMatch(releaseContent, launch, collectAnalytics))
                Debug.LogError("Strike Kings match startup failed: " + LastError, this);
            TryAutoEnrollKeyboardMouse();
        }

        private void TryAutoEnrollKeyboardMouse()
        {
            if (autoEnrollKeyboardMouse && owned != null && input == null)
            {
                var scheme = owned.Session.Router.Scheme;
                if ((scheme == MatchInputScheme.KeyboardMouse || scheme == MatchInputScheme.SharedKeyboardMouse) &&
                    (Keyboard.current != null || Mouse.current != null))
                    TryBindPhysicalInput(Keyboard.current, Mouse.current, null, null);
            }
        }

        public bool TryStartMatch(ReleaseMatchContent content, ReleaseSceneLaunchOptions options,
            bool captureAnalytics = false)
        {
            if (!isActiveAndEnabled) return Fail("Scene host is not enabled.");
            if (owned != null || ticking) return Fail("Stop the existing session before starting another.");
            if (content == null || options == null) return Fail("Release content and launch options are required.");

            try
            {
                // Capture is opt-in; there are no automatic storage writes.
                // Future explicit save UI can establish its own persistence policy.
                var frozenOptions = options.CopyForReplay();
                var policy = new AnalyticsSettings(collectionEnabled: captureAnalytics);
                owned = AnalyticsReleaseMatchSession.Start(hook => frozenOptions.Create(content, hook), policy,
                    Application.version, ReleaseRulesIdentity.RulesVersion, ReleaseRulesIdentity.ContentRevision);
                lastLaunchContent = content;
                lastLaunchOptions = frozenOptions;
                lastLaunchAnalytics = captureAnalytics;
                LastResult = null;
                ClearStagedPairing();
                lastFrameSeconds = null;
                stopRequested = false;
                deferredLifecycleStop = false;
                IsAwaitingHuman = false;
                LastError = null;
                LastTerminalStatus = null;
                LastCapture = null;
                FrameTickCount = 0;
                FrameInputDispatchCount = 0;
                LastInputOutcome = null;
                return true;
            }
            catch (Exception error) { return Fail(error.Message); }
        }

        // Front-end composition uses the same host startup and optional
        // keyboard enrollment as the existing automatically launched prefab.
        internal bool TryStartFromFrontEnd(ReleaseMatchContent content, ReleaseSceneLaunchOptions options,
            bool captureAnalytics)
        {
            if (!TryStartMatch(content, options, captureAnalytics)) return false;
            TryAutoEnrollKeyboardMouse();
            return true;
        }

        // A result token prevents a delayed UI click from replaying a different
        // match. Explicit replay never abandons an active match.
        public bool TryReplayLastMatch(ReleaseSceneMatchResult expected)
        {
            if (!CanReplay || expected == null || !ReferenceEquals(expected, LastResult))
                return false;
            if (owned != null && !TryStopMatch()) return false;
            if (!TryStartMatch(lastLaunchContent, lastLaunchOptions, lastLaunchAnalytics)) return false;
            TryAutoEnrollKeyboardMouse();
            return true;
        }

        private void CaptureTerminalIfNeeded()
        {
            if (owned == null || LastResult != null ||
                (Status != MatchStatus.Completed && Status != MatchStatus.Aborted)) return;
            LastResult = new ReleaseSceneMatchResult(owned.Session.Controller, PlayerOnePublic, PlayerTwoPublic);
            LastTerminalStatus = LastResult.Status;
            IsAwaitingHuman = false;
            input?.Clear();
            ClearStagedPairing();
        }

        // Explicit physical enrollment by seat; logical pairing IDs cannot
        // be inferred from Gamepad.current or Unity device IDs.
        public bool TryBindPhysicalInput(Keyboard keyboard, Mouse mouse,
            Gamepad firstSeatGamepad, Gamepad secondSeatGamepad)
        {
            if (owned == null || Status != MatchStatus.Active || ticking || stopRequested)
                return Fail("A live idle session is required for physical enrollment.");
            ReleaseSceneDecisionBridge replacement = null;
            try
            {
                replacement = new ReleaseSceneDecisionBridge(owned.Session.Router, keyboard, mouse,
                    firstSeatGamepad, secondSeatGamepad);
                ClearPassControlAcknowledgement();
                input?.Dispose();
                input = replacement;
                replacement = null;
                input.SetPointerUiEnabled(pointerUiEnabled);
                if (!input.Synchronize())
                {
                    input.Dispose();
                    input = null;
                    return Fail("Physical input synchronization failed.");
                }
                ClearStagedPairing();
                PhysicalEnrollmentRevision++;
                LastError = null;
                return true;
            }
            catch (Exception error)
            {
                replacement?.Dispose();
                return Fail(error.Message);
            }
        }

        public bool TrySelectAction(ReleaseSceneDecisionView expected, int actionIndex)
            => inputFocused && !stopRequested && !ticking && input != null && input.SelectAction(expected, actionIndex);

        public bool TrySelectMandatoryCleanup(ReleaseSceneDecisionView expected, IReadOnlyList<int> cardInstanceIds)
            => inputFocused && !stopRequested && !ticking && input != null && input.SelectCleanup(expected, cardInstanceIds);

        public bool TryClearSelection(ReleaseSceneDecisionView expected)
            => inputFocused && !stopRequested && !ticking && input != null && input.ClearSelection(expected);

        public void SetPointerUiEnabled(bool enabled)
        {
            if (pointerUiEnabled == enabled) return;
            pointerUiEnabled = enabled;
            ClearPassControlAcknowledgement();
            input?.SetPointerUiEnabled(enabled);
        }

        public bool CanUsePointer(ReleaseSceneDecisionView expected, Mouse device)
            => pointerUiEnabled && inputFocused && !stopRequested && !ticking && input != null &&
               input.CanUsePointer(expected, device);

        public bool TryQueuePointerConfirmation(ReleaseSceneDecisionView expected, Mouse device)
            => CanUsePointer(expected, device) && input.QueuePointer(expected, device, null);

        public bool TryQueuePointerReaction(ReleaseSceneDecisionView expected, Mouse device, GameCommandType type)
            => CanUsePointer(expected, device) && input.QueuePointer(expected, device, type);

        public ReleaseSceneNavigation ReadNavigation(ReleaseSceneDecisionView expected)
            => inputFocused && !stopRequested && !ticking && input != null
                ? input.ReadNavigation(expected) : ReleaseSceneNavigation.None;

        // Presentation may acknowledge only the exact current private decision.
        // The scene owns the timestamp; the UI cannot supply or reset time.
        public bool IsPassControlAcknowledged(ReleaseSceneDecisionView expected) =>
            expected != null && RequiresPassControl && ReferenceEquals(expected, CurrentDecision) &&
            owned.Session.Controller.ParticipantCommands.IsPassControlAcknowledged(
                expected.Context.TurnNumber, expected.PlayerId);

        public bool TryAcknowledgePassControl(ReleaseSceneDecisionView expected)
        {
            if (!RequiresPassControl || expected == null || !expected.PrivateCardsVisible ||
                !ReferenceEquals(expected, CurrentDecision) || ticking || !lastFrameSeconds.HasValue)
                return false;

            return ObservePassControl(expected.Context.TurnNumber, expected.PlayerId);
        }

        public void ClearPassControlAcknowledgement()
        {
            if (!RequiresPassControl || !lastFrameSeconds.HasValue ||
                owned == null || Status != MatchStatus.Active || ticking) return;

            ObservePassControl(TurnNumber, null);
        }

        private bool ObservePassControl(int turn, int? owner)
        {
            // Unity UI may report a reveal before this frame's Update or
            // after it in LateUpdate. Use the host's unscaled time in play,
            // and the injected frame clock for deterministic Edit Mode.
            var processor = owned.Session.Controller.ParticipantCommands;
            double now = lastFrameSeconds.Value;
            if (Application.isPlaying) now = Math.Max(now, Time.unscaledTimeAsDouble);
            bool accepted = processor.TrySetPassControlAcknowledgement(turn, owner, now);
            if (processor.TurnClock?.CapturedAtSeconds is double observed)
                lastFrameSeconds = Math.Max(lastFrameSeconds.Value, observed);
            return accepted;
        }

        public void ClearDecisionPresentation()
        {
            ClearPassControlAcknowledgement();
            input?.Clear();
        }

        private void OnApplicationFocus(bool focused) => SetInputFocus(focused);

        internal void SetInputFocus(bool focused)
        {
            inputFocused = focused;
            if (!focused)
            {
                ClearPassControlAcknowledgement();
                input?.Clear();
                ClearStagedPairing();
            }
        }

        private void Update()
        {
            if (StopPending)
            {
                TryStopMatch();
                return;
            }
            if (owned != null && Status == MatchStatus.Active &&
                !AdvanceFrame(Time.unscaledTimeAsDouble))
                Debug.LogError("Strike Kings frame tick failed: " + LastError, this);
        }

        // One gameplay host step per Update, with a monotonic, unscaled clock.
        // No synthetic human selection, no catch-up AI loop during normal frames.
        internal bool AdvanceFrame(double trustedNowSeconds)
        {
            if (owned == null || stopRequested || ticking || Status != MatchStatus.Active)
                return false;
            if (double.IsNaN(trustedNowSeconds) || double.IsInfinity(trustedNowSeconds) ||
                trustedNowSeconds < 0 || (lastFrameSeconds.HasValue && trustedNowSeconds < lastFrameSeconds.Value))
                return Fail("Invalid or decreasing scene clock.");

            ticking = true;
            try
            {
                var processor = owned.Session.Controller.ParticipantCommands;
                // Activate once using the trusted unscaled scene timestamp.
                // PvP starts covered; the next actual turn also starts covered.
                var before = input?.Current;
                bool hadQueuedOrdinary = input?.HasPendingInput == true &&
                    before != null && !before.ReactionState.HasValue;
                bool sampled = processor.TurnClock.HasValue
                    ? processor.TryObserveSceneTurnClock(trustedNowSeconds)
                    : processor.TryEnableTurnClock(trustedNowSeconds, RequiresPassControl);
                if (!sampled) return Fail("Turn clock enrollment or observation rejected.");
                if (!inputFocused && RequiresPassControl)
                    processor.TrySetPassControlAcknowledgement(TurnNumber, null, trustedNowSeconds);

                // Expiration precedes adapter synchronization, selection and
                // dispatch. The original processor Submit gate still provides
                // defense in depth for direct or late input routes.
                if (hadQueuedOrdinary && processor.TurnClock.Value.HasExpired)
                {
                    input.Clear();
                    LastInputOutcome = "TurnExpired";
                }

                bool synchronized = input?.Synchronize() == true;
                // A queued physical edge is processed in place of a host tick.
                // Do not submit an AI command or automatic step in that frame.
                if (inputFocused && synchronized && input.HasPendingInput)
                {
                    bool forwarded = input.Dispatch(trustedNowSeconds, out var result);
                    FrameInputDispatchCount++;
                    LastInputOutcome = forwarded ? result?.Outcome.ToString() : "NotForwarded";
                    lastFrameSeconds = trustedNowSeconds;
                    IsAwaitingHuman = false;
                    CaptureTerminalIfNeeded();
                    LastError = null;
                    return true;
                }

                var step = owned.Tick(trustedNowSeconds);
                lastFrameSeconds = trustedNowSeconds;
                FrameTickCount++;
                IsAwaitingHuman = Status == MatchStatus.Active && step.Outcome == MatchDecisionHostOutcome.AwaitingHuman;
                if (inputFocused && synchronized && IsAwaitingHuman && step.DecisionOwnerId.HasValue)
                {
                    input.PresentOwner(step.DecisionOwnerId.Value, trustedNowSeconds);
                    // An off-turn decision may hand controls to another player.
                    // Even a concealed reaction retires the former reveal.
                    var presented = input.Current;
                    if (RequiresPassControl && presented != null &&
                        !processor.IsPassControlAcknowledged(presented.Context.TurnNumber, presented.PlayerId))
                        processor.TrySetPassControlAcknowledgement(
                            presented.Context.TurnNumber, null, trustedNowSeconds);
                }
                else input?.Clear();
                CaptureTerminalIfNeeded();
                LastError = null;
                return true;
            }
            catch (Exception error)
            {
                stopRequested = true;
                return Fail(error.Message);
            }
            finally
            {
                ticking = false;
                // A synchronous lifecycle callback can arrive during a tick.
                // Finish the operation before attempting authoritative teardown.
                if (deferredLifecycleStop)
                {
                    deferredLifecycleStop = false;
                    if (!TryStopMatch())
                        Debug.LogError("Strike Kings deferred teardown could not complete: " + LastError, this);
                }
            }
        }

        public bool TryStopMatch()
        {
            if (owned == null) return true;
            stopRequested = true;
            IsAwaitingHuman = false;
            if (ticking) return Fail("Stop deferred until the current frame operation finishes.");
            var controller = owned.Session.Controller;
            var processor = controller.ParticipantCommands;
            try
            {
                // Unsubscribe physical events before authoritative teardown;
                // an old device edge must not survive a scene or match.
                input?.Dispose();
                input = null;
                ClearStagedPairing();
                // Recover only an outstanding committed operation that blocks
                // authoritative abort; never select a human action or start
                // another match to bypass a rejected disposal.
                for (int n = 0; n < AnalyticsBatchMatchRunner.MaximumRecoveryTicksPerAttempt &&
                     controller.IsActive && !controller.CanAbortMatch(); n++)
                {
                    double now = (lastFrameSeconds ?? 0d) + AnalyticsBatchMatchRunner.SyntheticTickSeconds;
                    var step = owned.Tick(now);
                    lastFrameSeconds = now;
                    if (step.Outcome == MatchDecisionHostOutcome.AwaitingHuman ||
                        step.Outcome == MatchDecisionHostOutcome.Busy ||
                        (step.Outcome == MatchDecisionHostOutcome.AutomaticStep &&
                         !step.Automatic.MadeProgress))
                        break;
                }

                // Capture a completed result while its public participant
                // state is still live. For abort, publish only after the
                // authoritative disposal actually commits it.
                CaptureTerminalIfNeeded();
                var first = LastResult == null ? PlayerOnePublic : null;
                var second = LastResult == null ? PlayerTwoPublic : null;
                owned.Dispose();
                processor.StopSceneTurnClock(lastFrameSeconds ?? 0d);
                LastTerminalStatus = controller.Status;
                if (LastResult == null &&
                    (controller.Status == MatchStatus.Completed || controller.Status == MatchStatus.Aborted))
                    LastResult = new ReleaseSceneMatchResult(controller, first, second);
                LastCapture = owned.Capture;
                owned = null;
                stopRequested = false;
                LastError = null;
                return true;
            }
            catch (Exception error)
            {
                // Retain ownership for explicit retry; do not force a lock open.
                return Fail(error.Message);
            }
        }

        private bool Fail(string message) { LastError = message; return false; }

        private void OnDisable()
        {
            if (ticking)
            {
                stopRequested = deferredLifecycleStop = true;
                IsAwaitingHuman = false;
                return;
            }
            if (!TryStopMatch())
                Debug.LogError("Strike Kings retained a pending match teardown: " + LastError, this);
        }

        private void OnDestroy()
        {
            if (ticking)
            {
                stopRequested = deferredLifecycleStop = true;
                IsAwaitingHuman = false;
                return;
            }
            if (!TryStopMatch())
                Debug.LogError("Strike Kings match teardown could not complete before scene destruction: " + LastError, this);
        }
    }
}

