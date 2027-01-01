#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class PhysicalFighterStatusViewTests
{
    private sealed class Scope : IDisposable
    {
        public readonly GameObject HostObject = new GameObject("Status host");
        public readonly ReleaseMatchSceneHost Host;
        public readonly PresentationLifecycleDriver Driver;
        public readonly TabletopLayout Layout;
        public readonly PhysicalCardView Template;
        public readonly PhysicalEnergyBoardView Board;
        public readonly PhysicalFighterStatusView View;
        private readonly ReleaseMatchContent content;
        private readonly List<EffectData> definitions = new List<EffectData>();
        private int nextEffect = 10000;

        public Scope()
        {
            Host = HostObject.AddComponent<ReleaseMatchSceneHost>();
            Driver = HostObject.AddComponent<PresentationLifecycleDriver>();
            content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Layout = TabletopPreviewMenu.CreateHierarchy();
            Template = PhysicalCardPreviewMenu.CreateHierarchy();
            Board = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            Assert.That(content, Is.Not.Null);
            Assert.That(Board.TryConfigure(Driver, Layout, Template), Is.True);
            Board.SetRenderPublicZones(true);
            View = Layout.gameObject.AddComponent<PhysicalFighterStatusView>();
        }

        public MatchController Controller => Host.OwnedSession.Session.Controller;
        public void Start()
            => Assert.That(Host.TryStartMatch(content, new ReleaseSceneLaunchOptions()), Is.True, Host.LastError);

        public PresentationFrame Capture()
        {
            var frame = Driver.RefreshNow();
            Assert.That(frame, Is.Not.Null);
            Assert.That(Board.ReconcileNow(), Is.True);
            Assert.That(View.RefreshNow(), Is.True);
            Assert.That(View.AppliedFrame, Is.SameAs(frame));
            return frame;
        }

        public PhysicalFighterStatus Read(int seat)
        {
            Assert.That(View.TryGetStatus(seat, out var status), Is.True);
            return status;
        }

        public Transform Anchor(TabletopAnchorRole role)
        {
            Assert.That(Layout.TryGetAnchor(role, out var anchor), Is.True);
            return anchor;
        }

        public EffectInstance ApplyEffect(PlayerState target, SpecialType special = SpecialType.None,
            FinisherType finisher = FinisherType.None)
        {
            var definition = ScriptableObject.CreateInstance<EffectData>();
            definitions.Add(definition);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var specialField = typeof(EffectData).GetField("specialType", flags);
            var finisherField = typeof(EffectData).GetField("finisherType", flags);
            Assert.That(specialField, Is.Not.Null);
            Assert.That(finisherField, Is.Not.Null);
            specialField.SetValue(definition, special);
            finisherField.SetValue(definition, finisher);
            var source = special != SpecialType.None ? target : Controller.Match.GetOpponent(target.PlayerId);
            var effect = new EffectInstance(nextEffect++, source.PlayerId, target.PlayerId,
                definition, Controller.TurnNumber, Controller.RoundNumber);
            Assert.That(target.Effects.TryApplyEffect(effect), Is.Not.EqualTo(EffectSlotChangeOutcome.Rejected));
            return effect;
        }

        public void Dispose()
        {
            if (View != null) View.ClearOwnedVisuals();
            if (Board != null) Board.ClearOwnedViews();
            if (Host != null) Host.TryStopMatch();
            Object.DestroyImmediate(HostObject);
            Object.DestroyImmediate(Layout.gameObject);
            Object.DestroyImmediate(Template.gameObject);
            foreach (var definition in definitions) Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void IdleDoesNotCreateStatusOrStartHost()
    {
        using var s = new Scope();
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.View.TryGetStatus(0, out _), Is.False);
        Assert.That(s.Anchor(TabletopAnchorRole.SeatOneFighter).Find("Public fighter status"), Is.Null);
    }

    [Test]
    public void BothSeatsUseExactPublicDurabilityAndTurnOwner()
    {
        using var s = new Scope();
        s.Start();
        var frame = s.Capture();
        var first = s.Read(0);
        var second = s.Read(1);
        Assert.That(first.PlayerId, Is.EqualTo(frame.Board.PlayerOne.PlayerId));
        Assert.That(second.PlayerId, Is.EqualTo(frame.Board.PlayerTwo.PlayerId));
        Assert.That(first.Durability, Is.EqualTo(frame.Board.PlayerOne.PublicState.Durability));
        Assert.That(second.Durability, Is.EqualTo(frame.Board.PlayerTwo.PublicState.Durability));
        Assert.That(first.MaxDurability, Is.EqualTo(frame.Board.PlayerOne.PublicState.MaxDurability));
        Assert.That(second.MaxDurability, Is.EqualTo(frame.Board.PlayerTwo.PublicState.MaxDurability));
        Assert.That(first.IsTurnOwner, Is.EqualTo(frame.Board.ActivePlayerId == first.PlayerId));
        Assert.That(second.IsTurnOwner, Is.EqualTo(frame.Board.ActivePlayerId == second.PlayerId));
        Assert.That(s.View.TryGetStatus(-1, out _), Is.False);
        Assert.That(s.View.TryGetStatus(2, out _), Is.False);
    }

    [Test]
    public void ActualDurabilityChangeUpdatesMeterWithoutReplacingRoot()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var root = s.Anchor(TabletopAnchorRole.SeatOneFighter).Find("Public fighter status");
        var fill = root.Find("Durability fill");
        var before = s.Read(0);
        float oldWidth = fill.localScale.x;
        Assert.That(s.Controller.PlayerOne.ResourceResolver.TryApplyDamage(3).Success, Is.True);
        s.Capture();
        var after = s.Read(0);
        Assert.That(after.Durability, Is.EqualTo(s.Controller.PlayerOne.Durability.CurrentDurability));
        Assert.That(after.Durability, Is.LessThan(before.Durability));
        Assert.That(fill.localScale.x, Is.LessThan(oldWidth));
        Assert.That(after.DurabilityFraction, Is.EqualTo((float)after.Durability / after.MaxDurability).Within(0.0001f));
        Assert.That(s.Anchor(TabletopAnchorRole.SeatOneFighter).Find("Public fighter status"), Is.SameAs(root));
        Assert.That(root.Find("Durability readout").GetComponent<TextMesh>().text, Is.EqualTo(after.DurabilityText));
    }

    [Test]
    public void PublicSpecialAndFinisherAppearOnlyAtTheirOwners()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        s.ApplyEffect(s.Controller.PlayerOne, special: SpecialType.Flow);
        s.ApplyEffect(s.Controller.PlayerOne, finisher: FinisherType.Rocked);
        s.Capture();
        var first = s.Read(0);
        var second = s.Read(1);
        Assert.That(first.ActiveSpecial, Is.EqualTo(SpecialType.Flow));
        Assert.That(first.ActiveFinisher, Is.EqualTo(FinisherType.Rocked));
        Assert.That(second.ActiveSpecial, Is.Null);
        Assert.That(second.ActiveFinisher, Is.Null);
        var root = s.Anchor(TabletopAnchorRole.SeatOneEffects).Find("Public effect status");
        Assert.That(root.Find("Active special").GetComponent<TextMesh>().text, Is.EqualTo("Special: Flow"));
        Assert.That(root.Find("Active finisher").GetComponent<TextMesh>().text, Is.EqualTo("Finisher: Rocked"));
        Assert.That(root.Find("Active special").gameObject.activeSelf, Is.True);
        Assert.That(root.Find("Active finisher").gameObject.activeSelf, Is.True);
    }

    [Test]
    public void ExpiredEffectDisappearsWithoutReplayingHistory()
    {
        using var s = new Scope();
        s.Start();
        var effect = s.ApplyEffect(s.Controller.PlayerTwo, finisher: FinisherType.Rocked);
        s.Capture();
        Assert.That(s.Read(1).ActiveFinisher, Is.EqualTo(FinisherType.Rocked));
        Assert.That(effect.TryExpire(), Is.True);
        s.Capture();
        Assert.That(s.Read(1).ActiveFinisher, Is.Null);
        var label = s.Anchor(TabletopAnchorRole.SeatTwoEffects).Find("Public effect status/Active finisher");
        Assert.That(label.GetComponent<TextMesh>().text, Is.Empty);
        Assert.That(label.gameObject.activeSelf, Is.False);
    }

    [Test]
    public void RepeatedCaptureIsPassiveAndHasNoPhysicsHitTargets()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var ticks = s.Host.FrameTickCount;
        var events = s.Controller.GameplayEventCount;
        var root = s.Anchor(TabletopAnchorRole.SeatOneFighter).Find("Public fighter status");
        Assert.That(s.View.RefreshNow(), Is.True);
        s.Capture();
        Assert.That(s.Anchor(TabletopAnchorRole.SeatOneFighter).Find("Public fighter status"), Is.SameAs(root));
        Assert.That(root.GetComponentsInChildren<Collider>(true).Any(c => c.enabled), Is.False);
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(ticks));
        Assert.That(s.Controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(s.Driver.OwnsInput, Is.False);
    }

    [Test]
    public void CameraCutRetainsSeatOwnershipAndReorientsText()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var first = s.Read(0).PlayerId;
        var second = s.Read(1).PlayerId;
        Assert.That(s.Layout.TryApplyCameraPose(TabletopCameraPose.SeatTwo), Is.True);
        s.Capture();
        var label = s.Anchor(TabletopAnchorRole.SeatOneFighter).Find("Public fighter status/Durability readout");
        Assert.That(Quaternion.Angle(label.rotation, s.Layout.PresentationCamera.transform.rotation), Is.LessThan(0.01f));
        Assert.That(s.Read(0).PlayerId, Is.EqualTo(first));
        Assert.That(s.Read(1).PlayerId, Is.EqualTo(second));
    }

    [Test]
    public void OptOutClearsOwnedStatusAndDoesNotRemoveOtherObjects()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var anchor = s.Anchor(TabletopAnchorRole.SeatOneFighter);
        var unrelated = new GameObject("Unrelated status visual");
        unrelated.transform.SetParent(anchor, false);
        s.View.SetRenderStatus(false);
        Assert.That(s.View.AppliedFrame, Is.Null);
        Assert.That(anchor.Find("Public fighter status"), Is.Null);
        Assert.That(anchor.Find("Unrelated status visual"), Is.SameAs(unrelated.transform));
        Assert.That(s.Host.HasSession, Is.True);
        s.View.SetRenderStatus(true);
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.TryGetStatus(0, out _), Is.True);
    }

    [Test]
    public void BoardOptOutAndNewGenerationCannotExposeStaleStatus()
    {
        using var s = new Scope();
        s.Start();
        var old = s.Capture();
        s.Board.SetRenderPublicZones(false);
        Assert.That(s.View.AppliedFrame, Is.Null);
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.TryGetStatus(0, out _), Is.False);
        s.Board.SetRenderPublicZones(true);
        s.Capture();
        Assert.That(s.Host.TryStopMatch(), Is.True, s.Host.LastError);
        Assert.That(s.View.RefreshNow(), Is.False);
        s.Start();
        var fresh = s.Capture();
        Assert.That(fresh.Generation, Is.Not.SameAs(old.Generation));
        Assert.That(s.Read(0).ActiveSpecial, Is.Null);
        Assert.That(s.Read(0).ActiveFinisher, Is.Null);
    }
}
#endif
