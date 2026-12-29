namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        internal bool TryExpireBoundaryEffects(
            EffectExpirationBoundary boundary,
            int? expectedActivePlayerId,
            int expectedTurnNumber,
            int expectedRoundNumber,
            out EffectExpirationResult playerOneResult,
            out EffectExpirationResult playerTwoResult)
        {
            playerOneResult = default;
            playerTwoResult = default;

            if (IsResolvingEffectOperation ||
                Match.IsResolving ||
                Match.TurnNumber != expectedTurnNumber ||
                Match.RoundNumber != expectedRoundNumber ||
                Match.ActivePlayerId != expectedActivePlayerId)
            {
                return false;
            }

            if (!CanExpireParticipantEffects(
                    Match.PlayerOne) ||
                !CanExpireParticipantEffects(
                    Match.PlayerTwo))
            {
                return false;
            }

            if (!ValidateExpirationBoundary(boundary))
            {
                return false;
            }

            int? contextPlayerId =
                boundary == EffectExpirationBoundary.RoundEnd ||
                boundary == EffectExpirationBoundary.MatchEnd
                    ? null
                    : Match.ActivePlayerId;

            var context = new EffectExpirationContext(
                boundary,
                Match.TurnNumber,
                Match.RoundNumber,
                contextPlayerId);

            if (!context.IsValid)
            {
                return false;
            }

            playerOneResult =
                Match.PlayerOne.Effects.ExpireAtBoundary(
                    context);

            playerTwoResult =
                Match.PlayerTwo.Effects.ExpireAtBoundary(
                    context);

            return true;
        }

        private bool ValidateExpirationBoundary(
            EffectExpirationBoundary boundary)
        {
            if (boundary ==
                EffectExpirationBoundary.MatchEnd)
            {
                return Match.IsTerminal &&
                       Match.ActivePlayer == null;
            }

            if (!Match.IsActive ||
                Match.ActivePlayer == null ||
                !IsParticipantAvailable(Match.PlayerOne) ||
                !IsParticipantAvailable(Match.PlayerTwo))
            {
                return false;
            }

            switch (boundary)
            {
                case EffectExpirationBoundary.AttackPhaseEnd:

                    return Match.CurrentPhase ==
                        MatchPhase.Cleanup;

                case EffectExpirationBoundary.TurnEnd:

                    return Match.CurrentPhase ==
                        MatchPhase.End;

                case EffectExpirationBoundary.RoundEnd:

                    return Match.CurrentPhase ==
                               MatchPhase.End &&
                           Match.OpeningPlayer != null &&
                           !ReferenceEquals(
                               Match.ActivePlayer,
                               Match.OpeningPlayer);

                default:

                    return false;
            }
        }

        private static bool CanExpireParticipantEffects(
            PlayerState player)
        {
            return player != null &&
                   !player.IsDisposed &&
                   !player.Effects.IsDisposed;
        }
    }
}