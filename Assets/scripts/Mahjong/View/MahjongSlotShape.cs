using UnityEngine;
using UnityEngine.UI;

namespace MahjongGame.View
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MahjongSlotShape : MaskableGraphic
    {
        private const int SegmentsPerCorner = 6;
        private const int PointsPerCorner = SegmentsPerCorner + 1;
        private const int PointCount = PointsPerCorner * 4;
        [SerializeField, Min(0f)] private float radius;
        [SerializeField, Min(0f)] private float thickness;
        private bool arch;

        public void Configure(float cornerRadius, float borderThickness)
        {
            radius = cornerRadius;
            thickness = borderThickness;
            SetVerticesDirty();
        }

        public void UseArch()
        {
            arch = true;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f)
                return;

            if (arch)
            {
                AddArch(mesh, rect);
                return;
            }

            float rounded = Mathf.Min(radius, rect.width * 0.5f, rect.height * 0.5f);
            bool outline = thickness > 0f && rect.width > thickness * 2f && rect.height > thickness * 2f;
            AddPerimeter(mesh, rect, rounded);
            if (outline)
            {
                var inset = Rect.MinMaxRect(rect.xMin + thickness, rect.yMin + thickness,
                    rect.xMax - thickness, rect.yMax - thickness);
                AddPerimeter(mesh, inset, Mathf.Max(0f, rounded - thickness));
            }
            else
            {
                mesh.AddVert(rect.center, color, Vector2.zero);
            }

            for (int i = 0; i < PointCount; i++)
            {
                int next = (i + 1) % PointCount;
                int inner = outline ? i + PointCount : PointCount;
                mesh.AddTriangle(i, inner, next);
                if (outline)
                    mesh.AddTriangle(next, i + PointCount, next + PointCount);
            }
        }

        private void AddArch(VertexHelper mesh, Rect rect)
        {
            const int segments = 32;
            var outer = new Vector2(rect.width * 0.5f, rect.height);
            Vector2 inner = outer - Vector2.one * thickness;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI / segments;
                Vector2 radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(Vector2.Scale(radial, outer), color, Vector2.zero);
                mesh.AddVert(Vector2.Scale(radial, inner), color, Vector2.zero);
                if (i == 0)
                    continue;

                int next = i * 2;
                mesh.AddTriangle(next - 2, next - 1, next);
                mesh.AddTriangle(next, next - 1, next + 1);
            }
        }

        private void AddPerimeter(VertexHelper mesh, Rect rect, float cornerRadius)
        {
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 center = rect.center;
                center.x += (corner == 0 || corner == 3 ? 1f : -1f) * (rect.width * 0.5f - cornerRadius);
                center.y += (corner <= 1 ? 1f : -1f) * (rect.height * 0.5f - cornerRadius);
                for (int point = 0; point < PointsPerCorner; point++)
                {
                    float angle = (corner + (float)point / SegmentsPerCorner) * (Mathf.PI * 0.5f);
                    Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * cornerRadius;
                    mesh.AddVert(center + offset, color, Vector2.zero);
                }
            }
        }
    }
}
