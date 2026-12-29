using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

internal sealed class EffectCatalogTestFixture : IDisposable
{
    public EffectDefinitionCatalog Catalog { get; }

    public List<EffectData> Entries { get; } =
        new List<EffectData>();

    private readonly List<EffectData> ownedDefinitions =
        new List<EffectData>();

    public EffectCatalogTestFixture()
    {
        Catalog =
            ScriptableObject
                .CreateInstance<EffectDefinitionCatalog>();

        foreach (SpecialType special in
            Enum.GetValues(typeof(SpecialType)))
        {
            if (special == SpecialType.None ||
                special == SpecialType.Taunt)
            {
                continue;
            }

            if (special == SpecialType.FightOrFlight)
            {
                Entries.Add(
                    CreateSpecial(
                        special,
                        FightOrFlightChoice.Fight));

                Entries.Add(
                    CreateSpecial(
                        special,
                        FightOrFlightChoice.Flight));
            }
            else
            {
                Entries.Add(
                    CreateSpecial(special));
            }
        }

        foreach (FinisherType finisher in
            Enum.GetValues(typeof(FinisherType)))
        {
            if (finisher != FinisherType.None)
            {
                Entries.Add(
                    CreateFinisher(finisher));
            }
        }

        Apply();
    }

    public EffectData CreateSpecial(
        SpecialType special,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        var definition = CreateDefinition();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.FindProperty("fightOrFlightChoice")
            .intValue = (int)choice;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return definition;
    }

    public EffectData CreateFinisher(
        FinisherType finisher)
    {
        var definition = CreateDefinition();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return definition;
    }

    private EffectData CreateDefinition()
    {
        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        ownedDefinitions.Add(definition);

        return definition;
    }

    public EffectData GetSpecial(
        SpecialType special,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        return Entries.Single(
            definition =>
                definition.Special == special &&
                definition.Choice == choice);
    }

    public EffectData GetFinisher(
        FinisherType finisher)
    {
        return Entries.Single(
            definition =>
                definition.Finisher == finisher);
    }

    public void Apply()
    {
        var serialized =
            new SerializedObject(Catalog);

        var definitions =
            serialized.FindProperty("definitions");

        definitions.arraySize = Entries.Count;

        for (int i = 0; i < Entries.Count; i++)
        {
            definitions.GetArrayElementAtIndex(i)
                .objectReferenceValue = Entries[i];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    public void Dispose()
    {
        foreach (EffectData definition in ownedDefinitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        ownedDefinitions.Clear();

        UnityEngine.Object.DestroyImmediate(Catalog);
    }
}

public sealed class EffectDefinitionCatalogTests
{
    private EffectCatalogTestFixture fixture;

    [SetUp]
    public void SetUp()
    {
        fixture = new EffectCatalogTestFixture();
    }

    [TearDown]
    public void TearDown()
    {
        fixture.Dispose();
    }

    [Test]
    public void CompleteCatalog_ContainsAllReleaseDefinitions()
    {
        var lookup =
            fixture.Catalog.CreateLookup();

        Assert.That(
            lookup.SpecialDefinitionCount,
            Is.EqualTo(15));

        Assert.That(
            lookup.FinisherDefinitionCount,
            Is.EqualTo(8));

        Assert.That(
            lookup.DefinitionCount,
            Is.EqualTo(23));

        foreach (EffectData definition in fixture.Entries)
        {
            EffectData found;

            bool success =
                definition.Group == EffectGroup.Special

                    ? lookup.TryGetSpecialDefinition(
                        definition.Special,
                        definition.Choice,
                        out found)

                    : lookup.TryGetFinisherDefinition(
                        definition.Finisher,
                        out found);

            Assert.That(success, Is.True);

            Assert.That(found, Is.SameAs(definition));
        }
    }

    [Test]
    public void FightOrFlight_ChoicesResolveIndependently()
    {
        var lookup =
            fixture.Catalog.CreateLookup();

        Assert.That(
            lookup.TryGetSpecialDefinition(
                SpecialType.FightOrFlight,
                FightOrFlightChoice.Fight,
                out EffectData fight),
            Is.True);

        Assert.That(
            lookup.TryGetSpecialDefinition(
                SpecialType.FightOrFlight,
                FightOrFlightChoice.Flight,
                out EffectData flight),
            Is.True);

        Assert.That(fight, Is.Not.SameAs(flight));

        Assert.That(
            fight.Choice,
            Is.EqualTo(FightOrFlightChoice.Fight));

        Assert.That(
            flight.Choice,
            Is.EqualTo(FightOrFlightChoice.Flight));
    }

    [TestCase(
        SpecialType.Calculate,
        FightOrFlightChoice.None)]
    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.Fight)]
    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.Flight)]
    public void DuplicateSpecialDefinition_IsRejected(
        SpecialType special,
        FightOrFlightChoice choice)
    {
        fixture.Entries.Add(
            fixture.CreateSpecial(
                special,
                choice));

        fixture.Apply();

        Assert.Throws<InvalidOperationException>(
            () => fixture.Catalog.CreateLookup());
    }

    [Test]
    public void DuplicateFinisherDefinition_IsRejected()
    {
        fixture.Entries.Add(
            fixture.CreateFinisher(
                FinisherType.Staggered));

        fixture.Apply();

        Assert.Throws<InvalidOperationException>(
            () => fixture.Catalog.CreateLookup());
    }

    [Test]
    public void NullDefinition_IsRejected()
    {
        fixture.Entries.Add(null);

        fixture.Apply();

        Assert.Throws<InvalidOperationException>(
            () => fixture.Catalog.CreateLookup());
    }

    [TestCase(
        SpecialType.Taunt,
        FightOrFlightChoice.None)]
    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.None)]
    public void InvalidEffectDefinition_IsRejected(
        SpecialType special,
        FightOrFlightChoice choice)
    {
        fixture.Entries.Add(
            fixture.CreateSpecial(
                special,
                choice));

        fixture.Apply();

        Assert.Throws<InvalidOperationException>(
            () => fixture.Catalog.CreateLookup());
    }

    [TestCase(
        SpecialType.Calculate,
        FightOrFlightChoice.None)]
    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.Fight)]
    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.Flight)]
    public void MissingSpecialDefinition_IsRejected(
        SpecialType special,
        FightOrFlightChoice choice)
    {
        fixture.Entries.Remove(
            fixture.GetSpecial(
                special,
                choice));

        fixture.Apply();

        Assert.Throws<InvalidOperationException>(
            () => fixture.Catalog.CreateLookup());
    }

    [TestCase(FinisherType.Dazed)]
    [TestCase(FinisherType.Winded)]
    public void MissingFinisherDefinition_IsRejected(
        FinisherType finisher)
    {
        fixture.Entries.Remove(
            fixture.GetFinisher(finisher));

        fixture.Apply();

        Assert.Throws<InvalidOperationException>(
            () => fixture.Catalog.CreateLookup());
    }

    [Test]
    public void UnsupportedEffectQueries_ReturnFalse()
    {
        var lookup =
            fixture.Catalog.CreateLookup();

        Assert.That(
            lookup.TryGetSpecialDefinition(
                SpecialType.Taunt,
                FightOrFlightChoice.None,
                out _),
            Is.False);

        Assert.That(
            lookup.TryGetSpecialDefinition(
                SpecialType.None,
                FightOrFlightChoice.None,
                out _),
            Is.False);

        Assert.That(
            lookup.TryGetSpecialDefinition(
                SpecialType.Calculate,
                FightOrFlightChoice.Fight,
                out _),
            Is.False);

        Assert.That(
            lookup.TryGetSpecialDefinition(
                SpecialType.FightOrFlight,
                FightOrFlightChoice.None,
                out _),
            Is.False);

        Assert.That(
            lookup.TryGetFinisherDefinition(
                FinisherType.None,
                out _),
            Is.False);
    }

    [Test]
    public void CreatedLookup_IsIndependentOfCatalogListChanges()
    {
        var lookup =
            fixture.Catalog.CreateLookup();

        var calculate =
            fixture.GetSpecial(SpecialType.Calculate);

        fixture.Entries.Clear();

        fixture.Apply();

        Assert.That(
            lookup.DefinitionCount,
            Is.EqualTo(23));

        Assert.That(
            lookup.TryGetSpecialDefinition(
                SpecialType.Calculate,
                FightOrFlightChoice.None,
                out EffectData found),
            Is.True);

        Assert.That(found, Is.SameAs(calculate));

        Assert.Throws<InvalidOperationException>(
            () => fixture.Catalog.CreateLookup());
    }

    [Test]
    public void ModifiedDefinition_DoesNotResolveUsingStaleIdentity()
    {
        var lookup =
            fixture.Catalog.CreateLookup();

        var calculate =
            fixture.GetSpecial(SpecialType.Calculate);

        // Deliberate test-only asset modification.

        var serialized =
            new SerializedObject(calculate);

        serialized.FindProperty("specialType")
            .intValue = (int)SpecialType.Flow;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        Assert.That(
            lookup.TryGetSpecialDefinition(
                SpecialType.Calculate,
                FightOrFlightChoice.None,
                out EffectData found),
            Is.False);

        Assert.That(found, Is.Null);
    }
}