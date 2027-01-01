using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace StrikeKings.Presentation
{
    // Functional release UI. Uses only copied public/authorized scene data.
    // Card artwork and final presentation are intentionally independent.
    [RequireComponent(typeof(ReleaseMatchSceneHost))]
    [DisallowMultipleComponent]
    public sealed class ReleaseMatchView : MonoBehaviour
    {
        private sealed class Cell
        {
            internal GameObject Object;
            internal Image Fill;
            internal Text Label;
            internal ReleasePointerControl Pointer;
        }

        private ReleaseMatchSceneHost host;
        private ReleaseFrontEndFlow frontEnd;
        private ReleaseFrontEndState leavePending;
        private InputDevice leaveDevice;
        private int leaveFrame = -1;
        private long leaveRevision;
        private int enabledFrame;
        private bool shellFocused = true;
        private string navigationError;
        private GameObject canvasObject, ownedEventSystem;
        private Font font;
        private Text heading, firstStats, secondStats, handHeading, actionHeading, footer;
        private Cell[] cards, actions;
        private Cell reveal, confirm, previous, next, handPrevious, handNext, ready, claim, decline, rematch, leave, cancelLeave;
        private ReleaseSceneMatchResult displayedResult;
        private ReleaseSceneDecisionView displayed;
        private int? revealedOwner, lastOwner;
        private Guid? displayedMatch;
        private long displayedEnrollment = -1;
        private int actionPosition = -1, actionPage, cardPage, cleanupCursor = -1;
        private bool selectionReady;
        private readonly List<int> cleanup = new List<int>();

        private const int CardPageSize = 8;
        private const int ActionPageSize = 6;

        public bool HasRenderedDecision => displayed != null;
        public bool HasRenderedResult => displayedResult != null;
        public bool IsLeaveConfirmationPending => leavePending != null &&
            frontEnd != null && ReferenceEquals(leavePending, frontEnd.Current);

        internal void AttachFrontEnd(ReleaseFrontEndFlow flow)
        {
            frontEnd = flow;
            ClearLeave();
            navigationError = null;
        }

        public bool TryRequestLeave(ReleaseFrontEndState expected)
        {
            if (!shellFocused || !isActiveAndEnabled || frontEnd == null || expected == null || !ReferenceEquals(expected, frontEnd.Current)) return false;
            if (expected.Screen == ReleaseFrontEndScreen.Results)
                return Leave(expected);
            if (expected.Screen != ReleaseFrontEndScreen.Match) return false;
            ClearLeave();
            leavePending = expected;
            navigationError = null;
            return true;
        }

        public bool TryConfirmLeave(ReleaseFrontEndState expected)
        {
            if (!shellFocused || !isActiveAndEnabled || !IsLeaveConfirmationPending || !ReferenceEquals(expected, leavePending)) return false;
            return Leave(expected);
        }

        public bool TryCancelLeave(ReleaseFrontEndState expected)
        {
            if (!IsLeaveConfirmationPending || !ReferenceEquals(expected, leavePending)) return false;
            ClearLeave();
            navigationError = null;
            return true;
        }

        private void ClearLeave()
        {
            leavePending = null;
            leaveDevice = null;
            leaveFrame = -1;
            leaveRevision++;
        }

        private bool PhysicalLeave(ReleaseFrontEndState expected, InputDevice device, long revision)
        {
            if (!ReleaseShellInput.IsConnected(device) || revision != leaveRevision) return false;
            if (IsLeaveConfirmationPending)
            {
                // A distinct later press from the same physical device is
                // required. Stale pointer captures cannot confirm a re-armed prompt.
                if (!ReferenceEquals(device, leaveDevice) || Time.frameCount == leaveFrame) return false;
                return TryConfirmLeave(expected);
            }
            if (!TryRequestLeave(expected)) return false;
            if (IsLeaveConfirmationPending)
            {
                leaveDevice = device;
                leaveFrame = Time.frameCount;
                return false;
            }
            return true; // terminal return to setup
        }

        private bool Leave(ReleaseFrontEndState expected)
        {
            if (!frontEnd.TryLeaveMatch(expected))
            {
                navigationError = frontEnd.LastError;
                return false;
            }
            ClearLeave();
            navigationError = null;
            displayed = null;
            displayedResult = null;
            ResetSelection();
            if (canvasObject != null) canvasObject.SetActive(false);
            return true;
        }
        public bool IsHandRevealed => displayed != null && displayed.PrivateCardsVisible && !NeedsReveal;
        private bool NeedsReveal => displayed != null && host.RequiresPassControl &&
            displayed.PrivateCardsVisible &&
            (revealedOwner != displayed.PlayerId || !host.IsPassControlAcknowledged(displayed));

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            enabledFrame = Time.frameCount;
            shellFocused = true;
            host = GetComponent<ReleaseMatchSceneHost>();
            host.SetPointerUiEnabled(true);
            Build();
        }

        private void OnDisable()
        {
            if (host != null)
            {
                host.ClearDecisionPresentation();
                host.SetPointerUiEnabled(false);
            }
            displayed = null;
            displayedResult = null;
            ClearLeave();
            navigationError = null;
            if (canvasObject != null) { canvasObject.SetActive(false); Destroy(canvasObject); }
            if (ownedEventSystem != null) { ownedEventSystem.SetActive(false); Destroy(ownedEventSystem); }
            canvasObject = null;
            ownedEventSystem = null;
            revealedOwner = lastOwner = null;
            displayedMatch = null;
            displayedEnrollment = -1;
        }

        private void OnApplicationFocus(bool focused)
        {
            shellFocused = focused;
            if (!focused)
            {
                revealedOwner = lastOwner = null;
                ClearLeave();
                displayed = null;
                ResetSelection();
                if (canvasObject != null) Render();
            }
        }

        private void LateUpdate()
        {
            if (host == null || canvasObject == null) return;
            if (frontEnd != null && frontEnd.Current.Screen != ReleaseFrontEndScreen.Match &&
                frontEnd.Current.Screen != ReleaseFrontEndScreen.Results) return;
            if (leavePending != null && (!IsLeaveConfirmationPending ||
                (leaveDevice != null && !ReleaseShellInput.IsConnected(leaveDevice)))) ClearLeave();
            if (Time.frameCount != enabledFrame)
            {
                host.PollPhysicalPairing();
                if (ReadShellInput())
                {
                    if (canvasObject.activeSelf) Render();
                    return;
                }
            }
            var current = host.CurrentDecision;
            if (host.MatchId != displayedMatch || host.PhysicalEnrollmentRevision != displayedEnrollment)
            {
                displayedMatch = host.MatchId;
                displayedEnrollment = host.PhysicalEnrollmentRevision;
                revealedOwner = lastOwner = null;
            }
            if (!ReferenceEquals(displayed, current))
            {
                displayed = current;
                ResetSelection();
                if (current != null && lastOwner != current.PlayerId)
                {
                    revealedOwner = null;
                    lastOwner = current.PlayerId;
                }
            }
            if (Time.frameCount != enabledFrame) HandleNavigation();
            Render();
        }

        private bool ReadShellInput()
        {
            if (!shellFocused) return false;
            var result = host.LastResult;
            bool terminal = result != null && ReferenceEquals(result, displayedResult);
            if (result != null && !terminal) return false;
            var edge = ReleaseShellInput.ReadMatch(terminal, IsLeaveConfirmationPending);
            var expected = frontEnd?.Current;
            switch (edge.Command)
            {
                case ReleaseShellCommand.CancelLeave:
                    if (expected != null) TryCancelLeave(expected);
                    return false;
                case ReleaseShellCommand.Leave:
                    return expected != null && PhysicalLeave(expected, edge.Device, leaveRevision);
                case ReleaseShellCommand.Replay:
                    return terminal && TryReplayDisplayedResult(result);
                default:
                    return false;
            }
        }

        public bool TryReplayDisplayedResult(ReleaseSceneMatchResult expected)
        {
            if (!shellFocused || !isActiveAndEnabled || expected == null || !ReferenceEquals(expected, displayedResult)) return false;
            bool replayed;
            if (frontEnd != null)
            {
                var current = frontEnd.Current;
                replayed = current.Screen == ReleaseFrontEndScreen.Results &&
                    ReferenceEquals(current.Result, expected) && frontEnd.TryRematch(current);
                if (!replayed) navigationError = frontEnd.LastError;
            }
            else replayed = host.TryReplayLastMatch(expected);
            if (!replayed) return false;
            enabledFrame = Time.frameCount;
            ClearLeave();
            navigationError = null;
            displayedResult = null;
            displayed = null;
            revealedOwner = lastOwner = null;
            displayedMatch = null;
            displayedEnrollment = -1;
            ResetSelection();
            return true;
        }

        private void ResetSelection()
        {
            actionPosition = cleanupCursor = -1;
            actionPage = cardPage = 0;
            selectionReady = false;
            cleanup.Clear();
        }

        private bool Current(ReleaseSceneDecisionView expected)
            => expected != null && ReferenceEquals(expected, displayed) &&
               ReferenceEquals(expected, host.CurrentDecision);

        private bool Pointer(ReleaseSceneDecisionView expected, Mouse mouse)
            => Current(expected) && host.CanUsePointer(expected, mouse);

        private void Reveal(ReleaseSceneDecisionView expected)
        {
            if (!Current(expected) || !host.TryClearSelection(expected) ||
                !host.TryAcknowledgePassControl(expected)) return;
            revealedOwner = expected.PlayerId;
        }

        private ReleaseSceneActionView[] OrdinaryActions() => displayed == null
            ? Array.Empty<ReleaseSceneActionView>()
            : displayed.Actions.Where(a => a.Type != GameCommandType.ConfirmReactionReadiness &&
                a.Type != GameCommandType.ClaimReaction && a.Type != GameCommandType.DeclineReaction).ToArray();

        private void ChooseAction(ReleaseSceneDecisionView expected, int position)
        {
            if (!Current(expected) || !IsHandRevealed) return;
            var ordinary = OrdinaryActions();
            if (position < 0 || position >= ordinary.Length) return;
            if (!host.TrySelectAction(expected, ordinary[position].Index)) return;
            actionPosition = position;
            actionPage = position / ActionPageSize;
            selectionReady = true;
            cleanup.Clear();
        }

        private void ToggleCleanup(ReleaseSceneDecisionView expected, int instanceId)
        {
            if (!Current(expected) || !IsHandRevealed || !expected.RequiredCleanupDiscardCount.HasValue ||
                !expected.EligibleCleanupCardIds.Contains(instanceId)) return;
            int required = expected.RequiredCleanupDiscardCount.Value;
            if (cleanup.Contains(instanceId)) cleanup.Remove(instanceId);
            else if (cleanup.Count < required) cleanup.Add(instanceId);
            else return;
            actionPosition = -1;
            // Fail closed when an already valid ordered selection changes.
            host.TryClearSelection(expected);
            selectionReady = cleanup.Count == required &&
                host.TrySelectMandatoryCleanup(expected, cleanup.ToArray());
        }

        private void SelectEmptyCleanup(ReleaseSceneDecisionView expected)
        {
            if (Current(expected) && IsHandRevealed && expected.RequiredCleanupDiscardCount == 0)
                selectionReady = host.TrySelectMandatoryCleanup(expected, Array.Empty<int>());
        }

        private void HandleNavigation()
        {
            if (displayed == null) return;
            var navigation = host.ReadNavigation(displayed);
            if (navigation == ReleaseSceneNavigation.None) return;
            if (NeedsReveal)
            {
                if (navigation == ReleaseSceneNavigation.Toggle) Reveal(displayed);
                return;
            }
            if (!IsHandRevealed) return;
            if (displayed.RequiredCleanupDiscardCount.HasValue)
            {
                var eligible = displayed.EligibleCleanupCardIds;
                if (navigation == ReleaseSceneNavigation.Toggle)
                {
                    if (displayed.RequiredCleanupDiscardCount == 0) SelectEmptyCleanup(displayed);
                    else if (cleanupCursor >= 0 && cleanupCursor < eligible.Count)
                        ToggleCleanup(displayed, eligible[cleanupCursor]);
                    return;
                }
                if (eligible.Count == 0) return;
                cleanupCursor = Mathf.Clamp(cleanupCursor + (navigation == ReleaseSceneNavigation.Next ? 1 : -1),
                    0, eligible.Count - 1);
                int id = eligible[cleanupCursor];
                int handIndex = displayed.OwnHand.ToList().FindIndex(c => c.InstanceId == id);
                if (handIndex >= 0) cardPage = handIndex / CardPageSize;
                return;
            }
            var ordinary = OrdinaryActions();
            if (ordinary.Length == 0 || navigation == ReleaseSceneNavigation.Toggle) return;
            ChooseAction(displayed, Mathf.Clamp(actionPosition + (navigation == ReleaseSceneNavigation.Next ? 1 : -1),
                0, ordinary.Length - 1));
        }

        private int Seat(int playerId) => host.PlayerOnePublic?.PlayerId == playerId ? 1 : 2;

        private static string Stats(ReleaseSceneParticipantView player, int seat)
        {
            if (player == null) return "—";
            return $"P{seat}  {player.FighterName}\n" +
                $"Durability {player.Durability}/{player.MaxDurability}     Energy {player.AvailableEnergy}\n" +
                $"Hand {player.HandCount}   Deck {player.DeckCount}   Discard {player.DiscardCount}";
        }

        private static string CardName(ReleaseSceneDecisionView view, int id)
        {
            var card = view.OwnHand.Concat(view.OwnDiscard).FirstOrDefault(c => c.InstanceId == id);
            return card != null ? card.DisplayName + " #" + id : "Card #" + id;
        }

        private static string Describe(ReleaseSceneDecisionView view, ReleaseSceneActionView action)
        {
            if (action.Type == GameCommandType.BeginDraw) return "Draw cards";
            if (action.Type == GameCommandType.CompleteEnergyPhase) return "Finish energy placement";
            if (action.Type == GameCommandType.CompleteAttackPhase) return "Finish attack phase";
            if (action.Type == GameCommandType.CompleteEndPhase) return "End turn";
            if (action.Type == GameCommandType.ResolveCleanupExchange && !action.CardInstanceId.HasValue)
                return "Skip optional exchange";
            if (action.AttackSelections.Count > 0)
                return "Attack: " + string.Join("  →  ", action.AttackSelections.Select(a =>
                    CardName(view, a.CardInstanceId) + " (" + a.AssignedTier + ")"));
            if (action.ReactionChoice.HasValue)
                return "React: " + CardName(view, action.ReactionChoice.Value.CardInstanceId) +
                    " " + action.ReactionChoice.Value.Choice;
            return action.Type + (action.CardInstanceId.HasValue
                ? ": " + CardName(view, action.CardInstanceId.Value) : "");
        }

        private void Render()
        {
            var view = displayed;
            // A late input topology change can revoke a view before this render.
            if (view != null && !Current(view)) { displayed = view = null; ResetSelection(); }
            string headingText = "STRIKE KINGS   |   " + (host.Status == MatchStatus.Completed
                ? $"Player {Seat(host.WinnerPlayerId.GetValueOrDefault())} wins"
                : $"Round {host.RoundNumber}   Turn {host.TurnNumber}   {host.Phase}");
            var clock = TurnClockDisplay.Create(host.MatchId, host.TurnNumber, host.Status, host.CurrentTurnClock);
            if (clock != null)
                headingText += "   |   " + clock.TimeText +
                    (clock.Tone != TurnClockDisplayTone.Normal
                        ? " " + clock.StatusText : "");
            if (heading.text != headingText) heading.text = headingText;
            firstStats.text = Stats(host.PlayerOnePublic, 1);
            secondStats.text = Stats(host.PlayerTwoPublic, 2);
            bool visible = IsHandRevealed;
            bool cover = NeedsReveal;
            var nextSeat = host.NextGamepadPairingSeat;
            string pairing = nextSeat.HasValue
                ? $"Player {nextSeat.Value}: press Start / Menu on your controller"
                : host.NeedsKeyboardMousePairing ? "Press Enter or left-click to pair keyboard/mouse" : null;
            handHeading.text = view == null ? (pairing ?? (host.HasPhysicalInput ? "Waiting for next decision" : "No physical input enrolled"))
                : cover ? $"Pass control to Player {Seat(view.PlayerId)}"
                : !visible ? "Private cards concealed" : $"Player {Seat(view.PlayerId)} • Hand";
            Show(reveal, cover, "Reveal hand  •  Right / D-pad right",
                mouse => { if (Pointer(view, mouse)) Reveal(view); });

            for (int i = 0; i < cards.Length; i++)
            {
                int index = cardPage * CardPageSize + i;
                if (!visible || index >= view.OwnHand.Count) { Show(cards[i], false, "", null); continue; }
                var card = view.OwnHand[index];
                bool chosen = cleanup.Contains(card.InstanceId);
                bool cursor = cleanupCursor >= 0 && cleanupCursor < view.EligibleCleanupCardIds.Count &&
                    view.EligibleCleanupCardIds[cleanupCursor] == card.InstanceId;
                string details = card.CardType == CardType.Attack
                    ? $"Cost {card.PrintedEnergyCost}  Acc {card.PrintedAccuracy}  Dmg {card.PrintedDamage}" : card.CardType.ToString();
                string rank = chosen ? $" [{cleanup.IndexOf(card.InstanceId) + 1}]" : "";
                Show(cards[i], true, card.DisplayName + rank + "\n#" + card.InstanceId + "\n" + details,
                    mouse => { if (Pointer(view, mouse)) ToggleCleanup(view, card.InstanceId); }, chosen || cursor);
            }
            Show(handPrevious, visible && cardPage > 0, "‹ Hand", mouse => { if (Pointer(view, mouse)) cardPage--; });
            Show(handNext, visible && (cardPage + 1) * CardPageSize < view.OwnHand.Count, "Hand ›",
                mouse => { if (Pointer(view, mouse)) cardPage++; });

            var ordinary = visible ? OrdinaryActions() : Array.Empty<ReleaseSceneActionView>();
            bool isCleanup = visible && view.RequiredCleanupDiscardCount.HasValue;
            actionHeading.text = isCleanup ? $"Cleanup: choose {view.RequiredCleanupDiscardCount} cards in order ({cleanup.Count} selected)"
                : view?.ReactionState != null ? "Reaction • " + view.ReactionState
                : ordinary.Length > 0 ? $"Legal actions ({ordinary.Length})" : "Actions";
            for (int i = 0; i < actions.Length; i++)
            {
                int position = actionPage * ActionPageSize + i;
                bool show = !isCleanup && position < ordinary.Length;
                Show(actions[i], show, show ? Describe(view, ordinary[position]) : "",
                    mouse => { if (Pointer(view, mouse)) ChooseAction(view, position); }, actionPosition == position);
            }
            Show(previous, !isCleanup && actionPage > 0 && visible, "‹ Actions",
                mouse => { if (Pointer(view, mouse)) actionPage--; });
            Show(next, !isCleanup && (actionPage + 1) * ActionPageSize < ordinary.Length, "Actions ›",
                mouse => { if (Pointer(view, mouse)) actionPage++; });

            bool emptyCleanup = isCleanup && view.RequiredCleanupDiscardCount == 0;
            int confirmationPosition = actionPosition;
            var confirmationCleanup = cleanup.ToArray();
            Show(confirm, visible && (selectionReady || emptyCleanup), "Confirm  •  Enter / South", mouse =>
            {
                if (!Pointer(view, mouse) || confirmationPosition != actionPosition ||
                    !confirmationCleanup.SequenceEqual(cleanup)) return;
                if (emptyCleanup && !selectionReady) SelectEmptyCleanup(view);
                if (selectionReady) host.TryQueuePointerConfirmation(view, mouse);
            }, selectionReady);
            ReactionButton(ready, view, GameCommandType.ConfirmReactionReadiness, "Ready  •  Space / North");
            ReactionButton(claim, view, GameCommandType.ClaimReaction, "Claim  •  R / L1");
            ReactionButton(decline, view, GameCommandType.DeclineReaction, "Decline  •  Esc / East");
            footer.text = cover ? "Hand off the controls before revealing the hand."
                : isCleanup ? "Click cards or navigate ↑/↓ and toggle →. Confirm the exact ordered selection."
                : "Click an action or navigate ↑/↓. Confirm explicitly. Reaction controls are separate.";
            if (pairing != null) footer.text = pairing;
            var result = host.LastResult;
            displayedResult = result;
            Show(rematch, result != null && host.CanReplay, "Rematch  •  Enter / Start", mouse =>
            {
                // Terminal controls are shell-level, not gameplay commands;
                // the exact displayed result token guards delayed clicks.
                if (mouse != null && mouse.added && mouse.enabled) TryReplayDisplayedResult(result);
            });
            if (result != null)
            {
                string winner = result.WinnerPlayerId == result.PlayerOne?.PlayerId
                    ? result.PlayerOne?.FighterName : result.PlayerTwo?.FighterName;
                heading.text = result.Status == MatchStatus.Completed
                    ? "STRIKE KINGS   |   " + (result.WinnerPlayerId.HasValue ? winner + " wins" : "Match complete")
                    : "STRIKE KINGS   |   Match aborted";
                firstStats.text = Stats(result.PlayerOne, 1);
                secondStats.text = Stats(result.PlayerTwo, 2);
                handHeading.text = result.Status == MatchStatus.Completed ? "Final result" : "Match ended";
                actionHeading.text = result.Status == MatchStatus.Completed
                    ? $"Victory: {result.VictoryReason}   •   Round {result.RoundNumber}   Turn {result.TurnNumber}"
                    : $"Aborted   •   Round {result.RoundNumber}   Turn {result.TurnNumber}";
                footer.text = host.CanReplay ? "Rematch uses the same fighters, settings and seed." :
                    host.StopPending ? "Finishing match teardown…" : "Match ended.";
            }

            var navigation = frontEnd?.Current;
            bool showLeave = navigation != null && (navigation.Screen == ReleaseFrontEndScreen.Match ||
                navigation.Screen == ReleaseFrontEndScreen.Results);
            bool pending = IsLeaveConfirmationPending;
            long capturedLeaveRevision = leaveRevision;
            Show(leave, showLeave, pending ? "Confirm leave" : navigation?.Screen == ReleaseFrontEndScreen.Results
                ? "Return to setup" : "Leave match", mouse =>
            {
                PhysicalLeave(navigation, mouse, capturedLeaveRevision);
            }, pending);
            Show(cancelLeave, pending, "Cancel", mouse =>
            {
                if (ReleaseShellInput.IsConnected(mouse) && capturedLeaveRevision == leaveRevision) TryCancelLeave(navigation);
            });
            if (pending) footer.text = "Confirm using the same device. Left cancels. Match clock continues.";
            if (!string.IsNullOrEmpty(navigationError)) footer.text = navigationError;
        }

        private void ReactionButton(Cell cell, ReleaseSceneDecisionView view, GameCommandType type, string label)
        {
            bool show = view != null && !NeedsReveal && view.Actions.Any(a => a.Type == type);
            Show(cell, show, label, mouse =>
            { if (Pointer(view, mouse)) host.TryQueuePointerReaction(view, mouse, type); });
        }

        private void Build()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            canvasObject = new GameObject("Release Match Canvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            if (EventSystem.current == null && UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
            {
                ownedEventSystem = new GameObject("Release Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
                ownedEventSystem.transform.SetParent(transform, false);
                var module = ownedEventSystem.GetComponent<InputSystemUIInputModule>();
                if (module.actionsAsset == null) module.AssignDefaultActions();
            }
            var root = canvasObject.GetComponent<RectTransform>();
            var background = Rect(root, "Background", 0, 0, 1, 1).gameObject.AddComponent<Image>();
            background.color = new Color(0.045f, 0.07f, 0.10f, 1f);
            background.raycastTarget = false;
            heading = Label(root, "Match", 0.03f, 0.91f, frontEnd == null ? 0.97f : 0.61f, 0.985f, 26);
            leave = MakeCell(root, "Leave match", 0.78f, 0.91f, 0.97f, 0.985f, 18);
            cancelLeave = MakeCell(root, "Cancel leave", 0.63f, 0.91f, 0.77f, 0.985f, 18);
            firstStats = Label(root, "Player One", 0.03f, 0.76f, 0.49f, 0.90f, 22);
            secondStats = Label(root, "Player Two", 0.51f, 0.76f, 0.97f, 0.90f, 22);
            handHeading = Label(root, "Hand Header", 0.03f, 0.69f, 0.68f, 0.75f, 20);
            handPrevious = MakeCell(root, "Previous Hand", 0.70f, 0.69f, 0.83f, 0.75f);
            handNext = MakeCell(root, "Next Hand", 0.84f, 0.69f, 0.97f, 0.75f);
            reveal = MakeCell(root, "Reveal", 0.16f, 0.49f, 0.84f, 0.66f);
            cards = new Cell[CardPageSize];
            for (int i = 0; i < cards.Length; i++)
            {
                float x = 0.03f + i * 0.118f;
                cards[i] = MakeCell(root, "Hand " + i, x, 0.47f, x + 0.112f, 0.68f, 17);
            }
            actionHeading = Label(root, "Actions Header", 0.03f, 0.41f, 0.68f, 0.465f, 20);
            previous = MakeCell(root, "Previous Actions", 0.70f, 0.41f, 0.83f, 0.465f);
            next = MakeCell(root, "Next Actions", 0.84f, 0.41f, 0.97f, 0.465f);
            actions = new Cell[ActionPageSize];
            for (int i = 0; i < actions.Length; i++)
            {
                int column = i % 2, row = i / 2;
                float x = 0.03f + column * 0.476f, y = 0.31f - row * 0.09f;
                actions[i] = MakeCell(root, "Action " + i, x, y, x + 0.464f, y + 0.08f, 17);
            }
            ready = MakeCell(root, "Ready", 0.03f, 0.04f, 0.22f, 0.125f);
            claim = MakeCell(root, "Claim", 0.23f, 0.04f, 0.42f, 0.125f);
            decline = MakeCell(root, "Decline", 0.43f, 0.04f, 0.62f, 0.125f);
            confirm = MakeCell(root, "Confirm", 0.64f, 0.04f, 0.97f, 0.125f);
            rematch = MakeCell(root, "Rematch", 0.28f, 0.26f, 0.72f, 0.38f, 22);
            footer = Label(root, "Help", 0.03f, 0.001f, 0.97f, 0.038f, 15);
            Render();
        }

        private static RectTransform Rect(Transform parent, string name, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(x0, y0);
            rect.anchorMax = new Vector2(x1, y1);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private Text Label(Transform parent, string name, float x0, float y0, float x1, float y1, int size)
        {
            var text = Rect(parent, name, x0, y0, x1, y1).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 11;
            text.resizeTextMaxSize = size;
            return text;
        }

        private Cell MakeCell(Transform parent, string name, float x0, float y0, float x1, float y1, int size = 18)
        {
            var rect = Rect(parent, name, x0, y0, x1, y1);
            return new Cell { Object = rect.gameObject, Fill = rect.gameObject.AddComponent<Image>(),
                Label = Label(rect, "Label", 0.02f, 0.04f, 0.98f, 0.96f, size),
                Pointer = rect.gameObject.AddComponent<ReleasePointerControl>() };
        }

        private static void Show(Cell cell, bool visible, string label, Action<Mouse> click, bool selected = false)
        {
            cell.Object.SetActive(visible);
            cell.Label.text = visible ? label : "";
            cell.Pointer.Click = visible ? click : null;
            cell.Fill.color = selected ? new Color(0.13f, 0.43f, 0.58f, 1f)
                : new Color(0.13f, 0.18f, 0.24f, 1f);
        }
    }
}

