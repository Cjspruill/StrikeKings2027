using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed class ReactionClosure
    {
        public int WindowId { get; }

        public ReactionOpportunityContext Context { get; }

        public ReactionWindowCloseReason Reason { get; }

        public IReadOnlyList<SpecialCardFinalization>
            SpecialFinalizations
        {
            get;
        }

        public int CommittedSpecialCount =>
            SpecialFinalizations.Count;

        public int AuthorizedPlayerId =>
            Context.AuthorizedPlayerId;

        public int TurnNumber =>
            Context.TurnNumber;

        public int RoundNumber =>
            Context.RoundNumber;

        public SpecialActivationTiming Timing =>
            Context.Timing;

        public int? SequenceId =>
            Context.SequenceId;

        public int? AttemptIndex =>
            Context.AttemptIndex;

        internal ReactionClosure(
            ReactionWindow window,
            ReactionOpportunityContext context,
            IEnumerable<SpecialCardFinalization>
                specialFinalizations = null)
        {
            if (window == null)
            {
                throw new ArgumentNullException(
                    nameof(window));
            }

            Context = context ??
                throw new ArgumentNullException(
                    nameof(context));

            if (!window.IsClosed ||
                !context.MatchesWindow(window))
            {
                throw new ArgumentException(
                    "A closure requires a closed reaction " +
                    "window with matching context.");
            }

            WindowId = window.WindowId;
            Reason = window.CloseReason;

            var finalizations =
                new List<SpecialCardFinalization>();

            if (specialFinalizations != null)
            {
                foreach (SpecialCardFinalization
                    finalization in specialFinalizations)
                {
                    if (finalization == null ||
                        !ReferenceEquals(
                            finalization.Commitment.Match,
                            context.Match) ||
                        finalization.PlayerId !=
                            context.AuthorizedPlayerId ||
                        finalization.TurnNumber !=
                            context.TurnNumber ||
                        finalization.RoundNumber !=
                            context.RoundNumber ||
                        finalization.Commitment.Timing !=
                            context.Timing ||
                        !ReferenceEquals(
                            finalization.Commitment.Session,
                            context.Session) ||
                        !ReferenceEquals(
                            finalization.Commitment.Execution,
                            context.Execution) ||
                        !ReferenceEquals(
                            finalization.Commitment.Attack,
                            context.Attack) ||
                        !finalization.Commitment.IsFinalized ||
                        finalizations.Contains(finalization))
                    {
                        throw new ArgumentException(
                            "Invalid Special finalization " +
                            "for reaction closure.",
                            nameof(specialFinalizations));
                    }

                    finalizations.Add(finalization);
                }
            }

            SpecialFinalizations =
                finalizations.AsReadOnly();
        }
    }
}