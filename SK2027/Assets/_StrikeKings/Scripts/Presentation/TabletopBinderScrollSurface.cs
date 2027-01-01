using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace StrikeKings.Presentation
{
    // An actual page hit target, not global polling: wheel events outside
    // the physical page do not browse the binder or consume shell input.
    [DisallowMultipleComponent]
    public sealed class TabletopBinderScrollSurface : MonoBehaviour, IScrollHandler
    {
        internal Action<int, Mouse> Scroll;

        public void OnScroll(PointerEventData eventData)
        {
            if (!isActiveAndEnabled || !(eventData is ExtendedPointerEventData extended) ||
                !(extended.device is Mouse mouse) || !ReleaseShellInput.IsConnected(mouse)) return;
            float y = eventData.scrollDelta.y;
            if (Mathf.Abs(y) > 0.001f) Scroll?.Invoke(y > 0 ? -1 : 1, mouse);
        }
    }
}
