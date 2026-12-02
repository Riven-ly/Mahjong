using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MahjongGame.View
{
    [DisallowMultipleComponent]
    public sealed class MahjongReferenceSlotEffects : MonoBehaviour
    {
        private const string AssetResource = "Mahjong/ReferenceSlotVfx";
        private const int PoolCapacity = 640;
        private const float MilestoneWordOffset = 210f;
        private const float GoldenPraiseOffset = MilestoneWordOffset + 10f;

        private RectTransform vfxLayer;
        private RectTransform canvasRoot;
        private Font scoreFont;
        private MahjongReferenceSlotEffectAssets assets;
        private Coroutine _activePerfectCo;
        private GameObject _activePerfectGo;
        private Coroutine hintWordAnimation;
        private GameObject hintWord;
        private Coroutine milestoneWordAnimation;
        private GameObject milestoneWord;
        private readonly List<GameObject> popups = new List<GameObject>(16);

        private bool CanPlay => isActiveAndEnabled && assets != null && vfxLayer != null;

        public void Initialize(RectTransform effectsLayer, Font font)
        {
            if (effectsLayer == null) throw new System.ArgumentNullException(nameof(effectsLayer));
            if (vfxLayer != null) return;

            Canvas canvas = effectsLayer.GetComponentInParent<Canvas>();
            canvasRoot = canvas != null ? canvas.rootCanvas.transform as RectTransform : effectsLayer;
            scoreFont = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            assets = Resources.Load<MahjongReferenceSlotEffectAssets>(AssetResource);
            if (assets == null)
            {
                Debug.LogError("The reference Mahjong slot effects asset is missing.", this);
                return;
            }

            GameObject layer = new GameObject("Reference Slot VFX", typeof(RectTransform));
            layer.layer = effectsLayer.gameObject.layer;
            vfxLayer = (RectTransform)layer.transform;
            vfxLayer.SetParent(effectsLayer, false);
            vfxLayer.anchorMin = Vector2.zero;
            vfxLayer.anchorMax = Vector2.one;
            vfxLayer.offsetMin = Vector2.zero;
            vfxLayer.offsetMax = Vector2.zero;
        }

        public void Clear()
        {
            StopAllCoroutines();
            _activePerfectCo = null;
            _activePerfectGo = null;
            hintWordAnimation = null;
            hintWord = null;
            milestoneWordAnimation = null;
            milestoneWord = null;
            foreach (GameObject popup in popups)
            {
                if (popup == null) continue;
                popup.SetActive(false);
                Destroy(popup);
            }
            popups.Clear();

            foreach (ParticleItem particle in _particles)
                ReturnImage(particle.img);
            _particles.Clear();
        }

        private void OnDisable()
        {
            Clear();
        }

        private void OnDestroy()
        {
            if (vfxLayer == null) return;
            vfxLayer.gameObject.SetActive(false);
            Destroy(vfxLayer.gameObject);
        }

        private void RemovePopup(GameObject popup)
        {
            popups.Remove(popup);
            if (popup == null) return;
            popup.SetActive(false);
            Destroy(popup);
        }

        private static readonly Color[] MilestoneTierColors =
        {
            new Color(0.18f, 0.96f, 0.74f),
            new Color(0.24f, 0.76f, 1f),
            new Color(1f, 0.84f, 0.18f),
            new Color(0.78f, 0.42f, 1f),
            new Color(1f, 0.48f, 0.72f),
            new Color(0.32f, 1f, 0.92f),
            new Color(1f, 0.68f, 0.18f)
        };

        private struct ParticleItem
        {
            public Image img;
            public RectTransform rt;
            public Vector2 pos;
            public Vector2 vel;
            public float gravity;
            public float drag;
            public float rot;
            public float rotSpeed;
            public Vector2 startScale;
            public Vector2 endScale;
            public float age;
            public float lifetime;
            public Color baseColor;
            public float fadeInFrac;
            public float fadeOutStart;
            public bool scaleEaseOut;
        }

        private readonly List<ParticleItem> _particles = new List<ParticleItem>(PoolCapacity);
        private readonly Stack<Image> _imgPool = new Stack<Image>(PoolCapacity);
        private readonly Stack<Image> trayRimPool = new Stack<Image>(6);

        private Vector2 WorldToVfxLocal(Vector3 worldPos)
        {
            if (vfxLayer == null) return Vector2.zero;
            Vector3 local = vfxLayer.InverseTransformPoint(worldPos);
            return new Vector2(local.x, local.y);
        }

        private Image RentImage(Sprite sp, Vector2 size, bool additive, bool preserveAspect, TrayRimPass rimPass)
        {
            bool fitTrayRim = rimPass != TrayRimPass.None;
            Stack<Image> pool = fitTrayRim ? trayRimPool : _imgPool;
            Image img = null;
            while (pool.Count > 0 && img == null) img = pool.Pop();
            if (img == null)
            {
                GameObject go = new GameObject(fitTrayRim ? "Tray Rim" : "VfxParticle", typeof(RectTransform));
                go.layer = vfxLayer.gameObject.layer;
                go.transform.SetParent(vfxLayer, false);
                img = fitTrayRim ? go.AddComponent<MahjongReferenceTrayRimImage>() : go.AddComponent<Image>();
                img.raycastTarget = false;
            }
            else
            {
                img.gameObject.SetActive(true);
            }
            img.sprite = sp;
            img.type = Image.Type.Simple;
            img.preserveAspect = preserveAspect;
            img.material = additive ? assets.AdditiveMaterial : null;
            if (img is MahjongReferenceTrayRimImage rim)
                rim.SetPass(rimPass);
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
            return img;
        }

        private void ReturnImage(Image img)
        {
            if (img == null) return;
            img.gameObject.SetActive(false);
            img.material = null;
            Stack<Image> pool = img is MahjongReferenceTrayRimImage ? trayRimPool : _imgPool;
            if (pool.Count < PoolCapacity) pool.Push(img);
            else Destroy(img.gameObject);
        }

        private void SpawnParticle(
            Sprite sp, Vector2 localPos, Vector2 size, Color color, bool additive,
            Vector2 vel, float gravity, float drag,
            float rot, float rotSpeed,
            float startScale, float endScale, float lifetime,
            float fadeInFrac = 0.08f, float fadeOutStart = 0.52f, bool scaleEaseOut = true)
        {
            SpawnParticleVec(sp, localPos, size, color, additive, vel, gravity, drag, rot, rotSpeed,
                Vector2.one * startScale, Vector2.one * endScale, lifetime, fadeInFrac, fadeOutStart, scaleEaseOut);
        }

        private void SpawnParticleVec(
            Sprite sp, Vector2 localPos, Vector2 size, Color color, bool additive,
            Vector2 vel, float gravity, float drag,
            float rot, float rotSpeed,
            Vector2 startScale, Vector2 endScale, float lifetime,
            float fadeInFrac = 0.08f, float fadeOutStart = 0.52f, bool scaleEaseOut = true,
            bool preserveAspect = true, TrayRimPass rimPass = TrayRimPass.None, float startDelay = 0f)
        {
            if (sp == null || !CanPlay) return;
            Image img = RentImage(sp, size, additive, preserveAspect, rimPass);
            RectTransform rt = img.rectTransform;
            rt.anchoredPosition = localPos;
            rt.localEulerAngles = new Vector3(0f, 0f, rot);
            rt.localScale = new Vector3(startScale.x, startScale.y, 1f);
            Color initialColor = color;
            if (startDelay > 0f)
                initialColor.a = 0f;
            img.color = initialColor;

            _particles.Add(new ParticleItem
            {
                img = img,
                rt = rt,
                pos = localPos,
                vel = vel,
                gravity = gravity,
                drag = drag,
                rot = rot,
                rotSpeed = rotSpeed,
                startScale = startScale,
                endScale = endScale,
                age = -startDelay,
                lifetime = Mathf.Max(0.05f, lifetime),
                baseColor = color,
                fadeInFrac = fadeInFrac,
                fadeOutStart = fadeOutStart,
                scaleEaseOut = scaleEaseOut
            });
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (dt <= 0f) return;

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                ParticleItem p = _particles[i];
                if (p.img == null || p.rt == null)
                {
                    _particles.RemoveAt(i);
                    continue;
                }

                p.age += dt;
                if (p.age < 0f)
                {
                    _particles[i] = p;
                    continue;
                }
                if (p.age >= p.lifetime)
                {
                    ReturnImage(p.img);
                    _particles.RemoveAt(i);
                    continue;
                }

                float u = p.age / p.lifetime;
                p.vel.y += p.gravity * dt;
                if (p.drag > 0f) p.vel *= Mathf.Clamp01(1f - p.drag * dt);
                p.pos += p.vel * dt;
                p.rot += p.rotSpeed * dt;

                float su = p.scaleEaseOut ? (1f - (1f - u) * (1f - u)) : u;
                Vector2 sc = Vector2.Lerp(p.startScale, p.endScale, su);

                float alpha = p.baseColor.a;
                if (p.fadeInFrac > 0.001f && u < p.fadeInFrac)
                    alpha *= (u / p.fadeInFrac);
                else if (u > p.fadeOutStart)
                    alpha *= Mathf.Clamp01(1f - (u - p.fadeOutStart) / Mathf.Max(0.001f, 1f - p.fadeOutStart));

                p.rt.anchoredPosition = p.pos;
                p.rt.localEulerAngles = new Vector3(0f, 0f, p.rot);
                p.rt.localScale = new Vector3(sc.x, sc.y, 1f);
                Color c = p.baseColor;
                c.a = alpha;
                p.img.color = c;
                if (p.img is MahjongReferenceTrayRimImage rim)
                    rim.UpdatePulse(su);
                _particles[i] = p;
            }
        }

        public void PlayCollision(Vector3 firstSlotWorld, Vector3 secondSlotWorld, int combo)
        {
            if (!CanPlay) return;
            Vector2 mid = WorldToVfxLocal((firstSlotWorld + secondSlotWorld) * 0.5f);
            const float sm = 1.08f;
            int visualTier = combo >= 10 ? 3 : (combo >= 5 ? 2 : (combo >= 3 ? 1 : 0));
            float tierScale = 1f + visualTier * 0.16f;

            Color coreColor = visualTier == 0
                ? new Color(1.0f, 0.99f, 0.78f, 0.96f)
                : (visualTier == 1 ? new Color(1.0f, 0.92f, 0.45f, 1.0f) : new Color(1.0f, 0.96f, 0.72f, 1.0f));
            Color haloColor = visualTier == 0
                ? new Color(0.86f, 1.0f, 0.36f, 0.80f)
                : (visualTier == 1 ? new Color(1.0f, 0.72f, 0.16f, 0.90f)
                    : (visualTier == 2 ? new Color(1.0f, 0.56f, 0.12f, 0.95f) : new Color(0.45f, 0.95f, 1.0f, 0.96f)));

            SpawnParticle(
                assets.GlowCore, mid, new Vector2(340f, 340f) * sm * tierScale,
                coreColor, true,
                Vector2.zero, 0f, 0f, UnityEngine.Random.Range(0f, 360f), 45f,
                0.30f, 1.38f, 0.30f, 0.04f, 0.28f, true);

            SpawnParticle(
                assets.GlowHalo, mid, new Vector2(420f, 420f) * sm * tierScale,
                haloColor, true,
                Vector2.zero, 0f, 0f, 0f, -25f,
                0.35f, 1.58f, 0.42f, 0.05f, 0.36f, true);

            SpawnParticle(
                assets.RingGold, mid, new Vector2(340f, 340f) * sm * tierScale,
                visualTier >= 1 ? new Color(1.0f, 0.84f, 0.18f, 0.98f) : new Color(0.96f, 1.0f, 0.45f, 0.92f), true,
                Vector2.zero, 0f, 0f, UnityEngine.Random.Range(0f, 360f), 32f,
                0.24f, 1.72f, 0.36f, 0.04f, 0.40f, true);

            if (visualTier >= 1)
            {
                SpawnParticle(
                    assets.RingWave ?? assets.RingGold, mid, new Vector2(400f, 400f) * sm * tierScale,
                    visualTier >= 3 ? new Color(1.0f, 0.46f, 0.88f, 0.92f) : new Color(0.50f, 0.96f, 1.0f, 0.88f), true,
                    Vector2.zero, 0f, 0f, 0f, -45f,
                    0.18f, 2.05f, 0.44f, 0.05f, 0.42f, true);
            }
            if (visualTier >= 2)
            {
                SpawnParticle(
                    assets.FullComboGlow ?? assets.GlowHalo, mid, new Vector2(520f, 520f) * sm * tierScale,
                    new Color(1.0f, 0.82f, 0.22f, 0.85f), true,
                    Vector2.zero, 0f, 0f, 0f, 60f,
                    0.22f, 1.65f, 0.48f, 0.06f, 0.38f, true);
            }

            if (visualTier >= 1 && assets.RayLine != null)
            {
                int rayCount = visualTier == 1 ? 8 : (visualTier == 2 ? 12 : 16);
                for (int r = 0; r < rayCount; r++)
                {
                    float deg = (r / (float)rayCount) * 360f + UnityEngine.Random.Range(-8f, 8f);
                    float rad = deg * Mathf.Deg2Rad;
                    float spd = UnityEngine.Random.Range(420f, 760f) * sm * tierScale;
                    Color rc = visualTier >= 3
                        ? MilestoneTierColors[r % MilestoneTierColors.Length]
                        : (r % 2 == 0 ? new Color(1f, 0.92f, 0.32f, 0.96f) : new Color(1f, 0.72f, 0.16f, 0.90f));
                    SpawnParticleVec(
                        assets.RayLine, mid + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * 28f,
                        new Vector2(36f, 150f) * sm, rc, true,
                        new Vector2(Mathf.Cos(rad) * spd, Mathf.Sin(rad) * spd), 0f, 3.2f,
                        deg - 90f, 0f,
                        new Vector2(0.85f, 0.55f), new Vector2(0.18f, 1.65f), UnityEngine.Random.Range(0.28f, 0.44f),
                        0.04f, 0.38f, true);
                }
            }

            int sparkCount = 14 + visualTier * 7;
            for (int i = 0; i < sparkCount; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float speed = UnityEngine.Random.Range(200f, 680f) * sm * tierScale;
                Vector2 vel = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + UnityEngine.Random.Range(40f, 180f));
                bool isStar = (i % 2 == 0);
                Sprite sp = isStar ? (assets.StarSharp ?? assets.StarSoft) : assets.Point;
                float sz = (isStar ? UnityEngine.Random.Range(42f, 84f) : UnityEngine.Random.Range(18f, 36f)) * sm;
                Color c = (i % 3 == 0)
                    ? new Color(1f, 0.99f, 0.86f, 1f)
                    : (i % 3 == 1 ? new Color(1f, 0.86f, 0.22f, 1f) : new Color(0.42f, 0.96f, 1f, 0.98f));

                SpawnParticle(
                    sp, mid + new Vector2(UnityEngine.Random.Range(-45f, 45f), UnityEngine.Random.Range(-28f, 28f)),
                    new Vector2(sz, sz), c, true,
                    vel, -360f, 1.8f,
                    UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-340f, 340f),
                    1.1f, 0.14f, UnityEngine.Random.Range(0.42f, 0.74f),
                    0.03f, 0.45f, false);
            }
        }

        public void PlaySlotScorePop(Vector3 slotWorldPos, int scoreGain, int combo, int bonusPerPopup = 0, IReadOnlyList<Vector3> scatterTileWorlds = null)
        {
            if (!CanPlay) return;
            StartCoroutine(CoSlotScorePop(slotWorldPos, scoreGain, combo));

            if (bonusPerPopup > 0 && scatterTileWorlds != null && scatterTileWorlds.Count > 0)
            {
                StartCoroutine(CoCyanBonusPop(slotWorldPos, bonusPerPopup, new Vector2(0f, -46f), 0.03f));
                for (int i = 0; i < scatterTileWorlds.Count; i++)
                    StartCoroutine(CoCyanBonusPop(scatterTileWorlds[i], bonusPerPopup, new Vector2(0f, 10f), 0.06f + i * 0.04f));
            }
        }

        private IEnumerator CoSlotScorePop(Vector3 slotWorldPos, int scoreGain, int combo)
        {
            Vector2 basePos = WorldToVfxLocal(slotWorldPos);
            Font font = scoreFont;
            bool isGolden = combo >= 3;

            GameObject mainGo = new GameObject("SlotScorePop", typeof(RectTransform), typeof(CanvasGroup));
            mainGo.layer = vfxLayer.gameObject.layer;
            mainGo.transform.SetParent(vfxLayer, false);
            popups.Add(mainGo);
            RectTransform rt = mainGo.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = basePos + new Vector2(0f, 22f);
            rt.sizeDelta = new Vector2(360f, 120f);
            CanvasGroup cg = mainGo.GetComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            if (isGolden && assets.GlowHalo != null)
            {
                GameObject gGo = new GameObject("GoldenFlare", typeof(RectTransform), typeof(Image));
                gGo.layer = vfxLayer.gameObject.layer;
                gGo.transform.SetParent(mainGo.transform, false);
                RectTransform grt = gGo.GetComponent<RectTransform>();
                grt.anchorMin = grt.anchorMax = new Vector2(0.5f, 0.5f);
                grt.sizeDelta = new Vector2(260f, 110f);
                Image gImg = gGo.GetComponent<Image>();
                gImg.sprite = assets.GlowHalo;
                gImg.color = new Color(1f, 0.82f, 0.22f, 0.65f);
                gImg.material = assets.AdditiveMaterial;
                gImg.raycastTarget = false;
            }

            GameObject txtGo = new GameObject("TxtScore", typeof(RectTransform), typeof(Text));
            txtGo.layer = vfxLayer.gameObject.layer;
            txtGo.transform.SetParent(mainGo.transform, false);
            RectTransform trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.sizeDelta = Vector2.zero;
            Text txt = txtGo.GetComponent<Text>();
            txt.text = $"+{scoreGain}";
            txt.font = font;
            txt.fontSize = isGolden ? 74 : 66;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.raycastTarget = false;

            Outline ol = txtGo.AddComponent<Outline>();
            Shadow sh = txtGo.AddComponent<Shadow>();

            if (isGolden)
            {
                txt.color = Color.white;
                MahjongReferenceTextGradient grad = txtGo.AddComponent<MahjongReferenceTextGradient>();
                grad.topColor = new Color32(255, 246, 118, 255);
                grad.bottomColor = new Color32(255, 162, 14, 255);
                ol.effectColor = new Color32(126, 46, 4, 255);
                ol.effectDistance = new Vector2(4f, -4f);
                sh.effectColor = new Color(0.28f, 0.08f, 0f, 0.65f);
                sh.effectDistance = new Vector2(0f, -6f);
            }
            else
            {
                txt.color = new Color32(255, 255, 255, 255);
                ol.effectColor = new Color32(14, 44, 98, 255);
                ol.effectDistance = new Vector2(4f, -4f);
                sh.effectColor = new Color(0.03f, 0.12f, 0.28f, 0.62f);
                sh.effectDistance = new Vector2(0f, -6f);
            }

            float dur = 0.78f;
            float t = 0f;
            Vector2 startP = rt.anchoredPosition;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / dur);
                float pop = u < 0.20f ? Mathf.Lerp(0.42f, 1.24f, u / 0.20f) : Mathf.Lerp(1.24f, 1.0f, Mathf.Clamp01((u - 0.20f) / 0.18f));
                rt.localScale = Vector3.one * pop;
                rt.anchoredPosition = startP + new Vector2(0f, 98f * (1f - (1f - u) * (1f - u)));
                cg.alpha = u > 0.64f ? (1f - (u - 0.64f) / 0.36f) : 1f;
                yield return null;
            }
            RemovePopup(mainGo);
        }

        private IEnumerator CoCyanBonusPop(Vector3 worldPos, int bonusVal, Vector2 localOffset, float delay)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            Vector2 p = WorldToVfxLocal(worldPos) + localOffset;
            Font font = scoreFont;

            SpawnParticle(assets.StarSharp ?? assets.Point, p, new Vector2(56f, 56f),
                new Color(0.32f, 0.95f, 1f, 0.95f), true, Vector2.zero, 0f, 0f, 0f, 120f,
                0.35f, 1.15f, 0.34f, 0.08f, 0.45f, true);

            GameObject go = new GameObject("CyanScatterBonus", typeof(RectTransform), typeof(CanvasGroup));
            go.layer = vfxLayer.gameObject.layer;
            go.transform.SetParent(vfxLayer, false);
            popups.Add(go);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = p;
            rt.sizeDelta = new Vector2(180f, 76f);
            CanvasGroup cg = go.GetComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            GameObject txtGo = new GameObject("TxtBonus", typeof(RectTransform), typeof(Text));
            txtGo.layer = vfxLayer.gameObject.layer;
            txtGo.transform.SetParent(go.transform, false);
            RectTransform trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.sizeDelta = Vector2.zero;
            Text txt = txtGo.GetComponent<Text>();
            txt.text = $"+{bonusVal}";
            txt.font = font;
            txt.fontSize = 48;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color32(72, 240, 255, 255);
            txt.raycastTarget = false;
            Outline ol = txtGo.AddComponent<Outline>();
            ol.effectColor = new Color32(10, 62, 116, 255);
            ol.effectDistance = new Vector2(3.2f, -3.2f);
            Shadow sh = txtGo.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0.14f, 0.28f, 0.55f);
            sh.effectDistance = new Vector2(0f, -4f);

            float dur = 0.70f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / dur);
                float pop = u < 0.22f ? Mathf.Lerp(0.45f, 1.20f, u / 0.22f) : Mathf.Lerp(1.20f, 1.0f, Mathf.Clamp01((u - 0.22f) / 0.20f));
                rt.localScale = Vector3.one * pop;
                rt.anchoredPosition = p + new Vector2(0f, 64f * (1f - (1f - u) * (1f - u)));
                cg.alpha = u > 0.62f ? (1f - (u - 0.62f) / 0.38f) : 1f;
                yield return null;
            }
            RemovePopup(go);
        }

        public void PlayTrayMatchCyanRim(Image tray, bool strong = false)
        {
            if (!CanPlay) return;

            Rect trayRect = tray.GetPixelAdjustedRect();
            RectTransform trayTransform = tray.rectTransform;
            Vector2 min = WorldToVfxLocal(trayTransform.TransformPoint(trayRect.min));
            Vector2 max = WorldToVfxLocal(trayTransform.TransformPoint(trayRect.max));
            Vector2 size = max - min;
            Vector2 center = (min + max) * 0.5f;
            // Let the pale hit flash give way to a wider cyan pulse after the collision flare.
            Color rimCol = strong ? new Color(0.24f, 0.88f, 1.00f, 0.66f) : new Color(0.28f, 0.86f, 1.00f, 0.55f);

            SpawnParticleVec(
                assets.TrayOuterRect, center, size,
                new Color(0.14f, 0.84f, 1.00f, strong ? 0.57f : 0.48f), true,
                Vector2.zero, 0f, 0f, 0f, 0f,
                Vector2.one, Vector2.one, strong ? 0.75f : 0.67f, 0.22f, 0.54f, true,
                preserveAspect: false, rimPass: TrayRimPass.InnerGlow, startDelay: 0.10f);

            SpawnParticleVec(
                assets.TrayOuterRect, center, size,
                rimCol, true,
                Vector2.zero, 0f, 0f, 0f, 0f,
                Vector2.one, Vector2.one, strong ? 0.66f : 0.57f, 0.20f, 0.60f, true,
                preserveAspect: false, rimPass: TrayRimPass.CyanBand, startDelay: strong ? 0.22f : 0.20f);

            SpawnParticleVec(
                assets.TrayOuterRect, center, size,
                new Color(0.74f, 0.98f, 1.00f, strong ? 0.59f : 0.45f), true,
                Vector2.zero, 0f, 0f, 0f, 0f,
                Vector2.one, Vector2.one, strong ? 0.42f : 0.30f, 0.05f, 0.38f, true,
                preserveAspect: false, rimPass: TrayRimPass.Edge);
        }

        public void PlaySlotTargetGreenFlash(Vector3 slotSocketWorldPos)
        {
            if (!CanPlay) return;
            Vector2 p = WorldToVfxLocal(slotSocketWorldPos);
            SpawnParticleVec(
                assets.SlotSquareFlash ?? assets.GlowCore, p, new Vector2(138f, 146f),
                new Color(0.45f, 1.00f, 0.34f, 0.96f), true,
                Vector2.zero, 0f, 0f, 0f, 0f,
                new Vector2(0.94f, 0.94f), new Vector2(1.04f, 1.04f), 0.30f, 0.08f, 0.48f, true,
                preserveAspect: false);
        }

        public void PlayPerfectClearBanner(Vector3 slotTrayCenterWorld)
        {
            if (!CanPlay) return;
            if (_activePerfectCo != null) StopCoroutine(_activePerfectCo);
            if (_activePerfectGo != null) RemovePopup(_activePerfectGo);
            _activePerfectCo = StartCoroutine(CoPerfectClearBanner(slotTrayCenterWorld));
        }

        private IEnumerator CoPerfectClearBanner(Vector3 slotTrayCenterWorld)
        {
            Vector2 pos = WorldToVfxLocal(slotTrayCenterWorld);

            GameObject go = new GameObject("PerfectClearBanner", typeof(RectTransform), typeof(CanvasGroup));
            go.layer = vfxLayer.gameObject.layer;
            go.transform.SetParent(vfxLayer, false);
            popups.Add(go);
            _activePerfectGo = go;
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(540f, 140f);
            CanvasGroup cg = go.GetComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            if (assets.RainbowArc != null)
            {
                GameObject rbGo = new GameObject("RainbowArc", typeof(RectTransform), typeof(Image));
                rbGo.layer = vfxLayer.gameObject.layer;
                rbGo.transform.SetParent(go.transform, false);
                RectTransform rbrt = rbGo.GetComponent<RectTransform>();
                rbrt.anchorMin = rbrt.anchorMax = new Vector2(0.5f, 0.5f);
                rbrt.anchoredPosition = new Vector2(0f, -2f);
                rbrt.sizeDelta = new Vector2(490f, 118f);
                Image rbImg = rbGo.GetComponent<Image>();
                rbImg.sprite = assets.RainbowArc;
                rbImg.color = new Color(1f, 1f, 1f, 0.86f);
                rbImg.preserveAspect = true;
                rbImg.raycastTarget = false;
            }

            GameObject lblGo = new GameObject("TxtPerfectClear", typeof(RectTransform), typeof(Text));
            lblGo.layer = vfxLayer.gameObject.layer;
            lblGo.transform.SetParent(go.transform, false);
            RectTransform lrt = lblGo.GetComponent<RectTransform>();
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.anchoredPosition = new Vector2(0f, 4f);
            lrt.sizeDelta = new Vector2(520f, 82f);
            Text txt = lblGo.GetComponent<Text>();
            txt.text = "Perfect Clear";
            txt.font = scoreFont;
            txt.fontSize = 48;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.raycastTarget = false;
            MahjongReferenceTextGradient pGrad = lblGo.AddComponent<MahjongReferenceTextGradient>();
            pGrad.topColor = new Color32(255, 250, 152, 255);
            pGrad.bottomColor = new Color32(255, 184, 34, 255);
            Outline ol = lblGo.AddComponent<Outline>();
            ol.effectColor = new Color32(108, 42, 6, 255);
            ol.effectDistance = new Vector2(2.8f, -2.8f);
            Shadow sh = lblGo.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.50f);
            sh.effectDistance = new Vector2(0f, -4f);

            for (int i = 0; i < 8; i++)
            {
                float xOff = UnityEngine.Random.Range(-220f, 220f);
                float yOff = UnityEngine.Random.Range(-32f, 38f);
                SpawnParticle(assets.StarSharp ?? assets.Point, pos + new Vector2(xOff, yOff),
                    new Vector2(30f, 30f), new Color(1f, 0.96f, 0.55f, 0.92f),
                    true, new Vector2(xOff * 0.25f, UnityEngine.Random.Range(18f, 65f)), -60f, 1.5f,
                    UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-180f, 180f),
                    0.35f, 0.95f, UnityEngine.Random.Range(0.55f, 0.95f), 0.1f, 0.55f, true);
            }

            float t = 0f;
            while (t < 0.24f)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / 0.24f);
                float sc = u < 0.65f ? Mathf.Lerp(0.35f, 1.14f, u / 0.65f) : Mathf.Lerp(1.14f, 1.0f, (u - 0.65f) / 0.35f);
                rt.localScale = Vector3.one * sc;
                cg.alpha = Mathf.Clamp01(u * 2.5f);
                yield return null;
            }
            rt.localScale = Vector3.one;
            cg.alpha = 1f;

            yield return new WaitForSecondsRealtime(1.15f);

            t = 0f;
            while (t < 0.30f)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / 0.30f);
                cg.alpha = 1f - u;
                rt.anchoredPosition = pos + new Vector2(0f, 24f * u);
                yield return null;
            }

            if (_activePerfectGo == go)
            {
                _activePerfectGo = null;
                _activePerfectCo = null;
            }
            RemovePopup(go);
        }

        public void PlayMultiplierTierUp(Vector3 barWorldPos, Vector3 multTextWorldPos)
        {
            if (!CanPlay) return;
            Vector2 bp = WorldToVfxLocal(barWorldPos);
            Vector2 mp = WorldToVfxLocal(multTextWorldPos);

            SpawnParticleVec(assets.GlowHalo, bp, new Vector2(560f, 96f),
                new Color(1f, 0.90f, 0.28f, 0.92f), true, Vector2.zero, 0f, 0f, 0f, 0f,
                new Vector2(0.4f, 0.7f), new Vector2(1.25f, 1.25f), 0.48f, 0.06f, 0.42f, true);

            SpawnParticle(assets.RingGold, mp, new Vector2(180f, 180f),
                new Color(1f, 0.92f, 0.32f, 0.98f), true, Vector2.zero, 0f, 0f, 0f, 80f,
                0.28f, 1.65f, 0.45f, 0.05f, 0.42f, true);
            SpawnParticle(assets.GlowCore ?? assets.GlowHalo, mp, new Vector2(190f, 190f),
                new Color(1f, 0.96f, 0.62f, 0.95f), true, Vector2.zero, 0f, 0f, 0f, 0f,
                0.35f, 1.35f, 0.40f, 0.05f, 0.38f, true);

            for (int i = 0; i < 12; i++)
            {
                float a = (i / 12f) * Mathf.PI * 2f;
                float spd = UnityEngine.Random.Range(140f, 300f);
                SpawnParticle(assets.StarSharp ?? assets.Point, mp, new Vector2(36f, 36f),
                    i % 2 == 0 ? new Color(1f, 0.94f, 0.36f, 1f) : Color.white, true,
                    new Vector2(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd), -120f, 2.2f,
                    0f, 260f, 0.9f, 0.12f, 0.52f, 0.05f, 0.48f, false);
            }
        }

        public void PlayScoreGoldenLeaves(Vector3 scoreWorldPos)
        {
            if (!CanPlay) return;
            Vector2 p = WorldToVfxLocal(scoreWorldPos);

            for (int i = 0; i < 4; i++)
            {
                float side = (i % 2 == 0) ? -1f : 1f;
                Sprite sp = (assets.Petals != null && assets.Petals.Length > 0 && i < 2)
                    ? assets.Petals[UnityEngine.Random.Range(0, assets.Petals.Length)]
                    : (assets.StarSharp ?? assets.Point);
                bool add = (i >= 2);
                SpawnParticle(
                    sp, p + new Vector2(side * UnityEngine.Random.Range(90f, 155f), UnityEngine.Random.Range(-18f, 26f)),
                    new Vector2(add ? 34f : 42f, add ? 34f : 42f),
                    add ? new Color(1f, 0.94f, 0.42f, 0.98f) : new Color(0.95f, 0.96f, 0.56f, 0.95f), add,
                    new Vector2(side * UnityEngine.Random.Range(18f, 58f), UnityEngine.Random.Range(20f, 62f)),
                    -40f, 1.1f, UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-190f, 190f),
                    0.45f, 1.0f, UnityEngine.Random.Range(0.62f, 1.05f), 0.14f, 0.55f, true);
            }
        }

        public void PlayLockBlockedBadges(Vector3 cardWorldPos, float cardHalfWidthWorld)
        {
            if (!CanPlay || assets.LockBadge == null) return;
            Vector2 center = WorldToVfxLocal(cardWorldPos);
            float localHalfWidth = WorldToVfxLocal(cardWorldPos + Vector3.right * cardHalfWidthWorld).x - center.x;
            float dx = Mathf.Clamp(Mathf.Abs(localHalfWidth), 56f, 88f);
            SpawnParticle(assets.LockBadge, center + new Vector2(-dx, 0f), new Vector2(68f, 68f), Color.white, false,
                new Vector2(-6f, 8f), 0f, 3.2f, 0f, 0f, 0.45f, 1.02f, 0.56f, 0.10f, 0.65f, true);
            SpawnParticle(assets.LockBadge, center + new Vector2(dx, 0f), new Vector2(68f, 68f), Color.white, false,
                new Vector2(6f, 8f), 0f, 3.2f, 0f, 0f, 0.45f, 1.02f, 0.56f, 0.10f, 0.65f, true);
        }

        public void PlayMilestoneBanner(string text, Vector3 trayCenterWorld)
        {
            if (!CanPlay || string.IsNullOrEmpty(text)) return;

            StopWord(ref hintWordAnimation, ref hintWord);
            StopWord(ref milestoneWordAnimation, ref milestoneWord);
            Vector2 center = WorldToVfxLocal(trayCenterWorld) + Vector2.down * MilestoneWordOffset;
            milestoneWord = CreateWordPopup("Combo Milestone Word", center, new Vector2(520f, 120f));
            Text label = CreateWordLabel(milestoneWord.transform, text, scoreFont,
                text.Length <= 2 ? 72 : (text.Length <= 4 ? 62 : 54));
            StyleWordLabel(label, Color.white, new Color32(226, 245, 255, 255),
                new Color32(26, 98, 214, 255), 4.2f, new Color32(12, 52, 138, 220));
            milestoneWordAnimation = StartCoroutine(CoWordPopup(milestoneWord, 0.18f, 0.85f, 0.28f,
                0.45f, 1.18f, 0.60f, 3.2f, true));
        }

        public void PlayHintWord(string text, bool isBlueReminder, Vector3 anchorWorld, Transform drawBehind = null)
        {
            if (!CanPlay || string.IsNullOrEmpty(text)) return;

            StopWord(ref hintWordAnimation, ref hintWord);
            float offset = isBlueReminder ? 94f : GoldenPraiseOffset;
            Vector2 center = WorldToVfxLocal(anchorWorld) + Vector2.down * offset;
            hintWord = CreateWordPopup(isBlueReminder ? "Blue Slot Reminder" : "Golden Slot Praise",
                center, new Vector2(780f, 118f));
            if (drawBehind != null)
            {
                hintWord.transform.SetParent(drawBehind.parent, true);
                hintWord.transform.SetSiblingIndex(drawBehind.GetSiblingIndex());
            }

            Sprite backdrop = assets.GlowHalo ?? assets.GlowCore;
            if (backdrop != null)
            {
                var glowObject = new GameObject("Word Pill Glow", typeof(RectTransform), typeof(Image));
                glowObject.layer = vfxLayer.gameObject.layer;
                var rect = (RectTransform)glowObject.transform;
                rect.SetParent(hintWord.transform, false);
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(540f, 118f);
                Image glow = glowObject.GetComponent<Image>();
                glow.sprite = backdrop;
                glow.color = isBlueReminder
                    ? new Color(0.18f, 0.72f, 1f, 0.72f) : new Color(1f, 0.76f, 0.16f, 0.78f);
                glow.material = assets.AdditiveMaterial;
                glow.raycastTarget = false;
            }

            Text label = CreateWordLabel(hintWord.transform, text, assets.HintFont ?? scoreFont,
                text.Length > 9 ? 46 : 58);
            if (isBlueReminder)
            {
                StyleWordLabel(label, new Color32(242, 252, 255, 255), new Color32(138, 224, 255, 255),
                    new Color32(10, 46, 102, 255), 3.6f, new Color(0.02f, 0.10f, 0.28f, 0.70f));
            }
            else
            {
                StyleWordLabel(label, new Color32(255, 250, 152, 255), new Color32(255, 166, 22, 255),
                    new Color32(124, 42, 4, 255), 3f, useTextOutline: true);
            }

            int sparkCount = isBlueReminder ? 8 : 14;
            for (int i = 0; i < sparkCount; i++)
            {
                float x = Random.Range(-240f, 240f);
                float y = Random.Range(-26f, 26f);
                bool star = i % 2 == 0;
                Color color = isBlueReminder
                    ? (star ? new Color(0.62f, 0.94f, 1f, 0.95f) : Color.white)
                    : (star ? new Color(1f, 0.94f, 0.36f, 1f) : new Color(1f, 0.74f, 0.18f, 0.95f));
                SpawnParticle(star ? assets.StarSharp ?? assets.Point : assets.GlowTrail ?? assets.Point,
                    center + new Vector2(x, y), Vector2.one * (star ? 36f : 22f), color, true,
                    new Vector2(x * 0.55f, Random.Range(24f, 96f)), -60f, 1.8f,
                    Random.Range(0f, 360f), Random.Range(-220f, 220f),
                    0.45f, 1f, Random.Range(0.55f, 0.92f), 0.08f, 0.50f, true);
            }

            hintWordAnimation = StartCoroutine(CoWordPopup(hintWord, 0.26f, 1.08f, 0.32f,
                0.42f, 1.16f, 0.62f, 2.8f, false, fadeRise: isBlueReminder ? 34f : 6f));
        }

        private GameObject CreateWordPopup(string name, Vector2 center, Vector2 size)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
            root.layer = vfxLayer.gameObject.layer;
            var rect = (RectTransform)root.transform;
            rect.SetParent(vfxLayer, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = center;
            rect.sizeDelta = size;
            CanvasGroup group = root.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            popups.Add(root);
            return root;
        }

        private Text CreateWordLabel(Transform parent, string text, Font font, int fontSize)
        {
            var word = new GameObject("Word", typeof(RectTransform), typeof(Text));
            word.layer = parent.gameObject.layer;
            var rect = (RectTransform)word.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Text label = word.GetComponent<Text>();
            label.text = text;
            label.font = font;
            label.fontSize = fontSize;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
            return label;
        }

        private static void StyleWordLabel(Text label, Color top, Color bottom,
            Color outlineColor, float outlineSize, Color? shadowColor = null, bool useTextOutline = false)
        {
            var gradient = label.gameObject.AddComponent<MahjongReferenceTextGradient>();
            gradient.topColor = top;
            gradient.bottomColor = bottom;
            Outline outline = useTextOutline
                ? label.gameObject.AddComponent<TextOutline>()
                : label.gameObject.AddComponent<Outline>();
            outline.effectColor = outlineColor;
            outline.effectDistance = new Vector2(outlineSize, -outlineSize);
            if (shadowColor is Color color)
            {
                Shadow shadow = label.gameObject.AddComponent<Shadow>();
                shadow.effectColor = color;
                shadow.effectDistance = new Vector2(0f, -6f);
            }
        }

        private void StopWord(ref Coroutine animation, ref GameObject word)
        {
            if (animation != null) StopCoroutine(animation);
            animation = null;
            RemovePopup(word);
            word = null;
        }

        private IEnumerator CoWordPopup(GameObject word, float appear, float hold, float fade,
            float initialScale, float overshoot, float peakTime, float alphaScale, bool milestone, float fadeRise = 34f)
        {
            var rect = (RectTransform)word.transform;
            Vector2 center = rect.anchoredPosition;
            CanvasGroup group = word.GetComponent<CanvasGroup>();
            float time = 0f;
            while (time < appear)
            {
                time += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(time / appear);
                float scale = progress < peakTime
                    ? Mathf.Lerp(initialScale, overshoot, progress / peakTime)
                    : Mathf.Lerp(overshoot, 1f, (progress - peakTime) / (1f - peakTime));
                rect.localScale = Vector3.one * scale;
                group.alpha = Mathf.Clamp01(progress * alphaScale);
                if (milestone) rect.SetAsLastSibling();
                yield return null;
            }
            rect.localScale = Vector3.one;
            group.alpha = 1f;
            yield return new WaitForSecondsRealtime(hold);

            time = 0f;
            while (time < fade)
            {
                time += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(time / fade);
                group.alpha = 1f - progress;
                rect.anchoredPosition = center + Vector2.up * (fadeRise * progress);
                yield return null;
            }

            if (milestone)
            {
                milestoneWord = null;
                milestoneWordAnimation = null;
            }
            else
            {
                hintWord = null;
                hintWordAnimation = null;
            }
            RemovePopup(word);
        }

        public void PlayMilestoneConfetti()
        {
            if (!CanPlay || assets.ConfettiRibbons.Length == 0) return;

            Vector2 canvasCenter = WorldToVfxLocal(canvasRoot.TransformPoint(canvasRoot.rect.center));
            PlaySideScreenLightRibbons(canvasCenter);
            for (int i = 0; i < 24; i++)
            {
                bool left = (i % 2 == 0);
                float sx = left ? UnityEngine.Random.Range(-470f, -120f) : UnityEngine.Random.Range(120f, 470f);
                float sy = UnityEngine.Random.Range(260f, 760f);
                Sprite sp = assets.ConfettiRibbons[i % assets.ConfettiRibbons.Length];
                float w = UnityEngine.Random.Range(26f, 44f);
                float h = w * 0.72f;
                SpawnParticleVec(
                    sp, canvasCenter + new Vector2(sx, sy), new Vector2(w, h), Color.white, false,
                    new Vector2((left ? 1f : -1f) * UnityEngine.Random.Range(40f, 165f), UnityEngine.Random.Range(-210f, 65f)),
                    -260f, 0.65f, UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-340f, 340f),
                    Vector2.one * 0.95f, Vector2.one * 0.85f, UnityEngine.Random.Range(1.1f, 1.75f), 0.06f, 0.72f, false);
            }
        }

        private void PlaySideScreenLightRibbons(Vector2 canvasCenter)
        {
            Vector2 canvasCorner = WorldToVfxLocal(canvasRoot.TransformPoint(canvasRoot.rect.max));
            float halfW = Mathf.Abs(canvasCorner.x - canvasCenter.x);
            float fullH = Mathf.Abs(canvasCorner.y - canvasCenter.y) * 2f + 160f;
            float halfH = fullH * 0.5f;
            Sprite edgeMask = assets.SideLightMask ?? assets.GlowHalo;

            for (int s = 0; s < 2; s++)
            {
                bool isLeft = (s == 0);
                float dir = isLeft ? 1f : -1f;
                float flipX = isLeft ? 1f : -1f;
                float edgeX = isLeft ? -halfW : halfW;

                float wideW = 268f;
                SpawnParticleVec(
                    edgeMask, canvasCenter + new Vector2(edgeX + dir * (wideW * 0.5f), 0f), new Vector2(wideW, fullH),
                    new Color(0.02f, 0.96f, 0.24f, 0.30f), true,
                    Vector2.zero, 0f, 0f, 0f, 0f,
                    new Vector2(flipX * 0.88f, 1f), new Vector2(flipX * 1.05f, 1f), 1.95f, 0.14f, 0.36f, true,
                    preserveAspect: false);

                float narrowW = 124f;
                SpawnParticleVec(
                    edgeMask, canvasCenter + new Vector2(edgeX + dir * (narrowW * 0.5f), 0f), new Vector2(narrowW, fullH),
                    new Color(0.06f, 1.00f, 0.30f, 0.24f), true,
                    Vector2.zero, 0f, 0f, 0f, 0f,
                    new Vector2(flipX * 0.90f, 1f), new Vector2(flipX * 1.04f, 1f), 1.75f, 0.12f, 0.32f, true,
                    preserveAspect: false);

                for (int i = 0; i < 72; i++)
                {
                    float px = edgeX + dir * UnityEngine.Random.Range(2f, 30f);
                    float py = UnityEngine.Random.Range(-halfH * 0.94f, halfH * 0.94f);
                    bool brightCore = (i % 4 == 0);
                    Sprite dotSp = brightCore ? (assets.PointCrisp ?? assets.GlowTrail ?? assets.Point) : (assets.GlowTrail ?? assets.PointCrisp ?? assets.Point);
                    float sz = brightCore ? UnityEngine.Random.Range(10f, 22f) : UnityEngine.Random.Range(14f, 30f);
                    Color dotCol = brightCore
                        ? new Color(0.88f, 1.00f, 0.44f, 0.98f)
                        : new Color(0.67f, 1.00f, 0.08f, 0.95f);
                    SpawnParticle(
                        dotSp, canvasCenter + new Vector2(px, py), new Vector2(sz, sz), dotCol, true,
                        new Vector2(dir * UnityEngine.Random.Range(42f, 278f), UnityEngine.Random.Range(-28f, 84f)),
                        14f, 1.35f, 0f, 0f,
                        0.45f, 0.95f, UnityEngine.Random.Range(0.85f, 1.55f), 0.16f, 0.56f, false);
                }

                for (int i = 0; i < 18; i++)
                {
                    float px = edgeX + dir * UnityEngine.Random.Range(0f, 18f);
                    float py = UnityEngine.Random.Range(-340f, 480f);
                    Sprite ribSp = assets.ConfettiRibbons[i % assets.ConfettiRibbons.Length];
                    float sz = UnityEngine.Random.Range(32f, 54f);
                    SpawnParticleVec(
                        ribSp, canvasCenter + new Vector2(px, py), new Vector2(sz, sz * 0.72f), Color.white, false,
                        new Vector2(dir * UnityEngine.Random.Range(150f, 455f), UnityEngine.Random.Range(60f, 330f)),
                        -420f, 0.85f, UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-480f, 480f),
                        Vector2.one * 0.85f, Vector2.one * 0.96f, UnityEngine.Random.Range(1.05f, 1.50f), 0.05f, 0.78f, false,
                        preserveAspect: true);
                }

                for (int i = 0; i < 14; i++)
                {
                    float px = edgeX + dir * UnityEngine.Random.Range(4f, 26f);
                    float py = UnityEngine.Random.Range(-220f, 420f);
                    bool hasStar = (assets.SideStars != null && assets.SideStars.Length > 0 && i % 2 == 0);
                    Sprite stSp = hasStar ? assets.SideStars[i % assets.SideStars.Length] : (assets.StarSoft ?? assets.StarSharp ?? assets.GlowTrail);
                    Color stCol = hasStar
                        ? new Color(1f, 1f, 1f, 0.96f)
                        : (i % 3 == 0 ? new Color(1.00f, 0.95f, 0.30f, 0.96f) : new Color(0.58f, 0.96f, 0.22f, 0.96f));
                    float sz = UnityEngine.Random.Range(28f, 56f);
                    SpawnParticle(
                        stSp, canvasCenter + new Vector2(px, py), new Vector2(sz, sz), stCol, true,
                        new Vector2(dir * UnityEngine.Random.Range(115f, 365f), UnityEngine.Random.Range(-65f, 235f)),
                        -110f, 1.45f, UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-210f, 210f),
                        0.42f, 1.05f, UnityEngine.Random.Range(0.95f, 1.48f), 0.14f, 0.56f, false);
                }
            }
        }
    }
}
