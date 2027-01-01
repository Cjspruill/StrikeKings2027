using System;
using System.Collections.Generic;
using UnityEngine;

namespace StrikeKings.Presentation
{
    [Serializable]
    public sealed class TabletopAnchorBinding
    {
        [SerializeField] private TabletopAnchorRole role;
        [SerializeField] private Transform anchor;
        public TabletopAnchorRole Role => role;
        public Transform Anchor => anchor;

        public TabletopAnchorBinding(TabletopAnchorRole role, Transform anchor)
        {
            this.role = role;
            this.anchor = anchor;
        }
    }

    // Pure scene composition: no host, game state, input, or gameplay authority.
    [DisallowMultipleComponent]
    public sealed class TabletopLayout : MonoBehaviour
    {
        [SerializeField] private TabletopAnchorBinding[] anchors = Array.Empty<TabletopAnchorBinding>();
        [SerializeField] private Camera presentationCamera;

        public Camera PresentationCamera => presentationCamera;
        // Instance notification before an explicit camera cut. Presentation
        // owners must conceal private content synchronously before moving it.
        public event Action CameraPoseChanging;

        public bool IsCameraAtPose(TabletopCameraPose pose)
        {
            if (!IsConfigured || !presentationCamera.isActiveAndEnabled ||
                !presentationCamera.orthographic ||
                !TabletopLayoutDefinition.TryGetCameraPose(pose, out var position, out var rotation, out var size))
                return false;
            return Vector3.Distance(presentationCamera.transform.position, transform.TransformPoint(position)) < 0.001f &&
                Quaternion.Angle(presentationCamera.transform.rotation, transform.rotation * rotation) < 0.05f &&
                Mathf.Abs(presentationCamera.orthographicSize - size) < 0.001f;
        }

        public bool TryConfigure(IReadOnlyList<TabletopAnchorBinding> bindings, Camera camera)
        {
            if (!Valid(bindings, camera)) return false;
            var copy = new TabletopAnchorBinding[bindings.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = bindings[i];
            anchors = copy;
            presentationCamera = camera;
            return true;
        }

        private bool Valid(IReadOnlyList<TabletopAnchorBinding> bindings, Camera camera)
        {
            if (camera == null || camera.transform == transform ||
                !camera.transform.IsChildOf(transform) ||
                bindings == null || bindings.Count != TabletopLayoutDefinition.Anchors.Count)
                return false;

            var roles = new HashSet<TabletopAnchorRole>();
            var transforms = new HashSet<Transform>();
            foreach (var binding in bindings)
            {
                if (binding == null || !Enum.IsDefined(typeof(TabletopAnchorRole), binding.Role) ||
                    binding.Anchor == null || binding.Anchor == transform ||
                    !binding.Anchor.IsChildOf(transform) || binding.Anchor == camera.transform ||
                    !roles.Add(binding.Role) || !transforms.Add(binding.Anchor))
                    return false;
            }
            return true;
        }

        public bool IsConfigured => Valid(anchors, presentationCamera);

        public bool TryGetAnchor(TabletopAnchorRole role, out Transform anchor)
        {
            anchor = null;
            if (!IsConfigured) return false;
            foreach (var binding in anchors)
            {
                if (binding.Role != role) continue;
                anchor = binding.Anchor;
                return true;
            }
            return false;
        }

        // Instant greybox pose only. Animation and private-view handoff will
        // belong to a later presentation layer; moving a camera never reveals cards.
        public bool TryApplyCameraPose(TabletopCameraPose pose)
        {
            if (!IsConfigured ||
                !TabletopLayoutDefinition.TryGetCameraPose(pose, out var position, out var rotation, out var size))
                return false;
            CameraPoseChanging?.Invoke();
            presentationCamera.transform.SetPositionAndRotation(
                transform.TransformPoint(position), transform.rotation * rotation);
            presentationCamera.orthographic = true;
            presentationCamera.orthographicSize = size;
            return true;
        }
    }
}
