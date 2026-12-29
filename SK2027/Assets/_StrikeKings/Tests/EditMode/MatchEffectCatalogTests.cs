using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class MatchEffectCatalogTests :
    MatchFoundationIntegrationFixture
{
    private MatchSettings CreateCatalogSettings(
        EffectDefinitionCatalog catalog)
    {
        MatchSettings baseline =
            CreateSettings(
                "Abraxas",
                "Bones",
                MatchMode.PlayerVsAI,
                123);

        return new MatchSettings(
            baseline.Mode,
            baseline.InputScheme,
            baseline.Difficulty,
            baseline.Seed,
            baseline.CardDatabase,
            baseline.PlayerOneFighter,
            baseline.PlayerTwoFighter,
            baseline.ReactionClaimDurationSeconds,
            catalog);
    }

    [Test]
    public void MatchWithoutCatalog_RemainsSupported()
    {
        var controller = CreateMatch();

        Assert.That(
            controller.HasEffectDefinitions,
            Is.False);

        Assert.That(
            controller.TryGetSpecialEffectDefinition(
                SpecialType.Calculate,
                FightOrFlightChoice.None,
                out _),
            Is.False);

        Assert.That(
            controller.TryGetFinisherEffectDefinition(
                FinisherType.Staggered,
                out _),
            Is.False);
    }

    [Test]
    public void MatchWithCatalog_UsesAuthoritativeDefinitions()
    {
        using (var fixture =
            new EffectCatalogTestFixture())
        {
            MatchSettings settings =
                CreateCatalogSettings(
                    fixture.Catalog);

            using (var controller =
                MatchController.Create(settings))
            {
                Assert.That(
                    controller.HasEffectDefinitions,
                    Is.True);

                Assert.That(
                    controller.EffectDefinitions
                        .DefinitionCount,
                    Is.EqualTo(23));

                Assert.That(
                    controller.TryGetSpecialEffectDefinition(
                        SpecialType.Calculate,
                        FightOrFlightChoice.None,
                        out EffectData special),
                    Is.True);

                Assert.That(
                    special,
                    Is.SameAs(
                        fixture.GetSpecial(
                            SpecialType.Calculate)));

                Assert.That(
                    controller.TryGetFinisherEffectDefinition(
                        FinisherType.Dazed,
                        out EffectData finisher),
                    Is.True);

                Assert.That(
                    finisher,
                    Is.SameAs(
                        fixture.GetFinisher(
                            FinisherType.Dazed)));
            }
        }
    }

    [Test]
    public void MatchWithIncompleteCatalog_IsRejected()
    {
        using (var fixture =
            new EffectCatalogTestFixture())
        {
            fixture.Entries.Remove(
                fixture.GetFinisher(
                    FinisherType.Stunned));

            fixture.Apply();

            MatchSettings settings =
                CreateCatalogSettings(
                    fixture.Catalog);

            Assert.Throws<InvalidOperationException>(
                () => MatchController.Create(settings));
        }
    }
}