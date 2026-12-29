using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public sealed class MatchEffectCompositionTests :
    MatchFoundationIntegrationFixture
{
    private static EffectData CreateCompositionEffect(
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

        return definition;
    }

    private static void EnterCompositionAttackPhase(
       MatchController controller)
    {
        int playerId =
            controller.ActivePlayer.PlayerId;

        var draw = controller.ResolveBeginDraw(playerId);

        Assert.That(
            draw.Success,
            Is.True,
            draw.Outcome.ToString());

        var energy = controller.CompleteEnergyPhase(playerId);

        Assert.That(
            energy.Success,
            Is.True,
            energy.Outcome.ToString());

        Assert.That(
            controller.TurnManager.IsCurrentTurnInitialized,
            Is.True);

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.Attack));
    }

    private CardInstance RegisterCompositionSpecial(
        MatchController controller,
        int instanceId = 1000)
    {
        var definition =
            (SpecialCardData)CreateDefinition(
                CardType.Special,
                "composition_calculate");

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)SpecialType.Calculate;

        serialized.FindProperty("triggers")
            .intValue = (int)SpecialTrigger.OwnTurn;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var card = new CardInstance(
            instanceId,
            controller.ActivePlayer.PlayerId,
            definition);

        controller.ZoneManager.RegisterCard(
            card,
            CardZone.Hand);

        return card;
    }

    private AttackSelection RegisterCompositionAttack(
        MatchController controller,
        int instanceId,
        AttackTier tier,
        FinisherType finisher = FinisherType.None)
    {
        var definition =
            (AttackCardData)CreateDefinition(
                CardType.Attack,
                $"composition_attack_{instanceId}");

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("energyCost")
            .intValue = 0;

        serialized.FindProperty("accuracy")
            .intValue = 0;

        serialized.FindProperty("damage")
            .intValue = 1;

        serialized.FindProperty("eligibleTiers")
            .intValue = (int)tier;

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        controller.ZoneManager.RegisterCard(
            new CardInstance(
                instanceId,
                controller.ActivePlayer.PlayerId,
                definition),
            CardZone.Hand);

        return new AttackSelection(
            instanceId,
            tier);
    }

    private static SpecialCardResolutionResult
        ResolveCompositionSpecial(
            MatchController controller,
            CardInstance card,
            EffectData definition)
    {
        return controller.SpecialCards
            .TryResolveOpenPhaseSpecial(
                card.OwnerId,
                card.InstanceId,
                controller.TurnNumber,
                controller.RoundNumber,
                SpecialActivationTiming.OwnTurnOpenPhase,
                definition);
    }

    private static void ReleaseCompositionTestResolution(
        MatchController controller)
    {
        if (!controller.IsResolving)
            return;

        foreach (PlayerState player in new[]
        {
            controller.PlayerOne,
            controller.PlayerTwo
        })
        {
            foreach (CardZone zone in new[]
            {
                CardZone.Resolving,
                CardZone.CommittedAttack
            })
            {
                foreach (CardInstance card in
                    player.GetCardsInZone(zone))
                {
                    controller.ZoneManager.TryTransferCard(
                        card.InstanceId,
                        zone,
                        CardZone.DiscardPile);
                }
            }
        }

        controller.Match.TryEndResolution();
    }

    [Test]
    public void MatchEffectServices_AreCreatedAndBoundToMatch()
    {
        var controller = CreateMatch();

        Assert.That(controller.Effects, Is.Not.Null);

        Assert.That(
            controller.SpecialCards,
            Is.Not.Null);

        Assert.That(
            controller.FinisherEffects,
            Is.Not.Null);

        Assert.That(
            controller.Effects.Match,
            Is.SameAs(controller.Match));

        Assert.That(
            controller.SpecialCards.Match,
            Is.SameAs(controller.Match));

        Assert.That(
            controller.FinisherEffects.Match,
            Is.SameAs(controller.Match));

        Assert.That(
            controller.Effects.BoundAttackController,
            Is.SameAs(controller.Attacks));
    }

    [Test]
    public void EffectResolverFactory_ReturnsCanonicalInstance()
    {
        var controller = StartMatch();

        var first =
            EffectResolver.CreateForMatch(controller);

        var second =
            EffectResolver.CreateForMatch(controller);

        Assert.That(
            first,
            Is.SameAs(controller.Effects));

        Assert.That(
            second,
            Is.SameAs(first));
    }

    [Test]
    public void MatchEffectServices_SeparateMatches_AreIsolated()
    {
        var first = CreateMatch();

        var second = CreateMatch();

        Assert.That(
            first.Effects,
            Is.Not.SameAs(second.Effects));

        Assert.That(
            first.SpecialCards,
            Is.Not.SameAs(second.SpecialCards));

        Assert.That(
            first.FinisherEffects,
            Is.Not.SameAs(second.FinisherEffects));

        Assert.That(
            first.SpecialCards.Allowances,
            Is.Not.SameAs(
                second.SpecialCards.Allowances));

        Assert.That(
            first.Effects.Match,
            Is.SameAs(first.Match));

        Assert.That(
            second.Effects.Match,
            Is.SameAs(second.Match));
    }

    [Test]
    public void MatchEffectServices_AllowancesAndActivations_AreIsolated()
    {
        var first = StartMatch();

        var second = StartMatch();

        EnterCompositionAttackPhase(first);

        EnterCompositionAttackPhase(second);

        var firstCard =
            RegisterCompositionSpecial(first);

        var secondCard =
            RegisterCompositionSpecial(second);

        var definition =
            CreateCompositionEffect(
                special: SpecialType.Calculate);

        try
        {
            var firstResult =
                ResolveCompositionSpecial(
                    first,
                    firstCard,
                    definition);

            Assert.That(firstResult.Success, Is.True);

            Assert.That(
                second.SpecialCards.Allowances
                    .TryGetAllowance(
                        second.ActivePlayer.PlayerId,
                        out _,
                        out int secondUses),
                Is.True);

            Assert.That(secondUses, Is.Zero);

            Assert.That(
                second.ActivePlayer.Effects.ActiveSpecial,
                Is.Null);

            var secondResult =
                ResolveCompositionSpecial(
                    second,
                    secondCard,
                    definition);

            Assert.That(secondResult.Success, Is.True);

            var firstInstance =
                first.ActivePlayer.Effects.ActiveSpecial;

            var secondInstance =
                second.ActivePlayer.Effects.ActiveSpecial;

            Assert.That(
                firstInstance,
                Is.Not.SameAs(secondInstance));

            Assert.That(
         firstInstance.InstanceId,
         Is.EqualTo(secondInstance.InstanceId));
        }
        finally
        {
            ReleaseCompositionTestResolution(first);

            ReleaseCompositionTestResolution(second);

            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Dazed)]
    [TestCase(FinisherType.Winded)]
    public void MatchEffectServices_SpecialAndFinisher_ShareAllocator(
        FinisherType finisher)
    {
        var controller = StartMatch();

        EnterCompositionAttackPhase(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        var specialCard =
            RegisterCompositionSpecial(controller);

        var specialDefinition =
            CreateCompositionEffect(
                special: SpecialType.Calculate);

        var finisherDefinition =
            CreateCompositionEffect(
                finisher: finisher);

        try
        {
            var special =
                ResolveCompositionSpecial(
                    controller,
                    specialCard,
                    specialDefinition);

            Assert.That(special.Success, Is.True);

            int specialActivationId =
                attacker.Effects.ActiveSpecial.InstanceId;

            Assert.That(
                controller.IsResolving,
                Is.False);

            var energyDefinition =
                CreateDefinition(
                    CardType.Energy,
                    "composition_defender_energy");

            for (int i = 0; i < 3; i++)
            {
                controller.ZoneManager.RegisterCard(
                    new CardInstance(
                        1100 + i,
                        defender.PlayerId,
                        energyDefinition),
                    CardZone.Energy);
            }

            var declared =
                controller.Attacks.TryDeclareSequence(
                    attacker.PlayerId,
                    defender.PlayerId,
                    new AttackSequenceSelection(
                        new[]
                        {
                            RegisterCompositionAttack(
                                controller,
                                1200,
                                AttackTier.Tier1),

                            RegisterCompositionAttack(
                                controller,
                                1201,
                                AttackTier.Tier2),

                            RegisterCompositionAttack(
                                controller,
                                1202,
                                AttackTier.Tier3,
                                finisher)
                        }));

            Assert.That(declared.Success, Is.True);

            var session = declared.Session;

            for (int i = 0; i < 3; i++)
            {
                var begun =
                    controller.Attacks.TryBeginNextAttempt(
                        session,
                        i);

                Assert.That(begun.Success, Is.True);

                var contact =
                    controller.Attacks.TryResolveContact(
                        session,
                        begun.Execution);

                Assert.That(contact.Success, Is.True);

                var finalized =
                    controller.FinisherEffects
                        .TryResolveFinisherAndFinalizeAttack(
                            session,
                            contact.Attack,
                            i == 2
                                ? finisherDefinition
                                : null);

                Assert.That(
                    finalized.Success,
                    Is.True,
                    finalized.Outcome.ToString());

                if (i < 2)
                {
                    Assert.That(
                        finalized.CanContinue,
                        Is.True);

                    continue;
                }

                Assert.That(
                    finalized.WasFinisherResolved,
                    Is.True);

                Assert.That(
                    finalized.SequenceEnded,
                    Is.True);

                var effect =
                    finalized.FinisherResolution.Value
                        .EffectResolution.Value;

                Assert.That(
                    effect.ActivationId.HasValue,
                    Is.True);

                Assert.That(
                    effect.ActivationId.Value,
                    Is.EqualTo(specialActivationId + 1));
            }

            Assert.That(
                controller.IsResolving,
                Is.False);
        }
        finally
        {
            ReleaseCompositionTestResolution(controller);

            Object.DestroyImmediate(specialDefinition);

            Object.DestroyImmediate(finisherDefinition);
        }
    }
}