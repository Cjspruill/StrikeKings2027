namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        internal bool CanCommitValidatedReaction(
            SpecialActivationValidationResult validation,
            bool ownsMatchResolution,
            AttackChainResolutionSession session = null,
            AttackAttemptExecution execution = null)
        {
            if (!validation.IsEligibleForCommitment ||
                isCommittingSpecial ||
                IsExecutingSpecial ||
                HasActiveCommitment)
            {
                return false;
            }

            if (ownsMatchResolution
                    ? Match.IsResolving
                    : !Match.IsResolving)
            {
                return false;
            }

            if (HasUnexpectedUnresolvedCards(
                    ownsMatchResolution,
                    session,
                    execution))
            {
                return false;
            }

            var requests = new[]
            {
                new CardTransferRequest(
                    validation.CardInstanceId,
                    CardZone.Hand,
                    CardZone.Resolving)
            };

            if (!Match.ZoneManager.CanTransferCards(
                    requests))
            {
                return false;
            }

            return Allowances.CanCommit(
                validation.PlayerId,
                validation.TurnNumber,
                validation.RoundNumber);
        }
    }
}