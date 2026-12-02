using System.Collections.Generic;
using Coffee.UIExtensions;
using CashRewards.ComboEffects;
using DG.Tweening;
using MahjongGame.GameLogic;
using MahjongGame.Model;
using UnityEngine;

namespace MahjongGame.View
{
    /// <summary>
    /// 麻将主玩法的视图协调组件。
    /// </summary>
    public sealed partial class MahjongGameplayView : MonoBehaviour
    {
        private const int SpecialCardTypeId = 999; // 特殊麻将的类型ID

        private enum HintSource
        {
            None,
            Idle,
            Tool
        }

        [SerializeField] private RectTransform boardRoot; // 牌面卡牌根节点
        [SerializeField] private RectTransform adaptivePointTop; // 牌面允许区域的上边界锚点
        [SerializeField] private RectTransform adaptivePointBottom; // 牌面允许区域的下边界锚点
        private readonly Dictionary<int, MahjongCell> cellViews = new Dictionary<int, MahjongCell>(); // 实例ID到卡牌视图的映射
        private readonly Stack<MahjongCell> cellPool = new Stack<MahjongCell>(); // 可复用的麻将卡牌视图池
        private MahjongGameLogic gameLogic; // 当前主玩法业务逻辑入口
        private int autoEliminationRemainingGroupCount; // 返回道具尚待自动消除的组数
        private int comboCount;
        private MahjongCellBackgroundStyle currentBackgroundStyle;
        private readonly List<MatchNewEffectPool> matchNewEffectPools = new List<MatchNewEffectPool>(); // 按颜色模板划分的可复用匹配特效池

        [SerializeField] private ComboEffectPlayer comboEffects;
        [SerializeField] private MatchEffectPlayer matchEffect;
        [SerializeField] private GameObject matchNewEffect_Blue;
        [SerializeField] private GameObject matchNewEffect_Green;
        [SerializeField] private GameObject matchNewEffect_Yellow;
        [SerializeField] private GameObject matchNewEffect_Pink;

        [SerializeField] private float luckyLevelPlaySeconds; // 本关累计的正常游戏秒数，换关清零
        private float luckyLastCheckTime; // 上次结算 Lucky 规则的全局时间戳
        private static float luckyLastShowTime = float.NegativeInfinity; // 上次 Lucky 奖励弹出的全局时间戳，换关不清零

        private float idleHintTimer; // 闲置计时器，玩家操作或高亮后清零
        private float idleHintLastCheckTime; // 上次结算闲置引导的全局时间戳
        private HintSource activeHintSource; // 当前牌面提示的来源
        private bool isEntryLocked;

        private static float remoteIdleHintWaitSeconds = MahjongConfig.IdleHintWaitSeconds; // 闲置等待秒数，可被远程配置覆盖
        private static float remoteIdleHintActiveSeconds = MahjongConfig.IdleHintActiveSeconds; // 闲置高亮持续秒数，可被远程配置覆盖

        private const float MahjongCellHalfWidth = 85.5f; // 单张麻将牌局部坐标宽度的一半
        private const float MahjongCellHalfHeight = 99.5f; // 单张麻将牌局部坐标高度的一半
        private const float HorizontalScreenMargin = 50f; // 屏幕安全区左右保留边距
        private const int Combo5EffectTriggerCount = 5; // 五连击特效触发所需连击数

        public event System.Action<int> HealthChanged; // 剩余生命变化事件
        public event System.Action<int> RemainingPairsChanged;

        public static float RemoteIdleHintWaitSeconds
        {
            set => remoteIdleHintWaitSeconds = value > 0f ? value : MahjongConfig.IdleHintWaitSeconds;
        }

        public static float RemoteIdleHintActiveSeconds
        {
            set => remoteIdleHintActiveSeconds = value > 0f ? value : MahjongConfig.IdleHintActiveSeconds;
        }

        /// <summary>
        /// 初始化麻将主玩法业务逻辑。
        /// </summary>
        private void Awake()
        {
            gameLogic = new MahjongGameLogic();

            if(GameManager.Instance.beforeMahjongCells != null)
            {
                foreach (var cell in GameManager.Instance.beforeMahjongCells)
                {
                    RecycleCellView(cell);
                }
                GameManager.Instance.beforeMahjongCells = null;
            }

            authoredSlotScale = slotHost.localScale;
        }

        /// <summary>
        /// 使用指定关卡配置重建牌面，大关入场时先隐藏牌面。
        /// </summary>
        public void PrepareNewGame(MahjongLevelDefinition levelDefinition, bool hideBoardForEntrance = true)
        {
            StopGameplay();
            ClearCellViews();
            luckyLevelPlaySeconds = 0f;
            luckyLastCheckTime = Time.time;
            comboCount = 0;
            currentBackgroundStyle = (MahjongCellBackgroundStyle)Random.Range(0, 4);
            SetMatchNewEffectsActive(false);
            autoEliminationRemainingGroupCount = 0;
            ApplyBoardScale(levelDefinition);
            gameLogic.StartNewGame(levelDefinition, coverOnly: !IsFirstGameTutorialActive());
            PrepareSlotView(levelDefinition, hideBoardForEntrance);
            HealthChanged?.Invoke(MahjongViewConfig.InitialHealth);
            boardRoot.gameObject.SetActive(true);
            BuildBoardViews();
            MarkSpecialPair();
            RefreshBoardStates();
            if (hideBoardForEntrance)
            {
                boardRoot.gameObject.SetActive(false);
            }
            RemainingPairsChanged?.Invoke(CountRemainingPairs());
        }

        private int CountRemainingPairs()
        {
            int remainingCardCount = 0;
            for (int i = 0; i < gameLogic.Model.Cards.Count; i++)
            {
                if (gameLogic.Model.Cards[i].State != MahjongCardState.Eliminated)
                {
                    remainingCardCount++;
                }
            }

            return remainingCardCount / MahjongConfig.MatchCount;
        }

        /// <summary>
        /// 以牌堆中线分左右，各牌同时从屏幕两侧以不同速度滑入。
        /// </summary>
        public void PlayEntranceAnimation(System.Action onComplete)
        {
            isEntryLocked = true;
            SetBoardInput(false);
            boardRoot.gameObject.SetActive(true);
            if (cellViews.Count == 0)
            {
                onComplete?.Invoke();
                return;
            }

            float minX = float.MaxValue;
            float maxX = float.MinValue;
            foreach (MahjongCell cell in cellViews.Values)
            {
                float x = cell.RectTransform.anchoredPosition.x;
                minX = Mathf.Min(minX, x);
                maxX = Mathf.Max(maxX, x);
            }

            float splitX = (minX + maxX) * 0.5f;
            var viewport = (RectTransform)boardRoot.GetComponentInParent<Canvas>().rootCanvas.transform;
            float leftEdge = boardRoot.InverseTransformPoint(viewport.TransformPoint(new Vector3(viewport.rect.xMin, 0f))).x;
            float rightEdge = boardRoot.InverseTransformPoint(viewport.TransformPoint(new Vector3(viewport.rect.xMax, 0f))).x;
            float viewportWidth = rightEdge - leftEdge;
            float leftOffset = leftEdge - MahjongCellHalfWidth - splitX;
            float rightOffset = rightEdge + MahjongCellHalfWidth - splitX;
            var entranceRandom = new System.Random();

            Sequence entrance = DOTween.Sequence().SetTarget(this);
            foreach (MahjongCell cell in cellViews.Values)
            {
                float distanceFromCenter = cell.RectTransform.anchoredPosition.x - splitX;
                bool fromLeft = distanceFromCenter < 0f || (distanceFromCenter == 0f && cell.InstanceId % 2 == 0);
                float offset = fromLeft ? leftOffset : rightOffset;
                float speed = viewportWidth * Mathf.Lerp(
                    MahjongViewConfig.EntranceMinSpeed, MahjongViewConfig.EntranceMaxSpeed, (float)entranceRandom.NextDouble());
                entrance.Join(cell.AnimateEntrance(offset, speed));
            }

            entrance.OnComplete(() => onComplete?.Invoke());
        }

        public void CompleteLevelEntry()
        {
            isEntryLocked = false;
            ResetIdleHintTimer();
            RefreshBoardStates();
        }

        /// <summary>
        /// 根据上下自适应锚点和屏幕安全区左右边距限制全部卡牌完整边缘的牌面缩放。
        /// </summary>
        private void ApplyBoardScale(MahjongLevelDefinition levelDefinition)
        {
            float minimumCardX = float.MaxValue;
            float maximumCardX = float.MinValue;
            float minimumCardY = float.MaxValue;
            float maximumCardY = float.MinValue;
            for (int i = 0; i < levelDefinition.cards.Count; i++)
            {
                MahjongLevelCardDefinition card = levelDefinition.cards[i];
                float x = (card.coordY * 0.5f - (levelDefinition.gridColumnCount - 1) * 0.5f) * MahjongViewConfig.BoardCellWidth -
                          card.layer * MahjongViewConfig.LayerVisualOffsetX;
                float y = (card.coordX * 0.5f - (levelDefinition.gridRowCount - 1) * 0.5f) * MahjongViewConfig.BoardCellHeight +
                          card.layer * MahjongViewConfig.LayerVisualOffsetY;
                minimumCardX = Mathf.Min(minimumCardX, x - MahjongCellHalfWidth);
                maximumCardX = Mathf.Max(maximumCardX, x + MahjongCellHalfWidth);
                minimumCardY = Mathf.Min(minimumCardY, y - MahjongCellHalfHeight);
                maximumCardY = Mathf.Max(maximumCardY, y + MahjongCellHalfHeight);
            }

            RectTransform parent = boardRoot.parent as RectTransform;
            float topLimitY = parent.InverseTransformPoint(adaptivePointTop.position).y - boardRoot.anchoredPosition.y;
            float bottomLimitY = parent.InverseTransformPoint(adaptivePointBottom.position).y - boardRoot.anchoredPosition.y;
            Rect safeArea = Screen.safeArea;
            float leftSafeAreaRatio = safeArea.xMin / Screen.width;
            float rightSafeAreaRatio = safeArea.xMax / Screen.width;
            float localMargin = HorizontalScreenMargin * parent.rect.width / Screen.width;
            float leftLimitX = Mathf.Lerp(parent.rect.xMin, parent.rect.xMax, leftSafeAreaRatio) + localMargin - boardRoot.anchoredPosition.x;
            float rightLimitX = Mathf.Lerp(parent.rect.xMin, parent.rect.xMax, rightSafeAreaRatio) - localMargin - boardRoot.anchoredPosition.x;
            float topScale = maximumCardY > 0f ? topLimitY / maximumCardY : 1f;
            float bottomScale = minimumCardY < 0f ? bottomLimitY / minimumCardY : 1f;
            float leftScale = minimumCardX < 0f ? leftLimitX / minimumCardX : 1f;
            float rightScale = maximumCardX > 0f ? rightLimitX / maximumCardX : 1f;
            boardRoot.localScale = Vector3.one * Mathf.Min(1f, topScale, bottomScale, leftScale, rightScale);
        }

        /// <summary>
        /// 停止当前玩法的补间与交互。面板隐藏或重建游戏前调用。
        /// </summary>
        public void StopGameplay()
        {
            isEntryLocked = true;
            CancelBoardShuffle();
            StopHint();
            DOTween.Kill(this);
            foreach (KeyValuePair<int, MahjongCell> pair in cellViews)
            {
                if (pair.Value != null)
                {
                    DOTween.Kill(pair.Value);
                }
            }

            foreach (MahjongCell cell in cellPool)
            {
                if (cell != null)
                {
                    DOTween.Kill(cell);
                }
            }

            SetBoardInput(false);
            StopSlotView();
            ResetMatchNewEffects();
            if (autoEliminationRemainingGroupCount > 0)
            {
                EndAutoElimination();
            }

            comboEffects?.Hide();
            AudioManager.Instance?.StopMahjongComboFeedback();
        }

        /// <summary>
        /// 【调试】直接完成当前关卡：清空剩余卡牌并触发胜利结算。
        /// </summary>
        public void DebugCompleteLevel()
        {
            if (isEntryLocked || gameLogic == null || gameLogic.Model == null || gameLogic.Model.State != MahjongGameState.Playing)
            {
                Debug.LogWarning("[Debug] 当前不在进行中的牌局，无法完成关卡");
                return;
            }

            if (!IsStable())
            {
                return;
            }

            int remainingPairs = CountRemainingPairs();
            for (int i = 0; i < remainingPairs; i++)
            {
                PhaseTaskService.NotifyArrowEscaped();
            }

            MahjongGameState gameState = gameLogic.DebugCompleteLevel();
            ClearCellViews();
            TriggerGameResultEvent(gameState);
        }

        /// <summary>
        /// 【调试】重播当前牌面的卡牌入场动画。
        /// </summary>
        public void DebugReplayEntrance()
        {
            if (cellViews.Count == 0)
            {
                Debug.LogWarning("[Debug] 当前没有牌面视图，无法重播入场动画");
                return;
            }

            if (!IsStable())
            {
                return;
            }

            RefreshBoardPositions();
            PlayEntranceAnimation(CompleteLevelEntry);
        }

        /// <summary>
        /// 根据当前逻辑数据构建整個牌面视图。调用前必须已开始新游戏。
        /// </summary>
        private void BuildBoardViews()
        {
            int layerCount = gameLogic.Model.LevelDefinition.GetLayerCount();
            for (int layer = 0; layer < layerCount; layer++)
            {
                int shadowSortingOrder = GetLayerSortingOrderStart(layer);
                for (int i = 0; i < gameLogic.Model.Cards.Count; i++)
                {
                    MahjongCardModel card = gameLogic.Model.Cards[i];
                    if (card.Layer != layer)
                    {
                        continue;
                    }

                    MahjongCell cell = GetCellView();
                    cell.Initialize(
                        card,
                        MahjongCardVisualCatalogLoader.GetSprite(card.TypeId),
                        MahjongCardColorUtility.GetColor(card.TypeId),
                        HandleCellSelectRequested);
                    cell.SetBackgroundStyle(currentBackgroundStyle);
                    cell.SetBoardPosition(GetBoardPosition(card, gameLogic.Model.LevelDefinition));
                    cell.SetSortingOrder(GetSortingOrder(card, gameLogic.Model.LevelDefinition));
                    cell.SetShadowSortingOrder(shadowSortingOrder);
                    cell.transform.SetAsLastSibling();
                    cellViews.Add(card.InstanceId, cell);
                }
            }
        }

        /// <summary>
        /// 从牌面随机挑一组同类型牌改造成特殊麻将。仅真实关卡生效。
        /// </summary>
        private void MarkSpecialPair()
        {
            if (TxGameBridge.CurrentLevel < 2)
            {
                return;
            }

            List<MahjongCardModel> boardCards = new List<MahjongCardModel>();
            for (int i = 0; i < gameLogic.Model.Cards.Count; i++)
            {
                MahjongCardModel card = gameLogic.Model.Cards[i];
                if (card.State == MahjongCardState.OnBoard)
                {
                    boardCards.Add(card);
                }
            }

            if (boardCards.Count < MahjongConfig.MatchCount)
            {
                return;
            }

            MahjongCardModel firstCard = boardCards[Random.Range(0, boardCards.Count)];
            List<MahjongCardModel> partners = new List<MahjongCardModel>();
            for (int i = 0; i < boardCards.Count; i++)
            {
                if (boardCards[i].InstanceId != firstCard.InstanceId && boardCards[i].TypeId == firstCard.TypeId)
                {
                    partners.Add(boardCards[i]);
                }
            }

            if (partners.Count == 0)
            {
                return;
            }

            SetSpecialCard(firstCard);
            SetSpecialCard(partners[Random.Range(0, partners.Count)]);
        }

        /// <summary>
        /// 将指定卡牌改造成特殊麻将并同步视图表现。
        /// </summary>
        private void SetSpecialCard(MahjongCardModel card)
        {
            card.SetTypeId(SpecialCardTypeId);
            if (cellViews.TryGetValue(card.InstanceId, out MahjongCell cell))
            {
                cell.SetSpecial(true);
            }
        }

        private void PlayComboEmoji(Vector3 worldPosition)
        {
            slotPresentation.PlayBoardEmoji(cheeringEmojiIndex, worldPosition);
            cheeringEmojiIndex = (cheeringEmojiIndex + 1) % 6;
        }

        /// <summary>
        /// 单一颜色匹配特效的对象池。
        /// </summary>
        private sealed class MatchNewEffectPool
        {
            public GameObject Template;
            public readonly Stack<MatchFragmentEffect> Idle = new Stack<MatchFragmentEffect>();
            public readonly List<MatchFragmentEffect> Instances = new List<MatchFragmentEffect>();
        }

        private sealed class MatchFragmentEffect
        {
            public GameObject Root;
            public UIParticle Renderer;
        }

        private void PlayMatchNewEffect(Vector3 worldPosition)
        {
            GameObject template = GetMatchNewEffect(currentBackgroundStyle);
            if (template == null)
                return;

            MatchNewEffectPool pool = GetMatchNewEffectPool(template);
            MatchFragmentEffect effect = pool.Idle.Count > 0 ? pool.Idle.Pop() : CreateMatchNewEffect(pool);
            if (effect == null)
                return;

            effect.Root.transform.position = worldPosition;
            effect.Root.SetActive(true);
            effect.Renderer.Clear();
            effect.Renderer.Play();
            DOVirtual.DelayedCall(MahjongViewConfig.EliminationEffectDuration,
                    () => RecycleMatchNewEffect(pool, effect))
                .SetTarget(effect.Root);
        }

        private MatchNewEffectPool GetMatchNewEffectPool(GameObject template)
        {
            foreach (MatchNewEffectPool pool in matchNewEffectPools)
            {
                if (pool.Template == template)
                    return pool;
            }

            var newPool = new MatchNewEffectPool { Template = template };
            matchNewEffectPools.Add(newPool);
            return newPool;
        }

        private MatchFragmentEffect CreateMatchNewEffect(MatchNewEffectPool pool)
        {
            GameObject root = Instantiate(pool.Template, slotFragmentLayer);
            root.SetActive(false);
            UIParticle renderer = root.GetComponentInChildren<UIParticle>(true);
            if (renderer == null)
            {
                Destroy(root);
                Debug.LogWarning($"No slot fragment renderer on {pool.Template.name}.");
                return null;
            }

            renderer.gameObject.SetActive(true);
            renderer.raycastTarget = false;
            renderer.particles.Clear();
            foreach (ParticleSystem particle in renderer.GetComponentsInChildren<ParticleSystem>(true))
            {
                bool fragment = particle.name == "suipian" || particle.name == "suipian (1)";
                if (!fragment)
                {
                    particle.gameObject.SetActive(false);
                    continue;
                }

                particle.gameObject.SetActive(true);
                ParticleSystem.MainModule settings = particle.main;
                settings.playOnAwake = false;
                renderer.particles.Add(particle);
            }

            if (renderer.particles.Count != 2)
            {
                Destroy(root);
                Debug.LogWarning($"Expected two slot fragment emitters on {pool.Template.name}.");
                return null;
            }

            var effect = new MatchFragmentEffect { Root = root, Renderer = renderer };
            pool.Instances.Add(effect);
            return effect;
        }

        private void RecycleMatchNewEffect(MatchNewEffectPool pool, MatchFragmentEffect effect)
        {
            DOTween.Kill(effect.Root);
            effect.Renderer.Clear();
            effect.Root.SetActive(false);
            if (!pool.Idle.Contains(effect))
                pool.Idle.Push(effect);
        }

        private void ResetMatchNewEffects()
        {
            foreach (MatchNewEffectPool pool in matchNewEffectPools)
            {
                pool.Idle.Clear();
                foreach (MatchFragmentEffect effect in pool.Instances)
                    RecycleMatchNewEffect(pool, effect);
            }
        }

        private GameObject GetMatchNewEffect(MahjongCellBackgroundStyle style)
        {
            switch (style)
            {
                case MahjongCellBackgroundStyle.Green:
                    return matchNewEffect_Green;
                case MahjongCellBackgroundStyle.Yellow:
                    return matchNewEffect_Yellow;
                case MahjongCellBackgroundStyle.Red:
                    return matchNewEffect_Pink;
                default:
                    return matchNewEffect_Blue;
            }
        }

        private void SetMatchNewEffectsActive(bool active)
        {
            if (matchNewEffect_Blue != null)
            {
                matchNewEffect_Blue.SetActive(active);
            }

            if (matchNewEffect_Green != null)
            {
                matchNewEffect_Green.SetActive(active);
            }

            if (matchNewEffect_Yellow != null)
            {
                matchNewEffect_Yellow.SetActive(active);
            }

            if (matchNewEffect_Pink != null)
            {
                matchNewEffect_Pink.SetActive(active);
            }
        }

        private void PlayComboCoinFly(Vector3 worldPosition, int combo)
        {
            int goldAmount = combo * 10;
            GameManager.Instance.playerInfo.Add_gold(goldAmount);
            int coinCount = 4;
            PlayerInfoUI ui = UIManager.Instance.GetUI<PlayerInfoUI>();
            if (ui != null)
            {
                ui.ComboGoldFlyAnim(worldPosition, coinCount);
            }
        }

        public bool TryAutoEliminate(int groupCount)
        {
            ResetIdleHintTimer();
            if (!IsStable() || groupCount <= 0 || GetAutomaticPair().Count == 0)
            {
                return false;
            }

            autoEliminationRemainingGroupCount = groupCount;
            StopHint();
            UIManager.Instance.OpenUIMask();
            StartSlotMoves();
            return true;
        }

        private void EndAutoElimination()
        {
            autoEliminationRemainingGroupCount = 0;
            UIManager.Instance.HideUIMask();
        }

        public bool TryShowHint()
        {
            ResetIdleHintTimer();
            return IsStable() && ShowSlotHint(HintSource.Tool);
        }

        /// <summary>
        /// 获取首关手势引导指向的两张目标牌。
        /// </summary>
        public bool TryGetFirstGameGuideTargets(
            out int firstTargetCardId,
            out RectTransform firstTargetRectTransform,
            out int secondTargetCardId,
            out RectTransform secondTargetRectTransform)
        {
            firstTargetCardId = 0;
            firstTargetRectTransform = null;
            secondTargetCardId = 0;
            secondTargetRectTransform = null;
            if (!IsStable())
            {
                return false;
            }

            IReadOnlyList<int> hintCardIds = gameLogic.GetHintCardIds();
            if (hintCardIds.Count < 2 ||
                !cellViews.TryGetValue(hintCardIds[0], out MahjongCell firstTargetCell) ||
                !cellViews.TryGetValue(hintCardIds[1], out MahjongCell secondTargetCell))
            {
                return false;
            }

            firstTargetCardId = firstTargetCell.InstanceId;
            firstTargetRectTransform = firstTargetCell.RectTransform;
            secondTargetCardId = secondTargetCell.InstanceId;
            secondTargetRectTransform = secondTargetCell.RectTransform;
            return true;
        }

        /// <summary>
        /// 转发首关引导目标牌的点击操作。
        /// </summary>
        public bool SelectFirstGameGuideCard(int cardInstanceId)
        {
            return cellViews.TryGetValue(cardInstanceId, out MahjongCell cell) && TryPlaySlotCard(cell);
        }

        /// <summary>
        /// 关闭全部卡牌的提示特效并重新计算闲置等待时间。
        /// </summary>
        public void StopHint()
        {
            activeHintSource = HintSource.None;
            idleHintTimer = 0f;
            idleHintLastCheckTime = Time.time;
            foreach (KeyValuePair<int, MahjongCell> pair in cellViews)
            {
                pair.Value.SetHintEffectActive(false);
            }
        }

        /// <summary>
        /// 判断当前是否没有入槽或消除动画，允许执行道具操作。
        /// </summary>
        private bool IsStable()
        {
            return !isEntryLocked &&
                   gameLogic != null &&
                   gameLogic.Model != null &&
                   gameLogic.Model.State == MahjongGameState.Playing &&
                   !HasSlotMotion &&
                   autoEliminationRemainingGroupCount == 0;
        }

        /// <summary>
        /// 根据当前逻辑中的层级与坐标更新全部牌面卡牌位置和显示层级。
        /// </summary>
        private void RefreshBoardPositions()
        {
            int layerCount = gameLogic.Model.LevelDefinition.GetLayerCount();
            for (int layer = 0; layer < layerCount; layer++)
            {
                int shadowSortingOrder = GetLayerSortingOrderStart(layer);
                for (int i = 0; i < gameLogic.Model.Cards.Count; i++)
                {
                    MahjongCardModel card = gameLogic.Model.Cards[i];
                    if (card.State != MahjongCardState.OnBoard || card.Layer != layer ||
                        !cellViews.TryGetValue(card.InstanceId, out MahjongCell cell))
                    {
                        continue;
                    }

                    cell.SetBoardPosition(GetBoardPosition(card, gameLogic.Model.LevelDefinition));
                    cell.SetSortingOrder(GetSortingOrder(card, gameLogic.Model.LevelDefinition));
                    cell.SetShadowSortingOrder(shadowSortingOrder);
                    cell.RefreshVisual(
                        MahjongCardVisualCatalogLoader.GetSprite(card.TypeId),
                        MahjongCardColorUtility.GetColor(card.TypeId));
                    cell.transform.SetAsLastSibling();
                }
            }
        }

        /// <summary>
        /// 每秒检查一次玩法状态与界面遮挡情况，通过后累计本关游戏时间，并在达到门槛时判定 Lucky 奖励弹出。
        /// </summary>
        private void UpdateLuckyReward()
        {
            if (Time.time - luckyLastCheckTime < 1f)
            {
                return;
            }

            luckyLastCheckTime = Time.time;

            if (!IsPlaying() || !IsNormalPlaying())
            {
                return;
            }

            luckyLevelPlaySeconds += 1f;

            if (luckyLevelPlaySeconds < MahjongConfig.LuckyRewardLevelSeconds)
            {
                return;
            }

            if (!CanShowLuckyReward())
            {
                return;
            }

            ShowLuckyReward();
        }

        /// <summary>
        /// 判断主玩法是否处于进行中状态，且当前关卡已达到 Lucky 奖励的开启关卡。
        /// </summary>
        private bool IsPlaying()
        {
            if (GameManager.Instance == null || GameManager.Instance.playerInfo == null)
            {
                return false;
            }

            if (GameManager.Instance.playerInfo.level < MahjongConfig.LuckyRewardMinLevel)
            {
                return false;
            }

            return gameLogic != null
                && gameLogic.Model != null
                && gameLogic.Model.State == MahjongGameState.Playing;
        }

        /// <summary>
        /// 判断当前是否处于可正常游玩状态，即玩法进行中且未被广告或弹窗打断。
        /// </summary>
        private bool IsNormalPlaying()
        {
            if (isEntryLocked || UIManager.Instance == null || UIManager.Instance.uiMask.gameObject.activeSelf)
            {
                return false;
            }

            return !UIManager.Instance.CheckIstheUIopen();
        }

        /// <summary>
        /// 判断 Lucky 奖励当前是否具备弹出条件，条件不满足时保留秒数等待下一秒。
        /// </summary>
        private bool CanShowLuckyReward()
        {
            if (Time.time - luckyLastShowTime < MahjongConfig.LuckyRewardCooldownSeconds)
            {
                return false;
            }

            return !HasSlotMotion && autoEliminationRemainingGroupCount == 0;
        }

        /// <summary>
        /// 弹出 Lucky 奖励并重置本关计时、刷新冷却。
        /// </summary>
        private void ShowLuckyReward()
        {
            OtherSdkManager.Instance.CustomEvent("bonus_page_enter");

            UIManager.Instance.OpenUI<GeneralRewardsPanel>(null, () =>
            {
                luckyLevelPlaySeconds = 0f;
                luckyLastShowTime = Time.time;
            });
        }

        /// <summary>
        /// 每帧累加闲置计时，达到阈值后高亮一对可消除牌，持续指定秒数后自动关闭并重新计时。
        /// </summary>
        private void UpdateIdleHint()
        {
            if (activeHintSource == HintSource.Tool || Time.time - idleHintLastCheckTime < 1f)
            {
                return;
            }
            idleHintLastCheckTime = Time.time;

            if (activeHintSource == HintSource.Idle)
            {
                if (!IsNormalPlaying() || HasSlotMotion)
                {
                    StopHint();
                    return;
                }
                idleHintTimer += 1f;
                if (idleHintTimer >= remoteIdleHintActiveSeconds)
                {
                    StopHint();
                }
                return;
            }

            if (IsFirstGameTutorialActive() || !IsNormalPlaying())
            {
                return;
            }

            if (!IsStable())
            {
                return;
            }

            idleHintTimer += 1f;
            if (idleHintTimer < remoteIdleHintWaitSeconds)
            {
                return;
            }

            if (!ShowSlotHint(HintSource.Idle))
            {
                idleHintTimer = 0f;
            }
        }

        private static bool IsFirstGameTutorialActive()
        {
            return GameManager.Instance != null
                && GameManager.Instance.playerInfo != null
                && GameManager.Instance.playerInfo.level == 1
                && TutorialStageCatalogLoader.StageCount > 0;
        }

        /// <summary>
        /// 重置闲置计时器，在玩家点击、触摸等操作时调用。
        /// </summary>
        private void ResetIdleHintTimer()
        {
            if (activeHintSource == HintSource.Idle)
            {
                StopHint();
                return;
            }
            idleHintTimer = 0f;
            idleHintLastCheckTime = Time.time;
        }

        private void Update()
        {
            //UpdateLuckyReward();
            UpdateIdleHint();
            UpdateCrowdedSlotReminder();
        }

        /// <summary>
        /// 根据游戏结果触发全局胜利或失败事件。
        /// </summary>
        private static void TriggerGameResultEvent(MahjongGameState gameState)
        {
            if (gameState == MahjongGameState.Won)
            {
                GameScenePanel panel = UIManager.Instance.GetUI<GameScenePanel>();
                if (panel != null)
                {
                    panel.ReportBoardWon();
                }
                else
                {
                    EventManager.Instance.TriggerEvent(GameEvent.MahjongGameWon);
                }
            }
            else if (gameState == MahjongGameState.Lost)
            {
                EventManager.Instance.TriggerEvent(GameEvent.MahjongGameLost);
            }
        }

        /// <summary>
        /// 根据业务逻辑刷新牌面卡牌的遮挡、邻牌阻挡与交互表现。
        /// </summary>
        private void RefreshBoardStates(bool animateUnlock = false)
        {
            if (gameLogic.Model.State == MahjongGameState.Lost)
            {
                return;
            }

            for (int i = 0; i < gameLogic.Model.Cards.Count; i++)
            {
                MahjongCardModel card = gameLogic.Model.Cards[i];
                if (card.State != MahjongCardState.OnBoard || !cellViews.TryGetValue(card.InstanceId, out MahjongCell cell))
                {
                    continue;
                }

                bool blocked = gameLogic.IsCardCovered(card.InstanceId) ||
                               gameLogic.IsCardBlockedByBothSides(card.InstanceId);
                cell.SetBlocked(blocked, !isEntryLocked &&
                    gameLogic.Model.State == MahjongGameState.Playing &&
                    autoEliminationRemainingGroupCount == 0, animateUnlock);
            }
        }

        /// <summary>
        /// 统一设置所有牌面卡牌是否允许交互。
        /// </summary>
        private void SetBoardInput(bool interactable)
        {
            if (gameLogic == null || gameLogic.Model == null)
            {
                return;
            }

            for (int i = 0; i < gameLogic.Model.Cards.Count; i++)
            {
                MahjongCardModel card = gameLogic.Model.Cards[i];
                if (card.State == MahjongCardState.OnBoard && cellViews.TryGetValue(card.InstanceId, out MahjongCell cell))
                {
                    cell.SetInteractable(interactable);
                }
            }
        }

        /// <summary>
        /// 从已预创建的对象池获取卡牌视图。
        /// </summary>
        private MahjongCell GetCellView()
        {
            
            MahjongCell cell = cellPool.Count > 0
                ? cellPool.Pop()
                : Instantiate(GameManager.Instance.mahjongCellPrefab, boardRoot);
            cell.transform.SetParent(boardRoot, false);
            cell.gameObject.SetActive(true);
            return cell;
        }

        /// <summary>
        /// 重置并回收卡牌视图。空引用会被忽略。
        /// </summary>
        private void RecycleCellView(MahjongCell cell)
        {
            if (cell == null)
            {
                return;
            }

            cell.ResetForPool(boardRoot);
            cellPool.Push(cell);
        }

        /// <summary>
        /// 将当前全部活动卡牌视图回收到对象池并清空实例映射。
        /// </summary>
        private void ClearCellViews()
        {
            foreach (KeyValuePair<int, MahjongCell> pair in cellViews)
            {
                RecycleCellView(pair.Value);
            }

            cellViews.Clear();
        }

        /// <summary>
        /// 将纯逻辑网格坐标按层级奇偶的半格错位规则换算为牌面 UGUI 局部坐标。
        /// </summary>
        private static Vector2 GetBoardPosition(MahjongCardModel card, MahjongLevelDefinition levelDefinition)
        {
            float centerColumn = card.CoordY * 0.5f;
            float centerRow = card.CoordX * 0.5f;
            float maxColumn = levelDefinition.gridColumnCount - 1;
            float maxRow = levelDefinition.gridRowCount - 1;
            float layerVisualOffset = card.Layer * MahjongViewConfig.LayerVisualOffsetX;
            float layerVisualOffsetY = card.Layer * MahjongViewConfig.LayerVisualOffsetY;
            float x = (centerColumn - maxColumn * 0.5f) * MahjongViewConfig.BoardCellWidth - layerVisualOffset;
            float y = (centerRow - maxRow * 0.5f) * MahjongViewConfig.BoardCellHeight + layerVisualOffsetY;
            return new Vector2(x, y);
        }

        /// <summary>
        /// 按层级与牌面位置换算卡牌画布排序层级：层越高越靠上，同层越靠屏幕下方越靠前，同排越靠右越靠前。
        /// </summary>
        private static int GetSortingOrder(MahjongCardModel card, MahjongLevelDefinition levelDefinition)
        {
            int maximumCoordX = levelDefinition.gridRowCount * MahjongLayoutGeometry.HalfGridUnitsPerCell
                                - MahjongLayoutGeometry.HalfGridUnitsPerCell;
            return GetLayerSortingOrderStart(card.Layer)
                   + 1
                   + (maximumCoordX - card.CoordX) * MahjongViewConfig.SortingOrderRowStep
                   + card.CoordY;
        }

        /// <summary>
        /// 获取指定层的固定起始排序层级，该层影子使用此层级，牌面从下一级开始。
        /// </summary>
        private static int GetLayerSortingOrderStart(int layer)
        {
            return MahjongViewConfig.SortingOrderBase
                   + layer * MahjongViewConfig.SortingOrderLayerStep;
        }


    }
}
