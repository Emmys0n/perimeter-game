using UnityEngine;
using UnityEngine.UI;

namespace Perimeter
{
    internal sealed class BoardStar : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            var rect = GetPixelAdjustedRect();
            var center = rect.center;
            var size = Mathf.Min(rect.width, rect.height) / 2;
            vertices.AddVert(center, color, Vector2.zero);
            for (var point = 0; point < 10; point++)
            {
                var angle = Mathf.PI / 2 + point * Mathf.PI / 5;
                var radius = point % 2 == 0 ? size : size * .43f;
                var vertex = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                vertices.AddVert(vertex, color, Vector2.zero);
                vertices.AddTriangle(0, point + 1, (point + 1) % 10 + 1);
            }
        }
    }
}
