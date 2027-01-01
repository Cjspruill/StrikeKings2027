#if UNITY_EDITOR
using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class PhysicalCombatActionViewTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture input = new InputTestFixture();
        private GameObject root;
        public ReleaseMatchSceneHost Host { get; private set; }
        public PresentationLifecycleDriver Driver { get; private set; }
        public TabletopLayout Layout { get; private set; }
        public PhysicalCardView Template { get; private set; }
        public PhysicalEnergyBoardView View { get; private set; }
        public PhysicalHandInteractionView Interaction { get; private set; }
        public PhysicalCombatActionView Combat { get; private set; }
        private EnergyCardData energy;
        private AttackCardData flexibleAttack;
        public ReleaseMatchContent Content { get; private set; }
        public Keyboard Keyboard { get; private set; }
        public Mouse Mouse { get; private set; }
        private double now = 100d;

        public Scope(bool claim = true, bool optIn = true)
        {
            input.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(Content, Is.Not.Null);
                root = new GameObject("Private hand host");
                Host = root.AddComponent<ReleaseMatchSceneHost>();
                Driver = root.AddComponent<PresentationLifecycleDriver>();
                Layout = TabletopPreviewMenu.CreateHierarchy();
                Template = PhysicalCardPreviewMenu.CreateHierarchy();
                View = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
                Assert.That(View.TryConfigure(Driver, Layout, Template), Is.True);
                View.SetRenderPublicZones(true);
                View.SetRenderAuthorizedPrivateHand(optIn);
                Interaction = Layout.gameObject.AddComponent<PhysicalHandInteractionView>();
                Combat = Layout.gameObject.AddComponent<PhysicalCombatActionView>();
                energy = ScriptableObject.CreateInstance<EnergyCardData>();
                if (claim) Assert.That(Driver.TryClaimInput(), Is.True);
            }
            catch { Dispose(); throw; }
        }

        public void StartQuiet(bool pve = false)
        {
            // Same naturally quiet opening strategy as the verified Phase 12/13.2 fixtures.
            for (int seed = 0; seed < 128; seed++)
            {
                var options = new ReleaseSceneLaunchOptions(
                    pve ? MatchMode.PlayerVsAI : MatchMode.LocalPlayerVsPlayer,
                    pve ? MatchInputScheme.KeyboardMouse : MatchInputScheme.SharedKeyboardMouse,
                    pve ? AIDifficulty.Easy : AIDifficulty.None, seed,
                    "fighter_abraxas", "fighter_bones", 0, 12, 34);
                Assert.That(Host.TryStartMatch(Content, options), Is.True, Host.LastError);
                var controller = Host.OwnedSession.Session.Controller;
                var hand = controller.ActivePlayer.GetCardsInZone(CardZone.Hand);
                if ((!pve || ReferenceEquals(controller.ActivePlayer, controller.PlayerOne)) &&
                    !hand.Any(c => c.CardType == CardType.Special) &&
                    hand.Any(c => c.CardType == CardType.Energy) &&
                    hand.Any(c => c.CardType == CardType.Attack)) break;
                Assert.That(Host.TryStopMatch(), Is.True, Host.LastError);
            }
            Assert.That(Host.HasSession, Is.True);
            Assert.That(Host.TryBindPhysicalInput(Keyboard, Mouse, null, null), Is.True, Host.LastError);
        }

        public void Tick() => TickAt(now);

        public void TickAt(double time)
        {
            Assert.That(Host.AdvanceFrame(time), Is.True, Host.LastError);
            now = time + 0.03125d;
        }

        public void Capture()
        {
            Assert.That(Driver.RefreshNow(), Is.Not.Null);
            Assert.That(View.ReconcileNow(), Is.True);
        }

        public PresentationDecisionBinding Await()
        {
            for (int i = 0; i < 32 && Host.CurrentDecision == null; i++) Tick();
            Assert.That(Host.CurrentDecision, Is.Not.Null);
            Capture();
            return Driver.CurrentDecision;
        }

        public TabletopAnchorRole Role(PresentationDecisionBinding binding) =>
            Driver.CurrentFrame.Board.PlayerOne.PlayerId == binding.PlayerId
                ? TabletopAnchorRole.SeatOneHand : TabletopAnchorRole.SeatTwoHand;

        public TabletopCameraPose WrongPose(PresentationDecisionBinding binding) =>
            Role(binding) == TabletopAnchorRole.SeatOneHand ? TabletopCameraPose.SeatTwo : TabletopCameraPose.SeatOne;

        public PresentationDecisionBinding Reveal()
        {
            var binding = Await();
            Assert.That(binding, Is.Not.Null);
            if (Driver.RequiresReveal(binding))
                Assert.That(Driver.TryRevealPointer(binding, Mouse), Is.True);
            Assert.That(View.TryPrepareAuthorizedHandCamera(binding), Is.True);
            Assert.That(View.ReconcileNow(), Is.True);
            Assert.That(View.PrivateHandCurrent, Is.True);
            Assert.That(Interaction.RefreshNow(), Is.True);
            return binding;
        }

        public PhysicalHandCardInteraction Energy()
        {
            var first = Reveal();
            var draw = Driver.RevealedDecision(first).Actions.Single(a => a.Type == GameCommandType.BeginDraw);
            Assert.That(Driver.TrySelectPointerAction(first, draw.Index, Mouse), Is.True);
            Assert.That(Driver.TryQueuePointerConfirmation(first, Mouse), Is.True);
            Tick();
            Capture(); // normal no-decision gap
            var second = Reveal();
            Assert.That(Host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
            var action = Driver.RevealedDecision(second).Actions.First(a => a.Type == GameCommandType.PlaceEnergy);
            var id = new PresentationCardIdentity(second.Lifetime.MatchId.Value, action.CardInstanceId.Value);
            Assert.That(Interaction.TryGetCardInteraction(id, out var token), Is.True);
            return token;
        }

        public int RegisterFlexibleAttack()
        {
            // Fixture-owned temporary card only. Never change release assets.
            flexibleAttack = ScriptableObject.CreateInstance<AttackCardData>();
            var definition = new SerializedObject(flexibleAttack);
            definition.FindProperty("cardId").stringValue = "test_canonical_flexible";
            definition.FindProperty("displayName").stringValue = "Flexible Test Attack";
            definition.FindProperty("energyCost").intValue = 0;
            definition.FindProperty("eligibleTiers").intValue = (int)(
                AttackTier.Tier1 | AttackTier.Tier2 | AttackTier.Tier3);
            definition.FindProperty("accuracy").intValue = 0;
            definition.FindProperty("damage").intValue = 1;
            definition.FindProperty("finisherType").intValue = (int)FinisherType.None;
            definition.ApplyModifiedPropertiesWithoutUndo();
            var controller = Host.OwnedSession.Session.Controller;
            int id = int.MaxValue - 200;
            controller.ZoneManager.RegisterCard(new CardInstance(id,
                controller.ActivePlayer.PlayerId, flexibleAttack), CardZone.Hand);
            return id;
        }

        public PresentationDecisionBinding Attack()
        {
            // Fixture-only resources. No production card composer can do this.
            // Use an actual owned energy-zone card, just as the board projection fixtures.
            var controller = Host.OwnedSession.Session.Controller;
            for (int i = 0; i < 5; i++)
                controller.ZoneManager.RegisterCard(new CardInstance(int.MaxValue - 100 + i,
                    controller.ActivePlayer.PlayerId, energy), CardZone.Energy);
            var first = Reveal();
            var draw = Driver.RevealedDecision(first).Actions.Single(a => a.Type == GameCommandType.BeginDraw);
            Assert.That(Driver.TrySelectPointerAction(first, draw.Index, Mouse), Is.True);
            Assert.That(Driver.TryQueuePointerConfirmation(first, Mouse), Is.True);
            Tick();
            Capture();
            var second = Reveal();
            Assert.That(Host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
            var complete = Driver.RevealedDecision(second).Actions.Single(a =>
                a.Type.ToString().StartsWith("CompleteEnergy", StringComparison.Ordinal));
            Assert.That(Driver.TrySelectPointerAction(second, complete.Index, Mouse), Is.True);
            Assert.That(Driver.TryQueuePointerConfirmation(second, Mouse), Is.True);
            Tick();
            Capture();
            // If a readiness/claim decision intervenes, use only its offered
            // dedicated control; no reaction choices are invented.
            for (int i = 0; i < 12; i++)
            {
                var binding = Await();
                if (Driver.RequiresReveal(binding))
                    Assert.That(Driver.TryRevealPointer(binding, Mouse), Is.True);
                var controls = Driver.ReactionControls(binding);
                var readiness = controls.Contains(GameCommandType.ConfirmReactionReadiness);
                var decline = controls.Contains(GameCommandType.DeclineReaction);
                if (!readiness && !decline)
                {
                    binding = Reveal();
                    Assert.That(Combat.RefreshNow(), Is.True, "Expected actual host attack candidates");
                    return binding;
                }
                Assert.That(Driver.TryQueuePointerReaction(binding, readiness ?
                    GameCommandType.ConfirmReactionReadiness : GameCommandType.DeclineReaction, Mouse), Is.True);
                Tick();
                Capture();
            }
            Assert.Fail("Attack decision not reached.");
            return null;
        }

        public PhysicalHandCardInteraction Token(PresentationDecisionBinding binding, int instanceId)
        {
            Assert.That(Interaction.TryGetCardInteraction(new PresentationCardIdentity(
                binding.Lifetime.MatchId.Value, instanceId), out var token), Is.True);
            return token;
        }

        public ReleaseSceneActionView Compose(PresentationDecisionBinding decision)
        {
            var offer = Driver.RevealedDecision(decision).Actions
                .Where(a => a.Type == GameCommandType.DeclareAttackSequence)
                .OrderByDescending(a => a.AttackSelections.Count).First();
            foreach (var selection in offer.AttackSelections.Reverse())
                Assert.That(Interaction.TryClick(Token(decision, selection.CardInstanceId), Mouse), Is.True);
            Assert.That(Combat.SelectionChronology, Is.EqualTo(offer.AttackSelections.Reverse()
                .Select(s => s.CardInstanceId)));
            return Driver.RevealedDecision(decision).Actions.Single(a => a.Index == Combat.CanonicalActionIndex);
        }

        public PhysicalCardView Card(PhysicalHandCardInteraction token)
        {
            Assert.That(View.TryGetPrivateHandCard(token.Identity, out var card), Is.True);
            return card;
        }

        public PhysicalHandCardInteraction RefreshToken(PhysicalHandCardInteraction token)
        {
            Assert.That(Interaction.TryGetCardInteraction(token.Identity, out var updated), Is.True);
            return updated;
        }

        public PhysicalCardView FirstPrivate(PresentationDecisionBinding binding)
        {
            var decision = Driver.RevealedDecision(binding);
            Assert.That(decision, Is.Not.Null);
            var source = decision.OwnHand.First();
            var identity = new PresentationCardIdentity(Driver.CurrentFrame.Board.MatchId, source.InstanceId);
            Assert.That(View.TryGetPrivateHandCard(identity, out var card), Is.True);
            return card;
        }

        public void AssertBacks(TabletopAnchorRole role)
        {
            Assert.That(View.TryGetPublicZoneCount(role, out var count), Is.True);
            for (int i = 0; i < count; i++)
            {
                Assert.That(View.TryGetPublicZoneCard(role, i, out var card), Is.True);
                Assert.That(card.Face, Is.EqualTo(PhysicalCardFace.Concealed));
                Assert.That(card.RuntimeIdentity(card.CurrentBinding), Is.Null);
                Assert.That(card.DisplayName(card.CurrentBinding), Is.Null);
            }
        }

        public void Dispose()
        {
            try
            {
                if (View != null) View.ClearOwnedViews();
                if (Host != null) Host.TryStopMatch();
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                if (Layout != null) UnityEngine.Object.DestroyImmediate(Layout.gameObject);
                if (Template != null) UnityEngine.Object.DestroyImmediate(Template.gameObject);
                if (energy != null) UnityEngine.Object.DestroyImmediate(energy);
                if (flexibleAttack != null) UnityEngine.Object.DestroyImmediate(flexibleAttack);
            }
            finally { input.TearDown(); }
        }
    }



    [Test]
    public void BeforeReveal_CombatHasNoBindingOrChoices()
    {
        using var s = new Scope();
        s.StartQuiet();
        s.Await();
        Assert.That(s.Combat.RefreshNow(), Is.False);
        Assert.That(s.Combat.CurrentBinding, Is.Null);
        Assert.That(s.Combat.MatchingActionIndices, Is.Empty);
    }

    [Test]
    public void NonAttackEnergySelectionUnaffected()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        Assert.That(s.Combat.RefreshNow(), Is.False);
        Assert.That(s.Combat.CurrentBinding, Is.Null);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.True);
        Assert.That(s.Driver.IsSelectionReady(token.Decision), Is.True);
        Assert.That(s.Layout.TryGetAnchor(s.Role(token.Decision), out var handAnchor), Is.True);
        Assert.That(s.Card(token).transform.parent, Is.SameAs(handAnchor));
    }

    [Test]
    public void OrderedAttackPreviewMovesOriginalCardsAndDoesNotStage()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        var before = s.Driver.RevealedDecision(decision).OwnHand.ToDictionary(c => c.InstanceId,
            c => s.Card(s.Token(decision, c.InstanceId)));
        var count = s.Host.FrameInputDispatchCount;
        var offer = s.Compose(decision);
        var expected = offer.AttackSelections.Select(a => a.CardInstanceId).ToArray();
        Assert.That(s.Combat.OrderedCardIds, Is.EqualTo(expected));
        Assert.That(s.Combat.CompleteActionIndices, Does.Contain(offer.Index));
        Assert.That(s.Combat.TryGetMatchingOffer(s.Combat.CurrentBinding, offer.Index, out var exact), Is.True);
        Assert.That(exact.AttackSelections.Select(a => a.AssignedTier),
            Is.EqualTo(offer.AttackSelections.Select(a => a.AssignedTier)));
        Assert.That(s.Layout.TryGetAnchor(TabletopAnchorRole.Combat, out var anchor), Is.True);
        foreach (int id in expected)
        {
            var card = s.Card(s.Token(decision, id));
            Assert.That(card, Is.SameAs(before[id]));
            Assert.That(card.transform.parent, Is.SameAs(anchor));
        }
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
        Assert.That(s.Combat.CanConfirm, Is.True);
        Assert.That(s.Combat.CompleteActionIndices, Is.EqualTo(new[] { offer.Index }));
        for (int i = 1; i < offer.AttackSelections.Count; i++)
            Assert.That((int)offer.AttackSelections[i].AssignedTier,
                Is.GreaterThanOrEqualTo((int)offer.AttackSelections[i-1].AssignedTier));
    }

    [Test]
    public void OneConfirm_OnlyHostTickSubmits()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        s.Compose(decision);
        var binding = s.Combat.CurrentBinding;
        var count = s.Host.FrameInputDispatchCount;
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);
        Assert.That(s.Combat.CanConfirm, Is.True);
        Assert.That(s.Combat.TryConfirm(binding, s.Mouse), Is.True);
        Assert.That(s.Driver.IsSubmissionQueued(decision), Is.True);
        Assert.That(s.Combat.TryUndo(binding, s.Mouse), Is.False);
        Assert.That(s.Combat.TryConfirm(binding, s.Mouse), Is.False);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
        s.Tick();
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count + 1));
        Assert.That(s.Combat.TryConfirm(binding, s.Mouse), Is.False);
    }

    [Test]
    public void CancelRestoresHandAndClearsStaging()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        var offer = s.Compose(decision);
        var binding = s.Combat.CurrentBinding;
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);
        Assert.That(s.Combat.TryCancel(binding, s.Mouse), Is.True);
        Assert.That(s.Combat.OrderedCardIds, Is.Empty);
        Assert.That(s.Driver.IsSelectionReady(decision), Is.False);
        Assert.That(s.Layout.TryGetAnchor(s.Role(decision), out var handAnchor), Is.True);
        foreach (var selection in offer.AttackSelections)
            Assert.That(s.Card(s.Token(decision, selection.CardInstanceId)).transform.parent, Is.SameAs(handAnchor));
    }

    [Test]
    public void ExternalStageCannotRebuildDraftOrBypassPhysicalConfirmation()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        var offer = s.Driver.RevealedDecision(decision).Actions.First(a =>
            a.Type == GameCommandType.DeclareAttackSequence);
        var first = s.Token(decision, offer.AttackSelections[0].CardInstanceId);
        Assert.That(s.Interaction.TryStageAction(first, offer.Index, s.Mouse), Is.False);
        // Simulate staging by the separate legacy input interface.
        Assert.That(s.Driver.TrySelectPointerAction(decision, offer.Index, s.Mouse), Is.True);
        Assert.That(s.Combat.RefreshNow(), Is.True);
        Assert.That(s.Combat.OrderedCardIds, Is.Empty);
        Assert.That(s.Combat.CanConfirm, Is.False);
        Assert.That(s.Interaction.TryConfirmSelection(decision, s.Mouse), Is.False);
        Assert.That(s.Combat.TryConfirm(s.Combat.CurrentBinding, s.Mouse), Is.False);
        var old = s.Combat.CurrentBinding;
        // Test the explicit owner boundary in Edit Mode; OnDisable uses
        // the same cleanup when Unity dispatches the lifecycle message.
        s.Combat.SetPresentationEnabled(false);
        Assert.That(s.Combat.enabled, Is.False);
        Assert.That(s.Combat.CurrentBinding, Is.Null);
        Assert.That(s.Layout.TryGetAnchor(s.Role(decision), out var anchor), Is.True);
        Assert.That(s.Card(first).transform.parent, Is.SameAs(anchor));
        // Disabling a presentation-only component does not mutate host staging.
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.EqualTo(offer.Index));
        s.Combat.SetPresentationEnabled(true);
        Assert.That(s.Combat.enabled, Is.True);
        Assert.That(s.Combat.RefreshNow(), Is.True);
        Assert.That(s.Combat.TryCancel(old, s.Mouse), Is.False);
        Assert.That(s.Combat.OrderedCardIds, Is.Empty);
        Assert.That(s.Combat.TryCancel(s.Combat.CurrentBinding, s.Mouse), Is.True);
    }

    [Test]
    public void DisablingHandAlsoRetiresCombatAndRestoresPhysicalCards()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        var offer = s.Compose(decision);
        var oldCombat = s.Combat.CurrentBinding;
        var token = s.Token(decision, offer.AttackSelections[0].CardInstanceId);
        var card = s.Card(token);
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);
        Assert.That(s.Layout.TryGetAnchor(TabletopAnchorRole.Combat, out var combatAnchor), Is.True);
        Assert.That(card.transform.parent, Is.SameAs(combatAnchor));

        s.Interaction.SetPresentationEnabled(false);
        Assert.That(s.Interaction.CurrentDecision, Is.Null);
        Assert.That(s.Combat.CurrentBinding, Is.Null);
        Assert.That(s.Layout.TryGetAnchor(s.Role(decision), out var handAnchor), Is.True);
        Assert.That(card.transform.parent, Is.SameAs(handAnchor));
        Assert.That(card.HandHitTargetEnabled, Is.False);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.False);
        Assert.That(s.Combat.TryCancel(oldCombat, s.Mouse), Is.False);
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);

        s.Interaction.SetPresentationEnabled(true);
        Assert.That(s.Interaction.RefreshNow(), Is.True);
        Assert.That(s.Combat.RefreshNow(), Is.True);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.False);
        Assert.That(s.Combat.TryCancel(oldCombat, s.Mouse), Is.False);
        Assert.That(s.Combat.OrderedCardIds, Is.Empty);
        Assert.That(s.Combat.CanConfirm, Is.False);
        Assert.That(s.Combat.ReservedEnergy, Is.Zero);
        Assert.That(s.Combat.RunningEnergy, Is.EqualTo(s.Combat.PlacedEnergy));
    }

    [Test]
    public void PreviewReservesExactPrintedBudgetWithoutSpendingOrCommitting()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        var source = s.Driver.RevealedDecision(decision);
        var owner = s.Host.OwnedSession.Session.Controller.ActivePlayer;
        int energy = owner.Energy.AvailableEnergy;
        int hand = owner.HandCount;
        var offer = s.Compose(decision);
        var costs = offer.AttackSelections.Select(a =>
            source.OwnHand.Single(c => c.InstanceId == a.CardInstanceId).PrintedEnergyCost.Value).ToArray();
        long required = AttackSequenceEnergyEvaluator.Evaluate(costs, energy).RequiredEnergy;
        Assert.That(s.Combat.PlacedEnergy, Is.EqualTo(energy));
        Assert.That(s.Combat.ReservedEnergy, Is.EqualTo(required));
        Assert.That(s.Combat.RunningEnergy, Is.EqualTo(energy - required));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);
        var first = s.Combat.SelectionChronology[0];
        Assert.That(s.Interaction.TryClick(s.Token(decision, first), s.Mouse), Is.True);
        Assert.That(s.Combat.SelectionChronology, Has.No.Member(first));
        Assert.That(s.Combat.SelectionChronology.Count, Is.EqualTo(offer.AttackSelections.Count-1));
        Assert.That(s.Combat.ReservedEnergy, Is.EqualTo(required - costs[Array.IndexOf(
            offer.AttackSelections.Select(a => a.CardInstanceId).ToArray(), first)]));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(owner.HandCount, Is.EqualTo(hand));
    }

    [Test]
    public void SceneProjectionAndBridgeKeepCanonicalAuthorityIndices()
    {
        using var s = new Scope();
        s.StartQuiet();
        int id = s.RegisterFlexibleAttack();
        var decision = s.Attack();
        var source = s.Driver.RevealedDecision(decision);
        var controller = s.Host.OwnedSession.Session.Controller;
        Assert.That(controller.ParticipantCommands.TryGetDecisionSnapshot(decision.PlayerId,
            out var raw), Is.True);

        var singles = raw.LegalActions.Commands.Select((command, index) => new { command, index })
            .Where(x => x.command.Type == GameCommandType.DeclareAttackSequence &&
                x.command.AttackSequence.Count == 1 &&
                x.command.AttackSequence.Selections[0].CardInstanceId == id).ToArray();
        Assert.That(singles.Length, Is.EqualTo(3));
        int valid = singles.Single(x => x.command.AttackSequence.Selections[0].AssignedTier ==
            AttackTier.Tier1).index;
        int rejected = singles.Single(x => x.command.AttackSequence.Selections[0].AssignedTier ==
            AttackTier.Tier3).index;
        Assert.That(source.Actions.Where(a => a.Type == GameCommandType.DeclareAttackSequence &&
            a.AttackSelections.Count == 1 && a.AttackSelections[0].CardInstanceId == id)
            .Select(a => a.Index), Is.EqualTo(new[] { valid }));
        Assert.That(source.AttackComposition.Resolve(new[] { id }).ActionIndex, Is.EqualTo(valid));
        Assert.That(s.Host.TrySelectAction(source, rejected), Is.False);
        Assert.That(s.Host.CurrentDecision, Is.SameAs(source));
        Assert.That(s.Interaction.TryClick(s.Token(decision, id), s.Mouse), Is.True);
        Assert.That(s.Combat.CanonicalActionIndex, Is.EqualTo(valid));
        Assert.That(s.Combat.CanConfirm, Is.True);
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void CoverAndForeignPointerRejectDraftEdits()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        s.Compose(decision);
        var old = s.Combat.CurrentBinding;
        var other = InputSystem.AddDevice<Mouse>();
        Assert.That(s.Combat.TryConfirm(old, other), Is.False);
        Assert.That(s.Combat.TryUndo(old, other), Is.False);
        s.View.SetPrivateHandCovered(true);
        Assert.That(s.Combat.CurrentBinding, Is.Null);
        Assert.That(s.Combat.OrderedCardIds, Is.Empty);
        Assert.That(s.Combat.TryConfirm(old, s.Mouse), Is.False);
        Assert.That(s.Combat.RefreshNow(), Is.False);
        Assert.That(s.Layout.TryGetAnchor(TabletopAnchorRole.Combat, out var combatAnchor), Is.True);
        Assert.That(combatAnchor.GetComponentsInChildren<PhysicalCardView>(true), Is.Empty);
    }
    [Test]
    public void LiveTurnClock_WaitsForPassControlAndResumesWithoutReset()
    {
        using var s = new Scope();
        s.StartQuiet();
        Assert.That(s.Host.CurrentTurnClock, Is.Null);
        var covered = s.Await();
        Assert.That(s.Driver.RequiresReveal(covered), Is.True);
        var initial = s.Host.CurrentTurnClock.Value;
        Assert.That(initial.State, Is.EqualTo(TurnClockState.Paused));
        Assert.That(initial.PauseReasons, Is.EqualTo(TurnClockPauseReason.PassControl));
        Assert.That(initial.RemainingSeconds, Is.EqualTo(60d));

        s.TickAt(400d);
        s.Capture();
        Assert.That(s.Host.CurrentTurnClock.Value.RemainingSeconds, Is.EqualTo(60d));
        covered = s.Driver.CurrentDecision;
        Assert.That(s.Driver.TryRevealPointer(covered, s.Mouse), Is.True);
        Assert.That(s.Host.CurrentTurnClock.Value.State, Is.EqualTo(TurnClockState.Running));
        s.TickAt(410d);
        s.Capture();
        Assert.That(s.Host.CurrentTurnClock.Value.RemainingSeconds, Is.EqualTo(50d));
        var retained = s.Host.CurrentDecision;

        // Screen invalidation clears the reveal and exact displayed view.
        s.Host.ClearDecisionPresentation();
        Assert.That(s.Host.TryAcknowledgePassControl(retained), Is.False);
        Assert.That(s.Host.CurrentTurnClock.Value.State, Is.EqualTo(TurnClockState.Paused));
        s.TickAt(800d);
        s.Capture();
        Assert.That(s.Host.CurrentTurnClock.Value.RemainingSeconds, Is.EqualTo(50d));
        Assert.That(s.Driver.RequiresReveal(s.Driver.CurrentDecision), Is.True);
        Assert.That(s.Driver.TryRevealPointer(s.Driver.CurrentDecision, s.Mouse), Is.True);
        s.TickAt(805d);
        Assert.That(s.Host.CurrentTurnClock.Value.RemainingSeconds, Is.EqualTo(45d));
        Assert.That(initial.RemainingSeconds, Is.EqualTo(60d)); // immutable observation
    }

    [Test]
    public void LiveTurnClock_PveStartsRunningWithoutPassControl()
    {
        using var s = new Scope();
        s.StartQuiet(pve: true);
        var decision = s.Await();
        Assert.That(s.Host.RequiresPassControl, Is.False);
        Assert.That(s.Driver.RequiresReveal(decision), Is.False);
        Assert.That(s.Host.CurrentTurnClock.Value.State, Is.EqualTo(TurnClockState.Running));
        Assert.That(s.Host.CurrentTurnClock.Value.RemainingSeconds, Is.EqualTo(60d));
        s.TickAt(120d);
        Assert.That(s.Host.CurrentTurnClock.Value.RemainingSeconds, Is.EqualTo(40d));
        s.TickAt(160d);
        Assert.That(s.Host.CurrentTurnClock.Value.HasExpired, Is.True);
        Assert.That(s.Host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LiveTurnClock_ExpirationRetiresPhysicalDraftAndQueuedConfirmation(bool queue)
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        var offer = s.Compose(decision);
        var old = s.Combat.CurrentBinding;
        var token = s.Token(decision, offer.AttackSelections[0].CardInstanceId);
        var card = s.Card(token);
        var controller = s.Host.OwnedSession.Session.Controller;
        var owner = controller.ActivePlayer;
        int energy = owner.Energy.AvailableEnergy;
        int handCount = owner.HandCount;
        Assert.That(s.Layout.TryGetAnchor(TabletopAnchorRole.Combat, out var combatAnchor), Is.True);
        Assert.That(card.transform.parent, Is.SameAs(combatAnchor));
        Assert.That(s.Combat.CanConfirm, Is.True);
        if (queue)
            Assert.That(s.Combat.TryConfirm(old, s.Mouse), Is.True);

        var clock = s.Host.CurrentTurnClock.Value;
        Assert.That(clock.State, Is.EqualTo(TurnClockState.Running));
        long dispatches = s.Host.FrameInputDispatchCount;
        long ticks = s.Host.FrameTickCount;
        s.TickAt(clock.CapturedAtSeconds.Value + clock.RemainingSeconds);
        Assert.That(s.Host.CurrentTurnClock.Value.HasExpired, Is.True);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(dispatches));
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(ticks + 1));
        if (queue) Assert.That(s.Host.LastInputOutcome, Is.EqualTo("TurnExpired"));
        Assert.That(s.Host.Phase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(owner.HandCount, Is.EqualTo(handCount));
        foreach (var selected in offer.AttackSelections)
            Assert.That(controller.ZoneManager.GetZone(selected.CardInstanceId), Is.EqualTo(CardZone.Hand));

        s.Capture();
        s.Interaction.RefreshNow();
        Assert.That(s.Combat.RefreshNow(), Is.False);
        Assert.That(s.Driver.CurrentDecision, Is.Null);
        Assert.That(s.Combat.CurrentBinding, Is.Null);
        Assert.That(s.Combat.OrderedCardIds, Is.Empty);
        Assert.That(s.Combat.ReservedEnergy, Is.Zero);
        Assert.That(s.Combat.CanConfirm, Is.False);
        Assert.That(s.Combat.TryConfirm(old, s.Mouse), Is.False);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.False);
        Assert.That(combatAnchor.GetComponentsInChildren<PhysicalCardView>(true), Is.Empty);
    }

}
#endif
