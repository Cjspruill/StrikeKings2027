using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace StrikeKings.Presentation
{
    // No generic Submit handler: physical keyboard/gamepad confirmation is
    // exclusively owned by the existing match input adapter.
    public sealed class ReleasePointerControl : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        internal Action<Mouse> Click;
        private Action<Mouse> pressed;
        private Mouse pressedMouse;
        private int pressedPointerId;

        public void OnPointerDown(PointerEventData eventData)
        {
            ClearPress();
            if (eventData.button == PointerEventData.InputButton.Left &&
                eventData is ExtendedPointerEventData extended && extended.device is Mouse mouse &&
                ReleaseShellInput.IsConnected(mouse) && isActiveAndEnabled)
            {
                pressedPointerId = eventData.pointerId;
                pressed = Click;
                pressedMouse = mouse;
            }
        }

        private void OnDisable() => ClearPress();
        private void OnApplicationFocus(bool focused) { if (!focused) ClearPress(); }

        private void ClearPress()
        {
            pressed = null;
            pressedMouse = null;
            pressedPointerId = 0;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            var action = pressed;
            var source = pressedMouse;
            int pointerId = pressedPointerId;
            ClearPress();
            if (eventData.button == PointerEventData.InputButton.Left &&
                eventData is ExtendedPointerEventData extended && extended.device is Mouse mouse &&
                ReferenceEquals(mouse, source) && pointerId == eventData.pointerId &&
                ReleaseShellInput.IsConnected(mouse) && isActiveAndEnabled)
                action?.Invoke(mouse);
        }
    }
}
