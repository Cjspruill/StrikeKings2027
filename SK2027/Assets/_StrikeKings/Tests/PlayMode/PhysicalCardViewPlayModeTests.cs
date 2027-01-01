#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using StrikeKings.Presentation;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PhysicalCardViewPlayModeTests
{
    [UnityTest]
    public IEnumerator RevocationAndDisable_ClearVisualDataWithoutResurrection()
    {
        var view = PhysicalCardPreviewMenu.CreateHierarchy();
        try
        {
            // Let startup/focus callbacks settle before the binding.
            yield return null;
            var lifetime = new PresentationLifetime();
            var generation = lifetime.Begin(Guid.NewGuid());
            var id = new PresentationCardIdentity(generation.MatchId.Value, 1);
            var token = view.TryBindRuntimeFace(generation, id, "Private", lifetime.IsCurrent);
            Assert.That(token, Is.Not.Null);
            var title = view.GetComponentInChildren<TextMesh>(true);
            lifetime.Invalidate();
            yield return null;
            yield return null;
            Assert.That(view.CurrentBinding, Is.Null);
            Assert.That(title.text, Is.Empty);
            Assert.That(view.transform.Find("Geometry").gameObject.activeSelf, Is.False);

            generation = lifetime.Begin(Guid.NewGuid());
            id = new PresentationCardIdentity(generation.MatchId.Value, 1);
            Assert.That(view.TryBindRuntimeFace(generation, id, "Private again", lifetime.IsCurrent), Is.Not.Null);
            view.enabled = false;
            Assert.That(title.text, Is.Empty);
            Assert.That(view.CurrentBinding, Is.Null);
            view.enabled = true;
            yield return null;
            Assert.That(view.Face, Is.EqualTo(PhysicalCardFace.Unbound));
            Assert.That(title.text, Is.Empty);
        }
        finally { if (view != null) UnityEngine.Object.Destroy(view.gameObject); }
        yield return null;
    }
}
#endif
