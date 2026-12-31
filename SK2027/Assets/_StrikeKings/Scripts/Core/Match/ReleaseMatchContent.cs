using System;
using System.Collections.Generic;
using UnityEngine;

namespace StrikeKings.Core
{
    // Explicit shared static content. Each created controller owns a new runtime match.
    [CreateAssetMenu(fileName = "ReleaseMatchContent", menuName = "Strike Kings/Databases/Release Match Content")]
    public sealed class ReleaseMatchContent : ScriptableObject
    {
        [SerializeField] private CardDatabase cardDatabase;
        [SerializeField] private EffectDefinitionCatalog effectCatalog;
        [SerializeField] private List<FighterData> fighters = new List<FighterData>();

        public CardDatabase CardDatabase => cardDatabase;
        public EffectDefinitionCatalog EffectCatalog => effectCatalog;
        public IReadOnlyList<FighterData> Fighters => fighters.AsReadOnly();

        public MatchSettings CreateSettings(MatchMode mode, MatchInputScheme inputScheme,
            AIDifficulty difficulty, int seed, string playerOneFighterId, string playerTwoFighterId,
            float reactionClaimDurationSeconds = MatchSettings.DefaultReactionClaimDurationSeconds)
        {
            ValidateReferences();
            var first = ResolveFighter(playerOneFighterId, nameof(playerOneFighterId));
            var second = ResolveFighter(playerTwoFighterId, nameof(playerTwoFighterId));
            return new MatchSettings(mode, inputScheme, difficulty, seed,
                cardDatabase, first, second, reactionClaimDurationSeconds, effectCatalog);
        }

        // Caller initializes and disposes the returned controller, and owns any decision host.
        public MatchController CreateController(MatchMode mode, MatchInputScheme inputScheme,
            AIDifficulty difficulty, int seed, string playerOneFighterId, string playerTwoFighterId,
            float reactionClaimDurationSeconds = MatchSettings.DefaultReactionClaimDurationSeconds)
        {
            var settings = CreateSettings(mode, inputScheme, difficulty, seed,
                playerOneFighterId, playerTwoFighterId, reactionClaimDurationSeconds);
            return MatchController.CreateReactionAware(settings);
        }

        private void ValidateReferences()
        {
            if (cardDatabase == null || effectCatalog == null)
                throw new InvalidOperationException("Release card and effect catalogs must be assigned.");
            if (fighters == null || fighters.Count != 8)
                throw new InvalidOperationException("Release content requires eight fighter definitions.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fighter in fighters)
            {
                if (fighter == null || string.IsNullOrWhiteSpace(fighter.FighterId) ||
                    !ids.Add(fighter.FighterId))
                    throw new InvalidOperationException("Release fighter references must have unique nonempty IDs.");
            }
        }

        private FighterData ResolveFighter(string fighterId, string parameter)
        {
            foreach (var fighter in fighters)
                if (string.Equals(fighter.FighterId, fighterId, StringComparison.Ordinal))
                    return fighter;
            throw new ArgumentException("Fighter ID is not present in release content.", parameter);
        }
    }
}
