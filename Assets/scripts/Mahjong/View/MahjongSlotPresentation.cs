using System;
using System.Collections.Generic;
using System.Globalization;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace MahjongGame.View
{
    public sealed class MahjongSlotPresentation : MonoBehaviour
    {
        private const int ComboVisualThreshold = 3;
        private const float EdgeVerticalOverscan = 300f;
        private static readonly Color32 ComboScoreGold = new Color32(255, 224, 58, 255);
        private static readonly Color32 NormalScoreOutline = new Color32(18, 64, 30, 255);
        private static readonly Color32 WarmOutline = new Color32(132, 52, 6, 255);
        private static readonly string[] MilestonePraise =
        {
            "Good!", "Great!", "Excellent!", "Amazing!", "Unbelievable!", "Brilliant!", "Legendary!"
        };

        [SerializeField] private Image[] socketEdges;
        [SerializeField] private RectTransform foreground;
        [SerializeField] private RectTransform effects;
        [SerializeField] private MahjongComboEdgeGlow lateRoundEdges;
        [SerializeField] private Image multiplierStar;
        [SerializeField] private Image tray;
        [SerializeField] private Image multiplierBack;
        [SerializeField] private Image multiplierFill;
        [SerializeField] private Text scoreLabel;
        [SerializeField] private Outline scoreOutline;
        [SerializeField] private Text multiplierLabel;
        [SerializeField] private Text multiplierProgress;
        [SerializeField] private CanvasGroup comboBadge;
        [SerializeField] private Image comboBadgeWord;
        [SerializeField] private Image comboBadgeHalo;
        [SerializeField] private RectTransform comboBadgeDigits;
        [SerializeField] private Sprite comboWordYellow;
        [SerializeField] private Sprite comboWordGold;
        [SerializeField] private Sprite[] comboDigitSprites; // 0–9 in each of yellow, green, gold and red.
        [SerializeField] private Texture comboSpark;

        private readonly List<Image> comboDigitImages = new List<Image>(3);
        private Canvas screenCanvas;
        private Rect edgeBounds;
        private MahjongReferenceSlotEffects referenceEffects;
        private MahjongReferenceBoardEmoji boardEmoji;
        private Sprite flightRimSprite;
        private Color normalScoreColor;
        private int normalScoreFontSize;
        private Vector3 scoreRestScale;
        private Vector2 comboRestPosition;
        private Vector3 comboRestScale;
        private Tween scoreTween;
        private Tween multiplierTween;
        private Tween comboTween;
        private Tween scoreAccentsTween;
        private bool scoreComboActive;
        private Image scoreBacklight;
        private int displayedScore;
        private float currentMultiplier = 1f;

        public float TrayWidth => TraySize.x;

        private Vector2 TraySize => tray.rectTransform.rect.size;
        private Vector3 TrayWorld => tray.rectTransform.TransformPoint(tray.rectTransform.rect.center);
        private Vector3 TrayBottomWorld => tray.rectTransform.TransformPoint(new Vector2(tray.rectTransform.rect.center.x, tray.rectTransform.rect.yMin));
        public bool HasActiveBoardEmoji => boardEmoji != null && boardEmoji.IsPlaying;

        private void Awake()
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            screenCanvas = canvas != null ? canvas.rootCanvas : null;
            normalScoreColor = scoreLabel.color;
            normalScoreFontSize = scoreLabel.fontSize;
            scoreRestScale = scoreLabel.rectTransform.localScale;
            var badge = (RectTransform)comboBadge.transform;
            comboRestPosition = badge.anchoredPosition;
            comboRestScale = badge.localScale;
            referenceEffects = gameObject.AddComponent<MahjongReferenceSlotEffects>();
            referenceEffects.Initialize(foreground, scoreLabel.font);
            boardEmoji = gameObject.AddComponent<MahjongReferenceBoardEmoji>();
            boardEmoji.Initialize(foreground, screenCanvas != null ? (RectTransform)screenCanvas.transform : foreground);
            flightRimSprite = Resources.Load<Sprite>("Mahjong/ReferenceParticles/Tex_obj_058_210x264");
        }

        public Vector3 GetSlotCenter(int index)
        {
            RectTransform socket = socketEdges[index].rectTransform;
            return socket.TransformPoint(socket.rect.center);
        }

        public void PlayBoardEmoji(int style, Vector3 worldPosition)
        {
            boardEmoji.Play(style, worldPosition);
        }
        public Tween Fly(MahjongCell cell, Vector3 targetWorld, float targetScale, bool matching = false)
        {
            RectTransform tile = cell.RectTransform;
            Vector3 startWorld = tile.position;
            Vector3 startScale = tile.localScale;
            Vector3 endScale = Vector3.one * targetScale;
            Image rim = null;
            if (!matching && flightRimSprite != null)
            {
                RectTransform background = tile.Find("Background") as RectTransform;
                Vector2 size = background != null ? background.rect.size : tile.rect.size;
                RectTransform rimRect = CreateRect("Flight Rim", tile);
                SetRect(rimRect, Vector2.zero, size + new Vector2(36f, 44f));
                rim = rimRect.gameObject.AddComponent<Image>();
                rim.sprite = flightRimSprite;
                rim.material = comboBadgeHalo.material;
                rim.color = new Color(1f, 0.88f, 0.24f, 0.92f);
                rim.raycastTarget = false;
            }
            return DOVirtual.Float(0f, 1f, matching ? 0.16f : 0.17f, progress =>
                {
                    float ease = 1f - Mathf.Pow(1f - progress, 3f);
                    float lift = matching ? 0f : Mathf.Sin(progress * Mathf.PI) * 32f * tile.lossyScale.y;
                    tile.position = Vector3.LerpUnclamped(startWorld, targetWorld, ease) + Vector3.up * lift;
                    tile.localScale = Vector3.LerpUnclamped(startScale, endScale, ease);
                })
                .SetEase(Ease.Linear)
                .SetUpdate(true)
                .SetTarget(cell)
                .OnKill(() => DestroyShape(rim));
        }

        public Tween Slide(MahjongCell cell, Vector3 targetWorld, float targetScale)
        {
            RectTransform tile = cell.RectTransform;
            tile.localScale = Vector3.one * targetScale;
            return tile.DOMove(targetWorld, 0.12f).SetEase(Ease.OutQuad).SetUpdate(true).SetTarget(cell);
        }
        public Sequence Crush(MahjongCell first, MahjongCell second, Action<Vector3> onImpact)
        {
            RectTransform firstTile = first.RectTransform;
            RectTransform secondTile = second.RectTransform;
            Vector3 center = (firstTile.position + secondTile.position) * 0.5f;
            Vector3 squash = new Vector3(0.76f, 1.16f, 1f);
            Sequence animation = DOTween.Sequence().SetUpdate(true);
            animation.Join(firstTile.DOMove(Vector3.Lerp(firstTile.position, center, 0.72f), 0.075f).SetEase(Ease.Linear));
            animation.Join(secondTile.DOMove(Vector3.Lerp(secondTile.position, center, 0.72f), 0.075f).SetEase(Ease.Linear));
            animation.Join(firstTile.DOScale(Vector3.Scale(firstTile.localScale, squash), 0.075f).SetEase(Ease.Linear));
            animation.Join(secondTile.DOScale(Vector3.Scale(secondTile.localScale, squash), 0.075f).SetEase(Ease.Linear));
            animation.AppendCallback(() => onImpact?.Invoke(center));
            animation.Append(first.GetComponent<CanvasGroup>().DOFade(0f, 0.06f));
            animation.Join(second.GetComponent<CanvasGroup>().DOFade(0f, 0.06f));
            return animation;
        }

        public void FlashSlot(int index)
        {
            referenceEffects.PlaySlotTargetGreenFlash(GetSlotCenter(index));
        }

        public void PlayImpact(Vector3 firstWorld, Vector3 secondWorld, int combo)
        {
            referenceEffects.PlayCollision(firstWorld, secondWorld, combo);
        }

        public void ShowLocked(string message, Vector3 worldPosition, float halfWidthWorld)
        {
            referenceEffects.PlayLockBlockedBadges(worldPosition, halfWidthWorld);
            ShowTrayReminder(message);
        }

        public void ShowTrayReminder(string message)
        {
            if (!string.IsNullOrEmpty(message))
                referenceEffects.PlayHintWord(message, true, TrayBottomWorld);
        }
        public void ShowPairScore(Vector3 impactWorld, int scoreGain, int totalScore, int combo, int currentCombo,
            IReadOnlyList<Vector3> bonusWorldPositions = null, int bonusPerPosition = 0)
        {
            bool showScore = scoreLabel.gameObject.activeSelf;
            if (showScore)
                referenceEffects.PlaySlotScorePop(impactWorld, scoreGain, combo, bonusPerPosition, bonusWorldPositions);

            SetCombo(combo, currentCombo);
            if (!showScore)
                return;

            scoreTween?.Kill();
            var scoreRect = scoreLabel.rectTransform;
            scoreRect.localScale = scoreRestScale;
            float peak = currentCombo >= ComboVisualThreshold ? 1.26f : 1.18f;
            scoreTween = DOTween.Sequence().SetTarget(this).SetUpdate(true)
                .Append(DOTween.To(() => displayedScore, value =>
                {
                    displayedScore = value;
                    scoreLabel.text = value.ToString();
                }, totalScore, 0.24f).SetEase(Ease.Linear))
                .Append(scoreRect.DOScale(scoreRestScale * peak, 0.108f).SetEase(Ease.OutQuad))
                .Append(scoreRect.DOScale(scoreRestScale, 0.072f).SetEase(Ease.Linear));
        }

        public void SetCombo(int combo)
        {
            SetCombo(combo, combo);
        }

        private void SetCombo(int combo, int currentCombo)
        {
            bool active = combo >= ComboVisualThreshold;
            bool goldScore = scoreLabel.gameObject.activeSelf && currentCombo >= ComboVisualThreshold;
            if (scoreComboActive != goldScore)
                SetScoreComboStyle(goldScore);

            comboTween?.Kill();
            if (!active)
            {
                HideComboBadge();
                return;
            }

            int digitTier = combo >= 15 ? 3 : combo >= 10 ? 2 : combo >= 5 ? 1 : 0;
            LayoutComboBadge(combo, digitTier);
            RectTransform badge = (RectTransform)comboBadge.transform;
            badge.localScale = comboRestScale * 0.32f;
            comboBadgeDigits.localScale = Vector3.one * 0.45f;
            badge.anchoredPosition = comboRestPosition;
            comboBadge.alpha = 0f;
            comboBadge.gameObject.SetActive(true);
            PlayComboBadgeSparks(digitTier);
            comboTween = DOTween.Sequence().SetTarget(this).SetUpdate(true)
                .Append(DOVirtual.Float(0f, 1f, 0.22f, progress =>
                {
                    badge.localScale = comboRestScale * (progress < 0.58f
                        ? Mathf.Lerp(0.32f, 1.24f, progress / 0.58f)
                        : Mathf.Lerp(1.24f, 1f, (progress - 0.58f) / 0.42f));
                    comboBadgeDigits.localScale = Vector3.one * (progress < 0.55f
                        ? Mathf.Lerp(0.45f, 1.38f, progress / 0.55f)
                        : Mathf.Lerp(1.38f, 1f, (progress - 0.55f) / 0.45f));
                    comboBadge.alpha = Mathf.Clamp01(progress * 3f);
                }).SetEase(Ease.Linear))
                .Append(DOVirtual.Float(0f, 2.2f, 2.2f, elapsed =>
                    badge.localScale = comboRestScale * (1f + Mathf.Sin(elapsed * 5.5f) * (0.03f + digitTier * 0.01f)))
                    .SetEase(Ease.Linear))
                .Append(DOVirtual.Float(0f, 1f, 0.30f, progress =>
                {
                    badge.anchoredPosition = comboRestPosition + Vector2.up * (18f * progress);
                    comboBadge.alpha = 1f - progress;
                }).SetEase(Ease.Linear))
                .OnComplete(HideComboBadge);

            referenceEffects.PlayTrayMatchCyanRim(tray, combo >= 5);
        }

        private void LayoutComboBadge(int combo, int digitTier)
        {
            string digits = combo.ToString(CultureInfo.InvariantCulture);
            float wordWidth = combo >= 10 ? 230f : 216f;
            float wordHeight = combo >= 10 ? 92f : 86f;
            const float digitWidth = 74f;
            const float digitHeight = 102f;
            const float digitStep = 64f;
            const float wordGap = 10f;
            float digitsWidth = digitWidth + (digits.Length - 1) * digitStep;
            float start = -(wordWidth + wordGap + digitsWidth) * 0.5f;

            comboBadgeWord.sprite = combo >= 10 ? comboWordGold : comboWordYellow;
            SetRect(comboBadgeWord.rectTransform, new Vector2(start + wordWidth * 0.5f, -4f),
                new Vector2(wordWidth, wordHeight));
            SetRect(comboBadgeDigits, new Vector2(start + wordWidth + wordGap + digitsWidth * 0.5f, 4f),
                new Vector2(digitsWidth, digitHeight));

            while (comboDigitImages.Count < digits.Length)
            {
                Image image = CreateRect("Combo Digit", comboBadgeDigits).gameObject.AddComponent<Image>();
                image.preserveAspect = true;
                image.raycastTarget = false;
                comboDigitImages.Add(image);
            }

            for (int i = 0; i < digits.Length; i++)
            {
                Image image = comboDigitImages[i];
                image.sprite = comboDigitSprites[digitTier * 10 + digits[i] - '0'];
                SetRect(image.rectTransform, new Vector2((digitWidth - digitsWidth) * 0.5f + i * digitStep, 0f),
                    new Vector2(digitWidth, digitHeight));
                image.gameObject.SetActive(true);
            }
            for (int i = digits.Length; i < comboDigitImages.Count; i++)
                comboDigitImages[i].gameObject.SetActive(false);

            comboBadgeHalo.gameObject.SetActive(digitTier > 0);
            comboBadgeHalo.color = digitTier == 3 ? new Color(1f, 0.42f, 0.16f, 0.78f)
                : digitTier == 2 ? new Color(1f, 0.88f, 0.22f, 0.72f)
                : new Color(0.42f, 1f, 0.62f, 0.62f);
        }

        private void PlayComboBadgeSparks(int digitTier)
        {
            const float lifetime = 0.45f;
            const float drag = 2.4f;
            var terminalVelocity = new Vector2(0f, -120f / drag);
            RectTransform badge = (RectTransform)comboBadge.transform;
            Vector3 digitOffset = badge.parent.TransformVector(Vector3.right * (comboBadgeDigits.anchoredPosition.x * comboRestScale.x));
            Vector2 origin = ToLocal(badge.position + digitOffset);
            int count = Mathf.Min(14, 6 + digitTier * 3);
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                Vector2 velocity = new Vector2(Mathf.Cos(angle) * 210f, Mathf.Sin(angle) * 140f);
                Color tint = i % 2 == 0 ? new Color(1f, 0.94f, 0.36f) : new Color(1f, 0.72f, 0.22f);
                RawImage spark = CreateRawImage("Combo Spark", effects);
                spark.texture = comboSpark;
                spark.material = comboBadgeHalo.material;
                spark.color = new Color(tint.r, tint.g, tint.b, 0f);
                SetRect(spark.rectTransform, origin, new Vector2(36f, 36f));
                DOVirtual.Float(0f, lifetime, lifetime, elapsed =>
                {
                    float progress = elapsed / lifetime;
                    float distance = (1f - Mathf.Exp(-drag * elapsed)) / drag;
                    spark.rectTransform.anchoredPosition =
                        origin + (velocity - terminalVelocity) * distance + terminalVelocity * elapsed;
                    spark.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.90f, 0.12f, progress);
                    spark.rectTransform.localEulerAngles = new Vector3(0f, 0f, 220f * elapsed);
                    tint.a = Mathf.Min(Mathf.Clamp01(progress / 0.04f), Mathf.InverseLerp(1f, 0.45f, progress));
                    spark.color = tint;
                }).SetEase(Ease.Linear).SetTarget(this).SetUpdate(true).OnKill(() => DestroyShape(spark));
            }
        }

        private void HideComboBadge()
        {
            comboBadge.gameObject.SetActive(false);
            RectTransform badge = (RectTransform)comboBadge.transform;
            badge.anchoredPosition = comboRestPosition;
            badge.localScale = comboRestScale;
            comboBadgeDigits.localScale = Vector3.one;
        }

        private void SetScoreComboStyle(bool active)
        {
            scoreComboActive = active;
            scoreLabel.color = active ? (Color)ComboScoreGold : normalScoreColor;
            scoreLabel.fontSize = active ? 74 : normalScoreFontSize;
            scoreOutline.effectColor = active ? WarmOutline : NormalScoreOutline;
            SetScoreBacklight(active);
            scoreAccentsTween?.Kill();
            if (!active)
                return;
            scoreAccentsTween = DOTween.Sequence().SetTarget(this).SetUpdate(true)
                .AppendInterval(0.38f)
                .AppendCallback(() => referenceEffects.PlayScoreGoldenLeaves(scoreLabel.transform.position))
                .SetLoops(-1);
        }

        private void SetScoreBacklight(bool visible)
        {
            if (visible && scoreBacklight == null)
            {
                RectTransform score = scoreLabel.rectTransform;
                RectTransform glow = CreateRect("Combo Score Backlight", foreground);
                scoreBacklight = glow.gameObject.AddComponent<Image>();
                scoreBacklight.sprite = comboBadgeHalo.sprite;
                scoreBacklight.material = comboBadgeHalo.material;
                scoreBacklight.color = new Color(1f, 0.88f, 0.28f, 0.62f);
                scoreBacklight.raycastTarget = false;
                SetRect(glow, score.anchoredPosition + Vector2.up * 86f, new Vector2(440f, 140f));
                glow.SetSiblingIndex(score.GetSiblingIndex());
            }

            if (scoreBacklight != null)
                scoreBacklight.gameObject.SetActive(visible);
        }

        public void SetMultiplier(float multiplier, int progress, int target, bool isMax)
        {
            bool increased = multiplier > currentMultiplier + 0.001f;
            currentMultiplier = multiplier;
            if (!multiplierBack.gameObject.activeSelf)
                return;

            multiplierLabel.text = multiplier.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "x";
            multiplierLabel.color = multiplier > 1f ? new Color32(255, 224, 62, 255) : new Color32(255, 246, 178, 255);
            multiplierProgress.text = isMax ? "MAX" : $"{progress}/{target}";
            float ratio = isMax ? 1f : target > 0 ? Mathf.Clamp01((float)progress / target) : 0f;
            float trackWidth = multiplierBack.rectTransform.rect.width;
            multiplierFill.gameObject.SetActive(ratio > 0f);
            RectTransform fill = multiplierFill.rectTransform;
            float filledWidth = ratio > 0.001f ? Mathf.Lerp(26f, trackWidth, ratio) : 0f;
            fill.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, filledWidth);
            fill.anchoredPosition = new Vector2((filledWidth - trackWidth) * 0.5f, fill.anchoredPosition.y);
            multiplierStar.gameObject.SetActive(ratio > 0f && multiplierStar.sprite != null);
            RectTransform star = multiplierStar.rectTransform;
            star.anchoredPosition = new Vector2(filledWidth - trackWidth * 0.5f, star.anchoredPosition.y);
            if (!increased)
                return;

            multiplierTween?.Kill();
            multiplierLabel.rectTransform.localScale = Vector3.one;
            multiplierTween = DOTween.Sequence().SetTarget(this).SetUpdate(true)
                .Append(multiplierLabel.rectTransform.DOScale(1.45f, 0.12f).SetEase(Ease.OutQuad))
                .Append(multiplierLabel.rectTransform.DOScale(1f, 0.18f).SetEase(Ease.InOutSine));
            referenceEffects.PlayMultiplierTierUp(multiplierBack.transform.position, multiplierLabel.transform.position);
        }

        public void PlayPerfectClear(Action onShown = null)
        {
            DOVirtual.DelayedCall(0.36f, () =>
            {
                onShown?.Invoke();
                referenceEffects.PlayPerfectClearBanner(TrayWorld);
            }).SetTarget(this);
        }

        private static string GetMilestonePraise(int combo)
        {
            return combo < 5 || combo % 5 != 0
                ? string.Empty
                : MilestonePraise[Mathf.Min(combo / 5 - 1, MilestonePraise.Length - 1)];
        }

        public void PlayMilestone(int combo)
        {
            string praise = GetMilestonePraise(combo);
            if (praise.Length == 0)
                return;

            referenceEffects.PlayMilestoneBanner(praise, TrayWorld);
            referenceEffects.PlayTrayMatchCyanRim(tray, true);
            referenceEffects.PlayMilestoneConfetti();
        }

        public void ShowContextPraise(string message)
        {
            referenceEffects.PlayHintWord(message, false, TrayWorld, comboBadge.transform);
        }

        public void SetLateRound(bool enabled)
        {
            if (lateRoundEdges == null)
                return;

            if (enabled)
                UpdateEdgeLayout();
            lateRoundEdges.SetLateRound(enabled);
        }

        private void LateUpdate()
        {
            float now = Time.unscaledTime;
            if (lateRoundEdges != null && lateRoundEdges.gameObject.activeSelf)
                UpdateEdgeLayout();

            if (scoreComboActive && scoreBacklight != null)
            {
                Color glowColor = scoreBacklight.color;
                glowColor.a = 0.48f + 0.24f * (0.5f + 0.5f * Mathf.Sin(now * 4.6f));
                scoreBacklight.color = glowColor;
            }

            if (multiplierStar.gameObject.activeInHierarchy)
            {
                float scale = 0.84f + 0.28f * Mathf.Sin(now * 9f);
                multiplierStar.rectTransform.localScale = new Vector3(scale, scale, 1f);
                multiplierStar.rectTransform.localEulerAngles = new Vector3(0f, 0f, now * -110f);
            }
        }

        private void UpdateEdgeLayout()
        {
            Vector2 min;
            Vector2 max;
            if (screenCanvas != null && screenCanvas.renderMode != RenderMode.WorldSpace)
            {
                Rect viewport = screenCanvas.pixelRect;
                Rect safeArea = Screen.safeArea;
                float left = Mathf.Max(safeArea.xMin, viewport.xMin);
                float right = Mathf.Min(safeArea.xMax, viewport.xMax);
                Camera camera = screenCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : screenCanvas.worldCamera;
                if (right > left &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        foreground, new Vector2(left, viewport.yMin), camera, out min) &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        foreground, new Vector2(right, viewport.yMax), camera, out max))
                {
                    ApplyEdgeBounds(min, max);
                    return;
                }
            }

            RectTransform bounds = screenCanvas != null
                ? (RectTransform)screenCanvas.transform
                : (RectTransform)transform.parent.parent;
            min = foreground.InverseTransformPoint(bounds.TransformPoint(bounds.rect.min));
            max = foreground.InverseTransformPoint(bounds.TransformPoint(bounds.rect.max));
            ApplyEdgeBounds(min, max);
        }

        private void ApplyEdgeBounds(Vector2 a, Vector2 b)
        {
            Vector2 min = Vector2.Min(a, b);
            Vector2 max = Vector2.Max(a, b);
            Rect bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            if (edgeBounds == bounds)
                return;

            edgeBounds = bounds;
            SetRect(lateRoundEdges.rectTransform, bounds.center, bounds.size + Vector2.up * (2f * EdgeVerticalOverscan));
        }

        public void Clear()
        {
            DOTween.Kill(this);
            if (effects == null)
                return;

            referenceEffects?.Clear();
            boardEmoji?.Hide();
            SetLateRound(false);
            HideComboBadge();
            scoreLabel.rectTransform.localScale = scoreRestScale;
            if (scoreComboActive)
                SetScoreComboStyle(false);
            for (int i = effects.childCount - 1; i >= 0; i--)
            {
                GameObject effect = effects.GetChild(i).gameObject;
                effect.SetActive(false);
                Destroy(effect);
            }
        }

        public void ResetRound()
        {
            Clear();
            SetRoundLabels();
        }

        private void OnDisable()
        {
            Clear();
        }

        private void SetRoundLabels()
        {
            displayedScore = 0;
            currentMultiplier = 1f;
            scoreLabel.text = "0";
            scoreLabel.color = normalScoreColor;
            multiplierStar.gameObject.SetActive(false);
            multiplierProgress.text = string.Empty;
            multiplierLabel.text = "1.0x";
            multiplierLabel.color = new Color32(255, 246, 178, 255);
            multiplierLabel.rectTransform.localScale = Vector3.one;
            multiplierFill.gameObject.SetActive(false);
            HideComboBadge();
        }

        private Vector2 ToLocal(Vector3 worldPosition)
        {
            return effects.InverseTransformPoint(worldPosition);
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            obj.layer = parent.gameObject.layer;
            var rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        private static void SetRect(RectTransform target, Vector2 position, Vector2 size)
        {
            target.anchoredPosition = position;
            target.sizeDelta = size;
        }

        private static RawImage CreateRawImage(string name, Transform parent)
        {
            RawImage image = CreateRect(name, parent).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            return image;
        }

        private static void DestroyShape(Graphic graphic)
        {
            if (graphic == null)
                return;

            graphic.gameObject.SetActive(false);
            Destroy(graphic.gameObject);
        }
    }

}
