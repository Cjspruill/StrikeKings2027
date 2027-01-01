using System;
using System.Collections.Generic;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;

namespace StrikeKings.Presentation
{
    // One immutable view binding for the current menu/match/result state.
    // It is not a gameplay command or a second front-end flow.
    public sealed class TabletopFrontEndBinding
    {
        public ReleaseFrontEndState State { get; }
        public PresentationLifetimeToken Generation { get; }
        public bool FirstFighterConfirmed { get; }
        public bool SecondFighterConfirmed { get; }
        public bool CanLaunch => State.Screen == ReleaseFrontEndScreen.Setup &&
            FirstFighterConfirmed && SecondFighterConfirmed;

        internal TabletopFrontEndBinding(ReleaseFrontEndState state, PresentationLifetimeToken generation,
            bool first, bool second)
        {
            State = state;
            Generation = generation;
            FirstFighterConfirmed = first;
            SecondFighterConfirmed = second;
        }
    }

    // Optional composition on the real tabletop. No scene loading, host
    // creation, input claim, automatic match launch or second input polling.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhysicalEnergyBoardView))]
    [DefaultExecutionOrder(-25)]
    public sealed class TabletopFrontEndComposition : MonoBehaviour
    {
        [SerializeField] private ReleaseMatchContent releaseContent;
        private PhysicalEnergyBoardView board;
        private TabletopFrontEndBinding binding;
        private PresentationLifecycleDriver binderDriver;
        private PresentationLifetimeToken ownedBinder;
        private PresentationLifecycleDriver appliedDriver;
        private TabletopLayout appliedLayout;
        private ReleaseFrontEndScreen? appliedScreen;
        private Guid? appliedMatch;
        private bool focused = true;

        private PresentationLifecycleDriver Driver => board != null ? board.SourceDriver : null;
        private TabletopLayout Layout => board != null ? board.SourceLayout : null;

        private bool Ready => isActiveAndEnabled && focused &&
            board != null && board.isActiveAndEnabled && Layout != null &&
            Layout.isActiveAndEnabled && Layout.IsConfigured && Driver != null && Driver.OwnsInput;

        public TabletopFrontEndBinding CurrentBinding => Ready && binding != null &&
            ReferenceEquals(binding.State, Driver.CurrentTabletopFrontEndState) &&
            ReferenceEquals(binding.Generation, Driver.FrontEndGeneration) &&
            ReferenceEquals(appliedDriver, Driver) && ReferenceEquals(appliedLayout, Layout)
            ? binding : null;

        public IReadOnlyList<ReleaseFighterMenuEntry> Fighters => CurrentBinding != null
            ? Driver.Fighters : Array.Empty<ReleaseFighterMenuEntry>();

        public bool TryConfigureContent(ReleaseMatchContent content)
        {
            if (board == null) board = GetComponent<PhysicalEnergyBoardView>();
            if (content == null || (Driver != null && Driver.CurrentFrontEndState != null)) return false;
            releaseContent = content;
            return true;
        }

        private void OnEnable() => focused = true;
        private void LateUpdate() => RefreshNow();
        private void OnDisable() => ClearBinding();
        private void OnDestroy() => ClearBinding();
        private void OnApplicationFocus(bool value)
        {
            focused = value;
            if (!value) ClearBinding();
        }

        public bool RefreshNow()
        {
            if (board == null) board = GetComponent<PhysicalEnergyBoardView>();
            if (!Ready || releaseContent == null)
            {
                ClearBinding();
                return false;
            }

            // Create Home only when explicitly configured, the existing
            // driver owns input, and the host is idle. The driver rejects
            // already-created legacy flows and running matches.
            var state = Driver.CurrentTabletopFrontEndState;
            if (state == null && Driver.CurrentFrontEndState == null)
            {
                if (Driver.TryCreateTabletopFrontEnd(releaseContent))
                    state = Driver.CurrentTabletopFrontEndState;
            }
            var generation = Driver.FrontEndGeneration;
            if (state == null || generation == null)
            {
                ClearBinding();
                return false;
            }

            bool transition = !ReferenceEquals(appliedDriver, Driver) ||
                !ReferenceEquals(appliedLayout, Layout) || appliedScreen != state.Screen ||
                appliedMatch != state.MatchId;
            if (transition)
            {
                // The authoritative state has already transitioned. Retire
                // outgoing visual ownership before any camera notification.
                // Do not capture another host frame or advance the game.
                RetireOutgoingPresentation(state.Screen);
                if (state.Screen == ReleaseFrontEndScreen.Home)
                    Layout.TryApplyCameraPose(TabletopCameraPose.Home);
                else if (state.Screen == ReleaseFrontEndScreen.Setup)
                    Layout.TryApplyCameraPose(TabletopCameraPose.Binder);
                else if (state.Screen == ReleaseFrontEndScreen.Match)
                    Layout.TryApplyCameraPose(state.Setup.HumanSeat == 1
                        ? TabletopCameraPose.SeatTwo : TabletopCameraPose.SeatOne);
                // Results retain the last gameplay camera. Do not reset the
                // active match camera on ordinary frame/state refresh.
                appliedDriver = Driver;
                appliedLayout = Layout;
                appliedScreen = state.Screen;
                appliedMatch = state.MatchId;
            }

            bool first = Driver.IsTabletopFighterConfirmed(0);
            bool second = Driver.IsTabletopFighterConfirmed(1);
            if (binding == null || !ReferenceEquals(binding.State, state) ||
                !ReferenceEquals(binding.Generation, generation) ||
                binding.FirstFighterConfirmed != first || binding.SecondFighterConfirmed != second)
            {
                ReleaseBinder();
                binding = new TabletopFrontEndBinding(state, generation, first, second);
            }
            return CurrentBinding != null;
        }

        // Only runs on a screen/match/source transition. The regular board
        // consumer will use the driver's next normal capture; no second
        // capture, event poll, gameplay tick, or transition timer is needed.
        private void RetireOutgoingPresentation(ReleaseFrontEndScreen next)
        {
            GetComponent<TabletopFrontEndMenuView>()?.ClearOwnedVisuals();
            GetComponent<TabletopFighterBinderView>()?.ClearOwnedVisuals();

            if (next == ReleaseFrontEndScreen.Results)
            {
                // Retain the final public board for the terminal screen.
                // Private hand controls must still be retired immediately.
                board.ConcealPrivateHand();
            }
            else
            {
                // A new match or return to menus must not show the previous
                // match's board, dice, labels or result overlay.
                GetComponent<PhysicalActionResolutionView>()?.ClearOwnedVisuals();
                board.ClearOwnedViews();
                GetComponent<PhysicalFighterStatusView>()?.ClearOwnedVisuals();
                GetComponent<PhysicalMatchProgressView>()?.ClearOwnedVisuals();
                GetComponent<PhysicalResultNavigationView>()?.ClearOwnedVisuals();
                GetComponent<PhysicalMatchResultView>()?.ClearOwnedVisuals();
            }

            // Explicit clear is safe even if the optional action view was
            // not subscribed to the board's private-invalidation event.
            GetComponent<PhysicalActionControlsView>()?.ClearPresentation();
            GetComponent<PhysicalCombatActionView>()?.ClearPresentation();
            GetComponent<PhysicalHandInteractionView>()?.Clear();
        }

        // Read-only entry readiness for future presentation effects. An old
        // setup/match token, an unrendered board, or a different fighter pair
        // can never be treated as a completed handoff. No polling or reveal.
        public bool TryGetMatchEntryFrame(TabletopFrontEndBinding expected, out PresentationFrame frame)
        {
            frame = null;
            if (!IsCurrent(expected) || expected.State.Screen != ReleaseFrontEndScreen.Match ||
                !board.PublicZonesCurrent) return false;
            var applied = board.AppliedFrame;
            if (applied == null || applied.Board.MatchId != expected.State.MatchId ||
                !string.Equals(applied.Board.PlayerOne.PublicState.FighterId,
                    expected.State.Setup.PlayerOneFighterId, StringComparison.Ordinal) ||
                !string.Equals(applied.Board.PlayerTwo.PublicState.FighterId,
                    expected.State.Setup.PlayerTwoFighterId, StringComparison.Ordinal)) return false;
            if (!board.TryGetPublicZoneCard(TabletopAnchorRole.SeatOneFighter, 0, out var first) ||
                !board.TryGetPublicZoneCard(TabletopAnchorRole.SeatTwoFighter, 0, out var second) ||
                first.CatalogId(first.CurrentBinding) != expected.State.Setup.PlayerOneFighterId ||
                second.CatalogId(second.CurrentBinding) != expected.State.Setup.PlayerTwoFighterId) return false;
            frame = applied;
            return true;
        }

        private bool IsCurrent(TabletopFrontEndBinding expected)
            => expected != null && ReferenceEquals(expected, CurrentBinding);

        private bool ObserveAccepted(bool accepted)
        {
            if (accepted) RefreshNow();
            return accepted;
        }

        public bool TryOpenSetup(TabletopFrontEndBinding expected)
            => ObserveAccepted(IsCurrent(expected) && Driver.TryOpenSetup(expected.Generation, expected.State));

        public bool TryConfigureSetup(TabletopFrontEndBinding expected, ReleaseMatchSetup candidate)
            => ObserveAccepted(IsCurrent(expected) && Driver.TryConfigureSetup(expected.Generation, expected.State, candidate));

        public bool TryBackHome(TabletopFrontEndBinding expected)
            => ObserveAccepted(IsCurrent(expected) && Driver.TryBackHome(expected.Generation, expected.State));

        public PresentationLifetimeToken BindFighterSeat(TabletopFrontEndBinding expected, int seat)
        {
            if (!IsCurrent(expected)) return null;
            var next = Driver.BindTabletopFighterSeat(expected.Generation, expected.State, seat);
            if (next == null) return null;
            ReleaseBinder(); // The old token cannot revoke the new token.
            binderDriver = Driver;
            ownedBinder = next;
            return next;
        }

        // The binder view must call this only after explicit confirmation.
        // Page browsing/highlight is never a launch or fighter commitment.
        public bool TryConfirmFighter(TabletopFrontEndBinding expected,
            PresentationLifetimeToken binderToken, int seat, string fighterId)
            => ObserveAccepted(IsCurrent(expected) && binderToken != null &&
                ReferenceEquals(binderToken, ownedBinder) &&
                Driver.TryChooseFighter(binderToken, seat, fighterId));

        public bool TryLaunch(TabletopFrontEndBinding expected)
            => ObserveAccepted(IsCurrent(expected) && expected.CanLaunch &&
                Driver.TryLaunch(expected.Generation, expected.State));

        // Called only by a future screen with explicit leave confirmation.
        public bool TryLeaveConfirmed(TabletopFrontEndBinding expected)
            => ObserveAccepted(IsCurrent(expected) && Driver.TryLeaveConfirmed(expected.Generation, expected.State));

        internal bool IsFighterSeatCurrent(TabletopFrontEndBinding expected, PresentationLifetimeToken token)
            => IsCurrent(expected) && token != null && ReferenceEquals(token, ownedBinder);

        // A retiring view may release only its own selection token.
        public void ReleaseFighterSeat(PresentationLifetimeToken expected)
        {
            if (expected != null && ReferenceEquals(expected, ownedBinder)) ReleaseBinder();
        }

        private void ReleaseBinder()
        {
            if (binderDriver != null) binderDriver.ReleaseTabletopFighterSeat(ownedBinder);
            binderDriver = null;
            ownedBinder = null;
        }

        public void ClearBinding()
        {
            ReleaseBinder();
            binding = null;
            // Preserve last camera transition across focus/disable. The
            // driver's generation prevents stale navigation callbacks.
        }
    }
}
