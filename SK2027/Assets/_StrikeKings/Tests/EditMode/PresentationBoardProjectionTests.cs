using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class PresentationBoardProjectionTests
{
    private GameObject root;
    private ReleaseMatchSceneHost host;
    private EnergyCardData energyDefinition;

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("Presentation board projection test");
        host = root.AddComponent<ReleaseMatchSceneHost>();
        energyDefinition = ScriptableObject.CreateInstance<EnergyCardData>();
    }

    [TearDown]
    public void TearDown()
    {
        if (host != null) host.TryStopMatch();
        UnityEngine.Object.DestroyImmediate(root);
        UnityEngine.Object.DestroyImmediate(energyDefinition);
    }

    private void StartMatch()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
            "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
        Assert.That(content, Is.Not.Null);
        Assert.That(host.TryStartMatch(content, new ReleaseSceneLaunchOptions()), Is.True, host.LastError);
    }

    private MatchController Controller => host.OwnedSession.Session.Controller;

    private PresentationBoardSnapshot Capture()
        => PresentationBoardSnapshot.FromPublicState(ReleaseSceneBoardSnapshot.Capture(host));

    // Synthetic fixture inputs only; production projection never registers or moves cards.
    private CardInstance RegisterEnergy(PlayerState owner, int id)
    {
        var card = new CardInstance(id, owner.PlayerId, energyDefinition);
        Controller.ZoneManager.RegisterCard(card, CardZone.Energy);
        return card;
    }

    [Test]
    public void NoSession_HasNoSnapshot()
    {
        Assert.That(Capture(), Is.Null);
        Assert.That(ReleaseSceneBoardSnapshot.Capture(null), Is.Null);
    }

    [Test]
    public void MatchMetadata_MatchesAuthoritativeHost()
    {
        StartMatch();
        var snapshot = Capture();
        Assert.That(snapshot.MatchId, Is.EqualTo(host.MatchId.Value));
        Assert.That(snapshot.Status, Is.EqualTo(host.Status));
        Assert.That(snapshot.Phase, Is.EqualTo(host.Phase));
        Assert.That(snapshot.TurnNumber, Is.EqualTo(host.TurnNumber));
        Assert.That(snapshot.RoundNumber, Is.EqualTo(host.RoundNumber));
        Assert.That(snapshot.ActivePlayerId, Is.EqualTo(Controller.ActivePlayer.PlayerId));
    }

    [Test]
    public void ParticipantStats_MatchPublicHostValues()
    {
        StartMatch();
        var snapshot = Capture();
        foreach (var seat in new[] { snapshot.PlayerOne, snapshot.PlayerTwo })
        {
            var state = seat.PublicState;
            var expected = Controller.Match.GetPlayer(seat.PlayerId);
            Assert.That(state.FighterId, Is.EqualTo(expected.Fighter.FighterId));
            Assert.That(state.FighterName, Is.EqualTo(expected.Fighter.Definition.DisplayName));
            Assert.That(state.Durability, Is.EqualTo(expected.Durability.CurrentDurability));
            Assert.That(state.MaxDurability, Is.EqualTo(expected.Durability.MaxDurability));
            Assert.That(state.HandCount, Is.EqualTo(expected.HandCount));
            Assert.That(state.DeckCount, Is.EqualTo(expected.DeckCount));
            Assert.That(state.DiscardCount, Is.EqualTo(expected.DiscardCount));
        }
    }

    [Test]
    public void InitialEnergy_UsesActualZoneCount()
    {
        StartMatch();
        var snapshot = Capture();
        Assert.That(snapshot.PlayerOne.AvailableEnergy, Is.EqualTo(Controller.PlayerOne.Energy.AvailableEnergy));
        Assert.That(snapshot.PlayerTwo.AvailableEnergy, Is.EqualTo(Controller.PlayerTwo.Energy.AvailableEnergy));
    }

    [Test]
    public void BothSeats_EnergyCardsHaveRealMatchScopedIdentities()
    {
        StartMatch();
        var first = RegisterEnergy(Controller.PlayerOne, int.MaxValue - 1);
        var second = RegisterEnergy(Controller.PlayerTwo, int.MaxValue);
        var snapshot = Capture();
        var a = snapshot.PlayerOne.EnergyCards.Single(c => c.Identity.InstanceId == first.InstanceId);
        var b = snapshot.PlayerTwo.EnergyCards.Single(c => c.Identity.InstanceId == second.InstanceId);
        Assert.That(a.Identity, Is.EqualTo(new PresentationCardIdentity(snapshot.MatchId, first.InstanceId)));
        Assert.That(b.Identity, Is.EqualTo(new PresentationCardIdentity(snapshot.MatchId, second.InstanceId)));
        Assert.That(a.OwnerId, Is.EqualTo(first.OwnerId));
        Assert.That(b.OwnerId, Is.EqualTo(second.OwnerId));
        Assert.That(a.Zone, Is.EqualTo(PresentationZone.Energy));
        Assert.That(b.Zone, Is.EqualTo(PresentationZone.Energy));
        Assert.That(a.CardId, Is.EqualTo(first.CardId));
    }

    [Test]
    public void SpendingEnergy_RemovesExactCardWithoutMutatingOldSnapshot()
    {
        StartMatch();
        var player = Controller.PlayerOne;
        var spent = RegisterEnergy(player, int.MaxValue);
        var retained = RegisterEnergy(player, int.MaxValue - 1);
        var before = Capture();
        Assert.That(Controller.ZoneManager.TryTransferCard(
            spent.InstanceId, CardZone.Energy, CardZone.DiscardPile), Is.True);
        var after = Capture();
        Assert.That(after.PlayerOne.AvailableEnergy, Is.EqualTo(before.PlayerOne.AvailableEnergy - 1));
        Assert.That(after.PlayerOne.PublicState.DiscardCount, Is.EqualTo(before.PlayerOne.PublicState.DiscardCount + 1));
        Assert.That(after.PlayerOne.EnergyCards.Any(c => c.Identity.InstanceId == spent.InstanceId), Is.False);
        Assert.That(after.PlayerOne.EnergyCards.Any(c => c.Identity.InstanceId == retained.InstanceId), Is.True);
        Assert.That(before.PlayerOne.EnergyCards.Any(c => c.Identity.InstanceId == spent.InstanceId), Is.True);
    }

    [Test]
    public void HiddenZones_AreNeverIncludedInEnergyProjection()
    {
        StartMatch();
        var snapshot = Capture();
        foreach (var seat in new[] { snapshot.PlayerOne, snapshot.PlayerTwo })
        {
            var player = Controller.Match.GetPlayer(seat.PlayerId);
            var hiddenIds = player.GetCardsInZone(CardZone.Hand)
                .Concat(player.GetCardsInZone(CardZone.DrawPile))
                .Concat(player.GetCardsInZone(CardZone.DiscardPile))
                .Select(card => card.InstanceId).ToArray();
            Assert.That(hiddenIds.Length, Is.GreaterThan(0));
            Assert.That(seat.EnergyCards.Any(c => hiddenIds.Contains(c.Identity.InstanceId)), Is.False);
        }
    }

    [Test]
    public void EnergyProjection_UsesStableIdentityOrder()
    {
        StartMatch();
        RegisterEnergy(Controller.PlayerOne, int.MaxValue);
        RegisterEnergy(Controller.PlayerOne, int.MaxValue - 1);
        var ids = Capture().PlayerOne.EnergyCards.Select(c => c.Identity.InstanceId).ToArray();
        Assert.That(ids, Is.EqualTo(ids.OrderBy(id => id).ToArray()));
    }

    [Test]
    public void EnergyCollections_AreReadOnly()
    {
        StartMatch();
        RegisterEnergy(Controller.PlayerOne, int.MaxValue);
        var snapshot = Capture();
        var cards = (IList<PresentationEnergyCard>)snapshot.PlayerOne.EnergyCards;
        Assert.That(cards.IsReadOnly, Is.True);
        Assert.Throws<NotSupportedException>(() => cards.Clear());
        var source = (IList<ReleaseSceneEnergyCard>)snapshot.PlayerOne.PublicState.EnergyCards;
        Assert.That(source.IsReadOnly, Is.True);
        Assert.Throws<NotSupportedException>(() => source.Clear());
    }

    [Test]
    public void Capture_DoesNotPublishGameplayEventsOrAdvanceMatch()
    {
        StartMatch();
        var events = Controller.GameplayEventCount;
        var phase = host.Phase;
        var turn = host.TurnNumber;
        for (int i = 0; i < 3; i++) Assert.That(Capture(), Is.Not.Null);
        Assert.That(Controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(host.Phase, Is.EqualTo(phase));
        Assert.That(host.TurnNumber, Is.EqualTo(turn));
    }

    [Test]
    public void FindParticipant_UsesActualPlayerIds()
    {
        StartMatch();
        var snapshot = Capture();
        Assert.That(snapshot.FindParticipant(snapshot.PlayerOne.PlayerId), Is.SameAs(snapshot.PlayerOne));
        Assert.That(snapshot.FindParticipant(snapshot.PlayerTwo.PlayerId), Is.SameAs(snapshot.PlayerTwo));
        Assert.That(snapshot.FindParticipant(-1), Is.Null);
    }

    [Test]
    public void StopAndRestart_IsolatesHistoricalEnergyIdentity()
    {
        StartMatch();
        RegisterEnergy(Controller.PlayerOne, int.MaxValue);
        var first = Capture();
        Assert.That(host.TryStopMatch(), Is.True, host.LastError);
        Assert.That(Capture(), Is.Null);
        StartMatch();
        RegisterEnergy(Controller.PlayerOne, int.MaxValue);
        var second = Capture();
        Assert.That(second.MatchId, Is.Not.EqualTo(first.MatchId));
        Assert.That(second.PlayerOne.EnergyCards.Single(c => c.Identity.InstanceId == int.MaxValue).Identity,
            Is.Not.EqualTo(first.PlayerOne.EnergyCards.Single(c => c.Identity.InstanceId == int.MaxValue).Identity));
    }
}
