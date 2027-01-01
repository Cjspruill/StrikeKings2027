using System;
using System.Collections.Generic;
using StrikeKings.Core;
using StrikeKings.Input;
using UnityEngine.InputSystem;

namespace StrikeKings.Infrastructure
{
    // Owns one adapter and exact router snapshot. The scene host alone
    // supplies the processing clock and determines when to dispatch.
    internal sealed class ReleaseSceneDecisionBridge : IDisposable
    {
        private readonly LocalInputRouter router;
        private readonly UnityLocalInputAdapter adapter;
        private readonly Keyboard keyboard;
        private readonly Mouse mouse;
        private readonly Gamepad firstPad;
        private readonly Gamepad secondPad;
        private LocalInputDevice source;
        private PlayerDecisionSnapshot raw;
        private ReleaseSceneDecisionView projected;

        internal ReleaseSceneDecisionView Current => raw != null &&
            adapter.IsPresentationCurrent(source, raw) ? projected : null;

        internal bool HasPendingInput => adapter.HasPendingInput;
        internal Keyboard BoundKeyboard => keyboard;
        internal Mouse BoundMouse => mouse;
        internal Gamepad BoundFirstPad => firstPad;
        internal Gamepad BoundSecondPad => secondPad;

        internal ReleaseSceneDecisionBridge(LocalInputRouter router, Keyboard keyboard, Mouse mouse,
            Gamepad firstSeatGamepad, Gamepad secondSeatGamepad)
        {
            this.router = router ?? throw new ArgumentNullException(nameof(router));
            this.keyboard = keyboard;
            this.mouse = mouse;
            firstPad = firstSeatGamepad;
            secondPad = secondSeatGamepad;
            var first = router.PlayerOneDevice;
            var second = router.PlayerTwoDevice;
            var assignments = new List<UnityInputDeviceAssignment>();
            bool needsKeyboard = first == LocalInputDevice.KeyboardMouse || second == LocalInputDevice.KeyboardMouse;
            if (needsKeyboard != (keyboard != null || mouse != null))
                throw new ArgumentException("Explicit keyboard/mouse enrollment must match the logical scheme.");

            if (needsKeyboard)
            {
                if (keyboard != null) assignments.Add(new UnityInputDeviceAssignment(
                    LocalInputDevice.KeyboardMouse, keyboard, UnityInputBindings.KeyboardDefaults));
                if (mouse != null) assignments.Add(new UnityInputDeviceAssignment(
                    LocalInputDevice.KeyboardMouse, mouse, UnityInputBindings.MouseDefaults));
            }

            AddGamepad(assignments, first, firstSeatGamepad);
            AddGamepad(assignments, second, secondSeatGamepad);
            adapter = new UnityLocalInputAdapter(router, assignments.ToArray());
        }

        private static void AddGamepad(List<UnityInputDeviceAssignment> assignments,
            LocalInputDevice logical, Gamepad device)
        {
            bool needsPad = logical.Kind == LocalInputDeviceKind.Gamepad;
            if (needsPad != (device != null))
                throw new ArgumentException("Explicit gamepad enrollment must match the logical seat.");
            if (needsPad)
                assignments.Add(new UnityInputDeviceAssignment(logical, device, UnityInputBindings.GamepadDefaults));
        }

        internal bool Synchronize()
        {
            if (!adapter.TrySynchronizeConnections())
            {
                Clear();
                return false;
            }
            if (raw != null && Current == null) Clear();
            return true;
        }

        internal void PresentOwner(int owner, double now)
        {
            if (Current != null && raw.PlayerId == owner) return;
            Clear();
            var first = router.PlayerOneDevice;
            var second = router.PlayerTwoDevice;
            if (router.TryResolveParticipant(first, out var firstOwner) && firstOwner == owner)
                source = first;
            else if (router.TryResolveParticipant(second, out var secondOwner) && secondOwner == owner)
                source = second;
            else return;

            if (!router.TryCaptureDecision(source, out raw) ||
                !adapter.TryPresent(source, raw))
            {
                Clear();
                return;
            }
            projected = new ReleaseSceneDecisionView(raw, now);
        }

        internal bool SelectAction(ReleaseSceneDecisionView expected, int index)
        {
            if (expected == null || !ReferenceEquals(expected, Current) || !raw.PrivateCardsVisible ||
                index < 0 || index >= raw.LegalActions.Commands.Count ||
                !raw.IsSelectableAction(index)) return false;
            var command = raw.LegalActions.Commands[index];
            if (command.Type == GameCommandType.ConfirmReactionReadiness ||
                command.Type == GameCommandType.ClaimReaction || command.Type == GameCommandType.DeclineReaction)
                return false; // dedicated controls, not generic confirmation
            return adapter.TryPresent(source, raw, selectedCommand: command);
        }

        internal bool SelectCleanup(ReleaseSceneDecisionView expected, IReadOnlyList<int> ids)
        {
            if (expected == null || !ReferenceEquals(expected, Current) || !raw.PrivateCardsVisible ||
                ids == null || !raw.LegalActions.ContainsMandatoryCleanupSelection(ids)) return false;
            return adapter.TryPresent(source, raw, cleanupIds: ids);
        }

        internal void SetPointerUiEnabled(bool enabled)
        {
            adapter.SetPointerUiEnabled(enabled);
            Clear();
        }

        internal bool ClearSelection(ReleaseSceneDecisionView expected)
            => expected != null && ReferenceEquals(expected, Current) && adapter.TryPresent(source, raw);

        internal bool CanUsePointer(ReleaseSceneDecisionView expected, Mouse device)
            => expected != null && ReferenceEquals(expected, Current) && source == LocalInputDevice.KeyboardMouse &&
               device != null && ReferenceEquals(device, mouse) && device.added && device.enabled;

        internal bool QueuePointer(ReleaseSceneDecisionView expected, Mouse device, GameCommandType? reaction)
        {
            if (!CanUsePointer(expected, device)) return false;
            UnityInputIntent intent;
            if (!reaction.HasValue) intent = UnityInputIntent.Confirm;
            else
            {
                bool offered = false;
                foreach (var action in raw.LegalActions.Commands)
                    if (action.Type == reaction.Value) { offered = true; break; }
                if (!offered) return false;
                switch (reaction.Value)
                {
                    case GameCommandType.ConfirmReactionReadiness: intent = UnityInputIntent.Readiness; break;
                    case GameCommandType.ClaimReaction: intent = UnityInputIntent.Reaction; break;
                    case GameCommandType.DeclineReaction: intent = UnityInputIntent.Decline; break;
                    default: return false;
                }
            }
            return adapter.TryQueuePointerIntent(device, source, raw, intent);
        }

        internal ReleaseSceneNavigation ReadNavigation(ReleaseSceneDecisionView expected)
        {
            if (expected == null || !ReferenceEquals(expected, Current)) return ReleaseSceneNavigation.None;
            if (source == LocalInputDevice.KeyboardMouse && keyboard != null && keyboard.added && keyboard.enabled)
            {
                if (keyboard.upArrowKey.wasPressedThisFrame) return ReleaseSceneNavigation.Previous;
                if (keyboard.downArrowKey.wasPressedThisFrame) return ReleaseSceneNavigation.Next;
                if (keyboard.rightArrowKey.wasPressedThisFrame) return ReleaseSceneNavigation.Toggle;
            }
            else if (source.Kind == LocalInputDeviceKind.Gamepad)
            {
                var pad = source == router.PlayerOneDevice ? firstPad : secondPad;
                if (pad == null || !pad.added || !pad.enabled) return ReleaseSceneNavigation.None;
                if (pad.dpad.up.wasPressedThisFrame) return ReleaseSceneNavigation.Previous;
                if (pad.dpad.down.wasPressedThisFrame) return ReleaseSceneNavigation.Next;
                if (pad.dpad.right.wasPressedThisFrame) return ReleaseSceneNavigation.Toggle;
            }
            return ReleaseSceneNavigation.None;
        }

        internal bool Dispatch(double now, out CommandProcessingResult result)
        {
            try { return adapter.TryDispatchPending(now, out result); }
            finally { Clear(); }
        }

        internal void Clear()
        {
            adapter.ClearPresentation();
            projected = null;
            raw = null;
            source = default;
        }

        public void Dispose()
        {
            Clear();
            adapter.Dispose();
        }
    }
}

