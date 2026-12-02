using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using MahjongGame.Model;
using UnityEngine;

namespace MahjongGame.View
{
    public sealed partial class MahjongGameplayView
    {
        private MahjongReferenceShuffleProfile shuffleProfile;
        private int lastShuffleAnimation;
        private Coroutine shuffleRoutine;
        private UIManager shuffleMaskOwner;
        private List<ShuffleTile> shuffleTiles;

        private struct ShuffleSeat
        {
            public Vector2 Position;
            public float Delay;
        }

        private struct ShuffleTile
        {
            public MahjongCardModel Model;
            public MahjongCell View;
            public ShuffleSeat Origin;
            public ShuffleSeat Destination;
            public bool ShadowWasVisible;
        }

        public bool TryShuffle()
        {
            ResetIdleHintTimer();
            if (!IsStable() || !IsNormalPlaying())
                return false;

            if (shuffleProfile == null)
                shuffleProfile = Resources.Load<MahjongReferenceShuffleProfile>("Mahjong/ReferenceShuffleProfile");
            MahjongReferenceShuffleAnimation animation = shuffleProfile != null
                ? shuffleProfile.SelectAnimation(ref lastShuffleAnimation)
                : null;

            var tiles = new List<ShuffleTile>();
            Vector2 center = Vector2.zero;
            foreach (MahjongCardModel card in gameLogic.Model.Cards)
            {
                if (card.State != MahjongCardState.OnBoard)
                    continue;
                if (!cellViews.TryGetValue(card.InstanceId, out MahjongCell cell))
                    return false;

                DOTween.Kill(cell);
                Vector2 position = cell.RectTransform.anchoredPosition;
                center += position;
                tiles.Add(new ShuffleTile
                {
                    Model = card,
                    View = cell,
                    Origin = new ShuffleSeat { Position = position },
                    ShadowWasVisible = cell.yingziCanvas.gameObject.activeSelf
                });
            }

            center /= Mathf.Max(1, tiles.Count);
            var seats = new Dictionary<(int Layer, int Row, int Column), ShuffleSeat>(tiles.Count);
            if (animation != null)
            {
                int layerCount = gameLogic.Model.LevelDefinition.GetLayerCount();
                for (int i = 0; i < tiles.Count; i++)
                {
                    ShuffleTile tile = tiles[i];
                    MahjongCardModel card = tile.Model;
                    tile.Origin.Delay = animation.GetDelay(tile.Origin.Position, center, card.Layer, layerCount);
                    seats.Add((card.Layer, card.CoordX, card.CoordY), tile.Origin);
                    tiles[i] = tile;
                }
            }

            if (!gameLogic.Shuffle().Succeeded)
                return false;

            RegisterLuckyBonusOperation();
            StopHint();
            if (animation == null || tiles.Count == 0)
            {
                RefreshBoardPositions();
                RefreshBoardStates();
                AudioManager.Instance?.PlayMahjongShuffleFeedback();
                return true;
            }

            // The model swaps tile positions. Keep the reference delay attached to each physical seat.
            for (int i = 0; i < tiles.Count; i++)
            {
                ShuffleTile tile = tiles[i];
                MahjongCardModel card = tile.Model;
                tile.Destination = seats[(card.Layer, card.CoordX, card.CoordY)];
                tile.View.SetBlocked(false, false);
                tile.View.yingziCanvas.gameObject.SetActive(false);
                tiles[i] = tile;
            }

            shuffleTiles = tiles;
            shuffleMaskOwner = UIManager.Instance;
            shuffleMaskOwner.OpenUIMask();
            AudioManager.Instance?.PlayMahjongShuffleFeedback();
            if (SettingPanel.IsVibrateEnabled)
                VibrationManager.Vibrate();
            shuffleRoutine = StartCoroutine(AnimateBoardShuffle(animation, center, tiles));
            return true;
        }

        private IEnumerator AnimateBoardShuffle(MahjongReferenceShuffleAnimation animation, Vector2 center, List<ShuffleTile> tiles)
        {
            bool gathered = false;
            bool shadowsRestored = false;
            float elapsed = 0f;
            while (elapsed < animation.Duration)
            {
                elapsed = Mathf.Min(elapsed + Time.unscaledDeltaTime, animation.Duration);
                if (!gathered && elapsed >= animation.GatherEnd)
                {
                    gathered = true;
                    RefreshBoardPositions();
                }

                foreach (ShuffleTile tile in tiles)
                {
                    ShuffleSeat seat = gathered ? tile.Destination : tile.Origin;
                    tile.View.SetBoardPosition(animation.Sample(seat.Position, center, seat.Delay, elapsed));
                }

                if (!shadowsRestored && elapsed >= animation.ShadowRevealTime)
                {
                    shadowsRestored = true;
                    RestoreShuffleShadows(tiles);
                }

                yield return null;
            }

            FinishBoardShuffle();
        }

        private static void RestoreShuffleShadows(List<ShuffleTile> tiles)
        {
            foreach (ShuffleTile tile in tiles)
            {
                if (tile.View != null)
                    tile.View.yingziCanvas.gameObject.SetActive(tile.ShadowWasVisible);
            }
        }

        private void CancelBoardShuffle()
        {
            if (shuffleRoutine == null)
                return;

            StopCoroutine(shuffleRoutine);
            FinishBoardShuffle();
        }

        private void FinishBoardShuffle()
        {
            shuffleRoutine = null;
            RestoreShuffleShadows(shuffleTiles);
            shuffleTiles = null;
            RefreshBoardPositions();
            if (isActiveAndEnabled)
                RefreshBoardStates();
            if (shuffleMaskOwner != null)
                shuffleMaskOwner.HideUIMask();
            shuffleMaskOwner = null;
        }

        private void OnDisable() => CancelBoardShuffle();
    }
}
