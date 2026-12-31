using System;
using StrikeKings.Core;

namespace StrikeKings.Infrastructure
{
    // Immutable, presentation-owned launch choices. No physical device refs,
    // runtime cards, controller instances or mutable fighter definitions.
    public sealed class ReleaseMatchSetup
    {
        public MatchMode Mode { get; }
        public MatchInputScheme InputScheme { get; }
        public AIDifficulty Difficulty { get; }
        public int Seed { get; }
        public string PlayerOneFighterId { get; }
        public string PlayerTwoFighterId { get; }
        public int HumanSeat { get; }
        public bool KeyboardOnSecondSeat { get; }
        public bool CaptureAnalytics { get; }

        public ReleaseMatchSetup(MatchMode mode, MatchInputScheme inputScheme, AIDifficulty difficulty,
            int seed, string playerOneFighterId, string playerTwoFighterId,
            int humanSeat = 0, bool keyboardOnSecondSeat = false, bool captureAnalytics = false)
        {
            Mode = mode;
            InputScheme = inputScheme;
            Difficulty = difficulty;
            Seed = seed;
            PlayerOneFighterId = playerOneFighterId;
            PlayerTwoFighterId = playerTwoFighterId;
            HumanSeat = humanSeat;
            KeyboardOnSecondSeat = keyboardOnSecondSeat;
            CaptureAnalytics = captureAnalytics;
        }

        // Changing modes intentionally resets the mode-dependent choices,
        // but preserves fighters, seed and explicit analytics preference.
        public ReleaseMatchSetup WithMode(MatchMode mode)
        {
            if (mode == Mode) return this;
            if (mode != MatchMode.PlayerVsAI && mode != MatchMode.LocalPlayerVsPlayer)
                throw new ArgumentOutOfRangeException(nameof(mode));
            bool pve = mode == MatchMode.PlayerVsAI;
            return new ReleaseMatchSetup(mode,
                pve ? MatchInputScheme.KeyboardMouse : MatchInputScheme.SharedKeyboardMouse,
                pve ? AIDifficulty.Medium : AIDifficulty.None, Seed,
                PlayerOneFighterId, PlayerTwoFighterId, captureAnalytics: CaptureAnalytics);
        }

        // The resulting complete candidate is validated by the flow before
        // it becomes authoritative menu state.
        public ReleaseMatchSetup With(MatchInputScheme? inputScheme = null,
            AIDifficulty? difficulty = null, int? seed = null, string playerOneFighterId = null,
            string playerTwoFighterId = null, int? humanSeat = null,
            bool? keyboardOnSecondSeat = null, bool? captureAnalytics = null)
        {
            var scheme = inputScheme ?? InputScheme;
            bool keyboardSecond = scheme == MatchInputScheme.MixedKeyboardMouseAndGamepad &&
                (keyboardOnSecondSeat ?? KeyboardOnSecondSeat);
            return new ReleaseMatchSetup(Mode, scheme, difficulty ?? Difficulty, seed ?? Seed,
                playerOneFighterId ?? PlayerOneFighterId, playerTwoFighterId ?? PlayerTwoFighterId,
                humanSeat ?? HumanSeat, keyboardSecond, captureAnalytics ?? CaptureAnalytics);
        }

        internal ReleaseSceneLaunchOptions ToLaunchOptions() => new ReleaseSceneLaunchOptions(
            Mode, InputScheme, Difficulty, Seed, PlayerOneFighterId, PlayerTwoFighterId,
            HumanSeat, firstGamepadPairingId: 0, secondGamepadPairingId: 1,
            keyboardOnSecondSeat: KeyboardOnSecondSeat,
            reactionClaimDurationSeconds: MatchSettings.DefaultReactionClaimDurationSeconds);
    }

    public sealed class ReleaseFighterMenuEntry
    {
        public string FighterId { get; }
        public string DisplayName { get; }
        public int StartingDurability { get; }
        public string AbilityDescription { get; }

        internal ReleaseFighterMenuEntry(FighterData fighter)
        {
            FighterId = fighter.FighterId;
            DisplayName = fighter.DisplayName;
            StartingDurability = fighter.StartingDurability;
            AbilityDescription = fighter.AbilityDescription;
        }
    }
}
