using UnityEngine;
using UnityEngine.UI;

namespace MahjongGame.View
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MahjongComboEdgeGlow : MaskableGraphic
    {
        private const float CelebrationDuration = 1.95f;
        private const float LateRoundFadeIn = 0.65f;
        private const int BandRows = 12;
        private const int CelebrationLightsPerSide = 60;
        private const int LateDustPerSide = 24;
        private const int LightSides = 8;
        private static readonly float[] BandStops = { 0f, 0.14f, 0.36f, 0.62f, 0.83f, 1f };
        private static readonly Color32 EmeraldAura = new Color32(16, 235, 72, 255);
        private static readonly Color32 EmeraldCore = new Color32(34, 255, 92, 255);
        private static readonly Color32 LateMint = new Color32(76, 247, 175, 255);
        private static readonly Color32 LimeLight = new Color32(189, 255, 50, 255);
        private static readonly Color32 WarmStar = new Color32(250, 248, 142, 255);
        private static readonly Color32 MintStar = new Color32(218, 255, 228, 255);

        private float celebrationStartedAt = float.NegativeInfinity;
        private float lateRoundStartedAt = float.NegativeInfinity;
        private uint celebrationSeed;
        private bool LateRoundActive => !float.IsNegativeInfinity(lateRoundStartedAt);

        protected override void Awake()
        {
            base.Awake();
            useLegacyMeshGeneration = false;
            raycastTarget = false;
        }

        public override bool Raycast(Vector2 screenPoint, Camera eventCamera)
        {
            return false;
        }

        public void PlayCelebration()
        {
            celebrationStartedAt = Time.unscaledTime;
            celebrationSeed = unchecked(celebrationSeed + 1u);
            RefreshMesh();
        }

        public void SetLateRound(bool enabled)
        {
            if (enabled == LateRoundActive)
                return;

            lateRoundStartedAt = enabled ? Time.unscaledTime : float.NegativeInfinity;
            RefreshMesh();
        }

        public void ResetFeedback()
        {
            celebrationStartedAt = float.NegativeInfinity;
            lateRoundStartedAt = float.NegativeInfinity;
            RefreshMesh();
        }

        private void Update()
        {
            RefreshMesh();
        }

        private void RefreshMesh()
        {
            bool active = LateRoundActive || Time.unscaledTime - celebrationStartedAt < CelebrationDuration;
            if (gameObject.activeSelf != active)
                gameObject.SetActive(active);
            if (active)
                SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect bounds = rectTransform.rect;
            if (bounds.width <= 0f || bounds.height <= 0f)
                return;

            float now = Time.unscaledTime;
            float celebrationTime = now - celebrationStartedAt;
            float lateRoundTime = now - lateRoundStartedAt;
            float sizeScale = Mathf.Clamp(bounds.width / 1080f, 0.35f, 1.35f);
            float outerWidth = Mathf.Min(232f * sizeScale, bounds.width * 0.22f);
            float coreWidth = outerWidth * 0.42f;
            float lateWidth = outerWidth * 0.51f;
            for (int side = 0; side < 2; side++)
            {
                float edge = side == 0 ? bounds.xMin : bounds.xMax;
                float inward = side == 0 ? 1f : -1f;
                if (LateRoundActive)
                {
                    float rise = Mathf.SmoothStep(0f, 1f, lateRoundTime / LateRoundFadeIn);
                    float breath = 0.145f + 0.026f * Mathf.Sin(lateRoundTime * Mathf.PI * 0.5f);
                    AddBand(mesh, bounds, edge, inward, lateWidth, LateMint, breath * rise, lateRoundTime);
                    AddLateDust(mesh, bounds, edge, inward, lateWidth, sizeScale, lateRoundTime, rise, side);
                }

                if (celebrationTime < CelebrationDuration)
                {
                    float aura = Envelope(celebrationTime, 0.14f, 0.55f, CelebrationDuration);
                    float core = Envelope(celebrationTime, 0.10f, 0.34f, 1.69f);
                    AddBand(mesh, bounds, edge, inward, outerWidth, EmeraldAura, 0.29f * aura, celebrationTime * 2.2f);
                    AddBand(mesh, bounds, edge, inward, coreWidth, EmeraldCore, 0.23f * core, celebrationTime * 3f);
                    AddCelebrationLights(mesh, bounds, edge, inward, outerWidth, sizeScale, celebrationTime, side);
                }
            }
        }

        private static void AddBand(VertexHelper mesh, Rect bounds, float edge, float inward, float width,
            Color32 tint, float opacity, float phase)
        {
            if (opacity <= 0f)
                return;

            int first = mesh.currentVertCount;
            int columns = BandStops.Length;
            for (int row = 0; row <= BandRows; row++)
            {
                float height = (float)row / BandRows;
                float y = Mathf.Lerp(bounds.yMin, bounds.yMax, height);
                float wave = 0.80f + 0.13f * Mathf.Sin(height * 13f - phase * 2.8f) +
                             0.07f * Mathf.Sin(height * 35f + phase * 2f);
                for (int column = 0; column < columns; column++)
                {
                    float stop = BandStops[column];
                    float fade = 1f - stop;
                    tint.a = Alpha(opacity * wave * fade * fade);
                    mesh.AddVert(new Vector3(edge + inward * width * stop, y), tint, Vector2.zero);
                }
            }

            for (int row = 0; row < BandRows; row++)
            for (int column = 0; column < columns - 1; column++)
            {
                int lower = first + row * columns + column;
                int upper = lower + columns;
                if (inward > 0f)
                {
                    mesh.AddTriangle(lower, upper, lower + 1);
                    mesh.AddTriangle(lower + 1, upper, upper + 1);
                }
                else
                {
                    mesh.AddTriangle(lower, lower + 1, upper);
                    mesh.AddTriangle(lower + 1, upper + 1, upper);
                }
            }
        }

        private void AddCelebrationLights(VertexHelper mesh, Rect bounds, float edge, float inward,
            float width, float sizeScale, float time, int side)
        {
            for (int index = 0; index < CelebrationLightsPerSide; index++)
            {
                uint seed = Seed(index, side, celebrationSeed);
                float delay = NextUnit(ref seed) * 0.24f;
                float duration = Mathf.Lerp(0.65f, 1.53f, NextUnit(ref seed));
                float age = (time - delay) / duration;
                if (age <= 0f || age >= 1f)
                    continue;

                bool star = index % 6 == 0;
                float radius = Mathf.Lerp(star ? 6.5f : 2.2f, star ? 14f : 6.2f, NextUnit(ref seed)) * sizeScale;
                radius = Mathf.Min(radius, Mathf.Min(width, bounds.height) * 0.12f);
                float start = Mathf.Lerp(0.02f, 0.17f, NextUnit(ref seed));
                float end = Mathf.Lerp(0.27f, 0.96f, NextUnit(ref seed));
                float advance = age * (2f - age);
                float depth = Mathf.Clamp(width * Mathf.Lerp(start, end, advance), radius, width - radius);
                float baseHeight = (index + NextUnit(ref seed)) / CelebrationLightsPerSide;
                float drift = Mathf.Lerp(-24f, 49f, NextUnit(ref seed)) * sizeScale * age;
                float y = Mathf.Clamp(Mathf.Lerp(bounds.yMin + radius, bounds.yMax - radius, baseHeight) + drift,
                    bounds.yMin + radius, bounds.yMax - radius);
                float fade = Envelope(age, 0.14f, 0.46f, 1f);
                Color32 tint = star ? (index % 12 == 0 ? WarmStar : MintStar) : LimeLight;
                AddLight(mesh, new Vector2(edge + inward * depth, y), radius, tint, fade * 0.88f,
                    star, inward * age * 2.4f);
            }
        }

        private static void AddLateDust(VertexHelper mesh, Rect bounds, float edge, float inward,
            float width, float sizeScale, float time, float opacity, int side)
        {
            for (int index = 0; index < LateDustPerSide; index++)
            {
                uint seed = Seed(index, side, 0u);
                float cycle = time / Mathf.Lerp(1.25f, 2.05f, NextUnit(ref seed)) + NextUnit(ref seed);
                int cycleIndex = Mathf.FloorToInt(cycle);
                float age = cycle - cycleIndex;
                seed = Seed(index, side, unchecked((uint)cycleIndex));
                bool star = index % 7 == 0;
                float radius = Mathf.Lerp(star ? 3.4f : 1.1f, star ? 6.6f : 2.5f, NextUnit(ref seed)) * sizeScale;
                radius = Mathf.Min(radius, Mathf.Min(width, bounds.height) * 0.12f);
                float depth = width * Mathf.Lerp(0.07f, 0.76f, NextUnit(ref seed));
                depth = Mathf.Clamp(depth + age * sizeScale * 13f, radius, width - radius);
                float baseHeight = (index + NextUnit(ref seed)) / LateDustPerSide;
                float rise = Mathf.Min(Mathf.Lerp(36f, 103f, NextUnit(ref seed)) * sizeScale, bounds.height * 0.24f);
                float y = Mathf.Lerp(bounds.yMin + radius, bounds.yMax - radius - rise, baseHeight) + rise * age;
                float fade = Envelope(age, 0.22f, 0.56f, 1f) * Mathf.Lerp(0.28f, 0.76f, 1f - depth / width);
                AddLight(mesh, new Vector2(edge + inward * depth, y), radius, star ? MintStar : LateMint,
                    opacity * fade, star, age);
            }
        }

        private static void AddLight(VertexHelper mesh, Vector2 center, float radius, Color32 tint,
            float opacity, bool star, float rotation)
        {
            if (opacity <= 0.004f)
                return;

            int start = mesh.currentVertCount;
            tint.a = Alpha(opacity);
            mesh.AddVert(center, tint, Vector2.zero);
            tint.a = 0;
            for (int side = 0; side < LightSides; side++)
            {
                float angle = side * Mathf.PI / 4f + rotation;
                float distance = star && side % 2 != 0 ? radius * 0.25f : radius;
                mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance, tint, Vector2.zero);
            }
            for (int side = 0; side < LightSides; side++)
                mesh.AddTriangle(start, start + 1 + (side + 1) % LightSides, start + 1 + side);
        }

        private static float Envelope(float time, float attack, float releaseAt, float duration)
        {
            return Mathf.SmoothStep(0f, 1f, time / attack) *
                   (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(releaseAt, duration, time)));
        }

        private static byte Alpha(float value)
        {
            return (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);
        }

        private static uint Seed(int index, int side, uint phase)
        {
            return unchecked(((uint)index + 1u) * 2246822519u ^ ((uint)side + 1u) * 3266489917u ^ phase * 668265263u);
        }

        private static float NextUnit(ref uint seed)
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            return (seed >> 8) / 16777216f;
        }
    }
}
