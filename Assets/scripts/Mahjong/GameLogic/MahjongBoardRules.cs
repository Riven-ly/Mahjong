using System;
using MahjongGame.Model;

namespace MahjongGame.GameLogic
{
    /// <summary>
    /// 麻将牌面遮挡与可选状态规则服务。
    /// </summary>
    public sealed class MahjongBoardRules
    {
        private readonly MahjongGameModel model; // 当前参与判定的游戏数据
        private readonly bool coverOnly;

        /// <summary>
        /// 创建牌面规则服务。调用前必须提供有效游戏数据。
        /// </summary>
        public MahjongBoardRules(MahjongGameModel model) : this(model, coverOnly: false)
        {
        }

        public MahjongBoardRules(MahjongGameModel model, bool coverOnly)
        {
            this.model = model ?? throw new ArgumentNullException(nameof(model));
            this.coverOnly = coverOnly;
        }

        /// <summary>
        /// 判断指定卡牌是否被更高层卡牌覆盖。调用前必须保证实例ID为正数。
        /// </summary>
        public bool IsCovered(int cardInstanceId)
        {
            MahjongCardModel card = model.GetCard(cardInstanceId);
            if (card == null || card.State != MahjongCardState.OnBoard)
            {
                return false;
            }

            for (int i = 0; i < model.Cards.Count; i++)
            {
                MahjongCardModel other = model.Cards[i];
                if (other.State != MahjongCardState.OnBoard ||
                    (coverOnly ? other.Layer != card.Layer + 1 : other.Layer <= card.Layer))
                {
                    continue;
                }

                int columnDistance = Math.Abs(card.CoordY - other.CoordY);
                int rowDistance = Math.Abs(card.CoordX - other.CoordX);
                if (columnDistance < MahjongLayoutGeometry.HalfGridUnitsPerCell && rowDistance < MahjongLayoutGeometry.HalfGridUnitsPerCell)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 判断指定卡牌同行的左右紧邻位置是否同时存在同层未移除卡牌。调用前必须保证实例ID为正数。
        /// </summary>
        public bool HasBothSideNeighbors(int cardInstanceId)
        {
            if (coverOnly)
            {
                return false;
            }

            MahjongCardModel card = model.GetCard(cardInstanceId);
            if (card == null || card.State != MahjongCardState.OnBoard)
            {
                return false;
            }

            bool hasLeft = false;
            bool hasRight = false;
            int leftCenterColumn = card.CoordY - MahjongLayoutGeometry.HalfGridUnitsPerCell;
            int rightCenterColumn = card.CoordY + MahjongLayoutGeometry.HalfGridUnitsPerCell;

            for (int i = 0; i < model.Cards.Count; i++)
            {
                MahjongCardModel other = model.Cards[i];
                if (other.State != MahjongCardState.OnBoard ||
                    other.Layer != card.Layer ||
                    other.CoordX != card.CoordX)
                {
                    continue;
                }

                if (other.CoordY == leftCenterColumn)
                {
                    hasLeft = true;
                }
                else if (other.CoordY == rightCenterColumn)
                {
                    hasRight = true;
                }

                if (hasLeft && hasRight)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 校验指定卡牌能否进入卡槽。调用前必须保证游戏数据已完成初始化。
        /// </summary>
        public MahjongOperationFailure ValidateSelection(int cardInstanceId)
        {
            if (model.State != MahjongGameState.Playing)
            {
                return MahjongOperationFailure.GameNotPlaying;
            }

            MahjongCardModel card = model.GetCard(cardInstanceId);
            if (card == null)
            {
                return MahjongOperationFailure.CardNotFound;
            }

            if (card.State != MahjongCardState.OnBoard)
            {
                return MahjongOperationFailure.CardNotOnBoard;
            }

            if (IsCovered(cardInstanceId))
            {
                return MahjongOperationFailure.CardCovered;
            }

            if (HasBothSideNeighbors(cardInstanceId))
            {
                return MahjongOperationFailure.CardBlockedByBothSides;
            }

            if (model.Slot.IsFull)
            {
                return MahjongOperationFailure.SlotFull;
            }

            return MahjongOperationFailure.None;
        }
    }
}
