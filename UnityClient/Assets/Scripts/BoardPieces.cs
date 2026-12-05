using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    internal sealed class BoardLock : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            var rect = GetPixelAdjustedRect();
            var w = rect.width;
            var h = rect.height;
            var x = rect.xMin;
            var y = rect.yMin;
            BoardMesh.Box(vertices, x, y, w, h * .59f, color);
            BoardMesh.Box(vertices, x + w * .20f, y + h * .50f, w * .15f, h * .32f, color);
            BoardMesh.Box(vertices, x + w * .65f, y + h * .50f, w * .15f, h * .32f, color);
            BoardMesh.Box(vertices, x + w * .29f, y + h * .78f, w * .42f, h * .15f, color);
            BoardMesh.Box(vertices, x + w * .42f, y + h * .16f, w * .16f, h * .22f, Hex("#4D2431"));
        }
    }

    internal sealed class BoardBanknote : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            var rect = GetPixelAdjustedRect();
            var ink = Hex("#1C694F");
            var paper = Hex("#C5E8AF");
            var green = Hex("#44885B");

            Box(.10f, .15f, .90f, .85f, ink);
            Box(.15f, .24f, .80f, .52f, green);
            Box(0, 0, .90f, .85f, ink);
            Box(.05f, .09f, .80f, .67f, paper);

            var radius = rect.height * .19f;
            var center = Point(.45f, .425f);
            BoardMesh.Disc(vertices, center, radius, green);
            BoardMesh.Disc(vertices, center, radius * .64f, paper);
            BoardMesh.Disc(vertices, Point(.19f, .425f), radius * .27f, green);
            BoardMesh.Disc(vertices, Point(.71f, .425f), radius * .27f, green);

            Vector2 Point(float x, float y) => new(rect.xMin + rect.width * x, rect.yMin + rect.height * y);

            void Box(float x, float y, float width, float height, Color fill)
            {
                var position = Point(x, y);
                BoardMesh.Box(vertices, position.x, position.y, rect.width * width, rect.height * height, fill);
            }
        }
    }

    internal sealed class BoardDiamond : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            var rect = GetPixelAdjustedRect();
            var bottom = new Vector2(rect.center.x, rect.yMin + rect.height * .12f);
            var left = new Vector2(rect.xMin, rect.center.y);
            var right = new Vector2(rect.xMax, rect.center.y);
            var topLeft = new Vector2(rect.xMin + rect.width * .20f, rect.yMax - rect.height * .16f);
            var topRight = new Vector2(rect.xMax - rect.width * .20f, topLeft.y);
            var center = rect.center;
            BoardMesh.Triangle(vertices, left, center, topLeft, Hex("#507EE6"));
            BoardMesh.Triangle(vertices, topLeft, center, topRight, Hex("#85E2FB"));
            BoardMesh.Triangle(vertices, topRight, center, right, Hex("#54B9ED"));
            BoardMesh.Triangle(vertices, left, bottom, center, Hex("#315DC9"));
            BoardMesh.Triangle(vertices, center, bottom, right, Hex("#3599D8"));
        }
    }

    internal sealed class BoardCrown : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            var rect = GetPixelAdjustedRect();
            var baseY = rect.yMin + rect.height * .2f;
            BoardMesh.Box(vertices, rect.xMin, rect.yMin, rect.width, rect.height * .22f, color);
            for (var point = 0; point < 3; point++)
            {
                var width = rect.width / 3;
                var x = rect.xMin + point * width;
                var tipY = rect.yMax - (point == 1 ? 0 : rect.height * .17f);
                BoardMesh.Triangle(vertices, new Vector2(x, baseY), new Vector2(x + width, baseY),
                    new Vector2(x + width / 2, tipY), color);
            }
        }
    }

    internal sealed class BoardJailHalf : MonoBehaviour, ICanvasRaycastFilter
    {
        public bool Rest { get; set; }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            var area = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screenPoint, eventCamera, out var point))
                return false;

            var rect = area.rect;
            var right = (point.x - rect.xMin) / rect.width;
            var above = (point.y - rect.yMin) / rect.height;
            return Rest == (right + above >= 1);
        }
    }

    internal sealed class BoardPawn : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            var rect = GetPixelAdjustedRect();
            var radius = Mathf.Min(rect.width, rect.height) / 2;
            BoardMesh.Disc(vertices, rect.center, radius, Color.black);
            BoardMesh.Disc(vertices, rect.center, radius * .77f, color);
        }
    }

    internal sealed class BoardJail : MaskableGraphic
    {
        private static readonly Color Jail = Hex("#CFDAEB");
        private static readonly Color Rest = Hex("#FFE8CF");
        private static readonly Color Divider = Hex("#8494AA");
        private static readonly Color Steel = Hex("#25374F");
        private static readonly Color Pastry = Hex("#A85427");
        private static readonly Color Glaze = Hex("#EB7C67");
        private static readonly Color Sprinkles = Hex("#FFEDAD");

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            var rect = GetPixelAdjustedRect();
            var topLeft = new Vector2(rect.xMin, rect.yMax);
            var bottomRight = new Vector2(rect.xMax, rect.yMin);
            var seam = new Vector2(rect.height, rect.width).normalized * .6f;
            BoardMesh.Triangle(vertices, topLeft, new Vector2(rect.xMin, rect.yMin), bottomRight, Jail);
            BoardMesh.Triangle(vertices, topLeft, bottomRight, new Vector2(rect.xMax, rect.yMax), Rest);
            BoardMesh.Triangle(vertices, topLeft - seam, bottomRight - seam, topLeft + seam, Divider);
            BoardMesh.Triangle(vertices, topLeft + seam, bottomRight - seam, bottomRight + seam, Divider);

            var iconSize = Mathf.Min(rect.width, rect.height) * .25f;
            var left = rect.xMin + rect.width * .45f - iconSize / 2;
            var bottom = rect.yMin + rect.height * .29f - iconSize / 2;
            var bar = iconSize * .12f;
            BoardMesh.Box(vertices, left, bottom, iconSize, bar, Steel);
            BoardMesh.Box(vertices, left, bottom + iconSize - bar, iconSize, bar, Steel);
            for (var index = 0; index < 4; index++)
                BoardMesh.Box(vertices, left + index * (iconSize - bar) / 3, bottom, bar, iconSize, Steel);

            var donut = new Vector2(rect.xMin + rect.width * .55f, rect.yMin + rect.height * .79f);
            BoardMesh.Disc(vertices, donut, iconSize / 2, Pastry);
            BoardMesh.Disc(vertices, donut, iconSize * .41f, Glaze);
            BoardMesh.Disc(vertices, donut, iconSize * .15f, Rest);
            BoardMesh.Disc(vertices, donut + iconSize * new Vector2(-.28f, .09f), iconSize * .055f, Sprinkles);
            BoardMesh.Disc(vertices, donut + iconSize * new Vector2(.2f, .21f), iconSize * .055f, Sprinkles);
            BoardMesh.Disc(vertices, donut + iconSize * new Vector2(.2f, -.21f), iconSize * .055f, Sprinkles);
        }
    }

    internal static class BoardMesh
    {
        public static void Disc(VertexHelper vertices, Vector2 center, float radius, Color color)
        {
            const int segments = 32;
            var first = vertices.currentVertCount;
            vertices.AddVert(center, color, Vector2.zero);
            for (var index = 0; index < segments; index++)
            {
                var angle = index * (2 * Mathf.PI / segments);
                vertices.AddVert(center + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), color, Vector2.zero);
                vertices.AddTriangle(first, first + 1 + index, first + 1 + (index + 1) % segments);
            }
        }

        public static void Triangle(VertexHelper vertices, Vector2 a, Vector2 b, Vector2 c, Color color)
        {
            var first = vertices.currentVertCount;
            vertices.AddVert(a, color, Vector2.zero);
            vertices.AddVert(b, color, Vector2.zero);
            vertices.AddVert(c, color, Vector2.zero);
            vertices.AddTriangle(first, first + 1, first + 2);
        }

        public static void Box(VertexHelper vertices, float x, float y, float width, float height, Color color)
        {
            var bottomLeft = new Vector2(x, y);
            var topRight = new Vector2(x + width, y + height);
            Triangle(vertices, bottomLeft, new Vector2(x + width, y), topRight, color);
            Triangle(vertices, bottomLeft, topRight, new Vector2(x, y + height), color);
        }
    }
}
