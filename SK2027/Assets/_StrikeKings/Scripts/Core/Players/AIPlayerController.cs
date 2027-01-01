using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // P03: AI orchestration only. P04 provides the default scoring policy
    // without obtaining a match, card zone manager, or gameplay RNG.
    // The policy chooses one offered command, or materializes a compact
    // mandatory-cleanup selection from the snapshot's selection contract.
    internal sealed class AIPlayerController : IPlayerController
    {
        public int PlayerId { get; }
        internal Guid MatchId { get; }
        internal AIDifficultyProfile Profile { get; }

        private readonly Func<PlayerDecisionSnapshot, AIDifficultyProfile,
            IReadOnlyList<GameCommand>, GameCommand> select;
        private GameCommandContext? latestContext;
        private readonly HashSet<PlayerDecisionSnapshot> consumedSnapshots =
            new HashSet<PlayerDecisionSnapshot>();
        private readonly HashSet<Guid> emittedIds = new HashSet<Guid>();
        private bool selecting;

        internal AIPlayerController(int playerId, Guid matchId, AIDifficultyProfile profile,
            Func<PlayerDecisionSnapshot, AIDifficultyProfile,
                IReadOnlyList<GameCommand>, GameCommand> policy = null)
        {
            if (playerId < 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            if (matchId == Guid.Empty)
                throw new ArgumentException("Match identity is required.", nameof(matchId));

            PlayerId = playerId;
            MatchId = matchId;
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            select = policy ?? new AIDecisionEngine().Select;
        }

        // One nonblocking decision. Only the trusted host may acquire
        // snapshots, refresh time, or submit the returned command to P07.
        public GameCommand SelectCommand(PlayerDecisionSnapshot decision)
        {
            if (selecting || !Accepts(decision))
                return null;

            if (!latestContext.HasValue || latestContext.Value != decision.Context)
            {
                latestContext = decision.Context;
                consumedSnapshots.Clear();
                emittedIds.Clear();
            }

            if (consumedSnapshots.Contains(decision))
                return null;

            var candidates = new List<GameCommand>();
            for (int index = 0; index < decision.LegalActions.Commands.Count; index++)
            {
                GameCommand offered = decision.LegalActions.Commands[index];
                if (!decision.IsSelectableAction(index) || offered == null || offered.PlayerId != PlayerId ||
                    offered.Context != decision.Context ||
                    emittedIds.Contains(offered.CommandId))
                    continue;

                // Count the ENTIRE declaration, not just its linked subset.
                // Keep non-attack commands and P05's original set unchanged.
                if (offered.Type == GameCommandType.DeclareAttackSequence &&
                    (offered.AttackSequence == null ||
                     offered.AttackSequence.Count > Profile.MaximumCommittedOrdinaryAttacks))
                    continue;

                candidates.Add(offered);
            }

            if (candidates.Count == 0 &&
                !decision.LegalActions.RequiredCleanupDiscardCount.HasValue)
                return null;

            selecting = true;
            try
            {
                GameCommand choice = select(decision, Profile, candidates.AsReadOnly());
                if (choice == null || choice.PlayerId != PlayerId ||
                    choice.Context != decision.Context)
                    return null;

                if (choice.Type == GameCommandType.ResolveMandatoryCleanup)
                {
                    if (!decision.LegalActions.ContainsMandatoryCleanupSelection(
                            choice.CleanupCardInstanceIds))
                        return null;

                    // The policy chooses the ordered IDs, not the final
                    // command identity. Rematerialize through the contract.
                    choice = decision.LegalActions.CreateMandatoryCleanupCommand(
                        Guid.NewGuid(), choice.CleanupCardInstanceIds);
                }
                else
                {
                    // Only an exact offered object from this filtered
                    // candidate list can be emitted. No fabricated commands
                    // or cap-bypassing selection from the unfiltered snapshot.
                    if (!candidates.Contains(choice))
                        return null;
                }

                if (!emittedIds.Add(choice.CommandId))
                    return null;

                consumedSnapshots.Add(decision);
                return choice;
            }
            finally
            {
                selecting = false;
            }
        }

        private bool Accepts(PlayerDecisionSnapshot decision)
        {
            if (decision == null || decision.PlayerId != PlayerId ||
                !decision.Context.IsValid || decision.Context.MatchId != MatchId ||
                !decision.LegalActions.HasActions)
                return false;

            if (!latestContext.HasValue)
                return true;

            return decision.Context.DecisionVersion > latestContext.Value.DecisionVersion ||
                decision.Context == latestContext.Value;
        }
    }
}

