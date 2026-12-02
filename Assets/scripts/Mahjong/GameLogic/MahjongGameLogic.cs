using System;
using System.Collections.Generic;
using MahjongGame.Model;

namespace MahjongGame.GameLogic
{
    /// <summary>
    /// 麻将主玩法业务逻辑统一入口。
    /// </summary>
    public sealed class MahjongGameLogic
    {
        private readonly MahjongLayoutGenerator layoutGenerator; // 卡牌布局生成器
        private MahjongBoardRules boardRules; // 当前牌面合法性规则
        private MahjongSlotRules slotRules;
        private IReadOnlyList<int> pendingElimination;
        private int maxOccupiedSlotsSinceClear;
        private readonly int[] lastHintCardIds = new int[MahjongConfig.MatchCount]; // 上一次提示的卡牌实例ID

        public MahjongGameModel Model { get; private set; } // 当前只供外部读取的游戏数据
        private MahjongGameState State => Model?.State ?? MahjongGameState.Ready;

        /// <summary>
        /// 创建主玩法逻辑。调用后必须先执行 StartNewGame 才能操作卡牌。
        /// </summary>
        public MahjongGameLogic()
        {
            layoutGenerator = new MahjongLayoutGenerator();
        }

        /// <summary>
        /// 使用指定关卡配置开始新游戏。该方法会丢弃当前局数据，仅允许在确认重新开局后调用。
        /// </summary>
        public MahjongOperationResult StartNewGame(MahjongLevelDefinition levelDefinition)
        {
            return StartNewGame(levelDefinition, coverOnly: false);
        }

        public MahjongOperationResult StartNewGame(MahjongLevelDefinition levelDefinition, bool coverOnly)
        {
            List<MahjongCardModel> cards = layoutGenerator.Generate(levelDefinition);
            Model = new MahjongGameModel(levelDefinition, cards);
            boardRules = new MahjongBoardRules(Model, coverOnly);
            slotRules = new MahjongSlotRules(Model);
            pendingElimination = null;
            maxOccupiedSlotsSinceClear = 0;
            Array.Clear(lastHintCardIds, 0, lastHintCardIds.Length);
            Model.SetState(MahjongGameState.Playing);
            return MahjongOperationResult.Success(Model.State);
        }

        /// <summary>
        /// 校验牌面卡牌能否被选中。调用前必须先通过 StartNewGame 完成游戏初始化。
        /// </summary>
        public MahjongOperationFailure ValidateSelectCard(int cardInstanceId)
        {
            if (Model == null || boardRules == null)
            {
                return MahjongOperationFailure.GameNotPlaying;
            }

            if (cardInstanceId <= 0)
            {
                return MahjongOperationFailure.CardNotFound;
            }

            return boardRules.ValidateSelection(cardInstanceId);
        }

        /// <summary>
        /// 将可操作的牌移入顶部槽。优先配对，第 4 张异牌才占满卡槽。
        /// </summary>
        public MahjongOperationResult TryMoveCardToSlot(int cardInstanceId)
        {
            if (State == MahjongGameState.SlotFull)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.SlotFull, State);
            }

            if (pendingElimination != null)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.EliminationInProgress, State);
            }

            MahjongOperationFailure failure = ValidateSelectCard(cardInstanceId);
            if (failure != MahjongOperationFailure.None)
            {
                return MahjongOperationResult.Failed(failure, State);
            }

            IReadOnlyList<int> matchedCardIds = slotRules.AddAndMarkMatches(cardInstanceId);
            if (matchedCardIds.Count > 0)
            {
                return BeginElimination(cardInstanceId, matchedCardIds);
            }

            maxOccupiedSlotsSinceClear = Math.Max(maxOccupiedSlotsSinceClear, Model.Slot.Count);
            if (Model.Slot.IsFull)
            {
                Model.SetState(MahjongGameState.SlotFull);
            }

            return MahjongOperationResult.Success(State, cardInstanceId, CopySlotCardIds());
        }

        /// <summary>
        /// 道具消除槽牌和台面牌，或两张当前可操作的同类型台面牌。
        /// </summary>
        public MahjongOperationResult MarkPairForElimination(int firstCardInstanceId, int secondCardInstanceId)
        {
            if (State != MahjongGameState.Playing)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.GameNotPlaying, State);
            }

            if (pendingElimination != null)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.EliminationInProgress, State);
            }

            MahjongCardModel firstCard = Model.GetCard(firstCardInstanceId);
            MahjongCardModel secondCard = Model.GetCard(secondCardInstanceId);
            if (firstCard == null || secondCard == null)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.CardNotFound, State);
            }

            if (firstCard == secondCard || firstCard.TypeId != secondCard.TypeId)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.NoMatchingCardInSlot, State);
            }

            if (firstCard.State == MahjongCardState.InSlot)
            {
                return TryMoveCardToSlot(secondCardInstanceId);
            }

            if (secondCard.State == MahjongCardState.InSlot)
            {
                return TryMoveCardToSlot(firstCardInstanceId);
            }

            MahjongOperationFailure failure = ValidateSelectCard(firstCardInstanceId);
            if (failure == MahjongOperationFailure.None)
            {
                failure = ValidateSelectCard(secondCardInstanceId);
            }

            if (failure != MahjongOperationFailure.None)
            {
                return MahjongOperationResult.Failed(failure, State);
            }

            if (Model.Slot.Count <= MahjongConfig.SlotCapacity - MahjongConfig.MatchCount)
            {
                Model.Slot.Insert(Model.Slot.Count, firstCardInstanceId);
                Model.Slot.Insert(Model.Slot.Count, secondCardInstanceId);
            }

            firstCard.SetState(MahjongCardState.PendingElimination);
            secondCard.SetState(MahjongCardState.PendingElimination);
            return BeginElimination(0, new[] { firstCardInstanceId, secondCardInstanceId });
        }

        private MahjongOperationResult BeginElimination(int movedCardId, IReadOnlyList<int> pair)
        {
            pendingElimination = new[] { pair[0], pair[1] };
            int[] slotBefore = CopySlotCardIds();
            var slotAfter = new List<int>(slotBefore.Length);
            foreach (int cardId in slotBefore)
            {
                if (cardId != pair[0] && cardId != pair[1])
                {
                    slotAfter.Add(cardId);
                }
            }

            bool perfectClear = slotBefore.Length != slotAfter.Count && slotAfter.Count == 0 && maxOccupiedSlotsSinceClear >= 2;
            return MahjongOperationResult.Success(State, movedCardId, slotBefore, pair, slotAfter.ToArray(),
                triggeredPerfectClear: perfectClear);
        }

        /// <summary>
        /// 确认一次配对，移除两张卡牌并检查胜利条件。
        /// </summary>
        public MahjongGameState CompleteElimination(IReadOnlyList<int> cardInstanceIds)
        {
            if (State != MahjongGameState.Playing || pendingElimination == null || cardInstanceIds == null ||
                cardInstanceIds.Count != MahjongConfig.MatchCount)
            {
                return State;
            }

            int firstCardId = pendingElimination[0];
            int secondCardId = pendingElimination[1];
            if (!(cardInstanceIds[0] == firstCardId && cardInstanceIds[1] == secondCardId) &&
                !(cardInstanceIds[0] == secondCardId && cardInstanceIds[1] == firstCardId))
            {
                return State;
            }

            for (int i = Model.Slot.Count - 1; i >= 0; i--)
            {
                int slotCardId = Model.Slot.CardInstanceIds[i];
                if (slotCardId == firstCardId || slotCardId == secondCardId)
                {
                    Model.Slot.Remove(slotCardId);
                }
            }

            Model.GetCard(firstCardId).SetState(MahjongCardState.Eliminated);
            Model.GetCard(secondCardId).SetState(MahjongCardState.Eliminated);
            pendingElimination = null;
            if (Model.Slot.Count == 0)
            {
                maxOccupiedSlotsSinceClear = 0;
            }

            ResolveGameState();
            return State;
        }

        /// <summary>
        /// 从槽尾退回指定数量的牌。留在槽中的牌维持原有顺序，退回的牌沿用原棋盘坐标。
        /// </summary>
        public MahjongOperationResult TryReturnSlotCards(int count = 1)
        {
            if (count <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            if (State != MahjongGameState.Playing && State != MahjongGameState.SlotFull)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.GameNotPlaying, State);
            }

            if (pendingElimination != null)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.EliminationInProgress, State);
            }

            if (Model.Slot.Count == 0)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.NoCardInSlot, State);
            }

            var returnedCardIds = new int[Math.Min(count, Model.Slot.Count)];
            for (int i = 0; i < returnedCardIds.Length; i++)
            {
                int cardId = Model.Slot.CardInstanceIds[Model.Slot.Count - 1];
                returnedCardIds[i] = cardId;
                Model.Slot.Remove(cardId);
                Model.GetCard(cardId).SetState(MahjongCardState.OnBoard);
            }

            if (Model.Slot.Count == 0)
            {
                maxOccupiedSlotsSinceClear = 0;
            }

            Model.SetState(MahjongGameState.Playing);
            return MahjongOperationResult.Success(State, slotCardIdsBeforeElimination: CopySlotCardIds(),
                returnedCardIds: returnedCardIds);
        }

        private int[] CopySlotCardIds()
        {
            var cardIds = new int[Model.Slot.Count];
            for (int i = 0; i < cardIds.Length; i++)
            {
                cardIds[i] = Model.Slot.CardInstanceIds[i];
            }

            return cardIds;
        }

        public MahjongGameState DebugCompleteLevel()
        {
            if (State == MahjongGameState.Playing || State == MahjongGameState.SlotFull)
            {
                foreach (MahjongCardModel card in Model.Cards)
                {
                    card.SetState(MahjongCardState.Eliminated);
                }

                Model.Slot.Clear();
                pendingElimination = null;
                maxOccupiedSlotsSinceClear = 0;
                ResolveGameState();
            }

            return State;
        }

        /// <summary>
        /// 结束当前牌局并将状态置为失败。
        /// </summary>
        public MahjongGameState LoseGame()
        {
            if (State == MahjongGameState.Playing || State == MahjongGameState.SlotFull)
            {
                Model.SetState(MahjongGameState.Lost);
            }

            return State;
        }

        /// <summary>
        /// 判断指定卡牌是否被覆盖。调用前必须先开始游戏，且实例ID必须为正数。
        /// </summary>
        public bool IsCardCovered(int cardInstanceId)
        {
            if (boardRules == null)
            {
                throw new InvalidOperationException("游戏尚未开始。");
            }

            return boardRules.IsCovered(cardInstanceId);
        }

        public bool IsCardBlockedByBothSides(int cardInstanceId)
        {
            if (boardRules == null)
            {
                throw new InvalidOperationException("游戏尚未开始。");
            }

            return boardRules.HasBothSideNeighbors(cardInstanceId);
        }

        /// <summary>
        /// 随机交换当前仍在牌面上的卡牌位置。
        /// </summary>
        public MahjongOperationResult Shuffle()
        {
            if (State != MahjongGameState.Playing)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.GameNotPlaying, State);
            }

            if (pendingElimination != null)
            {
                return MahjongOperationResult.Failed(MahjongOperationFailure.EliminationInProgress, State);
            }

            var boardCards = new List<MahjongCardModel>();
            for (int i = 0; i < Model.Cards.Count; i++)
            {
                if (Model.Cards[i].State == MahjongCardState.OnBoard)
                {
                    boardCards.Add(Model.Cards[i]);
                }
            }

            var random = new Random();
            for (int i = boardCards.Count - 1; i > 0; i--)
            {
                int swapIndex = random.Next(i + 1);
                boardCards[i].SwapBoardPosition(boardCards[swapIndex]);
            }

            EnsurePlayablePosition(boardCards);
            return MahjongOperationResult.Success(State, slotCardIdsBeforeElimination: CopySlotCardIds());
        }

        private void EnsurePlayablePosition(List<MahjongCardModel> boardCards)
        {
            List<MahjongCardModel> selectableCards = GetSelectableBoardCards();
            if (selectableCards.Count == 0 || FindCandidates(selectableCards, 0, false).Count != 0)
            {
                return;
            }

            foreach (int slotCardId in Model.Slot.CardInstanceIds)
            {
                int typeId = Model.GetCard(slotCardId).TypeId;
                MahjongCardModel mate = boardCards.Find(card => card.TypeId == typeId);
                if (mate != null)
                {
                    mate.SwapBoardPosition(selectableCards[0]);
                    return;
                }
            }

            if (selectableCards.Count < MahjongConfig.MatchCount)
            {
                return;
            }

            var firstOfType = new Dictionary<int, MahjongCardModel>();
            foreach (MahjongCardModel card in boardCards)
            {
                if (firstOfType.TryGetValue(card.TypeId, out MahjongCardModel first))
                {
                    MahjongCardModel second = card;
                    if (first == selectableCards[1] || second == selectableCards[0])
                    {
                        (first, second) = (second, first);
                    }

                    first.SwapBoardPosition(selectableCards[0]);
                    second.SwapBoardPosition(selectableCards[1]);
                    return;
                }

                firstOfType.Add(card.TypeId, card);
            }
        }

        /// <summary>
        /// 查找一组当前可操作的同类型牌并轮换提示候选。
        /// </summary>
        public IReadOnlyList<int> GetHintCardIds()
        {
            return GetCandidatePair(0, false);
        }

        /// <summary>
        /// 查找指定可操作牌对应的一张同类型可操作牌，用于优先提示已选卡牌。
        /// </summary>
        public IReadOnlyList<int> GetHintCardIdsForCard(int cardInstanceId)
        {
            return cardInstanceId > 0 ? GetCandidatePair(cardInstanceId, false) : Array.Empty<int>();
        }

        /// <summary>
        /// 自动消除优先清除槽中的牌，槽只剩一格时仍可直接消除台面上的可点配对。
        /// </summary>
        public IReadOnlyList<int> GetAutoEliminationCardIds()
        {
            return GetCandidatePair(0, true);
        }

        private IReadOnlyList<int> GetCandidatePair(int preferredCardId, bool forAutoElimination)
        {
            if (State != MahjongGameState.Playing || pendingElimination != null)
            {
                return Array.Empty<int>();
            }

            List<int[]> candidates = FindCandidates(GetSelectableBoardCards(), preferredCardId, forAutoElimination);
            if (candidates.Count == 0)
            {
                return Array.Empty<int>();
            }

            if (forAutoElimination)
            {
                return candidates[0];
            }

            int[] selectedCardIds = candidates[GetNextHintCandidateIndex(candidates)];
            lastHintCardIds[0] = selectedCardIds[0];
            lastHintCardIds[1] = selectedCardIds[1];
            return selectedCardIds;
        }

        private List<MahjongCardModel> GetSelectableBoardCards()
        {
            var selectableCards = new List<MahjongCardModel>();
            foreach (MahjongCardModel card in Model.Cards)
            {
                if (card.State == MahjongCardState.OnBoard && ValidateSelectCard(card.InstanceId) == MahjongOperationFailure.None)
                {
                    selectableCards.Add(card);
                }
            }

            return selectableCards;
        }

        private List<int[]> FindCandidates(IReadOnlyList<MahjongCardModel> selectableCards, int preferredCardId, bool allowOneFreeSlot)
        {
            var candidates = new List<int[]>();
            foreach (int slotCardId in Model.Slot.CardInstanceIds)
            {
                int slotTypeId = Model.GetCard(slotCardId).TypeId;
                foreach (MahjongCardModel boardCard in selectableCards)
                {
                    if (boardCard.TypeId == slotTypeId &&
                        (preferredCardId == 0 || preferredCardId == slotCardId || preferredCardId == boardCard.InstanceId))
                    {
                        candidates.Add(new[] { slotCardId, boardCard.InstanceId });
                    }
                }
            }

            if (candidates.Count > 0 || (!allowOneFreeSlot && Model.Slot.Count > MahjongConfig.SlotCapacity - MahjongConfig.MatchCount))
            {
                return candidates;
            }

            for (int i = 0; i < selectableCards.Count; i++)
            {
                MahjongCardModel first = selectableCards[i];
                for (int j = i + 1; j < selectableCards.Count; j++)
                {
                    MahjongCardModel second = selectableCards[j];
                    if (first.TypeId == second.TypeId &&
                        (preferredCardId == 0 || preferredCardId == first.InstanceId || preferredCardId == second.InstanceId))
                    {
                        candidates.Add(new[] { first.InstanceId, second.InstanceId });
                    }
                }
            }

            return candidates;
        }

        /// <summary>
        /// 获取与上次提示不同的下一组候选索引。
        /// </summary>
        private int GetNextHintCandidateIndex(IReadOnlyList<int[]> candidates)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                int[] candidate = candidates[i];
                if ((candidate[0] == lastHintCardIds[0] && candidate[1] == lastHintCardIds[1]) ||
                    (candidate[0] == lastHintCardIds[1] && candidate[1] == lastHintCardIds[0]))
                {
                    return (i + 1) % candidates.Count;
                }
            }

            return 0;
        }

        /// <summary>
        /// 根据剩余卡牌结算当前游戏状态。
        /// </summary>
        private void ResolveGameState()
        {
            if (Model.Slot.Count != 0)
            {
                return;
            }

            for (int i = 0; i < Model.Cards.Count; i++)
            {
                if (Model.Cards[i].State != MahjongCardState.Eliminated)
                {
                    return;
                }
            }

            Model.SetState(MahjongGameState.Won);
        }
    }
}
