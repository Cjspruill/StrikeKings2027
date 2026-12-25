using UnityEngine;

namespace StrikeKings.Core
{
    public abstract class CardData : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string cardId;
        [SerializeField] private string displayName;

        [Header("Presentation")]
        [SerializeField, TextArea(3, 6)]
        private string description;

        [SerializeField] private Sprite artwork;

        public string CardId => cardId;
        public string DisplayName => displayName;
        public string Description => description;
        public Sprite Artwork => artwork;

        public abstract CardType CardType { get; }
    }
}