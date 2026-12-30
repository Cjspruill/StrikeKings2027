using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed partial class ReactionManager
    {
        private bool isProcessingSelection;

        private SpecialCardCommitment pendingCommitment;

        private EffectData pendingDefinition;

        private SpecialCardExecutionResult? pendingExecution;

        private readonly List<SpecialCardFinalization>
            completedSpecials =
                new List<SpecialCardFinalization>();

        public bool IsProcessingSelection =>
            isProcessingSelection;

        public bool HasPendingSpecialCommitment =>
            pendingCommitment != null;

        internal ReactionSelectionResult
            TrySelectReactionChoice(
                int expectedWindowId,
                int playerId,
                ReactionChoice choice)
        {
            ReactionSelectionResult committed =
                TryCommitSelection(
                    expectedWindowId,
                    playerId,
                    choice);

            if (committed.Outcome !=
                ReactionSelectionOutcome.Committed)
            {
                return committed;
            }

            return TryCompleteSelection(
                expectedWindowId);
        }

        internal ReactionSelectionResult TryCommitSelection(
            int expectedWindowId,
            int playerId,
            ReactionChoice choice)
        {
            if (GameplayObserverMutationGuard.IsActive || isProcessingSelection ||
                (controller.RequiresScheduledReactions &&
                 (controller.IsExecutingCommand ||
                  controller.IsInitializingMatch ||
                  controller.ZoneManager.IsPublishingChanges)))
            {
                return new ReactionSelectionResult(
                    ReactionSelectionOutcome
                        .ResolutionInProgress,
                    expectedWindowId,
                    choice);
            }

            if (!controller.IsAuthorizedReactionManager(this) ||
                !MatchesWindow(expectedWindowId) ||
                pendingCommitment != null ||
                !IsUsableContext(activeContext) ||
                !ownership.CanSelectReactionChoice(
                    expectedWindowId,
                    playerId))
            {
                return new ReactionSelectionResult(
                    ReactionSelectionOutcome.InvalidContext,
                    expectedWindowId,
                    choice);
            }

            if (!validator.TryValidateSelection(
                    activeContext,
                    activeWindow,
                    expectedWindowId,
                    playerId,
                    choice,
                    out EffectData definition))
            {
                return new ReactionSelectionResult(
                    ReactionSelectionOutcome
                        .ValidationRejected,
                    expectedWindowId,
                    choice);
            }

            if (!activeWindow.TryBeginResolution(
                    expectedWindowId,
                    playerId,
                    choice))
            {
                return new ReactionSelectionResult(
                    ReactionSelectionOutcome
                        .ValidationRejected,
                    expectedWindowId,
                    choice);
            }

            isProcessingSelection = true;

            pendingDefinition = definition;

            SpecialCardCommitment previousCommitment =
                controller.SpecialCards.ActiveCommitment;

            try
            {
                SpecialCardCommitmentResult committed =
                    controller.DispatchSpecialReactionOperation(
                        this,
                        SpecialReactionAuthorityOperation.Commit,
                        () => CommitSelectedSpecial(choice));

                if (!committed.Success)
                {
                    RestoreUncommittedSelection(
                        expectedWindowId,
                        choice);

                    return new ReactionSelectionResult(
                        ReactionSelectionOutcome
                            .CommitmentRejected,
                        expectedWindowId,
                        choice,
                        commitmentResult: committed);
                }

                pendingCommitment =
                    committed.Commitment;

                RecordSubmittedGameplayReaction(pendingCommitment);

                return new ReactionSelectionResult(
                    ReactionSelectionOutcome.Committed,
                    expectedWindowId,
                    choice,
                    commitment: pendingCommitment,
                    commitmentResult: committed);
            }
            catch
            {
                // Preserve an irreversible commitment if
                // an exception occurred after its creation.
                SpecialCardCommitment candidate =
                    controller.SpecialCards.ActiveCommitment;

                if (candidate != null &&
                    !ReferenceEquals(
                        candidate,
                        previousCommitment) &&
                    ReferenceEquals(candidate.Match, Match) &&
                    candidate.PlayerId == playerId &&
                    candidate.CardInstanceId ==
                        choice.CardInstanceId &&
                    candidate.Choice == choice.Choice &&
                    candidate.TurnNumber ==
                        activeContext.TurnNumber &&
                    candidate.RoundNumber ==
                        activeContext.RoundNumber &&
                    candidate.Timing ==
                        activeContext.Timing &&
                    ReferenceEquals(
                        candidate.Session,
                        activeContext.Session))
                {
                    pendingCommitment = candidate;
                    RecordSubmittedGameplayReaction(pendingCommitment);
                }
                else
                {
                    RestoreUncommittedSelection(
                        expectedWindowId,
                        choice);
                }

                throw;
            }
            finally
            {
                isProcessingSelection = false;
                controller.CompleteTerminalReactionLifecycle();
            }
        }

        private SpecialCardCommitmentResult
            CommitSelectedSpecial(
                ReactionChoice choice)
        {
            if (activeContext.IsLiveAttack)
            {
                return controller.SpecialCards
                    .TryCommitLiveAttackSpecial(
                        activeContext.AuthorizedPlayerId,
                        choice.CardInstanceId,
                        activeContext.TurnNumber,
                        activeContext.RoundNumber,
                        activeContext.Timing,
                        activeContext.Session,
                        activeContext.AttemptIndex.Value,
                        activeContext.Execution,
                        activeContext.Attack,
                        choice.Choice);
            }

            return controller.SpecialCards
                .TryCommitOpenPhaseSpecial(
                    activeContext.AuthorizedPlayerId,
                    choice.CardInstanceId,
                    activeContext.TurnNumber,
                    activeContext.RoundNumber,
                    activeContext.Timing,
                    choice.Choice);
        }

        internal ReactionSelectionResult
            TryCompleteSelection(int expectedWindowId)
        {
            if (GameplayObserverMutationGuard.IsActive || isProcessingSelection ||
                (controller.RequiresScheduledReactions &&
                 (controller.IsExecutingCommand ||
                  controller.IsInitializingMatch ||
                  controller.ZoneManager.IsPublishingChanges)))
            {
                return new ReactionSelectionResult(
                    ReactionSelectionOutcome
                        .ResolutionInProgress,
                    expectedWindowId);
            }

            if (!controller.IsAuthorizedReactionManager(this) ||
                !MatchesWindow(expectedWindowId) ||
                activeWindow.State !=
                    ReactionWindowState.Resolving ||
                !activeWindow.SelectedChoice.HasValue ||
                pendingCommitment == null ||
                controller.IsDisposed ||
                !ReferenceEquals(
                    controller.SpecialCards.ActiveCommitment,
                    pendingCommitment))
            {
                return new ReactionSelectionResult(
                    ReactionSelectionOutcome.InvalidContext,
                    expectedWindowId);
            }

            ReactionChoice choice =
                activeWindow.SelectedChoice.Value;

            if (pendingCommitment.CardInstanceId !=
                    choice.CardInstanceId ||
                pendingCommitment.Choice != choice.Choice)
            {
                return new ReactionSelectionResult(
                    ReactionSelectionOutcome.InvalidContext,
                    expectedWindowId,
                    choice);
            }

            SpecialCardCommitment commitment =
                pendingCommitment;

            isProcessingSelection = true;

            try
            {
                if (commitment.State ==
                    SpecialCardCommitmentState.Committed)
                {
                    ExecutePendingSpecial(commitment);
                }

                SpecialCardFinalizationResult?
                    finalizationResult = null;

                if (!commitment.IsFinalized)
                {
                    finalizationResult =
                        controller.DispatchSpecialReactionOperation(
                            this,
                            SpecialReactionAuthorityOperation.Finalize,
                            () => controller.SpecialCards
                                .TryFinalizeCommittedSpecial(commitment));

                    if (!finalizationResult.Value.Success)
                    {
                        return new ReactionSelectionResult(
                            ReactionSelectionOutcome
                                .FinalizationPending,
                            expectedWindowId,
                            choice,
                            commitment,
                            executionResult: pendingExecution,
                            finalizationResult:
                                finalizationResult);
                    }
                }

                SpecialCardFinalization finalization =
                    commitment.Finalization;

                if (finalization == null)
                {
                    return new ReactionSelectionResult(
                        ReactionSelectionOutcome
                            .FinalizationPending,
                        expectedWindowId,
                        choice,
                        commitment,
                        executionResult: pendingExecution,
                        finalizationResult:
                            finalizationResult);
                }

                // The card is finalized at this point even if resource
                // victory dispatch needs a retry. Publish once before victory.
                RecordResolvedGameplayReaction(finalization);

                ResourceVictoryCommandResult victory = null;

                if (finalization
                    .RequiresDeckExhaustionVictory)
                {
                    victory =
                        controller.ResolveReactionSpecialVictoryFromManager(
                            this, finalization);

                    if (!victory.IsMatchCompleted)
                    {
                        return new ReactionSelectionResult(
                            ReactionSelectionOutcome
                                .VictoryPending,
                            expectedWindowId,
                            choice,
                            commitment,
                            executionResult: pendingExecution,
                            finalizationResult:
                                finalizationResult,
                            finalization: finalization,
                            victoryResult: victory);
                    }
                }

                bool windowContinues =
                    TryContinueClaimedWindowAfterFinalization(
                        expectedWindowId,
                        choice,
                        finalization);

                if (!windowContinues &&
                    !activeWindow.TryCompleteResolution(
                        expectedWindowId,
                        choice))
                {
                    throw new InvalidOperationException(
                        "Unable to close a finalized " +
                        "Special reaction.");
                }

                var result = new ReactionSelectionResult(
                    finalization.WasEffectResolved
                        ? ReactionSelectionOutcome.Resolved
                        : ReactionSelectionOutcome
                            .FinalizedWithoutSuccessfulEffect,
                    expectedWindowId,
                    choice,
                    commitment,
                    executionResult: pendingExecution,
                    finalizationResult: finalizationResult,
                    finalization: finalization,
                    victoryResult: victory,
                    windowContinues: windowContinues);

                completedSpecials.Add(finalization);

                ClearPendingSelection();

                return result;
            }
            finally
            {
                isProcessingSelection = false;
                controller.CompleteTerminalReactionLifecycle();
            }
        }

        private void ExecutePendingSpecial(
            SpecialCardCommitment commitment)
        {
            try
            {
                pendingExecution =
                    controller.DispatchSpecialReactionOperation(
                        this,
                        SpecialReactionAuthorityOperation.Execute,
                        () => controller.SpecialCards
                            .TryExecuteCommittedSpecial(
                                commitment,
                                pendingDefinition));

                if (!pendingExecution.Value.Success &&
                    commitment.State ==
                        SpecialCardCommitmentState.Committed)
                {
                    controller.DispatchSpecialReactionOperation(
                        this,
                        SpecialReactionAuthorityOperation.MarkFailed,
                        () => commitment.TryMarkUnexecutedEffectFailed());
                }
            }
            catch
            {
                if (commitment.State ==
                    SpecialCardCommitmentState.Committed)
                {
                    controller.DispatchSpecialReactionOperation(
                        this,
                        SpecialReactionAuthorityOperation.MarkFailed,
                        () => commitment.TryMarkUnexecutedEffectFailed());
                }

                throw;
            }
        }

        private void RestoreUncommittedSelection(
            int expectedWindowId,
            ReactionChoice choice)
        {
            if (!activeWindow.TryRejectUncommittedChoice(
                    expectedWindowId,
                    choice))
            {
                throw new InvalidOperationException(
                    "Unable to restore an uncommitted " +
                    "reaction choice.");
            }

            ClearPendingSelection();
        }

        private void ClearPendingSelection()
        {
            pendingCommitment = null;
            pendingDefinition = null;
            pendingExecution = null;
            ClearPendingGameplayReaction();
        }
    }
}
