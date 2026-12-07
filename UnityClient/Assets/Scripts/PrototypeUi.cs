using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Perimeter
{
    internal sealed class PrototypeUi
    {
        private static Sprite roundedSurface;
        private readonly Font regularFont = Resources.Load<Font>("Fonts/SourceSans3-Regular");
        private readonly Font boldFont = Resources.Load<Font>("Fonts/SourceSans3-Bold");

        public static Color Hex(string value)
        {
            ColorUtility.TryParseHtmlString(value, out var color);
            return color;
        }

        public RectTransform Box(Transform parent, string name, float x, float y, float width, float height)
        {
            var box = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            box.SetParent(parent, false);
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0, 1);
            box.anchoredPosition = new Vector2(x, -y);
            box.sizeDelta = new Vector2(width, height);
            return box;
        }

        public RectTransform Panel(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var box = Box(parent, name, x, y, width, height);
            var image = box.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return box;
        }

        public static Texture2D LoadResourceTexture(string path, string name, bool mipmaps = false)
        {
            var asset = Resources.Load<TextAsset>(path);
            if (asset == null) return null;

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipmaps)
            {
                name = name,
                filterMode = mipmaps ? FilterMode.Trilinear : FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            if (ImageConversion.LoadImage(texture, asset.bytes, true)) return texture;
            Object.Destroy(texture);
            return null;
        }

        public void FitTexture(RectTransform parent, Texture2D texture, float x, float y, float width, float height)
        {
            var scale = Mathf.Min(width / texture.width, height / texture.height);
            var artWidth = texture.width * scale;
            var artHeight = texture.height * scale;
            var box = Box(parent, texture.name, x + (width - artWidth) / 2, y + (height - artHeight) / 2, artWidth, artHeight);
            var image = box.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
        }

        public RectTransform Surface(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var surface = Panel(parent, name, x, y, width, height, color);
            StyleSurface(surface.GetComponent<Image>());
            return surface;
        }

        public static void StyleSurface(Image image)
        {
            roundedSurface ??= CreateRoundedSurface();
            image.sprite = roundedSurface;
            image.type = Image.Type.Sliced;
        }

        private static Sprite CreateRoundedSurface()
        {
            const int size = 24;
            const float radius = 8;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "UI surface" };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var dx = Mathf.Max(0, Mathf.Abs(x + .5f - size / 2f) - (size / 2f - radius));
                var dy = Mathf.Max(0, Mathf.Abs(y + .5f - size / 2f) - (size / 2f - radius));
                var alpha = Mathf.Clamp01(radius + .5f - Mathf.Sqrt(dx * dx + dy * dy));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255));
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100, 0,
                SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        public Text Label(Transform parent, string value, float x, float y, float width, float height,
            int size, Color color, FontStyle style = FontStyle.Normal, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var box = Box(parent, value, x, y, width, height);
            var text = box.gameObject.AddComponent<Text>();
            text.font = style == FontStyle.Bold ? boldFont : regularFont;
            text.fontSize = size;
            text.alignment = alignment;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = color;
            text.text = value;
            text.raycastTarget = false;
            return text;
        }

        public Button Button(RectTransform box, UnityAction onClick)
        {
            var image = box.GetComponent<Image>();
            image.raycastTarget = true;

            var button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = Hex("#DBE0E3");
            colors.selectedColor = Color.white;
            colors.pressedColor = Hex("#B4C2C9");
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.onClick.AddListener(onClick);
            return button;
        }

        public InputField Field(Transform parent, string name, float x, float y, float width, float height,
            Color background, Color ink, int limit, bool password = false, string initial = null, string placeholder = null)
        {
            var field = Panel(parent, name, x, y, width, height, background);
            var image = field.GetComponent<Image>();
            image.raycastTarget = true;
            var value = Label(field, "", 12, 0, width - 24, height, 17, ink);
            value.verticalOverflow = VerticalWrapMode.Truncate;
            value.horizontalOverflow = HorizontalWrapMode.Overflow;
            var input = field.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.textComponent = value;
            input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.Standard;
            input.asteriskChar = '•';
            input.characterLimit = limit;
            if (!string.IsNullOrEmpty(placeholder))
                input.placeholder = Label(field, placeholder, 12, 0, width - 24, height, 15, Hex("#A8B4B5"));
            input.text = initial ?? "";
            return input;
        }
    }
}
