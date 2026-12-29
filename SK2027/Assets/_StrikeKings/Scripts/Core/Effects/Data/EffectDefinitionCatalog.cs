using System.Collections.Generic;
using UnityEngine;

namespace StrikeKings.Core
{
    [CreateAssetMenu(
        fileName = "EffectDefinitionCatalog",
        menuName = "Strike Kings/Databases/Effect Catalog")]
    public sealed class EffectDefinitionCatalog :
        ScriptableObject
    {
        [SerializeField]
        private List<EffectData> definitions =
            new List<EffectData>();

        public IReadOnlyList<EffectData> Definitions =>
            definitions.AsReadOnly();

        public EffectDefinitionLookup CreateLookup()
        {
            return new EffectDefinitionLookup(
                definitions);
        }
    }
}