using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace MahjongGame.View
{
    internal sealed class MahjongReferenceBoardEmoji : MonoBehaviour
    {
        private static readonly string[] StyleFolders =
        {
            "BoardEmoji_KissHeart", "BoardEmoji_DoubleThumbs", "DaCall",
            "BoardEmoji_StarEyes", "BoardEmoji_Cheer", "BoardEmoji_Cool"
        };

        private readonly Sprite[][] framesByStyle = new Sprite[StyleFolders.Length][];
        private RectTransform layer;
        private RectTransform viewport;
        private RectTransform view;
        private CanvasGroup opacity;
        private Image spriteImage;
        private Coroutine playback;

        public bool IsPlaying => playback != null;

        public void Initialize(RectTransform effectsLayer, RectTransform screen)
        {
            layer = effectsLayer;
            viewport = screen;
        }

        public void Play(int style, Vector3 boardWorldPosition)
        {
            int index = style % StyleFolders.Length;
            Sprite[] frames = framesByStyle[index];
            if (frames == null)
            {
                frames = Resources.LoadAll<Sprite>("Mahjong/ReferenceEmoji/" + StyleFolders[index]);
                Array.Sort(frames, (left, right) => string.CompareOrdinal(left.name, right.name));
                framesByStyle[index] = frames;
            }
            if (frames.Length == 0)
                return;

            Hide();
            EnsureView();
            Vector3 screenPosition = viewport.InverseTransformPoint(boardWorldPosition);
            screenPosition.x = Mathf.Clamp(screenPosition.x, -420f, 420f);
            screenPosition.y = Mathf.Clamp(screenPosition.y, -560f, 440f);
            Vector3 localPosition = layer.InverseTransformPoint(viewport.TransformPoint(screenPosition));
            view.SetAsLastSibling();
            view.gameObject.SetActive(true);
            playback = StartCoroutine(Animate(frames, localPosition));
        }

        public void Hide()
        {
            if (playback != null)
            {
                StopCoroutine(playback);
                playback = null;
            }
            if (view != null)
                view.gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            Hide();
        }

        private void EnsureView()
        {
            if (view != null)
                return;

            var root = new GameObject("Board Emoji", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            root.layer = layer.gameObject.layer;
            view = (RectTransform)root.transform;
            view.SetParent(layer, false);
            view.anchorMin = view.anchorMax = new Vector2(0.5f, 0.5f);
            view.sizeDelta = new Vector2(168f, 168f);
            opacity = root.GetComponent<CanvasGroup>();
            opacity.interactable = false;
            opacity.blocksRaycasts = false;
            spriteImage = root.GetComponent<Image>();
            spriteImage.preserveAspect = true;
            spriteImage.raycastTarget = false;
        }

        private IEnumerator Animate(Sprite[] frames, Vector2 position)
        {
            view.anchoredPosition = position;
            spriteImage.sprite = frames[0];
            opacity.alpha = 0f;
            float elapsed = 0f;
            while (elapsed < 1.48f)
            {
                elapsed += Time.unscaledDeltaTime;
                spriteImage.sprite = frames[Mathf.FloorToInt(elapsed * 12.5f) % frames.Length];

                if (elapsed < 0.20f)
                {
                    float progress = elapsed / 0.20f;
                    float scale = progress < 0.60f
                        ? Mathf.Lerp(0.22f, 1.18f, progress / 0.60f)
                        : Mathf.Lerp(1.18f, 1f, (progress - 0.60f) / 0.40f);
                    view.localScale = Vector3.one * scale;
                    opacity.alpha = Mathf.Clamp01(progress * 3.5f);
                }
                else if (elapsed < 1.22f)
                {
                    float hold = elapsed - 0.20f;
                    view.localScale = Vector3.one * (1f + 0.035f * Mathf.Sin(hold * 6.5f));
                    view.anchoredPosition = position + Vector2.up * (Mathf.Sin(hold * 4.8f) * 4f);
                    opacity.alpha = 1f;
                }
                else
                {
                    float progress = Mathf.Clamp01((elapsed - 1.22f) / 0.26f);
                    opacity.alpha = 1f - progress;
                    view.anchoredPosition = position + Vector2.up * (18f * progress);
                    view.localScale = Vector3.one * Mathf.Lerp(1f, 0.84f, progress);
                }
                yield return null;
            }

            view.gameObject.SetActive(false);
            playback = null;
        }
    }
}
