using UnityEngine;

namespace StrikeKings.Core
{
    [CreateAssetMenu(
        fileName = "NewFighter",
        menuName = "Strike Kings/Fighters/Fighter")]
    public sealed class FighterData : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string fighterId;
        [SerializeField] private FighterType fighterType;
        [SerializeField] private string displayName;

        [Header("Presentation")]
        [SerializeField] private Sprite artwork;

        [SerializeField, TextArea(3, 6)]
        private string abilityDescription;

        [Header("Base Gameplay Values")]
        [SerializeField, Min(1)]
        private int startingDurability = 50;

        [Header("Ability Configuration")]
        [SerializeField]
        private FighterAbilityType abilityType;

        public string FighterId => fighterId;

        public FighterType FighterType => fighterType;

        public string DisplayName => displayName;

        public Sprite Artwork => artwork;

        public string AbilityDescription =>
            abilityDescription;

        public int StartingDurability =>
            startingDurability;

        public int MaxDurability =>
            startingDurability;

        public FighterAbilityType AbilityType =>
            abilityType;

        public bool HasAbility =>
            abilityType != FighterAbilityType.None;
    }
}