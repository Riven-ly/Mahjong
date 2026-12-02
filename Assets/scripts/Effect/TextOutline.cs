using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

[AddComponentMenu("UI/Effects/Text Outline")]
[DisallowMultipleComponent]
[RequireComponent(typeof(Text))]
public sealed class TextOutline : Outline
{
    // A following Shadow can double the mesh before VertexHelper fills it.
    const int VertexBudget = (65000 - 1) / 2;
    const float Diagonal = 0.70710678f;
    const float Cos22 = 0.92387953f;
    const float Sin22 = 0.38268343f;

    // The first four and eight offsets are also evenly spaced around the glyph.
    static readonly Vector2[] Directions =
    {
        Vector2.right, Vector2.up, Vector2.left, Vector2.down,
        new Vector2(Diagonal, Diagonal), new Vector2(-Diagonal, Diagonal),
        new Vector2(-Diagonal, -Diagonal), new Vector2(Diagonal, -Diagonal),
        new Vector2(Cos22, Sin22), new Vector2(Sin22, Cos22),
        new Vector2(-Sin22, Cos22), new Vector2(-Cos22, Sin22),
        new Vector2(-Cos22, -Sin22), new Vector2(-Sin22, -Cos22),
        new Vector2(Sin22, -Cos22), new Vector2(Cos22, -Sin22)
    };

    public override void ModifyMesh(VertexHelper vertexHelper)
    {
        Vector2 distance = effectDistance;
        int sourceVertexCount = vertexHelper.currentIndexCount;
        if (!IsActive() || sourceVertexCount == 0 || distance == Vector2.zero || effectColor.a <= 0f)
            return;

        int availableCopies = VertexBudget / sourceVertexCount - 1;
        int copies = availableCopies >= Directions.Length ? Directions.Length
            : availableCopies >= 8 ? 8
            : availableCopies >= 4 ? 4 : 0;
        if (copies == 0)
            return;

        var vertices = ListPool<UIVertex>.Get();
        try
        {
            vertexHelper.GetUIVertexStream(vertices);
            int neededCapacity = sourceVertexCount * (copies + 1);
            if (vertices.Capacity < neededCapacity)
                vertices.Capacity = neededCapacity;

            Color32 color = effectColor;
            for (int i = 0; i < copies; i++)
            {
                Vector2 direction = Directions[i];
                // A zero axis makes the two mirrored samples identical.
                if ((distance.x == 0f && direction.x < 0f) || (distance.y == 0f && direction.y < 0f))
                    continue;

                Vector2 offset = Vector2.Scale(distance, direction);
                if (offset == Vector2.zero)
                    continue;

                int end = vertices.Count;
                ApplyShadowZeroAlloc(vertices, color, end - sourceVertexCount, end, offset.x, offset.y);
            }

            vertexHelper.Clear();
            vertexHelper.AddUIVertexTriangleStream(vertices);
        }
        finally
        {
            ListPool<UIVertex>.Release(vertices);
        }
    }
}
