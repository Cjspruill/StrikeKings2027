namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        internal bool TryBindTurnStartEffects(
            int expectedPlayerId,
            int expectedTurnNumber,
            int expectedRoundNumber)
        {
            if (!TryValidateLifetimeBindingContext(
                expectedPlayerId,
                expectedTurnNumber,
                expectedRoundNumber,
                MatchPhase.BeginDraw,
                out PlayerState owner))
            {
                return false;
            }

            return TryBindPendingLifetime(
                       owner,
                       owner.Effects.ActiveSpecial,
                       MatchPhase.BeginDraw) &&
                   TryBindPendingLifetime(
                       owner,
                       owner.Effects.ActiveFinisher,
                       MatchPhase.BeginDraw);
        }

        internal bool TryBindAttackPhaseEffects(
            int expectedPlayerId,
            int expectedTurnNumber,
            int expectedRoundNumber)
        {
            if (!TryValidateLifetimeBindingContext(
                expectedPlayerId,
                expectedTurnNumber,
                expectedRoundNumber,
                MatchPhase.Attack,
                out PlayerState owner))
            {
                return false;
            }

            if (Match.HasCommittedAttackThisTurn)
            {
                return false;
            }

            return TryBindPendingLifetime(
                       owner,
                       owner.Effects.ActiveSpecial,
                       MatchPhase.Attack) &&
                   TryBindPendingLifetime(
                       owner,
                       owner.Effects.ActiveFinisher,
                       MatchPhase.Attack);
        }

        private bool TryValidateLifetimeBindingContext(
            int expectedPlayerId,
            int expectedTurnNumber,
            int expectedRoundNumber,
            MatchPhase requiredPhase,
            out PlayerState owner)
        {
            owner = null;

            if (IsResolvingEffectOperation ||
                !Match.IsActive ||
                Match.IsResolving ||
                !IsParticipantAvailable(Match.PlayerOne) ||
                !IsParticipantAvailable(Match.PlayerTwo))
            {
                return false;
            }

            if (Match.ActivePlayerId != expectedPlayerId ||
                Match.TurnNumber != expectedTurnNumber ||
                Match.RoundNumber != expectedRoundNumber ||
                Match.CurrentPhase != requiredPhase)
            {
                return false;
            }

            return Match.TryGetPlayer(
                expectedPlayerId,
                out owner);
        }

        private bool TryBindPendingLifetime(
            PlayerState owner,
            EffectInstance instance,
            MatchPhase phase)
        {
            if (instance == null ||
                !instance.IsActive ||
                instance.BoundTurnNumber.HasValue)
            {
                return true;
            }

            if (Match.RoundNumber <
                instance.ActivationRoundNumber)
            {
                return false;
            }

            bool eligible = instance.Lifetime switch
            {
                EffectLifetime.NextAffectedTurnEnd =>
                    phase == MatchPhase.BeginDraw &&
                    Match.TurnNumber >
                        instance.ActivationTurnNumber,

                EffectLifetime.NextAffectedAttackPhaseEnd =>
                    phase == MatchPhase.Attack &&
                    Match.TurnNumber >
                        instance.ActivationTurnNumber,

                EffectLifetime.NextEligibleOwnerAttackPhaseEnd =>
                    phase == MatchPhase.Attack &&
                    Match.TurnNumber >=
                        instance.ActivationTurnNumber,

                _ => false
            };

            if (!eligible)
            {
                return true;
            }

            return owner.Effects.TryBindLifetimeTurn(
                instance,
                owner.PlayerId,
                Match.TurnNumber);
        }
    }
}