namespace StrikeKings.Core
{
    public sealed partial class AttackValidator
    {
        public AttackValidationResult ValidateCardSelections(
            int attackerId,
            int defenderId,
            AttackSequenceSelection sequence)
        {
            AttackValidationResult context =
                ValidateDeclarationContext(
                    attackerId,
                    defenderId);

            if (!context.IsValid)
                return context;

            AttackValidationResult Finish(
                AttackValidationOutcome outcome,
                int? rejectedIndex = null,
                int? rejectedCardId = null)
            {
                return new AttackValidationResult(
                    outcome,
                    attackerId,
                    defenderId,
                    context.TurnNumber,
                    context.RoundNumber,
                    rejectedIndex,
                    rejectedCardId);
            }

            if (sequence == null)
            {
                return Finish(
                    AttackValidationOutcome.MissingSequence);
            }

            CardZoneManager zones = Match.ZoneManager;

            for (int i = 0; i < sequence.Count; i++)
            {
                AttackSelection selection = sequence.Selections[i];

                int instanceId = selection.CardInstanceId;

                if (!zones.TryGetZone(
                    instanceId,
                    out CardZone zone))
                {
                    return Finish(
                        AttackValidationOutcome.UnknownCard,
                        i,
                        instanceId);
                }

                CardInstance card = zones.GetCard(instanceId);

                if (card.OwnerId != attackerId)
                {
                    return Finish(
                        AttackValidationOutcome.WrongCardOwner,
                        i,
                        instanceId);
                }

                if (card.CardType != CardType.Attack ||
                    !(card.Definition is AttackCardData))
                {
                    return Finish(
                        AttackValidationOutcome.InvalidCardType,
                        i,
                        instanceId);
                }

                if (zone != CardZone.Hand)
                {
                    return Finish(
                        AttackValidationOutcome.CardNotInHand,
                        i,
                        instanceId);
                }
            }

            return Finish(AttackValidationOutcome.Valid);
        }
    }
}