using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class VictoryResolverTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private AttackCardData attackDefinition;

    private CardZoneManager zones;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;
    private VictoryResolver resolver;

    private int nextInstanceId;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        zones = new CardZoneManager();

        playerOne = new PlayerState(
            4,
            fighterOne,
            zones,
            new System.Random(100));

        playerTwo = new PlayerState(
            9,
            fighterTwo,
            zones,
            new System.Random(200));

        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse,
            AIDifficulty.Medium,
            12345,
            database,
            fighterOne,
            fighterTwo);

        match = new MatchState(
            settings,
            playerOne,
            playerTwo);

        resolver = new VictoryResolver(match);

        nextInstanceId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        playerOne.Dispose();
        playerTwo.Dispose();

        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(attackDefinition);
    }

    private void ActivateMatch(
        int openingPlayerId = 4)
    {
        Assert.IsTrue(
            match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));
    }

    private ResourceTransactionResult DefeatPlayer(
        PlayerState player)
    {
        var result =
            player.ResourceResolver.TryApplyDamage(
                player.Durability.CurrentDurability);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.IsDefeated);

        return result;
    }

    private CardInstance RegisterCard(
        PlayerState player,
        CardZone zone)
    {
        var card = new CardInstance(
            nextInstanceId++,
            player.PlayerId,
            attackDefinition);

        zones.RegisterCard(card, zone);

        return card;
    }

    #region Constructor Tests

    [Test]
    public void Constructor_RejectsNullMatch()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new VictoryResolver(null));
    }

    [Test]
    public void Constructor_StoresAuthoritativeMatch()
    {
        Assert.AreSame(match, resolver.Match);
    }

    #endregion

    #region Match Context Tests

    [Test]
    public void Resolve_RejectsInactiveMatch()
    {
        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                default);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            result.Outcome);

        Assert.IsTrue(
            match.TryBeginInitialization());

        result =
            resolver.ResolveResourceVictory(
                playerTwo,
                default);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            result.Outcome);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Resolve_RejectsTerminalMatch(
        bool completed)
    {
        ActivateMatch();

        if (completed)
        {
            var defeat = DefeatPlayer(playerTwo);

            Assert.IsTrue(
                resolver.ResolveResourceVictory(
                    playerTwo,
                    defeat).Success);
        }
        else
        {
            Assert.IsTrue(match.TryAbortMatch());
        }

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                default);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void Resolve_WaitsForActiveResolution()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryBeginResolution());

        var defeat = DefeatPlayer(playerTwo);

        var blocked =
            resolver.ResolveResourceVictory(
                playerTwo,
                defeat);

        Assert.AreEqual(
            VictoryResolutionOutcome.ResolutionInProgress,
            blocked.Outcome);

        Assert.IsNull(match.Winner);
        Assert.IsTrue(match.IsActive);

        Assert.IsTrue(
            match.TryEndResolution());

        Assert.IsTrue(
            resolver.ResolveResourceVictory(
                playerTwo,
                defeat).Success);
    }

    #endregion

    #region Successful Victory Tests

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void Resolve_DurabilityDefeatRecordsCorrectWinner(
        int defeatedId,
        int winnerId)
    {
        ActivateMatch(winnerId);

        PlayerState defeated =
            match.GetPlayer(defeatedId);

        var transaction =
            DefeatPlayer(defeated);

        var result =
            resolver.ResolveResourceVictory(
                defeated,
                transaction);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            winnerId,
            result.WinnerId);

        Assert.AreEqual(
            defeatedId,
            result.LosingPlayerId);

        Assert.AreEqual(
            VictoryReason.DurabilityDepleted,
            result.Reason);

        Assert.AreEqual(
            MatchStatus.Completed,
            match.Status);

        Assert.AreEqual(
            winnerId,
            match.WinnerId);

        var duplicate =
            resolver.ResolveResourceVictory(
                defeated,
                transaction);

        Assert.IsFalse(duplicate.Success);
        Assert.AreEqual(winnerId, match.WinnerId);
    }

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void Resolve_DeckExhaustionRecordsCorrectReason(
        int defeatedId,
        int winnerId)
    {
        ActivateMatch(defeatedId);

        PlayerState defeated =
            match.GetPlayer(defeatedId);

        defeated.Durability.ApplyDamage(
            defeated.Durability.CurrentDurability - 5);

        var transaction =
            defeated.ResourceResolver
                .TryApplyDeckExhaustion();

        Assert.IsTrue(transaction.Success);
        Assert.IsTrue(transaction.IsDefeated);

        var result =
            resolver.ResolveResourceVictory(
                defeated,
                transaction);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            VictoryReason.DeckExhaustion,
            result.Reason);

        Assert.AreEqual(
            winnerId,
            match.WinnerId);

        Assert.AreEqual(
            VictoryReason.DeckExhaustion,
            match.VictoryReason);
    }

    [Test]
    public void Resolve_DoesNotRequireNormalHandCleanupAfterDefeat()
    {
        ActivateMatch();

        for (int i = 0; i < 8; i++)
        {
            RegisterCard(
                playerTwo,
                CardZone.Hand);
        }

        Assert.IsTrue(
            playerTwo.RequiresHandCleanup);

        var defeat = DefeatPlayer(playerTwo);

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                defeat);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(8, playerTwo.HandCount);
        Assert.IsTrue(match.IsTerminal);
    }

    #endregion

    #region Nonlethal Transactions Tests

    [Test]
    public void Resolve_NonlethalDamageDoesNotEndMatch()
    {
        ActivateMatch();

        var transaction =
            playerTwo.ResourceResolver.TryApplyDamage(5);

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
        Assert.IsNull(match.Winner);
    }

    [Test]
    public void Resolve_BiteDownPreventionDoesNotEndMatch()
    {
        ActivateMatch();

        var transaction =
            playerTwo.ResourceResolver.TryApplyDamage(
                playerTwo.Durability.CurrentDurability,
                authorizedBiteDown: true);

        Assert.IsTrue(
            transaction.DefeatPrevented);

        Assert.AreEqual(
            5,
            playerTwo.Durability.CurrentDurability);

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
    }

    [Test]
    public void Resolve_NonlethalExhaustionDoesNotEndMatch()
    {
        ActivateMatch();

        var transaction =
            playerTwo.ResourceResolver
                .TryApplyDeckExhaustion();

        Assert.IsTrue(transaction.Success);
        Assert.IsFalse(transaction.IsDefeated);

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsNull(match.Winner);
    }

    #endregion

    #region Evidence Validation Tests

    [Test]
    public void Resolve_RejectsUnsuccessfulTransaction()
    {
        ActivateMatch();

        var transaction =
            playerTwo.ResourceResolver.TryApplyDamage(-1);

        Assert.IsFalse(transaction.Success);

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);
    }

    [Test]
    public void Resolve_RejectsUnsupportedTransactionType()
    {
        ActivateMatch();

        var transaction =
            playerTwo.ResourceResolver
                .TryRestoreDurability(0);

        Assert.IsTrue(transaction.Success);

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);
    }

    [Test]
    public void Resolve_RejectsNullAffectedParticipant()
    {
        ActivateMatch();

        var transaction = DefeatPlayer(playerTwo);

        var result =
            resolver.ResolveResourceVictory(
                null,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);
    }

    [Test]
    public void Resolve_RejectsForeignParticipantWithSameId()
    {
        ActivateMatch();

        using var foreignPlayer = new PlayerState(
            playerTwo.PlayerId,
            fighterTwo,
            new CardZoneManager(),
            new System.Random(300));

        var transaction =
            DefeatPlayer(foreignPlayer);

        var result =
            resolver.ResolveResourceVictory(
                foreignPlayer,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);

        Assert.IsTrue(playerTwo.IsActive);
        Assert.IsTrue(match.IsActive);
    }

    [Test]
    public void Resolve_RejectsMismatchedTransactionOwner()
    {
        ActivateMatch();

        var transaction =
            DefeatPlayer(playerTwo);

        var result =
            resolver.ResolveResourceVictory(
                playerOne,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);
    }

    [Test]
    public void Resolve_RejectsPendingDefeat()
    {
        ActivateMatch();

        int durabilityBefore =
            playerTwo.Durability.CurrentDurability;

        playerTwo.Durability.ApplyDamage(
            durabilityBefore);

        Assert.IsTrue(
            playerTwo.Durability.IsDefeatPending);

        var evidence = new ResourceTransactionResult(
            true,
            ResourceTransactionType.Damage,
            playerTwo.PlayerId,
            0,
            0,
            durabilityBefore,
            0,
            false,
            true);

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                evidence);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);

        Assert.IsTrue(
            playerTwo.Durability.IsDefeatPending);

        Assert.IsTrue(match.IsActive);
    }

    [TestCase(0, 0, false)]
    [TestCase(10, 1, false)]
    [TestCase(10, 0, true)]
    public void Resolve_RejectsContradictoryDefeatEvidence(
        int durabilityBefore,
        int durabilityAfter,
        bool defeatPrevented)
    {
        ActivateMatch();

        DefeatPlayer(playerTwo);

        var evidence = new ResourceTransactionResult(
            true,
            ResourceTransactionType.Damage,
            playerTwo.PlayerId,
            0,
            0,
            durabilityBefore,
            durabilityAfter,
            defeatPrevented,
            true);

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                evidence);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);

        Assert.IsNull(match.Winner);
    }

    [Test]
    public void Resolve_RejectsDefeatEvidenceForActiveFighter()
    {
        ActivateMatch();

        var evidence = new ResourceTransactionResult(
            true,
            ResourceTransactionType.Damage,
            playerTwo.PlayerId,
            0,
            0,
            playerTwo.Durability.CurrentDurability,
            0,
            false,
            true);

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                evidence);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);

        Assert.IsTrue(playerTwo.IsActive);
    }

    #endregion

    #region Mandatory Resolution Cleanup Tests

    [TestCase(4, CardZone.CommittedAttack)]
    [TestCase(9, CardZone.CommittedAttack)]
    [TestCase(4, CardZone.Resolving)]
    [TestCase(9, CardZone.Resolving)]
    public void Resolve_RequiresUnresolvedCardsToBeCleared(
        int ownerId,
        CardZone zone)
    {
        ActivateMatch();

        var unresolved = RegisterCard(
            match.GetPlayer(ownerId),
            zone);

        var transaction =
            DefeatPlayer(playerTwo);

        var blocked =
            resolver.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.ResolutionCleanupRequired,
            blocked.Outcome);

        Assert.IsTrue(match.IsActive);
        Assert.IsNull(match.Winner);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolved.InstanceId,
                zone,
                CardZone.DiscardPile));

        var completed =
            resolver.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.IsTrue(completed.Success);
        Assert.AreEqual(4, match.WinnerId);
    }

    #endregion

    #region Participant State Protection Tests

    [TestCase(false)]
    [TestCase(true)]
    public void Resolve_RejectsUnavailableWinner(
        bool disposed)
    {
        ActivateMatch();

        var transaction =
            DefeatPlayer(playerTwo);

        if (disposed)
        {
            playerOne.Dispose();
        }
        else
        {
            playerOne.Durability.ApplyDamage(
                playerOne.Durability.CurrentDurability);
        }

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.StateRejected,
            result.Outcome);

        Assert.IsNull(match.Winner);
    }

    [Test]
    public void Resolve_RejectsDisposedDefeatedParticipant()
    {
        ActivateMatch();

        var transaction =
            DefeatPlayer(playerTwo);

        playerTwo.Dispose();

        var result =
            resolver.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.AreEqual(
            VictoryResolutionOutcome.StateRejected,
            result.Outcome);
    }

    #endregion
}