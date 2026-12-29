using System;

namespace StrikeKings.Core
{
    public sealed class MatchSettings
    {
        public const float DefaultReactionClaimDurationSeconds = 3f;

        public MatchMode Mode { get; }

        public MatchInputScheme InputScheme { get; }

        public AIDifficulty Difficulty { get; }

        public int Seed { get; }

        public CardDatabase CardDatabase { get; }

        public EffectDefinitionCatalog EffectDefinitionCatalog
        {
            get;
        }

        public FighterData PlayerOneFighter { get; }

        public FighterData PlayerTwoFighter { get; }

        public float ReactionClaimDurationSeconds { get; }

        public bool IsPlayerVsAI =>
            Mode == MatchMode.PlayerVsAI;

        public bool IsLocalPlayerVsPlayer =>
            Mode == MatchMode.LocalPlayerVsPlayer;

        public MatchSettings(
            MatchMode mode,
            MatchInputScheme inputScheme,
            AIDifficulty difficulty,
            int seed,
            CardDatabase cardDatabase,
            FighterData playerOneFighter,
            FighterData playerTwoFighter,
           float reactionClaimDurationSeconds =
    DefaultReactionClaimDurationSeconds,
EffectDefinitionCatalog effectDefinitionCatalog = null)
        {
            ValidateMode(mode);

            ValidateInputScheme(
                mode,
                inputScheme);

            ValidateDifficulty(
                mode,
                difficulty);

            if (cardDatabase == null)
            {
                throw new ArgumentNullException(
                    nameof(cardDatabase));
            }

            if (playerOneFighter == null)
            {
                throw new ArgumentNullException(
                    nameof(playerOneFighter));
            }

            if (playerTwoFighter == null)
            {
                throw new ArgumentNullException(
                    nameof(playerTwoFighter));
            }

            if (float.IsNaN(reactionClaimDurationSeconds) ||
                float.IsInfinity(reactionClaimDurationSeconds) ||
                reactionClaimDurationSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reactionClaimDurationSeconds));
            }

            Mode = mode;
            InputScheme = inputScheme;
            Difficulty = difficulty;
            Seed = seed;
            CardDatabase = cardDatabase;
            PlayerOneFighter = playerOneFighter;
            PlayerTwoFighter = playerTwoFighter;

            ReactionClaimDurationSeconds =
                reactionClaimDurationSeconds;

            EffectDefinitionCatalog = effectDefinitionCatalog;
        }

        private static void ValidateMode(
            MatchMode mode)
        {
            if (mode != MatchMode.PlayerVsAI &&
                mode != MatchMode.LocalPlayerVsPlayer)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(mode));
            }
        }

        private static void ValidateInputScheme(
            MatchMode mode,
            MatchInputScheme inputScheme)
        {
            bool valid = mode switch
            {
                MatchMode.PlayerVsAI =>
                    inputScheme == MatchInputScheme.KeyboardMouse ||
                    inputScheme == MatchInputScheme.Gamepad,

                MatchMode.LocalPlayerVsPlayer =>
                    inputScheme == MatchInputScheme.SharedKeyboardMouse ||
                    inputScheme == MatchInputScheme.TwoGamepads ||
                    inputScheme == MatchInputScheme.MixedKeyboardMouseAndGamepad,

                _ => false
            };

            if (!valid)
            {
                throw new ArgumentException(
                    "Input scheme is incompatible with the match mode.",
                    nameof(inputScheme));
            }
        }

        private static void ValidateDifficulty(
            MatchMode mode,
            AIDifficulty difficulty)
        {
            bool valid = mode switch
            {
                MatchMode.PlayerVsAI =>
                    difficulty == AIDifficulty.Easy ||
                    difficulty == AIDifficulty.Medium ||
                    difficulty == AIDifficulty.Hard,

                MatchMode.LocalPlayerVsPlayer =>
                    difficulty == AIDifficulty.None,

                _ => false
            };

            if (!valid)
            {
                throw new ArgumentException(
                    "AI difficulty is incompatible with the match mode.",
                    nameof(difficulty));
            }
        }
    }
}