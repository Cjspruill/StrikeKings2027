using System;
using System.Collections.Generic;
using StrikeKings.Core;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace StrikeKings.Input
{
    // Match-scoped, main-thread, disposable physical input adapter. Input
    // callbacks only record an intent for the currently presented view.
    // The host dispatches once using its trusted gameplay clock.
    internal sealed class UnityLocalInputAdapter : IDisposable
    {
        private sealed class DeviceActions : IDisposable
        {
            internal UnityInputDeviceAssignment Assignment { get; }
            private readonly InputActionMap map;
            private readonly Dictionary<InputAction, (UnityInputIntent Intent, ButtonControl Button)> intents =
                new Dictionary<InputAction, (UnityInputIntent, ButtonControl)>();
            private readonly Action<UnityInputDeviceAssignment, UnityInputIntent> pressed;

            internal DeviceActions(UnityInputDeviceAssignment assignment,
                Action<UnityInputDeviceAssignment, UnityInputIntent> pressed)
            {
                Assignment = assignment;
                this.pressed = pressed;
                map = new InputActionMap("StrikeKingsLocal_" + assignment.Device.deviceId);
                try
                {
                    foreach (var binding in assignment.Buttons)
                    {
                        // Use the canonical relative control path under the
                        // device layout; the map restricts the device object.
                        // Do not persist a transient device name or deviceId.
                        string relative = binding.Value.path.Substring(assignment.Device.path.Length);
                        var action = map.AddAction(binding.Key.ToString(), InputActionType.Button,
                            binding: "<" + assignment.Device.layout + ">" + relative);
                        intents.Add(action, (binding.Key, binding.Value));
                    }
                    map.actionTriggered += OnAction;
                    RefreshDevice();
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal void RefreshDevice()
            {
                map.Disable();
                map.devices = Assignment.IsConnected
                    ? new[] { Assignment.Device } : Array.Empty<InputDevice>();
                if (Assignment.IsConnected) map.Enable();
            }

            private void OnAction(InputAction.CallbackContext context)
            {
                if (!context.performed || context.control == null ||
                    !ReferenceEquals(context.control.device, Assignment.Device) ||
                    !Assignment.IsConnected ||
                    !intents.TryGetValue(context.action, out var binding) ||
                    !ReferenceEquals(context.control, binding.Button))
                    return;
                pressed(Assignment, binding.Intent);
            }

            public void Dispose()
            {
                map.actionTriggered -= OnAction;
                map.Disable();
                map.Dispose();
            }
        }

        private readonly LocalInputRouter router;
        private readonly PlayerInputHandler handler;
        private readonly List<DeviceActions> devices = new List<DeviceActions>();
        private readonly Dictionary<LocalInputDevice, bool> connectivity =
            new Dictionary<LocalInputDevice, bool>();
        private LocalInputDevice lastOne;
        private LocalInputDevice lastTwo;
        private bool topologyDirty = true;
        private bool disposed;
        private bool dispatching;
        private bool pointerUiEnabled;
        private LocalInputDevice source;
        private PlayerDecisionSnapshot view;
        private GameCommand selected;
        private int[] cleanup;
        private UnityInputIntent? pending;

        internal UnityLocalInputAdapter(LocalInputRouter router,
            params UnityInputDeviceAssignment[] assignments)
        {
            this.router = router ?? throw new ArgumentNullException(nameof(router));
            handler = new PlayerInputHandler(router);
            if (assignments == null || assignments.Length == 0)
                throw new ArgumentException("Explicit physical assignments are required.");

            // Validate the complete enrollment before subscribing or enabling.
            var seen = new List<UnityInputDeviceAssignment>();
            foreach (var a in assignments)
            {
                if (a == null || !a.Source.IsValid ||
                    (a.Source != router.PlayerOneDevice && a.Source != router.PlayerTwoDevice))
                    throw new ArgumentException("Assignment must belong to this router.");
                foreach (var b in seen)
                {
                    if (ReferenceEquals(a.Device, b.Device) ||
                        (a.Source == b.Source &&
                         (a.Source.Kind == LocalInputDeviceKind.Gamepad ||
                          (a.Device is Keyboard && b.Device is Keyboard) ||
                          (a.Device is Mouse && b.Device is Mouse))))
                        throw new ArgumentException("Duplicate physical or logical enrollment.");
                }
                seen.Add(a);
            }

            try
            {
                foreach (var a in seen)
                    devices.Add(new DeviceActions(a, OnPressed));
                InputSystem.onDeviceChange += OnDeviceChange;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Revoked immediately by device changes, even before the next host frame.
        internal bool IsPresentationCurrent(LocalInputDevice displayedSource, PlayerDecisionSnapshot displayedView)
            => !disposed && !dispatching && !topologyDirty && AssignmentsCurrent() &&
               source == displayedSource && ReferenceEquals(view, displayedView) &&
               HasConnectedDevice(displayedSource) && router.IsCurrentDecision(displayedSource, displayedView);

        internal bool HasPendingInput => !disposed && !topologyDirty && AssignmentsCurrent() && pending.HasValue;

        // Host calls before capturing/presenting a view and after hotplug.
        // A keyboard/mouse source is usable while at least one enrolled
        // member is usable. No newly discovered device is auto-enrolled.
        // If P07 is busy, retry on the next host tick before accepting input.
        internal bool TrySynchronizeConnections()
        {
            if (disposed || dispatching) return false;
            var first = router.PlayerOneDevice;
            var second = router.PlayerTwoDevice;
            bool firstConnected = HasConnectedDevice(first);
            bool secondConnected = HasConnectedDevice(second);
            bool changed = topologyDirty || first != lastOne || second != lastTwo ||
                !connectivity.TryGetValue(first, out bool oldFirst) || oldFirst != firstConnected ||
                !connectivity.TryGetValue(second, out bool oldSecond) || oldSecond != secondConnected ||
                router.IsDeviceConnected(first) != firstConnected ||
                router.IsDeviceConnected(second) != secondConnected;

            if (changed)
            {
                topologyDirty = true;
                ForgetPresentation();
            }

            // Even idempotent reports fail while the router/processor is busy.
            // PvE has exactly one valid source; the other slot is the AI
            // seat and must never be registered with the router.
            if ((!first.IsValid && !second.IsValid) ||
                (first.IsValid && !router.TrySetDeviceConnected(first, firstConnected)) ||
                (second.IsValid && second != first &&
                    !router.TrySetDeviceConnected(second, secondConnected)))
                return false;

            if (changed)
            {
                router.ClearDecision();
                foreach (var d in devices) d.RefreshDevice();
                connectivity.Clear();
                connectivity[first] = firstConnected;
                connectivity[second] = secondConnected;
                lastOne = first;
                lastTwo = second;
                topologyDirty = false;
            }
            return true;
        }

        // Called only by the presentation host, AFTER router capture.
        // Selection is optional for dedicated reaction controls; confirm
        // requires an explicitly selected offered action or cleanup list.
        // Updating presentation discards queued edges from the old view.
        internal bool TryPresent(LocalInputDevice displayedSource,
            PlayerDecisionSnapshot displayedView, GameCommand selectedCommand = null,
            IReadOnlyList<int> cleanupIds = null)
        {
            if (disposed || dispatching) return false;
            ForgetPresentation();
            if (topologyDirty || !AssignmentsCurrent() || displayedView == null ||
                displayedView.Context.MatchId != handler.MatchId ||
                !HasConnectedDevice(displayedSource) ||
                !router.TryResolveParticipant(displayedSource, out int owner) ||
                owner != displayedView.PlayerId ||
                (selectedCommand != null && cleanupIds != null))
                return false;

            if (selectedCommand != null)
            {
                bool offered = false;
                for (int index = 0; index < displayedView.LegalActions.Commands.Count; index++)
                    if (ReferenceEquals(displayedView.LegalActions.Commands[index], selectedCommand) &&
                        displayedView.IsSelectableAction(index))
                    { offered = true; break; }
                if (!offered || !displayedView.PrivateCardsVisible) return false;
            }

            int[] copied = null;
            if (cleanupIds != null)
            {
                if (!displayedView.PrivateCardsVisible ||
                    !displayedView.LegalActions.ContainsMandatoryCleanupSelection(cleanupIds))
                    return false;
                copied = new int[cleanupIds.Count];
                for (int i = 0; i < copied.Length; i++) copied[i] = cleanupIds[i];
            }

            source = displayedSource;
            view = displayedView;
            selected = selectedCommand;
            cleanup = copied;
            return true;
        }

        // A single edge is consumed against the exact recorded presentation.
        // No auto-capture, no time source from the physical device, no
        // automatic retry. A new presentation is required after any attempt.
        // True indicates forwarded; inspect result separately.
        internal bool TryDispatchPending(double trustedNowSeconds,
            out CommandProcessingResult result)
        {
            result = null;
            if (disposed || dispatching || topologyDirty || !AssignmentsCurrent() ||
                !pending.HasValue || view == null)
                return false;

            var intent = pending.Value;
            var expected = view;
            var device = source;
            var command = selected;
            var ids = cleanup;
            ForgetPresentation();
            if (!HasConnectedDevice(device)) return false;

            dispatching = true;
            try
            {
                switch (intent)
                {
                    case UnityInputIntent.Reaction:
                        return handler.TryHandleAction(device, expected, PlayerInputAction.Reaction,
                            trustedNowSeconds, out result);
                    case UnityInputIntent.Decline:
                        return handler.TryHandleAction(device, expected, PlayerInputAction.Decline,
                            trustedNowSeconds, out result);
                    case UnityInputIntent.Readiness:
                        return handler.TryHandleAction(device, expected, PlayerInputAction.Readiness,
                            trustedNowSeconds, out result);
                    case UnityInputIntent.Confirm:
                        return ids != null
                            ? handler.TryConfirmMandatoryCleanup(device, expected, ids, trustedNowSeconds, out result)
                            : handler.TryConfirmSelection(device, expected, command, trustedNowSeconds, out result);
                    default:
                        return false;
                }
            }
            finally
            {
                dispatching = false;
                router.ClearDecision();
            }
        }

        // UI teardown or focus loss: discard queued events and exact view.
        internal void ClearPresentation()
        {
            if (disposed || dispatching) return;
            ForgetPresentation();
            router.ClearDecision();
        }

        private bool AssignmentsCurrent() =>
            lastOne == router.PlayerOneDevice && lastTwo == router.PlayerTwoDevice;

        private bool HasConnectedDevice(LocalInputDevice logical)
        {
            foreach (var d in devices)
                if (d.Assignment.Source == logical && d.Assignment.IsConnected)
                    return true;
            return false;
        }

        // A pointer UI owns mouse clicks while enabled. Raw keyboard and
        // gamepad intent bindings remain unchanged.
        internal void SetPointerUiEnabled(bool enabled)
        {
            if (pointerUiEnabled == enabled) return;
            pointerUiEnabled = enabled;
            ClearPresentation();
        }

        internal bool TryQueuePointerIntent(Mouse mouse, LocalInputDevice displayedSource,
            PlayerDecisionSnapshot displayedView, UnityInputIntent intent)
        {
            if (!pointerUiEnabled || mouse == null || displayedSource != LocalInputDevice.KeyboardMouse ||
                pending.HasValue || !IsPresentationCurrent(displayedSource, displayedView))
                return false;
            foreach (var device in devices)
            {
                var assignment = device.Assignment;
                if (ReferenceEquals(assignment.Device, mouse) && assignment.Source == displayedSource &&
                    assignment.IsConnected)
                {
                    pending = intent;
                    return true;
                }
            }
            return false;
        }

        private void OnPressed(UnityInputDeviceAssignment assignment, UnityInputIntent intent)
        {
            if (pointerUiEnabled && assignment.Device is Mouse) return;
            if (disposed || dispatching || topologyDirty || !AssignmentsCurrent() ||
                pending.HasValue || view == null || assignment.Source != source ||
                !assignment.IsConnected ||
                !router.TryResolveParticipant(source, out int owner) || owner != view.PlayerId)
                return;
            pending = intent;
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (disposed) return;
            foreach (var d in devices)
            {
                if (!ReferenceEquals(d.Assignment.Device, device)) continue;
                // Any enrolled-device topology/configuration change revokes
                // presentation even when the logical source remains usable.
                topologyDirty = true;
                ForgetPresentation();
                break;
            }
        }

        private void ForgetPresentation()
        {
            pending = null;
            view = null;
            selected = null;
            cleanup = null;
            source = default;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            InputSystem.onDeviceChange -= OnDeviceChange;
            ForgetPresentation();
            foreach (var d in devices) d.Dispose();
            devices.Clear();
            connectivity.Clear();
            router.ClearDecision();
            // Never remove or disable a device owned by the application.
        }
    }
}


