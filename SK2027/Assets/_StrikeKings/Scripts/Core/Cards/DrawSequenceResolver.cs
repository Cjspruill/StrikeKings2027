using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class DrawSequenceResolver
    {
        private readonly HandDrawResolver drawResolver;
        private readonly DeckRefreshResolver refreshResolver;

        private bool isResolving;

        public int OwnerId =>
            drawResolver.OwnerId;

        internal bool IsResolving =>
    isResolving;

        public DrawSequenceResolver(
            HandDrawResolver drawResolver,
            DeckRefreshResolver refreshResolver)
        {
            this.drawResolver = drawResolver ??
                throw new ArgumentNullException(
                    nameof(drawResolver));

            this.refreshResolver = refreshResolver ??
                throw new ArgumentNullException(
                    nameof(refreshResolver));

            if (drawResolver.OwnerId !=
                refreshResolver.OwnerId)
            {
                throw new ArgumentException(
                    "Draw and refresh systems must share an owner.");
            }

            if (!ReferenceEquals(
                drawResolver.ZoneManager,
                refreshResolver.ZoneManager))
            {
                throw new ArgumentException(
                    "Draw and refresh systems must share a zone manager.");
            }
        }

        internal DrawSequenceResult DrawCards(
            int requestedCount)
        {
            return DrawCards(
                requestedCount,
                DrawPolicy.RespectHandLimit);
        }

        internal DrawSequenceResult DrawCards(
            int requestedCount,
            DrawPolicy policy)
        {
            if (requestedCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestedCount));
            }

            if (!Enum.IsDefined(
                typeof(DrawPolicy),
                policy))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(policy));
            }

            var drawnCards =
                new List<CardInstance>();

            var refreshResults =
                new List<DeckRefreshResult>();

            DrawSequenceResult Finish(
                DrawSequenceOutcome outcome)
            {
                return new DrawSequenceResult(
                    requestedCount,
                    outcome,
                    drawnCards,
                    refreshResults);
            }

            if (isResolving ||
                drawResolver.IsDeckDisposed ||
                refreshResolver.IsDeckDisposed)
            {
                return Finish(
                    DrawSequenceOutcome.TransactionRejected);
            }

            if (requestedCount == 0)
            {
                return Finish(
                    DrawSequenceOutcome.Completed);
            }

            isResolving = true;

            try
            {
                bool refreshAttempted = false;

                while (drawnCards.Count < requestedCount)
                {
                    if (!refreshResolver.IsPlayerActive)
                    {
                        return Finish(
                            DrawSequenceOutcome.PlayerDefeated);
                    }

                    if (drawResolver.IsDeckDisposed ||
                        refreshResolver.IsDeckDisposed)
                    {
                        return Finish(
                            DrawSequenceOutcome.TransactionRejected);
                    }

                    int remainingDemand =
                        requestedCount - drawnCards.Count;

                    int allowedDemand =
                        drawResolver.GetAllowedDrawCount(
                            remainingDemand,
                            policy);

                    if (allowedDemand == 0)
                    {
                        return Finish(
                            DrawSequenceOutcome.HandCapacityReached);
                    }

                    HandDrawResult drawResult =
                        drawResolver.DrawCards(
                            remainingDemand,
                            policy);

                    if (drawResult.TransactionRejected)
                    {
                        return Finish(
                            DrawSequenceOutcome.TransactionRejected);
                    }

                    foreach (var card in drawResult.DrawnCards)
                    {
                        drawnCards.Add(card);
                    }

                    if (!refreshResolver.IsPlayerActive)
                    {
                        return Finish(
                            DrawSequenceOutcome.PlayerDefeated);
                    }

                    if (drawnCards.Count == requestedCount)
                    {
                        return Finish(
                            DrawSequenceOutcome.Completed);
                    }

                    int eligibleDemand =
                        drawResolver.GetAllowedDrawCount(
                            requestedCount - drawnCards.Count,
                            policy);

                    if (eligibleDemand == 0)
                    {
                        return Finish(
                            DrawSequenceOutcome.HandCapacityReached);
                    }

                    if (!drawResult.RequiresDeckRefresh)
                    {
                        if (!drawResult.HasDrawnCards)
                        {
                            return Finish(
                                DrawSequenceOutcome.CardsUnavailable);
                        }

                        continue;
                    }

                    if (refreshAttempted)
                    {
                        return Finish(
                            DrawSequenceOutcome.CardsUnavailable);
                    }

                    refreshAttempted = true;

                    DeckRefreshResult refreshResult =
                        refreshResolver.TryRefresh(
                            eligibleDemand);

                    refreshResults.Add(refreshResult);

                    if (refreshResult.IsDefeated ||
                        !refreshResolver.IsPlayerActive)
                    {
                        return Finish(
                            DrawSequenceOutcome.PlayerDefeated);
                    }

                    if (refreshResult.TransactionRejected)
                    {
                        return Finish(
                            DrawSequenceOutcome.TransactionRejected);
                    }

                    if (!refreshResult.WasRefreshed)
                    {
                        return Finish(
                            DrawSequenceOutcome.CardsUnavailable);
                    }
                }

                return Finish(
                    DrawSequenceOutcome.Completed);
            }
            finally
            {
                isResolving = false;
            }
        }
    }
}