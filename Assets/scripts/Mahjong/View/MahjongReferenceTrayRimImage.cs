using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace MahjongGame.View
{
    internal enum TrayRimPass
    {
        None,
        Edge,
        CyanBand,
        InnerGlow
    }

    [AddComponentMenu("")]
    internal sealed class MahjongReferenceTrayRimImage : Image
    {
        private const float CornerRadius = 28f;
        private const int ArcSegments = 8;
        private const int VerticesPerCorner = ArcSegments + 1;
        private const int VerticesPerContour = 4 * VerticesPerCorner;
        private static readonly Vector2[] ArcDirections = CreateArcDirections();

        // Map distance inside the tray to the original sprite's top-center glow profile.
        private static readonly Vector2[] EdgeProfile =
        {
            new Vector2(0f, 0f), new Vector2(1f, 23f), new Vector2(3f, 40f),
            new Vector2(5f, 48f), new Vector2(7f, 52f), new Vector2(9f, 56f),
            new Vector2(12f, 65f), new Vector2(16f, 76f), new Vector2(22f, 92f)
        };

        private static readonly Vector2[] CyanBandProfile =
        {
            new Vector2(0f, 0f), new Vector2(1f, 23f), new Vector2(3f, 40f),
            new Vector2(5f, 48f), new Vector2(7f, 52f), new Vector2(12f, 54f),
            new Vector2(16f, 60f), new Vector2(23f, 71f), new Vector2(36f, 92f)
        };

        // Use the fainter shoulder of the same texture profile for the inward bloom.
        private static readonly Vector2[] InnerGlowProfile =
        {
            new Vector2(0f, 0f), new Vector2(2f, 23f), new Vector2(5f, 36f),
            new Vector2(9f, 43f), new Vector2(14f, 46f), new Vector2(21f, 35f),
            new Vector2(29f, 28f), new Vector2(38f, 16f), new Vector2(44f, 0f)
        };

        private TrayRimPass pass;
        private float spread = 1f;

        public void SetPass(TrayRimPass value)
        {
            pass = value;
            spread = pass == TrayRimPass.InnerGlow ? 0.72f : 1f;
            SetVerticesDirty();
        }

        public void UpdatePulse(float progress)
        {
            if (pass != TrayRimPass.InnerGlow)
                return;

            spread = Mathf.Lerp(0.72f, 1.05f, progress);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (sprite == null)
                return;

            Rect rect = GetPixelAdjustedRect();
            float halfExtent = Mathf.Min(rect.width, rect.height) * 0.5f;
            float radius = Mathf.Min(CornerRadius, halfExtent);
            if (radius <= 0f)
                return;

            Vector2[] profile = pass switch
            {
                TrayRimPass.CyanBand => CyanBandProfile,
                TrayRimPass.InnerGlow => InnerGlowProfile,
                _ => EdgeProfile
            };
            float innerRadius = Mathf.Min(4f, radius * 0.25f);
            float insetScale = Mathf.Min(radius / CornerRadius * spread,
                (halfExtent - innerRadius) / profile[profile.Length - 1].x);

            Vector4 uv = DataUtility.GetOuterUV(sprite);
            float u = (uv.x + uv.z) * 0.5f;
            for (int contour = 0; contour < profile.Length; contour++)
            {
                Vector2 sample = profile[contour];
                float inset = sample.x * insetScale;
                float contourRadius = Mathf.Max(innerRadius, radius - inset);
                float centerInset = inset + contourRadius;
                float v = Mathf.Lerp(uv.w, uv.y, (sample.y + 0.5f) / 256f);
                Vector2 texturePoint = new Vector2(u, v);

                for (int corner = 0; corner < 4; corner++)
                {
                    float x = corner == 0 || corner == 3 ? rect.xMin + centerInset : rect.xMax - centerInset;
                    float y = corner < 2 ? rect.yMin + centerInset : rect.yMax - centerInset;
                    Vector2 center = new Vector2(x, y);
                    for (int step = 0; step < VerticesPerCorner; step++)
                    {
                        Vector2 direction = ArcDirections[corner * VerticesPerCorner + step];
                        mesh.AddVert(center + direction * contourRadius, color, texturePoint);
                    }
                }
            }

            for (int contour = 0; contour < profile.Length - 1; contour++)
            {
                int outer = contour * VerticesPerContour;
                int inner = outer + VerticesPerContour;
                for (int vertex = 0; vertex < VerticesPerContour; vertex++)
                {
                    int next = (vertex + 1) % VerticesPerContour;
                    mesh.AddTriangle(outer + vertex, inner + vertex, inner + next);
                    mesh.AddTriangle(outer + vertex, inner + next, outer + next);
                }
            }
        }

        private static Vector2[] CreateArcDirections()
        {
            var directions = new Vector2[VerticesPerContour];
            for (int corner = 0; corner < 4; corner++)
            {
                for (int step = 0; step < VerticesPerCorner; step++)
                {
                    float angle = (2f + corner + (float)step / ArcSegments) * (Mathf.PI * 0.5f);
                    directions[corner * VerticesPerCorner + step] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                }
            }
            return directions;
        }
    }
}
