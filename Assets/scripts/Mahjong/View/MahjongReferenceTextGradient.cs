using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MahjongGame.View
{
    public sealed class MahjongReferenceTextGradient : BaseMeshEffect
    {
        public Color topColor = Color.white;
        public Color bottomColor = Color.white;

        private readonly List<UIVertex> vertices = new List<UIVertex>();

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount == 0) return;

            vertices.Clear();
            mesh.GetUIVertexStream(vertices);

            // The triangle stream has six vertices per glyph.
            for (int glyph = 0; glyph + 5 < vertices.Count; glyph += 6)
            {
                float bottom = float.MaxValue;
                float top = float.MinValue;
                for (int i = glyph; i < glyph + 6; i++)
                {
                    float y = vertices[i].position.y;
                    bottom = Mathf.Min(bottom, y);
                    top = Mathf.Max(top, y);
                }

                float height = Mathf.Max(0.0001f, top - bottom);
                for (int i = glyph; i < glyph + 6; i++)
                {
                    UIVertex vertex = vertices[i];
                    float relativeHeight = (vertex.position.y - bottom) / height;
                    vertex.color = (Color)vertex.color * Color.Lerp(bottomColor, topColor, relativeHeight);
                    vertices[i] = vertex;
                }
            }

            mesh.Clear();
            mesh.AddUIVertexTriangleStream(vertices);
        }
    }
}
