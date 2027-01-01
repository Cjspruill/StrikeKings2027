using System;
using System.Collections.Generic;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StrikeKings.Presentation
{
    // Historical public frame; never conveys gameplay authority.
    public sealed class PresentationFrame
    {
        public PresentationLifetimeToken Generation { get; }
        public PresentationBoardSnapshot Board { get; }
        public ReleaseSceneEventBatch Events { get; }
        public PresentationEnergyDelta Energy { get; }
        public TurnClockSnapshot? TurnClock { get; }
        public bool RequiresBoardResync => Events.RequiresBoardResync || Energy.RequiresBoardResync;

        internal PresentationFrame(PresentationLifetimeToken generation,
            PresentationBoardSnapshot board, ReleaseSceneEventBatch events, PresentationEnergyDelta energy,
            TurnClockSnapshot? turnClock = null)
        {
            Generation = generation;
            Board = board;
            Events = events;
            Energy = energy;
            // A historical snapshot from a different match, turn or owner
            // must never be rendered against the current public board.
            TurnClock = TurnClockDisplay.FilterForBoard(board, turnClock);
        }
    }

    // Historical timing-only projection of an authorized reaction decision.
    // No hand, candidate cards, or command indices are carried here.
    public sealed class PresentationReactionTiming
    {
        public ReactionWindowState State { get; }
        public double? RemainingClaimSecondsAtCapture { get; }
        public double CapturedAtSeconds { get; }

        internal PresentationReactionTiming(ReleaseSceneDecisionView view)
        {
            State = view.ReactionState.Value;
            RemainingClaimSecondsAtCapture = view.RemainingClaimSecondsAtCapture;
            CapturedAtSeconds = view.CapturedAtSeconds;
        }
    }

    // Opt-in composition root for the future tabletop view. The existing view
    // can coexist in passive mode, never in input-owner mode.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(ReleaseMatchSceneHost))]
    public sealed class PresentationLifecycleDriver : MonoBehaviour
    {
        private readonly PresentationLifetime lifetime = new PresentationLifetime();
        private readonly PresentationLifetime frontEndLifetime = new PresentationLifetime();
        private readonly ReleaseSceneEventCursor cursor = new ReleaseSceneEventCursor();
        private ReleaseMatchSceneHost host;
        private PresentationFrame frame;
        private ReleaseSceneBoardSnapshot previousPublicBoard;
        private PresentationMatchInteraction interaction;
        private PresentationDecisionBinding decision;
        private ReleaseFrontEndFlow frontEnd;
        private PresentationFighterBinderInteraction binder;
        private PresentationResultBinding resultNavigation;
        // The strict tabletop flow is opt-in. Phase 12 / existing preview
        // callers retain their established default-fighter launch contract.
        private bool tabletopFrontEnd;
        private string confirmedFirstFighter, confirmedSecondFighter;
        private PresentationLifetimeToken tabletopBinderToken;
        private int tabletopBinderSeat = -1;
        private bool focused = true;
        private bool ownsInput;
        private bool previewClaimRequested;
        private int inputClaimFrame = -1;

        private bool EnsureHost()
        {
            if (host == null) host = GetComponent<ReleaseMatchSceneHost>();
            return host != null;
        }

        private bool LegacyPresenterActive
        {
            get
            {
                var match = GetComponent<ReleaseMatchView>();
                var menu = GetComponent<ReleaseFrontEndView>();
                return (match != null && match.isActiveAndEnabled) ||
                    (menu != null && menu.isActiveAndEnabled);
            }
        }

        private bool CanRead => isActiveAndEnabled && focused && EnsureHost() && host.isActiveAndEnabled;
        public bool OwnsInput => ownsInput && CanRead && !LegacyPresenterActive;

        public PresentationFrame CurrentFrame =>
            frame != null && IsGenerationCurrent(frame.Generation) ? frame : null;

        public bool IsGenerationCurrent(PresentationLifetimeToken expected)
            => CanRead && lifetime.IsCurrent(expected) && expected.MatchId.HasValue &&
                host.HasSession && !host.StopPending && host.MatchId == expected.MatchId;

        public bool IsFrameCurrent(PresentationFrame expected)
            => expected != null && ReferenceEquals(expected, CurrentFrame);

        // Terminal result remains with the host even after session teardown.
        // It is not synthesized from animations or from the event history.
        public ReleaseSceneMatchResult Result => CanRead ? host.LastResult : null;

        private bool CanPresentGameplay => OwnsInput && (!tabletopFrontEnd ||
            CurrentTabletopFrontEndState?.Screen == ReleaseFrontEndScreen.Match);

        public PresentationDecisionBinding CurrentDecision =>
            CanPresentGameplay && interaction != null && interaction.IsCurrent(decision) ? decision : null;

        private void OnEnable()
        {
            focused = true;
            EnsureHost();
        }

        private void OnDisable()
        {
            ReleaseInput();
            ClearMatchState();
        }

        private void OnApplicationFocus(bool value) => SetPresentationFocus(value);

        // The host receives Unity focus separately and owns authoritative input
        // focus and gameplay clock. This method only revokes visual state.
        public void SetPresentationFocus(bool value)
        {
            if (focused == value) return;
            focused = value;
            if (!value)
            {
                resultNavigation = null;
                InvalidateTabletopBinder();
                binder?.Invalidate();
                frontEndLifetime.Invalidate();
                ClearMatchState();
                if (ownsInput && EnsureHost() && !LegacyPresenterActive)
                    host.ClearDecisionPresentation();
            }
            else if (OwnsInput)
            {
                inputClaimFrame = Time.frameCount;
                if (frontEnd != null) frontEndLifetime.Begin();
            }
        }

        // Explicit handoff while the legacy presenters are disabled.
        // Does not create a match, enroll a device, start a timer or tick gameplay.
        public bool TryClaimInput()
        {
            if (!CanRead || LegacyPresenterActive) return false;
            previewClaimRequested = false;
            if (ownsInput) return true;
            host.SetPointerUiEnabled(true);
            host.ClearDecisionPresentation();
            interaction = new PresentationMatchInteraction(host);
            ownsInput = true;
            inputClaimFrame = Time.frameCount;
            return true;
        }

        // The Inspector can remove Game-view focus before its context-menu
        // callback runs. Queue an explicit preview request without bypassing
        // CanRead, focus, host lifetime, or the legacy ownership check.
        public bool PreviewInputClaimPending => previewClaimRequested;

        public bool RequestTabletopPreviewInput()
        {
            if (!isActiveAndEnabled || !EnsureHost() || !host.isActiveAndEnabled || LegacyPresenterActive)
            {
                previewClaimRequested = false;
                return false;
            }
            if (TryClaimInput()) return true;
            previewClaimRequested = true;
            return true;
        }

        private void ServicePreviewInputClaim()
        {
            if (!previewClaimRequested) return;
            if (!isActiveAndEnabled || !EnsureHost() || !host.isActiveAndEnabled || LegacyPresenterActive)
            {
                previewClaimRequested = false;
                return;
            }
            // The normal claim gate stays closed while unfocused. The next
            // focused post-host capture fulfills the request once.
            if (TryClaimInput() && Application.isPlaying)
                Debug.Log("Tabletop preview input claimed after focus returned.", this);
        }

        [ContextMenu("Claim Input for Tabletop Preview")]
        private void ClaimInputForTabletopPreview()
        {
            if (!Application.isPlaying) return;
            if (!RequestTabletopPreviewInput())
            {
                if (!isActiveAndEnabled)
                    Debug.LogWarning("Tabletop preview: enable Presentation Lifecycle Driver.", this);
                else if (!EnsureHost() || !host.isActiveAndEnabled)
                    Debug.LogWarning("Tabletop preview: enable Release Match Scene Host.", this);
                else if (LegacyPresenterActive)
                    Debug.LogWarning("Tabletop preview: disable the active Release Match View or Release Front End View.", this);
                return;
            }
            if (previewClaimRequested)
                Debug.Log("Tabletop preview input request queued. Click inside the Game view to return focus.", this);
            else
                Debug.Log("Tabletop preview input claimed. Click inside the Game view to interact.", this);
        }

        [ContextMenu("Release Tabletop Preview Input")]
        private void ReleaseTabletopPreviewInput()
        {
            if (Application.isPlaying) ReleaseInput();
        }

        // Owner teardown; never stops/replays the authoritative match.
        // Keep the host's pointer configuration intact if legacy view has resumed.
        public void ReleaseInput()
        {
            previewClaimRequested = false;
            resultNavigation = null;
            if (!ownsInput) return;
            interaction?.Invalidate();
            decision = null;
            interaction = null;
            binder?.Invalidate();
            binder = null;
            frontEnd = null;
            tabletopFrontEnd = false;
            ResetTabletopSelections();
            frontEndLifetime.Invalidate();
            ownsInput = false;
            if (EnsureHost() && !LegacyPresenterActive)
            {
                host.ClearDecisionPresentation();
                host.SetPointerUiEnabled(false);
            }
        }

        private void ClearMatchState()
        {
            if (ownsInput) interaction?.Invalidate();
            decision = null;
            frame = null;
            previousPublicBoard = null;
            lifetime.Invalidate();
            cursor.Reset();
        }

        // Expose only host-owned pairing state. Passive views never enroll
        // devices or consume pairing edges.
        public int? NextGamepadPairingSeat => CanPresentGameplay ? host.NextGamepadPairingSeat : null;
        public bool NeedsKeyboardMousePairing => CanPresentGameplay && host.NeedsKeyboardMousePairing;
        public bool HasPhysicalInput => CanPresentGameplay && host.HasPhysicalInput;

        // Controlled test/manual frame seam. In play mode LateUpdate owns
        // polling, so do not call this additionally from the visual view.
        public void PollPhysicalPairing()
        {
            if (CanPresentGameplay) host.PollPhysicalPairing();
        }

        private void LateUpdate()
        {
            // Ignore pre-handoff device edges, mirroring the legacy presenter.
            bool canPoll = OwnsInput && Time.frameCount != inputClaimFrame;
            if (canPoll) PollPhysicalPairing();
            var previousCapture = CurrentFrame;
            RefreshNow();
            if (canPoll && CanPresentGameplay && interaction != null &&
                HasGameplayNavigationBaseline(previousCapture))
                interaction.PollNavigation(CurrentDecision);
        }

        // Strict tabletop navigation cannot inherit an edge on the first
        // capture of a new visual generation. The normal capture still
        // synchronizes its decision, and pairing / host ticks are untouched.
        // Legacy and standalone previews retain their established behavior.
        public bool HasGameplayNavigationBaseline(PresentationFrame previousCapture)
        {
            if (!tabletopFrontEnd) return true;
            var current = CurrentFrame;
            return previousCapture != null && current != null &&
                !ReferenceEquals(previousCapture, current) &&
                ReferenceEquals(previousCapture.Generation, current.Generation) &&
                previousCapture.Board.MatchId == current.Board.MatchId;
        }

        // Main-thread post-host-tick capture. In play mode LateUpdate owns
        // polling; exposed for controlled integration tests/manual capture.
        // Consumers must process each binding/frame once, not replay its batch.
        public PresentationFrame RefreshNow()
        {
            ServicePreviewInputClaim();
            if (ownsInput && LegacyPresenterActive) ReleaseInput();
            if (!CanRead)
            {
                ClearMatchState();
                return null;
            }

            if (host.HasSession) { binder?.Invalidate(); InvalidateTabletopBinder(); }
            var source = ReleaseSceneBoardSnapshot.Capture(host, previousPublicBoard);
            var board = PresentationBoardSnapshot.FromPublicState(source);
            if (board == null)
            {
                ClearMatchState();
                return null;
            }

            var events = cursor.Poll(host);
            if (events == null || events.MatchId != board.MatchId)
            {
                ClearMatchState();
                return null;
            }

            bool newGeneration = lifetime.Current == null ||
                lifetime.Current.MatchId != board.MatchId || events.RequiresBoardResync;
            if (newGeneration)
            {
                // Resync invalidates delayed visual callbacks even within same match.
                if (ownsInput) interaction?.Invalidate();
                decision = null;
                lifetime.Begin(board.MatchId);
                // Do not retain earlier discard knowledge across a resync.
                if (previousPublicBoard != null)
                {
                    source = ReleaseSceneBoardSnapshot.Capture(host);
                    board = PresentationBoardSnapshot.FromPublicState(source);
                    if (board == null)
                    {
                        ClearMatchState();
                        return null;
                    }
                }
            }

            var energy = PresentationEnergyDelta.Compare(newGeneration ? null : frame?.Board, board);
            previousPublicBoard = source;

            if (CanPresentGameplay && board.Status == MatchStatus.Active)
                decision = interaction.Synchronize();
            else
            {
                if (ownsInput) interaction?.Invalidate();
                decision = null;
            }

            // Capture after the interaction lifecycle has applied any
            // genuine pass-control invalidation. Never sample time here.
            frame = new PresentationFrame(lifetime.Current, board, events, energy, host.CurrentTurnClock);
            return frame;
        }

        // Optional pre-match flow for the future tabletop owner. It is created
        // on this same host, so fighter setup cannot configure another host.
        // Results have their own binding: the board generation is intentionally
        // absent after an authoritative stop. Never turn a passive result into
        // permission to replay or leave a match.
        public PresentationResultBinding CurrentResultNavigation
        {
            get
            {
                if (!OwnsInput || !host.CanReplay || host.LastResult == null)
                {
                    resultNavigation = null;
                    return null;
                }
                var terminal = host.LastResult;
                var state = frontEnd?.Current;
                var generation = frontEnd != null ? frontEndLifetime.Current : null;
                if (frontEnd != null && (generation == null || state == null ||
                    state.Screen != ReleaseFrontEndScreen.Results ||
                    !ReferenceEquals(state.Result, terminal) || state.MatchId != terminal.MatchId))
                {
                    resultNavigation = null;
                    return null;
                }
                if (resultNavigation == null ||
                    !ReferenceEquals(resultNavigation.Result, terminal) ||
                    !ReferenceEquals(resultNavigation.FrontEndState, state) ||
                    !ReferenceEquals(resultNavigation.FrontEndGeneration, generation))
                    resultNavigation = new PresentationResultBinding(terminal, state, generation);
                return resultNavigation;
            }
        }

        public bool TryNavigateResult(PresentationResultBinding expected,
            PhysicalResultNavigationKind action, InputDevice device)
        {
            if (expected == null || !ReferenceEquals(expected, CurrentResultNavigation) ||
                !ReleaseShellInput.IsConnected(device) ||
                !(device is Mouse || device is Keyboard || device is Gamepad)) return false;

            bool accepted;
            switch (action)
            {
                case PhysicalResultNavigationKind.Rematch:
                    if (expected.FrontEndState != null)
                        accepted = TryRematch(expected.FrontEndGeneration, expected.FrontEndState);
                    else
                    {
                        accepted = host.TryReplayLastMatch(expected.Result);
                        if (accepted)
                        {
                            inputClaimFrame = Time.frameCount;
                            ClearMatchState();
                        }
                    }
                    break;
                case PhysicalResultNavigationKind.ReturnToSetup:
                case PhysicalResultNavigationKind.ReturnHome:
                    if (expected.FrontEndState == null) return false;
                    accepted = TryLeaveConfirmed(expected.FrontEndGeneration, expected.FrontEndState);
                    if (accepted && action == PhysicalResultNavigationKind.ReturnHome)
                    {
                        // Leave has already succeeded. Home is an existing
                        // Setup -> Home transition on that same flow.
                        accepted = TryBackHome(expected.FrontEndGeneration, CurrentFrontEndState);
                    }
                    break;
                default: return false;
            }
            if (accepted) resultNavigation = null;
            return accepted;
        }

        public ReleaseFrontEndState CurrentFrontEndState => OwnsInput ? frontEnd?.Current : null;
        public PresentationLifetimeToken FrontEndGeneration => OwnsInput ? frontEndLifetime.Current : null;
        public IReadOnlyList<ReleaseFighterMenuEntry> Fighters =>
            OwnsInput && frontEnd != null ? frontEnd.Fighters : Array.Empty<ReleaseFighterMenuEntry>();

        public bool TryCreateFrontEnd(ReleaseMatchContent content)
        {
            if (!OwnsInput || host.HasSession || content == null || frontEnd != null) return false;
            try
            {
                frontEnd = new ReleaseFrontEndFlow(content, host);
                resultNavigation = null;
                binder = new PresentationFighterBinderInteraction(frontEnd);
                frontEndLifetime.Begin();
                return true;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        // Strict physical composition entry point. Never adopts an unrelated
        // already-running session or upgrades the legacy flow in place.
        public bool TryCreateTabletopFrontEnd(ReleaseMatchContent content)
        {
            if (!TryCreateFrontEnd(content)) return false;
            tabletopFrontEnd = true;
            ResetTabletopSelections();
            return true;
        }

        public ReleaseFrontEndState CurrentTabletopFrontEndState
        {
            get
            {
                if (!OwnsInput || !tabletopFrontEnd || frontEnd == null) return null;
                var state = frontEnd.Current;
                switch (state.Screen)
                {
                    case ReleaseFrontEndScreen.Home:
                    case ReleaseFrontEndScreen.Setup:
                        return !host.HasSession ? state : null;
                    case ReleaseFrontEndScreen.Match:
                        return host.HasSession && host.MatchId == state.MatchId ? state : null;
                    case ReleaseFrontEndScreen.Results:
                        return state.Result != null && ReferenceEquals(state.Result, host.LastResult) &&
                            (!host.HasSession || host.MatchId == state.MatchId) ? state : null;
                    default: return null;
                }
            }
        }

        public bool IsTabletopFighterConfirmed(int seat)
        {
            var state = CurrentTabletopFrontEndState;
            if (state == null || state.Screen != ReleaseFrontEndScreen.Setup) return false;
            if (seat == 0) return confirmedFirstFighter != null &&
                string.Equals(confirmedFirstFighter, state.Setup.PlayerOneFighterId, StringComparison.Ordinal);
            if (seat == 1) return confirmedSecondFighter != null &&
                string.Equals(confirmedSecondFighter, state.Setup.PlayerTwoFighterId, StringComparison.Ordinal);
            return false;
        }

        public bool CanLaunchTabletop => IsTabletopFighterConfirmed(0) && IsTabletopFighterConfirmed(1);

        private void InvalidateTabletopBinder()
        {
            tabletopBinderToken = null;
            tabletopBinderSeat = -1;
        }

        private void ResetTabletopSelections()
        {
            confirmedFirstFighter = confirmedSecondFighter = null;
            InvalidateTabletopBinder();
        }

        // Every page or seat rebind retires the old exact binder token.
        public PresentationLifetimeToken BindTabletopFighterSeat(PresentationLifetimeToken generation,
            ReleaseFrontEndState expected, int seat)
        {
            if (!tabletopFrontEnd || !FrontEndCurrent(generation, expected) ||
                host.HasSession || expected.Screen != ReleaseFrontEndScreen.Setup ||
                (seat != 0 && seat != 1)) return null;
            var token = binder.Bind(expected);
            if (token == null) return null;
            tabletopBinderToken = token;
            tabletopBinderSeat = seat;
            return token;
        }

        // A view can revoke only its own exact historical page/seat token.
        public void ReleaseTabletopFighterSeat(PresentationLifetimeToken expected)
        {
            if (expected == null || !ReferenceEquals(expected, tabletopBinderToken)) return;
            binder?.Invalidate();
            InvalidateTabletopBinder();
        }

        private bool FrontEndCurrent(PresentationLifetimeToken generation, ReleaseFrontEndState expected)
            => OwnsInput && frontEnd != null && frontEndLifetime.IsCurrent(generation) &&
                expected != null && ReferenceEquals(expected, frontEnd.Current) &&
                (!tabletopFrontEnd || ReferenceEquals(expected, CurrentTabletopFrontEndState));

        public bool TryOpenSetup(PresentationLifetimeToken generation, ReleaseFrontEndState expected)
        {
            if (!FrontEndCurrent(generation, expected) || !frontEnd.TryOpenSetup(expected)) return false;
            if (tabletopFrontEnd) ResetTabletopSelections();
            return true;
        }

        // Non-fighter configuration only. The binder changes roster choices.
        public bool TryConfigureSetup(PresentationLifetimeToken generation, ReleaseFrontEndState expected,
            ReleaseMatchSetup candidate)
        {
            if (!FrontEndCurrent(generation, expected) || candidate == null ||
                !string.Equals(candidate.PlayerOneFighterId, expected.Setup.PlayerOneFighterId, StringComparison.Ordinal) ||
                !string.Equals(candidate.PlayerTwoFighterId, expected.Setup.PlayerTwoFighterId, StringComparison.Ordinal))
                return false;
            if (!frontEnd.TryConfigure(expected, candidate)) return false;
            if (tabletopFrontEnd)
            {
                // Changes in participant/device assignment require deliberate
                // reconfirmation. Other settings preserve confirmed IDs.
                var old = expected.Setup;
                if (old.Mode != candidate.Mode || old.InputScheme != candidate.InputScheme ||
                    old.HumanSeat != candidate.HumanSeat ||
                    old.KeyboardOnSecondSeat != candidate.KeyboardOnSecondSeat)
                    ResetTabletopSelections();
                else InvalidateTabletopBinder();
            }
            resultNavigation = null;
            binder.Invalidate();
            return true;
        }

        public bool TryBackHome(PresentationLifetimeToken generation, ReleaseFrontEndState expected)
        {
            if (!FrontEndCurrent(generation, expected) || !frontEnd.TryBackHome(expected)) return false;
            if (tabletopFrontEnd) ResetTabletopSelections();
            resultNavigation = null;
            binder.Invalidate();
            return true;
        }

        // Call only from an explicit launch confirmation in the owning view.
        public bool TryLaunch(PresentationLifetimeToken generation, ReleaseFrontEndState expected)
        {
            if (!FrontEndCurrent(generation, expected) || (tabletopFrontEnd && !CanLaunchTabletop) ||
                !frontEnd.TryLaunch(expected)) return false;
            InvalidateTabletopBinder();
            resultNavigation = null;
            inputClaimFrame = Time.frameCount;
            binder.Invalidate();
            ClearMatchState();
            return true;
        }

        public bool TryRematch(PresentationLifetimeToken generation, ReleaseFrontEndState expected)
        {
            if (!FrontEndCurrent(generation, expected) || !frontEnd.TryRematch(expected)) return false;
            resultNavigation = null;
            inputClaimFrame = Time.frameCount;
            binder.Invalidate();
            ClearMatchState();
            return true;
        }

        // Active-match departure must already have been explicitly confirmed.
        public bool TryLeaveConfirmed(PresentationLifetimeToken generation, ReleaseFrontEndState expected)
        {
            if (!FrontEndCurrent(generation, expected) || !frontEnd.TryLeaveMatch(expected)) return false;
            if (tabletopFrontEnd) ResetTabletopSelections();
            resultNavigation = null;
            binder.Invalidate();
            ClearMatchState();
            return true;
        }

        public PresentationLifetimeToken BindBinder(PresentationLifetimeToken generation, ReleaseFrontEndState expected)
            => !tabletopFrontEnd && FrontEndCurrent(generation, expected) && !host.HasSession && binder != null
                ? binder.Bind(expected) : null;

        public bool TryChooseFighter(PresentationLifetimeToken expected, int seat, string fighterId)
        {
            if (!OwnsInput || host.HasSession || binder == null) return false;
            // The strict binder's caller invokes this only on final
            // confirmation, not hovering or browsing a slot.
            if (tabletopFrontEnd && (expected == null ||
                !ReferenceEquals(expected, tabletopBinderToken) || seat != tabletopBinderSeat ||
                CurrentTabletopFrontEndState?.Screen != ReleaseFrontEndScreen.Setup)) return false;
            if (!binder.TryChoose(expected, seat, fighterId)) return false;
            if (tabletopFrontEnd)
            {
                if (seat == 0) confirmedFirstFighter = fighterId;
                else confirmedSecondFighter = fighterId;
                InvalidateTabletopBinder();
            }
            return true;
        }

        // Only the driver-owned interaction may stage actions. Do not expose a
        // mutable interaction object that could be retained after handoff.
        public ReleaseSceneDecisionView RevealedDecision(PresentationDecisionBinding expected)
            => CanPresentGameplay && interaction != null ? interaction.GetRevealedDecision(expected) : null;

        public bool RequiresReveal(PresentationDecisionBinding expected)
            => CanPresentGameplay && interaction != null && interaction.RequiresReveal(expected);

        public bool IsSelectionReady(PresentationDecisionBinding expected)
            => CanPresentGameplay && interaction != null && interaction.IsSelectionReady(expected);

        public int? SelectedActionIndex(PresentationDecisionBinding expected)
            => CanPresentGameplay && interaction != null ? interaction.SelectedActionIndex(expected) : null;

        public int? CleanupFocusedCardId(PresentationDecisionBinding expected)
            => CanPresentGameplay && interaction != null ? interaction.CleanupFocusedCardId(expected) : null;

        public IReadOnlyList<int> CleanupSelection(PresentationDecisionBinding expected)
            => CanPresentGameplay && interaction != null ? interaction.CleanupSelection(expected) : Array.Empty<int>();

        public IReadOnlyList<GameCommandType> ReactionControls(PresentationDecisionBinding expected)
            => CanPresentGameplay && interaction != null ? interaction.ReactionControls(expected) : Array.Empty<GameCommandType>();

        // Claim/readiness can be visible while the hand remains concealed.
        // Never start or expire a window locally: the host owns the clock.
        public PresentationReactionTiming GetReactionTiming(PresentationDecisionBinding expected)
        {
            if (expected == null || !ReferenceEquals(expected, CurrentDecision) ||
                interaction.RequiresReveal(expected)) return null;
            var view = host.CurrentDecision;
            return view != null && view.ReactionState.HasValue
                ? new PresentationReactionTiming(view) : null;
        }

        public bool CanUseRevealedPointer(PresentationDecisionBinding expected, Mouse mouse)
            => CanPresentGameplay && interaction != null && interaction.CanUseRevealedPointer(expected, mouse);

        public bool IsSubmissionQueued(PresentationDecisionBinding expected)
            => CanPresentGameplay && interaction != null && interaction.IsSubmissionQueued(expected);

        public bool TryRevealPointer(PresentationDecisionBinding expected, Mouse mouse)
            => CanPresentGameplay && interaction != null && interaction.TryRevealPointer(expected, mouse);

        public bool TrySelectPointerAction(PresentationDecisionBinding expected, int actionIndex, Mouse mouse)
            => CanPresentGameplay && interaction != null && interaction.TrySelectPointerAction(expected, actionIndex, mouse);

        public bool TrySelectPointerCard(PresentationDecisionBinding expected, PresentationCardIdentity card,
            GameCommandType type, Mouse mouse)
            => CanPresentGameplay && interaction != null && interaction.TrySelectPointerCard(expected, card, type, mouse);

        public bool TrySetPointerCleanup(PresentationDecisionBinding expected,
            IReadOnlyList<PresentationCardIdentity> cards, Mouse mouse)
            => CanPresentGameplay && interaction != null && interaction.TrySetPointerCleanup(expected, cards, mouse);

        public bool TryClearPointerSelection(PresentationDecisionBinding expected, Mouse mouse)
            => CanPresentGameplay && interaction != null && interaction.TryClearPointerSelection(expected, mouse);

        public bool TryQueuePointerConfirmation(PresentationDecisionBinding expected, Mouse mouse)
            => CanPresentGameplay && interaction != null && interaction.TryQueuePointerConfirmation(expected, mouse);

        public bool TryQueuePointerReaction(PresentationDecisionBinding expected, GameCommandType type, Mouse mouse)
            => CanPresentGameplay && interaction != null && interaction.TryQueuePointerReaction(expected, type, mouse);
    }
}
