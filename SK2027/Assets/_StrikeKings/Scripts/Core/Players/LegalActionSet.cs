using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // A participant-scoped snapshot, not a permission token. Command
    // execution must revalidate the context and current match state.
    internal sealed class LegalActionSet
    {
        internal int PlayerId { get; }
        internal GameCommandContext Context { get; }

        // Fully specified candidates, including ordered attack sequences
        // and reaction choices. Mandatory cleanup is represented below.
        internal IReadOnlyList<GameCommand> Commands { get; }

        // Null: no mandatory cleanup decision. Zero: an explicit empty
        // selection is required to complete cleanup.
        internal int? RequiredCleanupDiscardCount { get; }
        internal IReadOnlyList<int> EligibleMandatoryCleanupCardIds { get; }

        internal bool HasActions =>
            Commands.Count > 0 || RequiredCleanupDiscardCount.HasValue;

        internal LegalActionSet(
            int playerId,
            GameCommandContext context,
            IReadOnlyList<GameCommand> commands,
            int? requiredCleanupDiscardCount = null,
            IReadOnlyList<int> eligibleMandatoryCleanupCardIds = null)
        {
            PlayerId = playerId;
            Context = context;
            Commands = new List<GameCommand>(commands).AsReadOnly();

            RequiredCleanupDiscardCount = requiredCleanupDiscardCount;
            EligibleMandatoryCleanupCardIds =
                eligibleMandatoryCleanupCardIds == null
                    ? Array.Empty<int>()
                    : (IReadOnlyList<int>)new List<int>(
                        eligibleMandatoryCleanupCardIds).AsReadOnly();
        }

        // A compact selection contract avoids enumerating every possible
        // discard combination. Preserve the caller's chosen discard order.
        internal bool ContainsMandatoryCleanupSelection(
            IReadOnlyList<int> selectedInstanceIds)
        {
            if (!RequiredCleanupDiscardCount.HasValue ||
                selectedInstanceIds == null ||
                selectedInstanceIds.Count != RequiredCleanupDiscardCount.Value)
            {
                return false;
            }

            var eligible = new HashSet<int>(EligibleMandatoryCleanupCardIds);
            var seen = new HashSet<int>();

            foreach (int id in selectedInstanceIds)
            {
                if (!eligible.Contains(id) || !seen.Add(id))
                    return false;
            }

            return true;
        }

        // This checks only the snapshot's selection contract. The returned
        // command still needs live authority and legality checks (P07).
        internal GameCommand CreateMandatoryCleanupCommand(
            Guid commandId, IReadOnlyList<int> selectedInstanceIds)
        {
            if (!RequiredCleanupDiscardCount.HasValue)
                throw new InvalidOperationException(
                    "No mandatory cleanup decision is available.");

            if (!ContainsMandatoryCleanupSelection(selectedInstanceIds))
                throw new ArgumentException(
                    "Select exactly the required number of distinct eligible cards.",
                    nameof(selectedInstanceIds));

            return GameCommand.ResolveMandatoryCleanup(
                commandId, PlayerId, Context, selectedInstanceIds);
        }
    }
}
