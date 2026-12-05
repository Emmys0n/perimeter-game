using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    internal static class InterfaceTheme
    {
        public static readonly Color Background = Hex("#0D1524");
        public static readonly Color Panel = Hex("#172236");
        public static readonly Color Raised = Hex("#243148");
        public static readonly Color Recess = Hex("#111C2E");
        public static readonly Color Line = Hex("#34455D");
        public static readonly Color Ink = Hex("#F6F1E8");
        public static readonly Color Muted = Hex("#ACBCD3");
        public static readonly Color Amber = Hex("#FFD08A");
        public static readonly Color Mint = Hex("#8BD5C3");
        public static readonly Color Coral = Hex("#FFAE9F");
        private static readonly Dictionary<string, Sprite> Illustrations = new Dictionary<string, Sprite>();

        public static void Brand(PrototypeUi ui, RectTransform parent, float x, float y)
        {
            var mark = ui.Surface(parent, "Знак Периметра", x, y, 36, 36, Amber);
            ui.Panel(mark, "Контур", 6, 6, 24, 24, Background);
            ui.Panel(mark, "Угол", 18, 6, 12, 12, Amber);
            ui.Panel(mark, "Фишка", 14, 14, 8, 8, Amber);
            ui.Label(parent, "ПЕРИМЕТР", x + 49, y, 180, 36, 22, Ink, FontStyle.Bold);
        }

        public static Sprite Illustration(string id)
        {
            if (Illustrations.TryGetValue(id, out var sprite)) return sprite;
            var asset = Resources.Load<TextAsset>("InterfaceArt/" + id);
            if (asset == null) return null;
            var boardIcons = id is "BoardIcons" or "BrandLogos";
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, boardIcons)
            {
                name = id,
                filterMode = boardIcons ? FilterMode.Trilinear : FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            if (!ImageConversion.LoadImage(texture, asset.bytes, true))
            {
                Object.Destroy(texture);
                return null;
            }

            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f),
                100, 0, SpriteMeshType.FullRect);
            sprite.name = id;
            Illustrations.Add(id, sprite);
            return sprite;
        }

        public static void Cover(PrototypeUi ui, RectTransform parent, Sprite art,
            float x, float y, float width, float height, Color tint, float verticalFocus = .5f)
        {
            if (art == null) return;

            var viewport = ui.Box(parent, art.name, x, y, width, height);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scale = Mathf.Max(width / art.rect.width, height / art.rect.height);
            var imageWidth = art.rect.width * scale;
            var imageHeight = art.rect.height * scale;
            var box = ui.Box(viewport, "Иллюстрация", (width - imageWidth) / 2,
                (height - imageHeight) * (1 - verticalFocus), imageWidth, imageHeight);
            var image = box.gameObject.AddComponent<Image>();
            image.sprite = art;
            image.color = tint;
            image.raycastTarget = false;
        }

        public static void Restrict(Text label)
        {
            label.verticalOverflow = VerticalWrapMode.Truncate;
        }
    }
}
