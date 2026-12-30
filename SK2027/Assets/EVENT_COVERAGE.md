# Phase 11.3.14 — static event coverage matrix

All 43 distinct event names referenced in production and tests of the cumulative Phase 11.3.1–11.3.13 packages (both hotfixes overlaid at their original sequence). Existing test references are evidence of source coverage, not a new Unity execution. The schema acceptance test compares the recovered list against the installed enum itself, excluding a non-event None sentinel if defined. GitHub contains only the Phase 10 baseline; Phase 11.2 enum and dispatcher source were not available locally.

| Event type | Producer / commit source | Existing test source |
|---|---|---|
| AttackAttempted | MatchController.AttackGameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs, MatchEffectAttackCostIntegrationTests.GameplayDamageEvents.cs |
| AttackCanceled | MatchController.AttackGameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs |
| AttackLanded | MatchController.AttackGameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs, AttackPhaseCommandTests.GameplayDamageRetry.cs, MatchEffectAttackCostIntegrationTests.GameplayDamageEvents.cs |
| AttackMissed | MatchController.AttackGameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs, MatchEffectAttackCostIntegrationTests.GameplayDamageEvents.cs |
| AttackSequenceCompleted | MatchController.AttackGameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs, AttackPhaseCommandTests.GameplayDamageRetry.cs, MatchEffectAttackCostIntegrationTests.GameplayDamageEvents.cs, MatchTerminalGameplayEventTests.cs |
| AttackSequenceDeclared | MatchController.AttackGameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs |
| AttackSequenceInterrupted | MatchController.AttackGameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs |
| CardDiscarded | AttackAttemptFinalizationResolver.cs, AttackSequenceCleanupResolver.cs, DiscardManager.cs, NowOrNeverFinalizationResolver.cs, PlayerCardOperationResolver.EffectDiscard.cs, PlayerCardOperationResolver.cs, ResourceTransactionResolver.Effects.cs, ResourceTransactionResolver.cs, SpecialCardResolver.Finalization.cs | AttackPhaseCommandTests.GameplayCardLifecycle.cs, MatchCardLifecycleGameplayEventTests.cs, MatchEffectAttackCostIntegrationTests.GameplayCardLifecycle.cs, MatchResourceGameplayEventTests.cs, MatchTerminalGameplayEventTests.cs |
| CardDrawn | DeckManager.cs | MatchCardLifecycleGameplayEventTests.cs, MatchEffectAttackCostIntegrationTests.GameplayFighterAbilities.cs |
| CardPlayed | AttackSequenceCommitmentResolver.cs, EnergySystem.cs, NowOrNeverCommitmentResolver.cs, SpecialCardResolver.Commitment.cs | AttackPhaseCommandTests.GameplayCardLifecycle.cs, AttackPhaseCommandTests.GameplayNowOrNever.cs, MatchCardLifecycleGameplayEventTests.cs, MatchEffectAttackCostIntegrationTests.GameplayCardLifecycle.cs, MatchResourceGameplayEventTests.cs |
| CardResolved | AttackAttemptFinalizationResolver.cs, NowOrNeverFinalizationResolver.cs, SpecialCardResolver.Finalization.cs | AttackPhaseCommandTests.GameplayCardLifecycle.cs, AttackPhaseCommandTests.GameplayNowOrNever.cs, MatchEffectAttackCostIntegrationTests.GameplayCardLifecycle.cs |
| CardRetrieved | DiscardRetrievalResolver.cs, PlayerCardOperationResolver.EffectRetrieval.cs | MatchCardLifecycleGameplayEventTests.cs, MatchEffectAttackCostIntegrationTests.GameplayCardLifecycle.cs |
| DamageApplied | MatchController.AttackGameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs, AttackPhaseCommandTests.GameplayDamageRetry.cs, MatchEffectAttackCostIntegrationTests.GameplayDamageEvents.cs |
| DeckRefreshed | MatchController.GameplayEvents.cs | MatchCardLifecycleGameplayEventTests.cs |
| DurabilityGained | MatchController.GameplayEvents.cs | MatchEffectAttackCostIntegrationTests.GameplayDamageEvents.cs, MatchResourceGameplayEventTests.cs |
| DurabilityLost | MatchController.GameplayEvents.cs | AttackPhaseCommandTests.GameplayDamageRetry.cs, AttackPhaseCommandTests.GameplayResourceEvents.cs, MatchCardLifecycleGameplayEventTests.cs, MatchEffectAttackCostIntegrationTests.GameplayDamageEvents.cs, MatchGameplayObserverProtectionTests.cs, MatchResourceGameplayEventTests.cs, MatchTerminalGameplayEventTests.cs |
| EffectApplied | EffectController.cs | MatchEffectAttackCostIntegrationTests.GameplayEffects.cs |
| EffectConsumed | EffectController.GameplayEvents.cs | MatchEffectAttackCostIntegrationTests.GameplayEffects.cs |
| EffectExpired | EffectController.Lifecycle.cs | MatchEffectAttackCostIntegrationTests.GameplayEffects.cs |
| EffectRefreshed | EffectController.cs | MatchEffectAttackCostIntegrationTests.GameplayEffects.cs |
| EffectRemoved | EffectController.Removal.cs, EffectController.cs | MatchEffectAttackCostIntegrationTests.GameplayEffects.cs |
| EffectTriggered | EffectController.GameplayEvents.cs | MatchEffectAttackCostIntegrationTests.GameplayEffects.cs |
| EnergyGained | MatchController.GameplayEvents.cs | MatchCardLifecycleGameplayEventTests.cs, MatchResourceGameplayEventTests.cs |
| EnergySpent | MatchController.GameplayEvents.cs | AttackPhaseCommandTests.GameplayNowOrNever.cs, AttackPhaseCommandTests.GameplayResourceEvents.cs, MatchCardLifecycleGameplayEventTests.cs, MatchEffectAttackCostIntegrationTests.GameplayDamageEvents.cs, MatchResourceGameplayEventTests.cs |
| FighterAbilityTriggered | MatchController.FighterGameplayEvents.cs | MatchEffectAttackCostIntegrationTests.GameplayCardLifecycle.cs, MatchEffectAttackCostIntegrationTests.GameplayFighterAbilities.cs |
| MatchAborted | MatchController.TerminalGameplayEvents.cs | MatchEffectAttackCostIntegrationTests.GameplayEffects.cs, MatchGameplayObserverProtectionTests.cs, MatchTerminalGameplayEventTests.cs, MatchTurnPhaseGameplayEventTests.cs |
| MatchCompleted | MatchController.TerminalGameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs, AttackPhaseCommandTests.GameplayDamageRetry.cs, AttackPhaseCommandTests.GameplayNowOrNever.cs, AttackPhaseCommandTests.GameplayResourceEvents.cs, MatchCardLifecycleGameplayEventTests.cs, MatchGameplayObserverProtectionTests.cs, MatchTerminalGameplayEventTests.cs |
| MatchStarted | MatchController.GameplayEvents.cs | MatchGameplayObserverProtectionTests.cs, MatchInitializationGameplayEventTests.cs, MatchTurnPhaseGameplayEventTests.cs |
| NowOrNeverAttempted | MatchController.NowOrNeverGameplayEvents.cs | AttackPhaseCommandTests.GameplayNowOrNever.cs |
| NowOrNeverFailed | MatchController.NowOrNeverGameplayEvents.cs | AttackPhaseCommandTests.GameplayNowOrNever.cs |
| NowOrNeverSucceeded | MatchController.NowOrNeverGameplayEvents.cs | AttackPhaseCommandTests.GameplayNowOrNever.cs, MatchTerminalGameplayEventTests.cs |
| PhaseChanged | MatchController.GameplayEvents.cs | AttackPhaseCommandTests.GameplayAttackEvents.cs, AttackPhaseCommandTests.GameplayDamageRetry.cs, AttackPhaseCommandTests.GameplayNowOrNever.cs, AttackPhaseCommandTests.GameplayResourceEvents.cs, MatchCardLifecycleGameplayEventTests.cs, MatchEffectAttackCostIntegrationTests.GameplayEffects.cs, MatchEffectAttackCostIntegrationTests.GameplayPhaseEvents.cs, MatchTerminalGameplayEventTests.cs, MatchTurnPhaseGameplayEventTests.cs |
| ReactionResolved | MatchController.ReactionGameplayEvents.cs, ReactionManager.GameplayEvents.cs | MatchEffectAttackCostIntegrationTests.GameplayReactions.cs, MatchTerminalGameplayEventTests.cs |
| ReactionSubmitted | ReactionManager.GameplayEvents.cs | MatchEffectAttackCostIntegrationTests.GameplayReactions.cs |
| ReactionWindowCanceled | MatchController.ReactionGameplayEvents.cs, ReactionWindow.cs | MatchEffectAttackCostIntegrationTests.GameplayReactions.cs, MatchTerminalGameplayEventTests.cs |
| ReactionWindowClaimed | ReactionWindow.cs | MatchEffectAttackCostIntegrationTests.GameplayReactions.cs, MatchGameplayObserverProtectionTests.cs |
| ReactionWindowDeclined | ReactionWindow.cs | MatchEffectAttackCostIntegrationTests.GameplayReactions.cs |
| ReactionWindowOffered | ReactionManager.cs | MatchEffectAttackCostIntegrationTests.GameplayReactions.cs, MatchGameplayObserverProtectionTests.cs |
| ReactionWindowTimedOut | ReactionWindow.cs | MatchEffectAttackCostIntegrationTests.GameplayReactions.cs |
| RoundCompleted | MatchController.GameplayEvents.cs | MatchTerminalGameplayEventTests.cs, MatchTurnPhaseGameplayEventTests.cs |
| RoundStarted | MatchController.GameplayEvents.cs | MatchGameplayObserverProtectionTests.cs, MatchTurnPhaseGameplayEventTests.cs |
| TurnCompleted | MatchController.GameplayEvents.cs | MatchTerminalGameplayEventTests.cs, MatchTurnPhaseGameplayEventTests.cs |
| TurnStarted | MatchController.GameplayEvents.cs | MatchTurnPhaseGameplayEventTests.cs |

## Reconciled package inventory (latest surviving source per archive)

- StrikeKings2027_Phase11.3.1.zip
- StrikeKings2027_Phase11.3.10.zip
- StrikeKings2027_Phase11.3.11.zip
- StrikeKings2027_Phase11.3.12.zip
- StrikeKings2027_Phase11.3.13.zip
- StrikeKings2027_Phase11.3.2.zip
- StrikeKings2027_Phase11.3.4.zip
- StrikeKings2027_Phase11.3.5.zip
- StrikeKings2027_Phase11.3.6.zip
- StrikeKings2027_Phase11.3.7.zip
- StrikeKings2027_Phase11.3.8.zip
- StrikeKings2027_Phase11.3.9.zip
- StrikeKings2027_Phase11.3.9_Hotfix1.zip
- StrikeKings2027_Phase11.3.10_Hotfix1.zip

Phase 11.3.3 was also inspected; all of its files were superseded by later packages. All 15 packages were inspected and ZIP CRC verified; later replacements supersede earlier scripts. The two hotfixes remain installed and are not replaced by this package.
