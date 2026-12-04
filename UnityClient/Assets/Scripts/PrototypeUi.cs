using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Perimeter
{
    internal sealed class PrototypeUi
    {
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
            input.text = initial ?? "";
            if (!string.IsNullOrEmpty(placeholder))
                input.placeholder = Label(field, placeholder, 12, 0, width - 24, height, 15, Hex("#A8B4B5"));
            return input;
        }
    }
}
