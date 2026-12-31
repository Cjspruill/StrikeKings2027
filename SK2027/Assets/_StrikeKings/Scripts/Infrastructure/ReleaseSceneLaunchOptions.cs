using System;
using StrikeKings.Core;
using UnityEngine;

namespace StrikeKings.Infrastructure
{
    [Serializable]
    public sealed class ReleaseSceneLaunchOptions
    {
        [SerializeField] private MatchMode mode = MatchMode.PlayerVsAI;
        [SerializeField] private MatchInputScheme inputScheme = MatchInputScheme.KeyboardMouse;
        [SerializeField] private AIDifficulty difficulty = AIDifficulty.Medium;
        [SerializeField] private int seed = 123;
        [SerializeField] private string playerOneFighterId = "fighter_abraxas";
        [SerializeField] private string playerTwoFighterId = "fighter_bones";
        [SerializeField] private int humanSeat = 0;
        [SerializeField] private int firstGamepadPairingId = 0;
        [SerializeField] private int secondGamepadPairingId = 1;
        [SerializeField] private bool keyboardOnSecondSeat;
        [SerializeField] private float reactionClaimDurationSeconds = MatchSettings.DefaultReactionClaimDurationSeconds;

        public ReleaseSceneLaunchOptions() { }

        public ReleaseSceneLaunchOptions(MatchMode mode, MatchInputScheme inputScheme,
            AIDifficulty difficulty, int seed, string playerOneFighterId, string playerTwoFighterId,
            int humanSeat = 0, int firstGamepadPairingId = 0, int secondGamepadPairingId = 1,
            bool keyboardOnSecondSeat = false,
            float reactionClaimDurationSeconds = MatchSettings.DefaultReactionClaimDurationSeconds)
        {
            this.mode = mode;
            this.inputScheme = inputScheme;
            this.difficulty = difficulty;
            this.seed = seed;
            this.playerOneFighterId = playerOneFighterId;
            this.playerTwoFighterId = playerTwoFighterId;
            this.humanSeat = humanSeat;
            this.firstGamepadPairingId = firstGamepadPairingId;
            this.secondGamepadPairingId = secondGamepadPairingId;
            this.keyboardOnSecondSeat = keyboardOnSecondSeat;
            this.reactionClaimDurationSeconds = reactionClaimDurationSeconds;
        }

        // Rematch uses a private snapshot, not the mutable inspector instance.
        internal ReleaseSceneLaunchOptions CopyForReplay() => new ReleaseSceneLaunchOptions(
            mode, inputScheme, difficulty, seed, playerOneFighterId, playerTwoFighterId,
            humanSeat, firstGamepadPairingId, secondGamepadPairingId,
            keyboardOnSecondSeat, reactionClaimDurationSeconds);

        // Logical pairings only. Physical device assignment is a separate
        // trusted input-adapter task, and these IDs are not Unity device IDs.
        internal ReleaseMatchSession Create(ReleaseMatchContent content, Action<MatchController> beforeInitialize)
        {
            if (mode == MatchMode.PlayerVsAI)
            {
                var device = inputScheme == MatchInputScheme.Gamepad
                    ? LocalInputDevice.Gamepad(firstGamepadPairingId) : LocalInputDevice.KeyboardMouse;
                return ReleaseMatchSession.StartPlayerVsAI(content, inputScheme, difficulty, seed,
                    playerOneFighterId, playerTwoFighterId, humanSeat, device,
                    reactionClaimDurationSeconds, beforeInitialize);
            }
            if (mode != MatchMode.LocalPlayerVsPlayer)
                throw new ArgumentOutOfRangeException(nameof(mode));
            if (difficulty != AIDifficulty.None)
                throw new ArgumentException("Local multiplayer must use AI difficulty None.");

            LocalInputDevice first, second;
            switch (inputScheme)
            {
                case MatchInputScheme.SharedKeyboardMouse:
                    first = second = LocalInputDevice.KeyboardMouse;
                    break;
                case MatchInputScheme.TwoGamepads:
                    first = LocalInputDevice.Gamepad(firstGamepadPairingId);
                    second = LocalInputDevice.Gamepad(secondGamepadPairingId);
                    break;
                case MatchInputScheme.MixedKeyboardMouseAndGamepad:
                    first = keyboardOnSecondSeat ? LocalInputDevice.Gamepad(firstGamepadPairingId)
                        : LocalInputDevice.KeyboardMouse;
                    second = keyboardOnSecondSeat ? LocalInputDevice.KeyboardMouse
                        : LocalInputDevice.Gamepad(secondGamepadPairingId);
                    break;
                default:
                    throw new ArgumentException("Invalid local input scheme.");
            }
            return ReleaseMatchSession.StartLocal(content, inputScheme, seed,
                playerOneFighterId, playerTwoFighterId, first, second,
                reactionClaimDurationSeconds, beforeInitialize);
        }
    }
}
