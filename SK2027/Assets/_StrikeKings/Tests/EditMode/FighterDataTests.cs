using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class FighterDataTests
{
    private FighterData definition;

    [SetUp]
    public void SetUp()
    {
        definition =
            ScriptableObject.CreateInstance<FighterData>();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(definition);
    }

    [TestCase(50)]
    [TestCase(55)]
    [TestCase(60)]
    public void MaxDurability_EqualsStartingDurability(
        int durability)
    {
        var serialized = new SerializedObject(definition);

        serialized.FindProperty("startingDurability")
            .intValue = durability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        Assert.AreEqual(
            durability,
            definition.StartingDurability);

        Assert.AreEqual(
            durability,
            definition.MaxDurability);
    }

    [Test]
    public void HasAbility_ReturnsFalseForNone()
    {
        Assert.AreEqual(
            FighterAbilityType.None,
            definition.AbilityType);

        Assert.IsFalse(definition.HasAbility);
    }

    [Test]
    public void HasAbility_ReturnsTrueForAssignedAbility()
    {
        var serialized = new SerializedObject(definition);

        serialized.FindProperty("abilityType").intValue =
            (int)FighterAbilityType.IncreasedHandLimit;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        Assert.AreEqual(
            FighterAbilityType.IncreasedHandLimit,
            definition.AbilityType);

        Assert.IsTrue(definition.HasAbility);
    }

    [Test]
    public void FighterIdentity_ReturnsConfiguredValues()
    {
        var serialized = new SerializedObject(definition);

        serialized.FindProperty("fighterId").stringValue =
            "fighter_abraxas";

        serialized.FindProperty("displayName").stringValue =
            "Abraxas";

        serialized.FindProperty("fighterType").intValue =
            (int)FighterType.Abraxas;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        Assert.AreEqual(
            "fighter_abraxas",
            definition.FighterId);

        Assert.AreEqual(
            "Abraxas",
            definition.DisplayName);

        Assert.AreEqual(
            FighterType.Abraxas,
            definition.FighterType);
    }
}