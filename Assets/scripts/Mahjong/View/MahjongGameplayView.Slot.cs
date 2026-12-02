using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using MahjongGame.GameLogic;
using MahjongGame.Model;
using UnityEngine;

namespace MahjongGame.View
{
    public sealed partial class MahjongGameplayView
    {
        private const int SlotBonusPoints = 20;
        private static readonly float[] MultiplierStageRatios = { 0.17f, 0.20f, 0.25f, 0.33f };
        private static readonly string[] CrowdedReminders = { "No rush", "Take your time" };
        private static readonly string[] QuickSlotReminders = { "Stay calm", "Steady" };
        private static readonly string[] CrowdedSlotPraise =
            { "Breakthrough!", "Turn the tide!", "Nailed it!", "Composed!", "Safe!" };
        private static readonly string[] QuickSlotPraise = { "Quick hands!", "Sharp eyes!" };
        private static readonly string[] RapidMatchPraise = { "In the zone!", "Smooth!" };

        private readonly Dictionary<int, Tween> openSlotFlights = new Dictionary<int, Tween>();
        private readonly Queue<(MahjongOperationResult Result, SlotMatchFeedback Feedback)> pendingSlotAnimations =
            new Queue<(MahjongOperationResult Result, SlotMatchFeedback Feedback)>();
        private readonly int[] multiplierStageTargets = new int[MultiplierStageRatios.Length];
        [SerializeField] private RectTransform slotHost;
        [SerializeField] private RectTransform slotFragmentLayer;
        [SerializeField] private MahjongSlotPresentation slotPresentation;
        [SerializeField, Min(0.01f)] private float slotCardScale = 0.49f;
        private Vector3 authoredSlotScale;
        private Coroutine slotRoutine;
        private Coroutine slotPairFlight;
        private Tween boardMatchShake;
        private bool winDispatched;
        private int roundScore;
        private int roundMatches;
        private int roundPairCount;
        private bool lateRound;
        private bool comboWasBroken;
        private int cheeringEmojiIndex;
        private int rapidMatchStreak;
        private float lastComboMatch = float.NegativeInfinity;
        private float crowdedSlotSince = -1f;
        private float lastUnmatchedSlotTap = float.NegativeInfinity;
        private float lastSlotInteraction;
        private bool crowdedSlotReminderShown;
        private float contextualPraiseUntil;
        private bool awaitingSlotRecovery;

        private bool HasSlotMotion => openSlotFlights.Count > 0 || slotPairFlight != null || slotRoutine != null ||
                                      shuffleRoutine != null;

        private struct SlotMatchFeedback
        {
            public int Combo;
            public int ScoreGain;
            public int TotalScore;
            public int MatchCount;
            public int RemainingPairs;
            public int RapidMatchStreak;
            public Vector3 BoardWorldPosition;
            public bool ComboWasBroken;
            public bool EscapedCrowdedSlot;
            public float CrowdedSeconds;
            public bool IsSpecial;
        }

        private void PrepareSlotView(MahjongLevelDefinition levelDefinition, bool newRound)
        {
            var parent = (RectTransform)slotHost.parent;
            float layoutScale = Mathf.Clamp((parent.rect.width - 64f) / Mathf.Max(1f, slotPresentation.TrayWidth), 0.6f, 1f);
            slotHost.localScale = authoredSlotScale * layoutScale;

            if (newRound)
            {
                roundScore = 0;
                roundMatches = 0;
                lateRound = false;
                comboWasBroken = false;
                cheeringEmojiIndex = 0;
                roundPairCount = levelDefinition.cards.Count / MahjongConfig.MatchCount;
                if (IsFirstGameTutorialActive())
                {
                    int stages = TutorialStageCatalogLoader.StageCount;
                    roundPairCount = 0;
                    for (int stage = 1; stage <= stages; stage++)
                    {
                        roundPairCount += TutorialStageCatalogLoader.CreateRuntimeStage(stage).cards.Count / MahjongConfig.MatchCount;
                    }
                }

                int pairsForMultiplier = Mathf.Max(12, roundPairCount);
                for (int i = 0; i < multiplierStageTargets.Length; i++)
                {
                    multiplierStageTargets[i] = Mathf.Max(4, Mathf.RoundToInt(pairsForMultiplier * MultiplierStageRatios[i]));
                }

                slotPresentation.ResetRound();
            }

            rapidMatchStreak = 0;
            lastComboMatch = float.NegativeInfinity;
            crowdedSlotSince = -1f;
            lastUnmatchedSlotTap = float.NegativeInfinity;
            lastSlotInteraction = Time.unscaledTime;
            crowdedSlotReminderShown = false;
            contextualPraiseUntil = 0f;
            winDispatched = false;
            slotPresentation.SetCombo(0);
            slotPresentation.SetLateRound(lateRound);
            ShowMultiplier(roundMatches);
        }

        private void StopSlotView()
        {
            if (slotRoutine != null)
            {
                StopCoroutine(slotRoutine);
                slotRoutine = null;
            }

            if (slotPairFlight != null)
            {
                StopCoroutine(slotPairFlight);
                slotPairFlight = null;
            }
            pendingSlotAnimations.Clear();
            foreach (Tween flight in openSlotFlights.Values)
                flight.Kill();
            openSlotFlights.Clear();
            boardMatchShake = null;
            awaitingSlotRecovery = false;
            if (slotPresentation != null)
                slotPresentation.Clear();
        }

        private void HandleCellSelectRequested(MahjongCell cell)
        {
            TryPlaySlotCard(cell);
        }

        private bool TryPlaySlotCard(MahjongCell cell)
        {
            if (isEntryLocked || shuffleRoutine != null || awaitingSlotRecovery || autoEliminationRemainingGroupCount > 0 ||
                gameLogic.Model == null || gameLogic.Model.State != MahjongGameState.Playing)
            {
                return false;
            }

            lastSlotInteraction = Time.unscaledTime;
            ResetIdleHintTimer();
            MahjongOperationResult result = gameLogic.TryMoveCardToSlot(cell.InstanceId);
            if (!result.Succeeded)
            {
                if (result.Failure == MahjongOperationFailure.CardCovered ||
                    result.Failure == MahjongOperationFailure.CardBlockedByBothSides)
                    BreakSlotCombo(cell);
                return false;
            }

            AudioManager.Instance?.PlayMahjongTileTap();
            StopHint();
            if (result.EliminatedCardIds.Count != 0)
            {
                StartAcceptedPair(result);
            }
            else
            {
                cell.SetInteractable(false);
                RefreshBoardStates(animateUnlock: true);
                UpdateEmptySlotTap(result.SlotCardIdsBeforeElimination.Count);
                QueueSlotAnimation(result);
            }
            return true;
        }

        private void BreakSlotCombo(MahjongCell cell)
        {
            bool showComboBroken = comboCount >= 2;
            comboCount = 0;
            comboWasBroken = true;
            slotPresentation.SetCombo(0);
            cell.AnimateRejected();
            RectTransform tile = cell.RectTransform;
            float halfWidthWorld = tile.TransformVector(Vector3.right * (tile.rect.width * 0.44f)).magnitude;
            slotPresentation.ShowLocked(showComboBroken ? "Tapping a locked tile breaks Combo" : null,
                tile.position, halfWidthWorld);
        }

        private void StartSlotMoves()
        {
            if (slotRoutine == null)
                slotRoutine = StartCoroutine(ProcessAutomaticSlotMoves());
        }

        private IEnumerator ProcessAutomaticSlotMoves()
        {
            yield return null;
            while (!isEntryLocked && autoEliminationRemainingGroupCount > 0 &&
                   gameLogic.Model.State == MahjongGameState.Playing)
            {
                IReadOnlyList<int> pair = GetAutomaticPair();
                if (pair.Count != MahjongConfig.MatchCount)
                    break;

                MahjongOperationResult result = gameLogic.MarkPairForElimination(pair[0], pair[1]);
                if (!result.Succeeded || result.EliminatedCardIds.Count != MahjongConfig.MatchCount)
                    break;

                StartAcceptedPair(result);
                while (slotPairFlight != null)
                    yield return null;
                autoEliminationRemainingGroupCount--;
            }

            slotRoutine = null;
            EndAutoElimination();
            RefreshBoardStates();
            CheckSlotRoundOutcome();
        }

        private void UpdateEmptySlotTap(int slotsUsed)
        {
            float now = Time.unscaledTime;
            if (slotsUsed == MahjongConfig.SlotCapacity - 1)
            {
                crowdedSlotSince = now;
                crowdedSlotReminderShown = false;
                if (now - lastUnmatchedSlotTap <= 2.6f && now >= contextualPraiseUntil)
                {
                    slotPresentation.ShowTrayReminder(PickPraise(QuickSlotReminders));
                    contextualPraiseUntil = now + 2.4f;
                }
            }

            lastUnmatchedSlotTap = now;
        }

        private void UpdateCrowdedSlotReminder()
        {
            if (crowdedSlotSince < 0f || crowdedSlotReminderShown ||
                gameLogic?.Model?.State != MahjongGameState.Playing ||
                gameLogic.Model.Slot.Count != MahjongConfig.SlotCapacity - 1 ||
                !IsNormalPlaying())
                return;

            float now = Time.unscaledTime;
            if (now - crowdedSlotSince < 6f || now - lastSlotInteraction < 5f)
                return;

            crowdedSlotReminderShown = true;
            slotPresentation.ShowTrayReminder(PickPraise(CrowdedReminders));
        }

        private void StartOpenSlotFlight(MahjongCell cell, int slotIndex)
        {
            int id = cell.InstanceId;
            PrepareFlyingCell(cell, MahjongViewConfig.SortingOrderEliminating + 2);
            slotPresentation.FlashSlot(slotIndex);
            Tween flight = slotPresentation.Fly(cell, SlotCenter(slotIndex), slotCardScale);
            openSlotFlights.Add(id, flight);
            flight.OnComplete(() =>
            {
                openSlotFlights.Remove(id);
                cell.SetSortingOrder(MahjongViewConfig.SortingOrderEliminating);
                cell.SetShadowSortingOrder(MahjongViewConfig.SortingOrderEliminating - 1);
                CheckSlotRoundOutcome();
            });
        }

        private void QueueSlotAnimation(MahjongOperationResult result, SlotMatchFeedback feedback = default)
        {
            if (slotPairFlight != null && result.MovedCardId != 0)
            {
                MahjongCell waiting = cellViews[result.MovedCardId];
                DOTween.Kill(waiting);
                waiting.GetComponent<CanvasGroup>().alpha = 0f;
            }

            pendingSlotAnimations.Enqueue((result, feedback));
            PlayQueuedSlotAnimations();
        }

        private void PlayQueuedSlotAnimations()
        {
            while (slotPairFlight == null && pendingSlotAnimations.Count > 0)
            {
                var (result, feedback) = pendingSlotAnimations.Dequeue();
                if (result.EliminatedCardIds.Count > 0)
                {
                    slotPairFlight = StartCoroutine(AnimateSlotPair(result, feedback));
                    return;
                }

                int cardId = result.MovedCardId;
                StartOpenSlotFlight(cellViews[cardId], FindSlotIndex(result.SlotCardIdsBeforeElimination, cardId));
            }
        }

        private Sequence ReflowSlots(IReadOnlyList<int> slots, int firstPairId = 0, int secondPairId = 0)
        {
            Sequence movement = null;
            for (int i = 0; i < slots.Count; i++)
            {
                int id = slots[i];
                if (id == firstPairId || id == secondPairId || !cellViews.TryGetValue(id, out MahjongCell cell))
                    continue;

                Vector3 destination = SlotCenter(i);
                bool wasFlying = StopOpenSlotFlight(id);
                if (!wasFlying && (cell.RectTransform.position - destination).sqrMagnitude <= 0.000001f)
                    continue;

                DOTween.Kill(cell);
                cell.SetSortingOrder(MahjongViewConfig.SortingOrderEliminating);
                cell.SetShadowSortingOrder(MahjongViewConfig.SortingOrderEliminating - 1);
                Tween move = wasFlying
                    ? slotPresentation.Fly(cell, destination, slotCardScale)
                    : slotPresentation.Slide(cell, destination, slotCardScale);
                movement ??= DOTween.Sequence().SetTarget(this).SetUpdate(true);
                movement.Join(move);
            }
            return movement;
        }

        private bool StopOpenSlotFlight(int id)
        {
            if (!openSlotFlights.TryGetValue(id, out Tween flight))
                return false;

            openSlotFlights.Remove(id);
            flight.Kill();
            return true;
        }

        private void CheckSlotRoundOutcome()
        {
            if (isEntryLocked || HasSlotMotion)
                return;

            MahjongGameState state = gameLogic.Model.State;
            if (state == MahjongGameState.Won && !winDispatched)
            {
                winDispatched = true;
                TriggerGameResultEvent(state);
            }
            else if (state == MahjongGameState.SlotFull && !awaitingSlotRecovery)
            {
                awaitingSlotRecovery = true;
                slotRoutine = StartCoroutine(ShowSlotFullWhenReady());
            }
        }

        private IEnumerator ShowSlotFullWhenReady()
        {
            yield return new WaitForSecondsRealtime(0.20f);
            slotRoutine = null;
            if (gameLogic.Model.State != MahjongGameState.SlotFull)
                yield break;

            AudioManager.Instance?.PlayMahjongSlotFullFeedback();
            GameScenePanel panel = UIManager.Instance.GetUI<GameScenePanel>();
            if (panel == null || !panel.ShowSlotFull(TryReturnLastTwoFromSlot))
                TryReturnLastTwoFromSlot();
        }

        private void StartAcceptedPair(MahjongOperationResult result)
        {
            IReadOnlyList<int> ids = result.EliminatedCardIds;
            int boardCardId = result.MovedCardId != 0 ? result.MovedCardId : ids[0];
            Vector3 boardWorldPosition = cellViews[boardCardId].RectTransform.position;

            // Confirm before rendering so the next tap sees the updated board and tray.
            gameLogic.CompleteElimination(ids);
            SlotMatchFeedback feedback = CaptureMatchFeedback(result, boardWorldPosition);
            RefreshBoardStates(animateUnlock: true);
            cellViews[ids[0]].SetInteractable(false);
            cellViews[ids[1]].SetInteractable(false);
            QueueSlotAnimation(result, feedback);
        }

        private SlotMatchFeedback CaptureMatchFeedback(MahjongOperationResult result, Vector3 boardWorldPosition)
        {
            int matchCombo = ++comboCount;
            roundMatches++;
            var multiplier = GetMultiplier(roundMatches);
            int baseScore = Mathf.Min(240 + (matchCombo - 1) * 40, 600);
            int scoreGain = Mathf.RoundToInt(baseScore * multiplier.Value / 10f) * 10;
            int remaining = result.SlotCardIdsAfterElimination.Count;
            roundScore += scoreGain + (remaining > 0 ? SlotBonusPoints * (remaining + 1) : 0);

            float now = Time.unscaledTime;
            rapidMatchStreak = now - lastComboMatch <= 2.3f ? rapidMatchStreak + 1 : 1;
            lastComboMatch = now;
            float crowdedSeconds = crowdedSlotSince >= 0f ? now - crowdedSlotSince : 0f;
            if (remaining < MahjongConfig.SlotCapacity - 1)
                crowdedSlotSince = -1f;

            return new SlotMatchFeedback
            {
                Combo = matchCombo,
                ScoreGain = scoreGain,
                TotalScore = roundScore,
                MatchCount = roundMatches,
                RemainingPairs = CountRemainingPairs(),
                RapidMatchStreak = rapidMatchStreak,
                BoardWorldPosition = boardWorldPosition,
                ComboWasBroken = comboWasBroken,
                EscapedCrowdedSlot = result.MovedCardId != 0 &&
                    result.SlotCardIdsBeforeElimination.Count == MahjongConfig.SlotCapacity,
                CrowdedSeconds = crowdedSeconds,
                IsSpecial = gameLogic.Model.GetCard(result.EliminatedCardIds[0]).TypeId == SpecialCardTypeId
            };
        }

        private IEnumerator AnimateSlotPair(MahjongOperationResult result, SlotMatchFeedback feedback)
        {
            int firstId = result.EliminatedCardIds[0];
            int secondId = result.EliminatedCardIds[1];
            MahjongCell first = cellViews[firstId];
            MahjongCell second = cellViews[secondId];
            int firstSlot = FindSlotIndex(result.SlotCardIdsBeforeElimination, firstId);
            int secondSlot = FindSlotIndex(result.SlotCardIdsBeforeElimination, secondId);

            StopOpenSlotFlight(firstId);
            StopOpenSlotFlight(secondId);
            PrepareFlyingCell(second, MahjongViewConfig.SortingOrderEliminating + 2);
            PrepareFlyingCell(first, MahjongViewConfig.SortingOrderEliminating + 2);

            // Use this move's pre-match order before the next accepted tap can reuse its sockets.
            Sequence spaceForPair = ReflowSlots(result.SlotCardIdsBeforeElimination, firstId, secondId);
            if (spaceForPair != null)
                yield return spaceForPair.WaitForCompletion();

            Vector3 firstSlotWorld;
            Vector3 secondSlotWorld;
            if (firstSlot >= 0)
            {
                firstSlotWorld = SlotCenter(firstSlot);
                secondSlotWorld = SlotCenter(secondSlot);
            }
            else
            {
                // The automatic tool can clear a board pair without two free sockets.
                Vector3 belowTray = slotHost.TransformVector(Vector3.down * (first.RectTransform.rect.height * slotCardScale + 12f));
                firstSlotWorld = SlotCenter(1) + belowTray;
                secondSlotWorld = SlotCenter(2) + belowTray;
            }

            Sequence flying = DOTween.Sequence().SetTarget(this).SetUpdate(true);
            flying.Join(slotPresentation.Fly(first, firstSlotWorld, slotCardScale, matching: true));
            flying.Join(slotPresentation.Fly(second, secondSlotWorld, slotCardScale, matching: true));
            yield return flying.WaitForCompletion();

            Vector3 impactWorld = default;
            Sequence crush = slotPresentation.Crush(first, second, center =>
            {
                impactWorld = center;
                PlaySlotImpact(center, firstSlotWorld, secondSlotWorld, result, feedback);
            }).SetTarget(this).SetUpdate(true);
            yield return crush.WaitForCompletion();

            cellViews.Remove(firstId);
            cellViews.Remove(secondId);
            RecycleCellView(first);
            RecycleCellView(second);
            PhaseTaskService.NotifyArrowEscaped();
            PlayComboCoinFly(impactWorld, feedback.Combo);
            RemainingPairsChanged?.Invoke(feedback.RemainingPairs);
            Sequence compact = ReflowSlots(result.SlotCardIdsAfterElimination);
            if (compact != null)
                yield return compact.WaitForCompletion();

            if (result.TriggeredPerfectClear)
            {
                slotPresentation.PlayPerfectClear(() =>
                {
                    AudioManager.Instance?.PlayMahjongFullComboFeedback();
                    if (!slotPresentation.HasActiveBoardEmoji)
                        PlayComboEmoji(feedback.BoardWorldPosition);
                });
            }

            if (feedback.IsSpecial)
            {
                bool rewardClosed = false;
                if (UIManager.Instance.TryOpenUI<GeneralRewardsPanel>(null, () => rewardClosed = true))
                {
                    while (!rewardClosed)
                    {
                        yield return null;
                    }
                }
            }

            slotPairFlight = null;
            PlayQueuedSlotAnimations();
            CheckSlotRoundOutcome();
        }

        private void PlaySlotImpact(Vector3 center, Vector3 firstSlotWorld, Vector3 secondSlotWorld,
            MahjongOperationResult result, SlotMatchFeedback feedback)
        {
            int matchCombo = feedback.Combo;
            var remaining = result.SlotCardIdsAfterElimination;
            if (!lateRound && roundPairCount > 0 && feedback.MatchCount >= Mathf.CeilToInt(roundPairCount * 0.7f))
            {
                lateRound = true;
                slotPresentation.SetLateRound(true);
            }

            Vector3[] bonusPositions = null;
            if (remaining.Count > 0)
            {
                bonusPositions = new Vector3[remaining.Count];
                for (int i = 0; i < remaining.Count; i++)
                {
                    bonusPositions[i] = cellViews.TryGetValue(remaining[i], out MahjongCell scatter)
                        ? scatter.RectTransform.position
                        : SlotCenter(i);
                }
            }

            bool isMilestone = matchCombo >= Combo5EffectTriggerCount && matchCombo % Combo5EffectTriggerCount == 0;
            AudioManager.Instance?.PlayMahjongMatchFeedback(matchCombo);
            if (SettingPanel.IsVibrateEnabled)
            {
                VibrationManager.Vibrate();
            }

            boardMatchShake?.Kill();
            Vector2 boardOrigin = boardRoot.anchoredPosition;
            float shakeStrength = matchCombo >= 5 ? 8f : matchCombo >= 3 ? 6f : 3.5f;
            boardMatchShake = DOVirtual.Float(0f, 1f, matchCombo >= 5 ? 0.16f : 0.12f, progress =>
                {
                    boardRoot.anchoredPosition = boardOrigin + Random.insideUnitCircle * (shakeStrength * (1f - progress));
                })
                .SetEase(Ease.Linear)
                .SetUpdate(true)
                .SetTarget(this)
                .OnKill(() =>
                {
                    boardMatchShake = null;
                    boardRoot.anchoredPosition = boardOrigin;
                });

            slotPresentation.PlayImpact(firstSlotWorld, secondSlotWorld, matchCombo);
            PlayMatchNewEffect(center);
            slotPresentation.ShowPairScore(center, feedback.ScoreGain, feedback.TotalScore, matchCombo, comboCount,
                bonusPositions, SlotBonusPoints);
            UpdateMatchPraise(feedback, isMilestone);
            ShowMultiplier(feedback.MatchCount);
        }

        private void UpdateMatchPraise(SlotMatchFeedback feedback, bool isMilestone)
        {
            float now = Time.unscaledTime;
            int combo = feedback.Combo;
            Vector3 boardWorldPosition = feedback.BoardWorldPosition;

            if (isMilestone)
            {
                slotPresentation.PlayMilestone(combo);
                PlayComboEmoji(boardWorldPosition);
                AudioManager.Instance?.PlayMahjongFullComboFeedback();
                return;
            }

            if (feedback.EscapedCrowdedSlot)
            {
                slotPresentation.ShowContextPraise(PickPraise(
                    feedback.CrowdedSeconds >= 4.2f ? CrowdedSlotPraise : QuickSlotPraise));
                PlayComboEmoji(boardWorldPosition);
                contextualPraiseUntil = now + 2.6f;
                return;
            }

            int pairsLeft = feedback.RemainingPairs;
            if (!feedback.ComboWasBroken && pairsLeft >= 1 && pairsLeft <= 5)
            {
                slotPresentation.ShowContextPraise($"{pairsLeft} more combos to Full Combo!");
                contextualPraiseUntil = now + 1.8f;
                return;
            }

            if (combo >= 3 && (combo == 3 || combo % 3 == 2))
            {
                PlayComboEmoji(boardWorldPosition);
                return;
            }

            if (feedback.RapidMatchStreak >= 2 && now >= contextualPraiseUntil)
            {
                slotPresentation.ShowContextPraise(PickPraise(RapidMatchPraise));
                PlayComboEmoji(boardWorldPosition);
                contextualPraiseUntil = now + 3.4f;
            }
        }

        private void ShowMultiplier(int matches)
        {
            var multiplier = GetMultiplier(matches);
            slotPresentation.SetMultiplier(multiplier.Value, multiplier.Progress, multiplier.Target, multiplier.IsMax);
        }

        private (float Value, int Progress, int Target, bool IsMax) GetMultiplier(int matches)
        {
            int progress = matches;
            for (int i = 0; i < multiplierStageTargets.Length; i++)
            {
                int target = Mathf.Max(4, multiplierStageTargets[i]);
                float multiplier = 1f + i * 0.1f;
                if (progress < target)
                    return (multiplier, progress, target, false);
                progress -= target;
            }

            int maxTarget = Mathf.Max(4, multiplierStageTargets[multiplierStageTargets.Length - 1]);
            return (1.4f, maxTarget, maxTarget, true);
        }

        public bool TryReturnLastTwoFromSlot()
        {
            if (!awaitingSlotRecovery || slotRoutine != null)
            {
                return false;
            }

            MahjongOperationResult result = gameLogic.TryReturnSlotCards(2);
            if (!result.Succeeded)
            {
                return false;
            }

            awaitingSlotRecovery = false;
            crowdedSlotSince = -1f;
            foreach (int cardId in result.ReturnedCardIds)
            {
                MahjongCell cell = cellViews[cardId];
                DOTween.Kill(cell);
                cell.RectTransform.SetParent(boardRoot, false);
                cell.RectTransform.localRotation = Quaternion.identity;
                cell.RectTransform.localScale = Vector3.one * 0.55f;
                DOTween.Sequence().SetTarget(cell).SetUpdate(true)
                    .Append(cell.RectTransform.DOScale(1.10f, 0.132f).SetEase(Ease.OutQuad))
                    .Append(cell.RectTransform.DOScale(1f, 0.088f).SetEase(Ease.Linear));
            }

            RefreshBoardPositions();
            RefreshBoardStates();
            ReflowSlots(gameLogic.Model.Slot.CardInstanceIds);
            return true;
        }

        private IReadOnlyList<int> GetAutomaticPair()
        {
            var pair = gameLogic.GetAutoEliminationCardIds();
            if (pair.Count == 0 && gameLogic.Shuffle().Succeeded)
            {
                RefreshBoardPositions();
                RefreshBoardStates();
                pair = gameLogic.GetAutoEliminationCardIds();
            }
            return pair;
        }

        private bool ShowSlotHint(HintSource source)
        {
            IReadOnlyList<int> hintCardIds = gameLogic.GetHintCardIds();
            if (hintCardIds.Count == 0)
            {
                return false;
            }

            StopHint();
            for (int i = 0; i < hintCardIds.Count; i++)
            {
                if (cellViews.TryGetValue(hintCardIds[i], out MahjongCell cell))
                {
                    cell.SetHintEffectActive(true);
                }
            }
            activeHintSource = source;
            return true;
        }

        private void PrepareFlyingCell(MahjongCell cell, int sortingOrder)
        {
            DOTween.Kill(cell);
            cell.SetBlocked(false, false);
            cell.SetSelectionEffectActive(false);
            cell.SetSortingOrder(sortingOrder);
            cell.SetShadowSortingOrder(sortingOrder - 1);
            cell.RectTransform.SetParent(slotHost, true);
            cell.RectTransform.SetAsLastSibling();
        }

        private Vector3 SlotCenter(int index)
        {
            return slotPresentation.GetSlotCenter(index);
        }

        private static int FindSlotIndex(IReadOnlyList<int> ids, int cardId)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == cardId)
                {
                    return i;
                }
            }
            return -1;
        }

        private static string PickPraise(string[] choices) => choices[Random.Range(0, choices.Length)];
    }
}
