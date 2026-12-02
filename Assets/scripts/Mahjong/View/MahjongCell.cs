using DG.Tweening;
using MahjongGame.Model;
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MahjongGame.View
{
    /// <summary>
    /// 麻将卡牌可切换的背景样式。
    /// </summary>
    public enum MahjongCellBackgroundStyle
    {
        Default,
        Green,
        Yellow,
        Red
    }

    /// <summary>
    /// 单张麻将卡牌的 UGUI 交互视图。
    /// </summary>
    public sealed class MahjongCell : MonoBehaviour, IPointerClickHandler
    {
        private static readonly Color HintBackgroundTint = new Color(0.8f, 1f, 0.8f, 1f);

        public Sprite specialIcon;
        public AudioSource audioSource;
        [SerializeField] private Image backgroundImage; // 卡牌背景图片
        [SerializeField] private Material hintBackgroundMaterial; // 提示期间沿背景轮廓流光的材质
        [SerializeField] private Sprite defaultBackgroundSprite; // 默认卡牌背景图片
        [SerializeField] private Sprite greenBackgroundSprite; // 绿色卡牌背景图片
        [SerializeField] private Sprite yellowBackgroundSprite; // 黄色卡牌背景图片
        [SerializeField] private Sprite redBackgroundSprite; // 红色卡牌背景图片
        [SerializeField] private Image iconImage; // 卡牌类型图标
        [SerializeField] private Text typeText; // 缺少图标时显示的卡牌类型数字文本
        [SerializeField] private CanvasGroup canvasGroup; // 卡牌透明度与交互控制
        [SerializeField] private GameObject BlockedMaskObj; // 被阻挡的牌的mask遮罩

        public Canvas yingziCanvas;
        public GameObject hintEffect; // 提示特效节点
        public GameObject specialMahjongEffect;
        public GameObject selectionEffect; // 选中特效节点
        private RectTransform rectTransform; // 当前卡牌矩形变换
        private Canvas cellCanvas; // 当前卡牌独立排序画布
        private Action<MahjongCell> selectRequested; // 卡牌选择事件
        private bool isPointerEnabled; // 当前是否允许接收点击与射线
        private bool blockedVisual;
        private Tween unlockTween;
        private Color baseBackgroundColor;
        private Material baseBackgroundMaterial;

        public int InstanceId { get; private set; } // 卡牌唯一实例ID
        public int TypeId { get; private set; } // 卡牌类型ID
        public bool IsSpecial { get; private set; } // 当前是否为特殊麻将
        public RectTransform RectTransform => rectTransform; // 卡牌矩形变换只读引用

        /// <summary>
        /// 缓存当前卡牌的矩形变换引用。
        /// </summary>
        private void Awake()
        {
            rectTransform = (RectTransform)transform;
            cellCanvas = GetComponent<Canvas>();
            baseBackgroundColor = backgroundImage.color;
            baseBackgroundMaterial = backgroundImage.material;
        }

        /// <summary>
        /// 初始化卡牌视图。调用前必须提供有效数据、拖拽区域、卡槽区域与选择回调。
        /// </summary>
        public void Initialize(
            MahjongCardModel card,
            Sprite displaySprite,
            Color fallbackColor,
            Action<MahjongCell> selectRequested)
        {
            if (card == null)
            {
                throw new ArgumentNullException(nameof(card));
            }

            this.selectRequested = selectRequested ?? throw new ArgumentNullException(nameof(selectRequested));
            InstanceId = card.InstanceId;
            TypeId = card.TypeId;
            transform.localScale = Vector3.one;
            canvasGroup.alpha = MahjongViewConfig.NormalAlpha;
            SetBackgroundStyle(MahjongCellBackgroundStyle.Default);
            bool hasDisplaySprite = displaySprite != null;
            baseBackgroundColor = hasDisplaySprite ? Color.white : fallbackColor;
            iconImage.sprite = displaySprite;
            iconImage.SetNativeSize();
            iconImage.gameObject.SetActive(hasDisplaySprite);
            typeText.gameObject.SetActive(!hasDisplaySprite);
            typeText.text = TypeId.ToString();
            name = hasDisplaySprite ? iconImage.sprite.name : TypeId.ToString();
            SetInteractable(true);
            BlockedMaskObj.SetActive(false);
            SetHintEffectActive(false);
            SetSelectionEffectActive(false);
        }

        /// <summary>
        /// 更新卡牌显示的类型图标和颜色。调用前必须已完成 Initialize。
        /// </summary>
        public void RefreshVisual(Sprite displaySprite, Color fallbackColor)
        {
            if (IsSpecial)
            {
                displaySprite = specialIcon;
            }

            bool hasDisplaySprite = displaySprite != null;
            baseBackgroundColor = hasDisplaySprite ? Color.white : fallbackColor;
            ApplyBackgroundTint();
            iconImage.sprite = displaySprite;
            iconImage.gameObject.SetActive(hasDisplaySprite);
            typeText.gameObject.SetActive(!hasDisplaySprite);
            typeText.text = TypeId.ToString();
            name = hasDisplaySprite ? iconImage.sprite.name : TypeId.ToString();
        }

        /// <summary>
        /// 设置特殊麻将状态，同步特殊图标与特效显示。调用前必须已完成 Initialize。
        /// </summary>
        public void SetSpecial(bool special)
        {
            IsSpecial = special;
            specialMahjongEffect.SetActive(special);
            if (special)
            {
                RefreshVisual(specialIcon, Color.white);
            }
        }

        /// <summary>
        /// 在当前牌底显示提示流光和绿色叠加，关闭时恢复普通显示。
        /// </summary>
        public void SetHintEffectActive(bool active)
        {
            backgroundImage.material = active ? hintBackgroundMaterial : baseBackgroundMaterial;
            hintEffect.SetActive(active);
            ApplyBackgroundTint();
        }

        private void ApplyBackgroundTint()
        {
            backgroundImage.color = hintEffect.activeSelf
                ? baseBackgroundColor * HintBackgroundTint
                : baseBackgroundColor;
        }

        /// <summary>
        /// 设置选中特效节点是否显示。
        /// </summary>
        public void SetSelectionEffectActive(bool active)
        {
            selectionEffect.SetActive(active);
        }

        /// <summary>
        /// 切换卡牌背景样式。调用前必须由预制体配置对应背景图片。
        /// </summary>
        public void SetBackgroundStyle(MahjongCellBackgroundStyle style)
        {
            switch (style)
            {
                case MahjongCellBackgroundStyle.Green:
                    backgroundImage.sprite = greenBackgroundSprite;
                    break;
                case MahjongCellBackgroundStyle.Yellow:
                    backgroundImage.sprite = yellowBackgroundSprite;
                    break;
                case MahjongCellBackgroundStyle.Red:
                    backgroundImage.sprite = redBackgroundSprite;
                    break;
                default:
                    backgroundImage.sprite = defaultBackgroundSprite;
                    break;
            }
        }

        /// <summary>
        /// 记录卡牌牌面位置。调用前必须先完成 Initialize。
        /// </summary>
        public void SetBoardPosition(Vector2 position)
        {
            rectTransform.anchoredPosition = position;
        }

        /// <summary>
        /// 设置卡牌所在画布的排序层级。调用前必须先完成 Awake。
        /// </summary>
        public void SetSortingOrder(int sortingOrder)
        {
            cellCanvas.sortingOrder = sortingOrder;
        }

        /// <summary>
        /// 设置卡牌影子的排序层级，使其位于所在层全部卡牌之下。
        /// </summary>
        public void SetShadowSortingOrder(int sortingOrder)
        {
            yingziCanvas.sortingOrder = sortingOrder;
        }

        /// <summary>
        /// 重置并回收卡牌视图。调用前必须确保该卡牌已从活动视图映射中移除。
        /// </summary>
        public void ResetForPool(Transform poolParent)
        {
            if (poolParent == null)
            {
                throw new ArgumentNullException(nameof(poolParent));
            }

            DOTween.Kill(this);
            transform.SetParent(poolParent, false);
            transform.localScale = Vector3.one;
            rectTransform.anchoredPosition = Vector2.zero;
            canvasGroup.alpha = MahjongViewConfig.NormalAlpha;
            canvasGroup.blocksRaycasts = false;
            InstanceId = 0;
            TypeId = 0;
            selectRequested = null;
            isPointerEnabled = false;
            blockedVisual = false;
            gameObject.SetActive(false);
            BlockedMaskObj.SetActive(false);
            SetSpecial(false);
            SetHintEffectActive(false);
            SetSelectionEffectActive(false);
        }

        /// <summary>
        /// 设置卡牌是否允许点击和拖拽，并同步射线检测状态。
        /// </summary>
        public void SetInteractable(bool interactable)
        {
            isPointerEnabled = interactable;
            canvasGroup.blocksRaycasts = interactable;
        }

        /// <summary>
        /// 设置卡牌被阻挡时的显示状态。调用前必须保证卡牌仍在牌面上。
        /// </summary>
        public void SetBlocked(bool blocked, bool interactable, bool animateUnlock = false)
        {
            bool justUnlocked = blockedVisual && !blocked;
            blockedVisual = blocked;
            SetInteractable(interactable);
            if (blocked || !interactable)
                unlockTween?.Kill();

            if (justUnlocked && animateUnlock && interactable)
            {
                PlayUnlockPop();
                return;
            }

            if (unlockTween == null)
                ApplyBlockedVisual();
        }

        private void PlayUnlockPop()
        {
            Vector3 restScale = rectTransform.localScale;
            Graphic mask = BlockedMaskObj.GetComponent<Graphic>();
            Color maskColor = mask != null ? mask.color : Color.white;
            float dimmedAlpha = canvasGroup.alpha;
            unlockTween = DOVirtual.Float(0f, 1f, 0.22f, progress =>
            {
                canvasGroup.alpha = Mathf.Lerp(dimmedAlpha, MahjongViewConfig.NormalAlpha, progress);
                rectTransform.localScale = restScale * (1f + 0.045f * Mathf.Sin(progress * Mathf.PI));
                if (mask != null)
                    mask.color = new Color(maskColor.r, maskColor.g, maskColor.b, maskColor.a * (1f - progress));
            }).SetEase(Ease.Linear).SetUpdate(true).SetTarget(this).OnKill(() =>
            {
                unlockTween = null;
                rectTransform.localScale = restScale;
                if (mask != null)
                    mask.color = maskColor;
                ApplyBlockedVisual();
            });
        }

        private void ApplyBlockedVisual()
        {
            BlockedMaskObj.SetActive(blockedVisual);
            canvasGroup.alpha = blockedVisual ? MahjongViewConfig.BlockedAlpha : MahjongViewConfig.NormalAlpha;
        }

        /// <summary>
        /// 播放非法操作抖动并返回原位。调用前必须保证卡牌未进入卡槽。
        /// </summary>
        public Sequence AnimateRejected()
        {
            AudioManager.Instance?.PlayMahjongTileLocked();
            DOTween.Kill(this);

            Vector2 origin = rectTransform.anchoredPosition;
            Quaternion rotation = rectTransform.localRotation;
            Color originalTint = backgroundImage.color;
            return DOTween.Sequence()
                .Append(DOVirtual.Float(0f, 1f, 0.28f, progress =>
                {
                    float wave = Mathf.Sin(progress * Mathf.PI * 5f) * (1f - progress);
                    rectTransform.anchoredPosition = origin + new Vector2(wave * 7f, -Mathf.Abs(wave) * 4f);
                    rectTransform.localRotation = rotation * Quaternion.Euler(0f, 0f, -wave * 2.8f);
                    backgroundImage.color = Color.Lerp(originalTint * new Color(0.75f, 0.75f, 0.75f), originalTint, progress);
                }).SetEase(Ease.Linear))
                .SetUpdate(true)
                .SetTarget(this)
                .OnKill(() =>
                {
                    rectTransform.anchoredPosition = origin;
                    rectTransform.localRotation = rotation;
                    backgroundImage.color = originalTint;
                });
        }

        /// <summary>
        /// 从当前牌面位置移动至中转点，再按指定时序执行两次碰撞。
        /// </summary>
        public Tween AnimateToEliminationPoint(
            Transform parent,
            Vector2 transitPosition,
            Vector2 firstCollisionPosition,
            Vector2 reboundPosition,
            Vector2 secondCollisionPosition)
        {
            transform.SetParent(parent, true);
            canvasGroup.alpha = MahjongViewConfig.NormalAlpha;
            return DOTween.Sequence()
                .Append(rectTransform.DOAnchorPos(transitPosition, MahjongViewConfig.MoveToTransitDuration)
                    .SetEase(Ease.OutQuad))
                .Append(rectTransform.DOAnchorPos(firstCollisionPosition, MahjongViewConfig.MoveToCenterDuration).OnComplete(() =>
                {
                    AudioManager.Instance.PlayMahjongCellMusic("cardyes");
                })
                    .SetEase(Ease.InQuad))
                .Append(rectTransform.DOAnchorPos(reboundPosition, MahjongViewConfig.ReboundDuration)
                    .SetEase(Ease.OutQuad))
                .Append(rectTransform.DOAnchorPos(secondCollisionPosition, MahjongViewConfig.SecondCollisionDuration).OnComplete(() =>
                {
                    //AudioManager.Instance.PlayMahjongCellMusic("cardyes");
                })
                    .SetEase(Ease.InQuad))
                .SetTarget(this);
        }

        /// <summary>
        /// 从牌堆对应的一侧滑到牌面位置。调用前必须已完成 Initialize。
        /// </summary>
        public Tween AnimateEntrance(float horizontalOffset, float speed)
        {
            DOTween.Kill(this);
            float targetX = rectTransform.anchoredPosition.x;
            rectTransform.anchoredPosition += Vector2.right * horizontalOffset;
            return rectTransform.DOAnchorPosX(targetX, Mathf.Abs(horizontalOffset) / speed)
                .SetEase(Ease.OutCubic)
                .SetTarget(this);
        }

        /// <summary>
        /// 播放卡牌消除动画。调用前必须由业务结果确认卡牌已经消除。
        /// </summary>
        public Tween AnimateEliminated(Action eliminationCompleted)
        {
            //AudioManager.Instance.PlayMahjongCellMusic2("xiaochu");
            SetInteractable(false);
            return transform.DOScale(Vector3.zero, MahjongViewConfig.EliminateDuration)
                .OnComplete(() => eliminationCompleted?.Invoke())
                .SetEase(Ease.InBack)
                .SetTarget(this);
        }

        /// <summary>
        /// 处理左键点击并派发选择事件。
        /// </summary>
        public void OnPointerClick(PointerEventData eventData)
        {
            if (!isPointerEnabled || eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            if (SettingPanel.IsVibrateEnabled)
            {
                VibrationManager.Vibrate();
            }

            selectRequested(this);
        }

        /// <summary>
        /// 销毁卡牌视图时停止以该视图为目标的补间动画。
        /// </summary>
        private void OnDestroy()
        {
            DOTween.Kill(this);
        }
    }

    /// <summary>
    /// 麻将 UGUI 视图层的静态表现配置。
    /// </summary>
    public static class MahjongViewConfig
    {
        public const int InitialHealth = 3; // 每关初始生命数
        public const float NormalAlpha = 1f; // 可操作卡牌透明度
        public const float BlockedAlpha = 1f; // 被阻挡卡牌透明度
        public const float TransitOffsetX = 300f; // 中转点相对碰撞中心的横向距离
        public const float CollisionHalfDistance = 105f; // 两张完整卡牌刚好触碰时中心到碰撞点的横向距离
        public const float ReboundOffsetX = 60f; // 首次碰撞后的横向回弹距离
        public const float MoveToTransitDuration = 0.22f; // 卡牌移动至中转点的动画时长
        public const float MoveToCenterDuration = 0.16f; // 卡牌首次碰撞的动画时长
        public const float ReboundDuration = 0.1f; // 卡牌首次碰撞后的回弹时长
        public const float SecondCollisionDuration = 0.12f; // 卡牌第二次碰撞的动画时长
        public const float EliminateDuration = 0.2f; // 卡牌消除动画时长
        public const float EntranceMinSpeed = 0.95f; // 入场最小平均速度，单位为屏宽/秒
        public const float EntranceMaxSpeed = 1.70f; // 入场最大平均速度，单位为屏宽/秒
        public const float EliminationEffectDuration = 2f; // 消除粒子完整播放及回收时长
        public const float HealthFadeDuration = 0.25f; // 扣除生命时的淡出时长
        public const float BoardCellWidth = 196f; // 牌面完整网格横向间距
        public const float BoardCellHeight = 243f; // 牌面完整网格纵向间距
        public const float LayerVisualOffsetX = 19f; // 每升一层额外增加的向左X轴视觉偏移
        public const float LayerVisualOffsetY = 25f;
        public const int SortingOrderBase = 120;
        public const int SortingOrderLayerStep = 256;
        public const int SortingOrderRowStep = 16;
        public const int SortingOrderEliminating = 2190;
    }
}
