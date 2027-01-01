#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Presentation;
using UnityEngine;

public sealed class TabletopLayoutTests
{
    private sealed class Scope : IDisposable
    {
        public TabletopLayout Layout { get; } = TabletopPreviewMenu.CreateHierarchy();
        public void Dispose() => UnityEngine.Object.DestroyImmediate(Layout.gameObject);
    }

    [Test]
    public void Definition_ContainsEveryRoleExactlyOnce()
    {
        var specs = TabletopLayoutDefinition.Anchors;
        Assert.That(specs.Select(s => s.Role), Is.EquivalentTo(
            Enum.GetValues(typeof(TabletopAnchorRole)).Cast<TabletopAnchorRole>()));
        Assert.That(specs.Count, Is.EqualTo(15));
    }

    [Test]
    public void Footprints_StayInsidePlaymatAndDoNotOverlapDuringGameplay()
    {
        var specs = TabletopLayoutDefinition.Anchors;
        foreach (var s in specs)
        {
            Assert.That(s.Footprint.x, Is.GreaterThan(0));
            Assert.That(s.Footprint.y, Is.GreaterThan(0));
            Assert.That(Mathf.Abs(s.Position.x) + s.Footprint.x / 2,
                Is.LessThanOrEqualTo(TabletopLayoutDefinition.MatWidth / 2), s.Role.ToString());
            Assert.That(Mathf.Abs(s.Position.z) + s.Footprint.y / 2,
                Is.LessThanOrEqualTo(TabletopLayoutDefinition.MatDepth / 2), s.Role.ToString());
        }
        var gameplay = specs.Where(s => s.Role != TabletopAnchorRole.Binder).ToArray();
        for (int i = 0; i < gameplay.Length; i++)
        for (int j = i + 1; j < gameplay.Length; j++)
        {
            var a = gameplay[i];
            var b = gameplay[j];
            bool overlap = Mathf.Abs(a.Position.x - b.Position.x) <
                (a.Footprint.x + b.Footprint.x) / 2 &&
                Mathf.Abs(a.Position.z - b.Position.z) <
                (a.Footprint.y + b.Footprint.y) / 2;
            Assert.That(overlap, Is.False, a.Role + " overlaps " + b.Role);
        }
    }

    [Test]
    public void SeatRoles_AreMirroredAndEqualInSize()
    {
        var specs = TabletopLayoutDefinition.Anchors;
        for (int i = 0; i < 6; i++)
        {
            var one = specs[i];
            var two = specs[i + 6];
            Assert.That(two.Position.x, Is.EqualTo(-one.Position.x));
            Assert.That(two.Position.z, Is.EqualTo(-one.Position.z));
            Assert.That(two.Position.y, Is.EqualTo(one.Position.y));
            Assert.That(two.Footprint, Is.EqualTo(one.Footprint));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(one.Yaw, two.Yaw)), Is.EqualTo(180));
        }
    }

    [Test]
    public void Preview_ContainsStableUniqueAnchorsWithoutCollidersOrBinderObstruction()
    {
        using var scope = new Scope();
        var layout = scope.Layout;
        Assert.That(layout.IsConfigured, Is.True);
        var used = new HashSet<Transform>();
        foreach (var spec in TabletopLayoutDefinition.Anchors)
        {
            Assert.That(layout.TryGetAnchor(spec.Role, out var anchor), Is.True);
            Assert.That(used.Add(anchor), Is.True);
            Assert.That(Vector3.Distance(anchor.position, spec.Position), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(anchor.rotation, Quaternion.Euler(0, spec.Yaw, 0)),
                Is.LessThan(0.01f));
            Assert.That(anchor.GetComponent<Renderer>(), Is.Null);
        }
        Assert.That(layout.GetComponentsInChildren<Collider>(), Is.Empty);
        Assert.That(layout.transform.Find("Greybox Markings/Binder Footprint"), Is.Null);
        Assert.That(layout.GetComponentsInChildren<Camera>().Length, Is.EqualTo(1));
        Assert.That(layout.GetComponentsInChildren<PresentationLifecycleDriver>(), Is.Empty);
        Assert.That(layout.TryGetAnchor(default, out var missing), Is.False);
        Assert.That(missing, Is.Null);
    }

    [Test]
    public void Energy_UsesSeparatePhysicalFootprintsForBothSeats()
    {
        using var scope = new Scope();
        Assert.That(scope.Layout.TryGetAnchor(TabletopAnchorRole.SeatOneEnergy, out var one), Is.True);
        Assert.That(scope.Layout.TryGetAnchor(TabletopAnchorRole.SeatTwoEnergy, out var two), Is.True);
        Assert.That(one, Is.Not.SameAs(two));
        foreach (var s in TabletopLayoutDefinition.Anchors.Where(a =>
            a.Role == TabletopAnchorRole.SeatOneEnergy || a.Role == TabletopAnchorRole.SeatTwoEnergy))
        {
            Assert.That(s.Footprint.x, Is.GreaterThan(3 * TabletopLayoutDefinition.CardFootprint.x));
            Assert.That(s.Footprint.y, Is.GreaterThanOrEqualTo(TabletopLayoutDefinition.CardFootprint.y));
        }
    }

    private static void AssertVisible(Camera camera, Vector3 point)
    {
        Vector3 p = camera.WorldToViewportPoint(point);
        Assert.That(p.z, Is.GreaterThan(camera.nearClipPlane));
        Assert.That(p.x, Is.InRange(0.02f, 0.98f));
        Assert.That(p.y, Is.InRange(0.02f, 0.98f));
    }

    [TestCase(TabletopCameraPose.Home, 4f / 3f)]
    [TestCase(TabletopCameraPose.Home, 16f / 9f)]
    [TestCase(TabletopCameraPose.SeatOne, 4f / 3f)]
    [TestCase(TabletopCameraPose.SeatOne, 16f / 9f)]
    [TestCase(TabletopCameraPose.SeatTwo, 4f / 3f)]
    [TestCase(TabletopCameraPose.SeatTwo, 16f / 9f)]
    public void BoardCamera_FitsMatCorners(TabletopCameraPose pose, float aspect)
    {
        using var scope = new Scope();
        var layout = scope.Layout;
        Assert.That(layout.TryApplyCameraPose(pose), Is.True);
        var camera = layout.PresentationCamera;
        camera.aspect = aspect;
        foreach (float x in new[] { -1f, 1f })
        foreach (float z in new[] { -1f, 1f })
            AssertVisible(camera, new Vector3(x * TabletopLayoutDefinition.MatWidth / 2,
                TabletopLayoutDefinition.AnchorHeight, z * TabletopLayoutDefinition.MatDepth / 2));
    }

    [TestCase(4f / 3f)]
    [TestCase(16f / 9f)]
    public void BinderCamera_FitsEntireOverlay(float aspect)
    {
        using var scope = new Scope();
        var layout = scope.Layout;
        Assert.That(layout.TryApplyCameraPose(TabletopCameraPose.Binder), Is.True);
        var camera = layout.PresentationCamera;
        camera.aspect = aspect;
        var s = TabletopLayoutDefinition.Anchors.Single(a => a.Role == TabletopAnchorRole.Binder);
        foreach (float x in new[] { -1f, 1f })
        foreach (float z in new[] { -1f, 1f })
            AssertVisible(camera, s.Position + new Vector3(x * s.Footprint.x / 2, 0, z * s.Footprint.y / 2));
    }

    [Test]
    public void PoseChange_PreservesPhysicalSeatAndRejectsUnknownPose()
    {
        using var scope = new Scope();
        var layout = scope.Layout;
        Assert.That(layout.TryGetAnchor(TabletopAnchorRole.SeatOneHand, out var one), Is.True);
        var position = one.position;
        Assert.That(layout.TryApplyCameraPose(TabletopCameraPose.SeatTwo), Is.True);
        Assert.That(layout.TryGetAnchor(TabletopAnchorRole.SeatOneHand, out var same), Is.True);
        Assert.That(same, Is.SameAs(one));
        Assert.That(same.position, Is.EqualTo(position));
        var cameraPosition = layout.PresentationCamera.transform.position;
        Assert.That(layout.TryApplyCameraPose((TabletopCameraPose)999), Is.False);
        Assert.That(layout.PresentationCamera.transform.position, Is.EqualTo(cameraPosition));
    }

    [Test]
    public void InvalidConfiguration_PreservesPreviouslyValidBindings()
    {
        using var scope = new Scope();
        var layout = scope.Layout;
        Assert.That(layout.TryGetAnchor(TabletopAnchorRole.SeatOneHand, out var one), Is.True);
        var duplicate = Enumerable.Repeat(new TabletopAnchorBinding(TabletopAnchorRole.SeatOneHand, one),
            TabletopLayoutDefinition.Anchors.Count).ToArray();
        Assert.That(layout.TryConfigure(duplicate, layout.PresentationCamera), Is.False);
        Assert.That(layout.TryConfigure(Array.Empty<TabletopAnchorBinding>(), layout.PresentationCamera), Is.False);
        Assert.That(layout.IsConfigured, Is.True);
        Assert.That(layout.TryGetAnchor(TabletopAnchorRole.SeatOneHand, out var same), Is.True);
        Assert.That(same, Is.SameAs(one));
    }

    [Test]
    public void DestroyedAnchor_InvalidatesLayoutAndPreventsPoseChanges()
    {
        using var scope = new Scope();
        var layout = scope.Layout;
        Assert.That(layout.TryGetAnchor(TabletopAnchorRole.Dice, out var dice), Is.True);
        UnityEngine.Object.DestroyImmediate(dice.gameObject);
        Assert.That(layout.IsConfigured, Is.False);
        Assert.That(layout.TryApplyCameraPose(TabletopCameraPose.Home), Is.False);
        Assert.That(layout.TryGetAnchor(TabletopAnchorRole.Combat, out var missing), Is.False);
        Assert.That(missing, Is.Null);
    }
}
#endif
