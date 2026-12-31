using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

public sealed class ReleaseEffectCatalogTests
{
    private const string ReleaseFolder = "Assets/_StrikeKings/Data/ReleaseCatalog";
    private const string EffectsFolder = ReleaseFolder + "/Effects";

    private static EffectDefinitionCatalog LoadCatalog()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<EffectDefinitionCatalog>(
            EffectsFolder + "/ReleaseEffectDefinitionCatalog.asset");
        Assert.That(catalog, Is.Not.Null);
        return catalog;
    }

    [TestCase(SpecialType.BiteDown, FightOrFlightChoice.None, EffectLifetime.ProtectedChainOrRoundEnd)]
    [TestCase(SpecialType.Evade, FightOrFlightChoice.None, EffectLifetime.CurrentAttackEnd)]
    [TestCase(SpecialType.Block, FightOrFlightChoice.None, EffectLifetime.CurrentAttackEnd)]
    [TestCase(SpecialType.DigDeep, FightOrFlightChoice.None, EffectLifetime.Immediate)]
    [TestCase(SpecialType.DeepBreath, FightOrFlightChoice.None, EffectLifetime.CurrentTurnEnd)]
    [TestCase(SpecialType.PerfectBlock, FightOrFlightChoice.None, EffectLifetime.CurrentAttackEnd)]
    [TestCase(SpecialType.Intimidate, FightOrFlightChoice.None, EffectLifetime.RoundEnd)]
    [TestCase(SpecialType.FightOrFlight, FightOrFlightChoice.Fight, EffectLifetime.NextEligibleOwnerAttackPhaseEnd)]
    [TestCase(SpecialType.FightOrFlight, FightOrFlightChoice.Flight, EffectLifetime.Immediate)]
    [TestCase(SpecialType.SideStep, FightOrFlightChoice.None, EffectLifetime.NextEligibleOwnerAttackPhaseEnd)]
    [TestCase(SpecialType.Flow, FightOrFlightChoice.None, EffectLifetime.CurrentAttackPhaseEnd)]
    [TestCase(SpecialType.Calculate, FightOrFlightChoice.None, EffectLifetime.NextEligibleOwnerAttackPhaseEnd)]
    [TestCase(SpecialType.AdrenalineRush, FightOrFlightChoice.None, EffectLifetime.NextEligibleOwnerAttackPhaseEnd)]
    [TestCase(SpecialType.BurnOut, FightOrFlightChoice.None, EffectLifetime.CurrentAttackPhaseEnd)]
    [TestCase(SpecialType.SecondWind, FightOrFlightChoice.None, EffectLifetime.Immediate)]
    public void SpecialEffect_MatchesApprovedContract(SpecialType special,
        FightOrFlightChoice choice, EffectLifetime lifetime)
    {
        string suffix = choice == FightOrFlightChoice.None ? "" : "_" + choice;
        var effect = AssetDatabase.LoadAssetAtPath<EffectData>(
            $"{EffectsFolder}/Effect_Special_{special}{suffix}.asset");
        Assert.That(effect, Is.Not.Null);
        Assert.That(effect.IsValidDefinition, Is.True);
        Assert.That(effect.Special, Is.EqualTo(special));
        Assert.That(effect.Finisher, Is.EqualTo(FinisherType.None));
        Assert.That(effect.Choice, Is.EqualTo(choice));
        Assert.That(effect.Group, Is.EqualTo(EffectGroup.Special));
        Assert.That(effect.Lifetime, Is.EqualTo(lifetime));
        Assert.That(effect.IsImmediate, Is.EqualTo(lifetime == EffectLifetime.Immediate));
        Assert.That(LoadCatalog().CreateLookup().TryGetSpecialDefinition(
            special, choice, out var registered), Is.True);
        Assert.That(registered, Is.SameAs(effect));
    }

    [TestCase(FinisherType.Staggered, EffectLifetime.NextAffectedAttackPhaseEnd)]
    [TestCase(FinisherType.Confused, EffectLifetime.NextAffectedTurnEnd)]
    [TestCase(FinisherType.Dazed, EffectLifetime.Immediate)]
    [TestCase(FinisherType.Drained, EffectLifetime.NextAffectedTurnEnd)]
    [TestCase(FinisherType.Paralyzed, EffectLifetime.NextAffectedTurnEnd)]
    [TestCase(FinisherType.Rocked, EffectLifetime.NextAffectedAttackPhaseEnd)]
    [TestCase(FinisherType.Winded, EffectLifetime.Immediate)]
    [TestCase(FinisherType.Stunned, EffectLifetime.NextAffectedAttackPhaseEnd)]
    public void FinisherEffect_MatchesApprovedContract(FinisherType finisher,
        EffectLifetime lifetime)
    {
        var effect = AssetDatabase.LoadAssetAtPath<EffectData>(
            $"{EffectsFolder}/Effect_Finisher_{finisher}.asset");
        Assert.That(effect, Is.Not.Null);
        Assert.That(effect.IsValidDefinition, Is.True);
        Assert.That(effect.Special, Is.EqualTo(SpecialType.None));
        Assert.That(effect.Finisher, Is.EqualTo(finisher));
        Assert.That(effect.Choice, Is.EqualTo(FightOrFlightChoice.None));
        Assert.That(effect.Group, Is.EqualTo(EffectGroup.Finisher));
        Assert.That(effect.Lifetime, Is.EqualTo(lifetime));
        Assert.That(effect.IsImmediate, Is.EqualTo(lifetime == EffectLifetime.Immediate));
        Assert.That(LoadCatalog().CreateLookup().TryGetFinisherDefinition(
            finisher, out var registered), Is.True);
        Assert.That(registered, Is.SameAs(effect));
    }

    [Test]
    public void EffectCatalog_RegistersExactlyTheReleaseDefinitions()
    {
        var catalog = LoadCatalog();
        var assets = AssetDatabase.FindAssets("t:EffectData", new[] { EffectsFolder })
            .Select(guid => AssetDatabase.LoadAssetAtPath<EffectData>(
                AssetDatabase.GUIDToAssetPath(guid))).ToArray();
        Assert.That(assets.Length, Is.EqualTo(23));
        Assert.That(assets.All(effect => effect != null && effect.IsValidDefinition), Is.True);
        Assert.That(catalog.Definitions.Count, Is.EqualTo(23));
        Assert.That(catalog.Definitions, Is.EquivalentTo(assets));
        var lookup = catalog.CreateLookup();
        Assert.That(lookup.SpecialDefinitionCount, Is.EqualTo(15));
        Assert.That(lookup.FinisherDefinitionCount, Is.EqualTo(8));
        Assert.That(lookup.DefinitionCount, Is.EqualTo(23));
        Assert.That(lookup.TryGetSpecialDefinition(SpecialType.Taunt,
            FightOrFlightChoice.None, out _), Is.False);
        Assert.That(lookup.TryGetSpecialDefinition(SpecialType.FightOrFlight,
            FightOrFlightChoice.None, out _), Is.False);
        Assert.That(lookup.TryGetFinisherDefinition(FinisherType.None, out _), Is.False);
    }

    [Test]
    public void ActiveCardAssets_ResolveEveryRequiredEffect()
    {
        var lookup = LoadCatalog().CreateLookup();
        var specials = AssetDatabase.FindAssets("t:SpecialCardData", new[] { ReleaseFolder })
            .Select(guid => AssetDatabase.LoadAssetAtPath<SpecialCardData>(
                AssetDatabase.GUIDToAssetPath(guid))).ToArray();
        Assert.That(specials.Length, Is.EqualTo(14));
        foreach (var card in specials)
        {
            Assert.That(card, Is.Not.Null);
            if (card.SpecialType == SpecialType.FightOrFlight)
            {
                Assert.That(lookup.TryGetSpecialDefinition(card.SpecialType,
                    FightOrFlightChoice.Fight, out _), Is.True);
                Assert.That(lookup.TryGetSpecialDefinition(card.SpecialType,
                    FightOrFlightChoice.Flight, out _), Is.True);
            }
            else
                Assert.That(lookup.TryGetSpecialDefinition(card.SpecialType,
                    FightOrFlightChoice.None, out _), Is.True, card.CardId);
        }

        var attacks = AssetDatabase.FindAssets("t:AttackCardData", new[] { ReleaseFolder })
            .Select(guid => AssetDatabase.LoadAssetAtPath<AttackCardData>(
                AssetDatabase.GUIDToAssetPath(guid))).ToArray();
        Assert.That(attacks.Length, Is.EqualTo(30));
        Assert.That(attacks.All(card => card != null), Is.True);
        var finishers = attacks.Where(card => card.HasFinisher).ToArray();
        Assert.That(finishers.Length, Is.EqualTo(8));
        foreach (var card in finishers)
            Assert.That(lookup.TryGetFinisherDefinition(card.FinisherType, out _),
                Is.True, card.CardId);
    }
}
