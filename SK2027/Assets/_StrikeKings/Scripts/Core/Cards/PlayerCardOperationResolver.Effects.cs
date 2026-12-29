using System;

namespace StrikeKings.Core
{
    public sealed partial class PlayerCardOperationResolver
    {
        internal DrawSequenceResult TryResolveEffectDraw(
            int requestedCount,
            Func<bool> commitEffect)
        {
            if (requestedCount <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestedCount));
            }

            if (commitEffect == null)
            {
                throw new ArgumentNullException(
                    nameof(commitEffect));
            }

            DrawSequenceResult Reject()
            {
                return new DrawSequenceResult(
                    requestedCount,
                    DrawSequenceOutcome.TransactionRejected,
                    Array.Empty<CardInstance>(),
                    Array.Empty<DeckRefreshResult>());
            }

            if (GetOperationBlockReason().HasValue ||
                player.Cards.DrawSequence.IsResolving ||
                player.ZoneManager.IsPublishingChanges ||
                player.ResourceResolver.IsResolvingTransaction)
            {
                return Reject();
            }

            isResolving = true;

            try
            {
                if (!commitEffect())
                    return Reject();

                return player.Cards.DrawSequence.DrawCards(
                    requestedCount,
                    DrawPolicy.Unrestricted);
            }
            finally
            {
                isResolving = false;
            }
        }
    }
}