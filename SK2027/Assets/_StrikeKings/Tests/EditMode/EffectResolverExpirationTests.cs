using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public sealed class EffectResolverExpirationTests
    : MatchFoundationIntegrationFixture
{
    private readonly List<EffectData> definitions =
        new List<EffectData>();

    private int nextActivationId = 1;

    [TearDown]
    public void DestroyEffectDefinitions()
    {
        foreach (EffectData definition in definitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        definitions.Clear();
    }

    private EffectInstance InstallEffect(
        MatchController controller,
        PlayerState source,
        PlayerState owner,
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None)
    {
        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        definitions.Add(definition);

        Assert.IsTrue(
            definition.IsValidDefinition);

        var instance = new EffectInstance(
            nextActivationId++,
            source.PlayerId,
            owner.PlayerId,
            definition,
            controller.TurnNumber,
            controller.RoundNumber);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            owner.Effects.TryApplyEffect(instance));

        return instance;
    }

    private static void AdvanceToAttack(
        MatchState match)
    {
        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));
    }

    private static void AdvanceToCleanup(
        MatchState match)
    {
        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Cleanup));
    }

    private static void AdvanceToEnd(
        MatchState match)
    {
        AdvanceToAttack(match);

        AdvanceToCleanup(match);

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));
    }

    private static void AdvanceToNextTurn(
        MatchState match)
    {
        PlayerState next =
            match.GetOpponent(
                match.ActivePlayer.PlayerId);

        AdvanceToEnd(match);

        int nextRound =
            ReferenceEquals(next, match.OpeningPlayer)
                ? match.RoundNumber + 1
                : match.RoundNumber;

        Assert.IsTrue(
            match.TryBeginNextTurn(
                next.PlayerId,
                match.TurnNumber + 1,
                nextRound));
    }

    private static int Expire(
        EffectResolver resolver,
        EffectExpirationBoundary boundary)
    {
        Assert.IsTrue(
            resolver.TryExpireBoundaryEffects(
                boundary,
                resolver.Match.ActivePlayerId,
                resolver.Match.TurnNumber,
                resolver.Match.RoundNumber,
                out EffectExpirationResult first,
                out EffectExpirationResult second));

        return first.ExpiredCount +
               second.ExpiredCount;
    }

    [Test]
    public void AttackPhaseEnd_ExpiresEligibleEffects()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState source = match.ActivePlayer;

        PlayerState owner =
            match.GetOpponent(source.PlayerId);

        EffectInstance finisher =
            InstallEffect(
                controller,
                source,
                owner,
                finisher: FinisherType.Stunned);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        AdvanceToNextTurn(match);

        AdvanceToAttack(match);

        EffectInstance special =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Flow);

        Assert.IsTrue(
            resolver.TryBindAttackPhaseEffects(
                owner.PlayerId,
                match.TurnNumber,
                match.RoundNumber));

        AdvanceToCleanup(match);

        Assert.AreEqual(
            2,
            Expire(
                resolver,
                EffectExpirationBoundary.AttackPhaseEnd));

        Assert.IsTrue(special.IsExpired);
        Assert.IsTrue(finisher.IsExpired);

        Assert.IsNull(owner.Effects.ActiveSpecial);
        Assert.IsNull(owner.Effects.ActiveFinisher);

        // Repeated expiration is harmless.
        Assert.AreEqual(
            0,
            Expire(
                resolver,
                EffectExpirationBoundary.AttackPhaseEnd));
    }

    [Test]
    public void AttackPhaseEnd_PreservesOtherPlayerEffects()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState active = match.ActivePlayer;

        PlayerState opponent =
            match.GetOpponent(active.PlayerId);

        EffectInstance opponentSpecial =
            InstallEffect(
                controller,
                opponent,
                opponent,
                special: SpecialType.Calculate);

        EffectInstance opponentFinisher =
            InstallEffect(
                controller,
                active,
                opponent,
                finisher: FinisherType.Rocked);

        AdvanceToAttack(match);

        EffectInstance activeSpecial =
            InstallEffect(
                controller,
                active,
                active,
                special: SpecialType.Flow);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        AdvanceToCleanup(match);

        Assert.AreEqual(
            1,
            Expire(
                resolver,
                EffectExpirationBoundary.AttackPhaseEnd));

        Assert.IsTrue(activeSpecial.IsExpired);

        Assert.IsTrue(opponentSpecial.IsActive);
        Assert.IsTrue(opponentFinisher.IsActive);

        Assert.AreSame(
            opponentSpecial,
            opponent.Effects.ActiveSpecial);

        Assert.AreSame(
            opponentFinisher,
            opponent.Effects.ActiveFinisher);
    }

    [Test]
    public void TurnEnd_ExpiresEligibleEffects()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState source = match.ActivePlayer;

        PlayerState owner =
            match.GetOpponent(source.PlayerId);

        EffectInstance finisher =
            InstallEffect(
                controller,
                source,
                owner,
                finisher: FinisherType.Drained);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        AdvanceToNextTurn(match);

        Assert.IsTrue(
            resolver.TryBindTurnStartEffects(
                owner.PlayerId,
                match.TurnNumber,
                match.RoundNumber));

        EffectInstance special =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.DeepBreath);

        AdvanceToEnd(match);

        Assert.AreEqual(
            2,
            Expire(
                resolver,
                EffectExpirationBoundary.TurnEnd));

        Assert.IsTrue(special.IsExpired);
        Assert.IsTrue(finisher.IsExpired);

        Assert.IsNull(owner.Effects.ActiveSpecial);
        Assert.IsNull(owner.Effects.ActiveFinisher);
    }

    [Test]
    public void RoundEnd_ExpiresBothParticipantsEffects()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState first = match.ActivePlayer;

        PlayerState second =
            match.GetOpponent(first.PlayerId);

        EffectInstance firstEffect =
            InstallEffect(
                controller,
                first,
                first,
                special: SpecialType.Intimidate);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        AdvanceToEnd(match);

        Assert.AreEqual(
            0,
            Expire(
                resolver,
                EffectExpirationBoundary.TurnEnd));

        Assert.IsTrue(firstEffect.IsActive);

        Assert.IsTrue(
            match.TryBeginNextTurn(
                second.PlayerId,
                match.TurnNumber + 1,
                match.RoundNumber));

        EffectInstance secondEffect =
            InstallEffect(
                controller,
                second,
                second,
                special: SpecialType.Intimidate);

        AdvanceToEnd(match);

        Assert.AreEqual(
            2,
            Expire(
                resolver,
                EffectExpirationBoundary.RoundEnd));

        Assert.IsTrue(firstEffect.IsExpired);
        Assert.IsTrue(secondEffect.IsExpired);

        Assert.IsNull(first.Effects.ActiveSpecial);
        Assert.IsNull(second.Effects.ActiveSpecial);
    }

    [Test]
    public void RoundEnd_FirstTurn_IsRejected()
    {
        MatchController controller = StartMatch();

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        PlayerState owner =
            controller.ActivePlayer;

        EffectInstance effect =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Intimidate);

        AdvanceToEnd(controller.Match);

        Assert.IsFalse(
            resolver.TryExpireBoundaryEffects(
                EffectExpirationBoundary.RoundEnd,
                owner.PlayerId,
                controller.TurnNumber,
                controller.RoundNumber,
                out _,
                out _));

        Assert.IsTrue(effect.IsActive);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MatchEnd_ExpiresAllRemainingEffects(
        bool completedByDefeat)
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState first =
            controller.PlayerOne;

        PlayerState second =
            controller.PlayerTwo;

        EffectInstance firstSpecial =
            InstallEffect(
                controller,
                first,
                first,
                special: SpecialType.Calculate);

        EffectInstance secondSpecial =
            InstallEffect(
                controller,
                second,
                second,
                special: SpecialType.Intimidate);

        EffectInstance firstFinisher =
            InstallEffect(
                controller,
                second,
                first,
                finisher: FinisherType.Confused);

        EffectInstance secondFinisher =
            InstallEffect(
                controller,
                first,
                second,
                finisher: FinisherType.Rocked);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        if (completedByDefeat)
        {
            ResourceTransactionResult damage =
                second.ResourceResolver.TryApplyDamage(
                    second.Durability.CurrentDurability);

            Assert.IsTrue(damage.IsDefeated);

            Assert.IsTrue(
                match.TryCompleteMatch(
                    first.PlayerId,
                    VictoryReason.DurabilityDepleted));
        }
        else
        {
            Assert.IsTrue(match.TryAbortMatch());
        }

        Assert.AreEqual(
    0,
    Expire(resolver, EffectExpirationBoundary.MatchEnd));

        Assert.IsTrue(firstSpecial.IsExpired);
        Assert.IsTrue(secondSpecial.IsExpired);

        Assert.IsTrue(firstFinisher.IsExpired);
        Assert.IsTrue(secondFinisher.IsExpired);

        Assert.IsNull(first.Effects.ActiveSpecial);
        Assert.IsNull(first.Effects.ActiveFinisher);

        Assert.IsNull(second.Effects.ActiveSpecial);
        Assert.IsNull(second.Effects.ActiveFinisher);

        Assert.AreEqual(
            0,
            Expire(
                resolver,
                EffectExpirationBoundary.MatchEnd));
    }

    [Test]
    public void MatchEnd_ActiveMatch_IsRejected()
    {
        MatchController controller = StartMatch();

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        PlayerState owner =
            controller.ActivePlayer;

        EffectInstance effect =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Calculate);

        Assert.IsFalse(
            resolver.TryExpireBoundaryEffects(
                EffectExpirationBoundary.MatchEnd,
                owner.PlayerId,
                controller.TurnNumber,
                controller.RoundNumber,
                out _,
                out _));

        Assert.IsTrue(effect.IsActive);
    }

    [Test]
    public void AttackPhaseEnd_PrematureExpiration_IsRejected()
    {
        MatchController controller = StartMatch();

        AdvanceToAttack(controller.Match);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        PlayerState owner =
            controller.ActivePlayer;

        EffectInstance effect =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Flow);

        Assert.IsFalse(
            resolver.TryExpireBoundaryEffects(
                EffectExpirationBoundary.AttackPhaseEnd,
                owner.PlayerId,
                controller.TurnNumber,
                controller.RoundNumber,
                out _,
                out _));

        Assert.IsTrue(effect.IsActive);
    }

    [TestCase(1, 0, 0)]
    [TestCase(0, 1, 0)]
    [TestCase(0, 0, 1)]
    public void Expiration_InvalidContext_IsRejected(
        int playerOffset,
        int turnOffset,
        int roundOffset)
    {
        MatchController controller = StartMatch();

        PlayerState owner =
            controller.ActivePlayer;

        AdvanceToAttack(controller.Match);

        EffectInstance effect =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Flow);

        AdvanceToCleanup(controller.Match);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        Assert.IsFalse(
            resolver.TryExpireBoundaryEffects(
                EffectExpirationBoundary.AttackPhaseEnd,
                owner.PlayerId + playerOffset,
                controller.TurnNumber + turnOffset,
                controller.RoundNumber + roundOffset,
                out _,
                out _));

        Assert.IsTrue(effect.IsActive);
    }

    [TestCase(EffectExpirationBoundary.None)]
    [TestCase(EffectExpirationBoundary.AttackEnd)]
    [TestCase(EffectExpirationBoundary.ChainEnd)]
    public void Expiration_UnsupportedBoundary_IsRejected(
        EffectExpirationBoundary boundary)
    {
        MatchController controller = StartMatch();

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        Assert.IsFalse(
            resolver.TryExpireBoundaryEffects(
                boundary,
                controller.ActivePlayer.PlayerId,
                controller.TurnNumber,
                controller.RoundNumber,
                out _,
                out _));
    }

    [Test]
    public void Expiration_ResolutionInProgress_IsRejected()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState owner = match.ActivePlayer;

        AdvanceToAttack(match);

        EffectInstance effect =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Flow);

        AdvanceToCleanup(match);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            Assert.IsFalse(
                resolver.TryExpireBoundaryEffects(
                    EffectExpirationBoundary.AttackPhaseEnd,
                    owner.PlayerId,
                    match.TurnNumber,
                    match.RoundNumber,
                    out _,
                    out _));

            Assert.IsTrue(effect.IsActive);
        }
        finally
        {
            match.TryEndResolution();
        }
    }
}