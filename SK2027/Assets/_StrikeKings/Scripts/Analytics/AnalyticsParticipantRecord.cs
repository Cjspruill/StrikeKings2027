using System;

namespace StrikeKings.Analytics
{
    public sealed class AnalyticsParticipantRecord
    {
        public int PlayerIndex { get; }
        public string FighterId { get; }
        public string ControllerType { get; }
        public string AIDifficulty { get; }
        public int StartingDurability { get; }

        public AnalyticsParticipantRecord(
            int playerIndex,
            string fighterId,
            string controllerType,
            string aiDifficulty,
            int startingDurability)
        {
            if (playerIndex < 0 || playerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));

            if (string.IsNullOrWhiteSpace(fighterId))
                throw new ArgumentException(
                    "Fighter ID is required.",
                    nameof(fighterId));

            if (controllerType != "Human" &&
                controllerType != "AI")
                throw new ArgumentException(
                    "Invalid controller type.",
                    nameof(controllerType));

            if (controllerType == "AI" &&
                string.IsNullOrWhiteSpace(aiDifficulty))
                throw new ArgumentException(
                    "AI difficulty is required.",
                    nameof(aiDifficulty));

            if (controllerType == "Human" &&
                !string.IsNullOrEmpty(aiDifficulty))
                throw new ArgumentException(
                    "Human participants cannot have AI difficulty.",
                    nameof(aiDifficulty));

            if (startingDurability <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(startingDurability));

            PlayerIndex = playerIndex;
            FighterId = fighterId;
            ControllerType = controllerType;
            AIDifficulty = aiDifficulty ?? string.Empty;
            StartingDurability = startingDurability;
        }
    }
}