using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    internal sealed class BoardTileView
    {
        public const float PriceMargin = 16f;
        private const float PriceGap = 2f;
        private readonly PrototypeUi ui;
        private readonly Dictionary<string, Texture2D> images = new(StringComparer.Ordinal);

        public BoardTileView(PrototypeUi ui) => this.ui = ui;

        public (Image Border, RectTransform Art, float ArtSize) Draw(RectTransform board,
            BoardDefinition definition, int index, float step, BoardSkin skin, int? ownerSeat, bool selected,
            Action select, bool mortgaged = false, string labelOverride = null)
        {
            var cell = definition.Cells[index];
            var (x, y) = definition.GridPosition(index);
            var palette = skin.Palette;
            var edgeSize = step - 2;
            var edge = ui.Panel(board, skin.CellName(cell), x * step + 1, y * step + 1,
                edgeSize, edgeSize, Hex(selected ? palette.accent : palette.line));
            var size = edgeSize - 4;
            var tile = ui.Panel(edge, "Cell face", 2, 2, size, size, Hex(cell.IsProperty ? palette.raised : palette.special));
            if (labelOverride != null || skin.CellImage(cell) == BoardSkin.DefaultCellImage)
            {
                var caption = ui.Label(tile, labelOverride ?? skin.CellLabel(cell), 3, 5, size - 6, size - 13,
                    size < 36 ? 8 : 10, Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
                caption.verticalOverflow = VerticalWrapMode.Truncate;
                caption.resizeTextForBestFit = true;
                caption.resizeTextMinSize = 7;
                caption.resizeTextMaxSize = size < 36 ? 8 : 10;
            }
            else
                DrawArt(tile, cell, skin, 2, 2, size - 4, size - 4);
            if (cell.IsProperty)
                ui.Panel(tile, "Group color", 0, 9, 2, size - 19, Hex(skin.GroupColor(cell.GroupId)));
            ui.Button(edge, () => select());
            if (cell.IsProperty)
            {
                var priceColor = ownerSeat.HasValue ? skin.TokenColor(ownerSeat.Value) : skin.GroupColor(cell.GroupId);
                var price = ownerSeat.HasValue ? (mortgaged ? 0 : cell.Rent) : cell.Price;
                DrawPrice(edge, PriceSide(x, y, definition.SideLength - 1), edgeSize, price, priceColor, palette.background, select);
            }

            return (edge.GetComponent<Image>(), tile, size);
        }

        private void DrawPrice(RectTransform edge, BoardSide side, float length, int price, string background, string ink, Action select)
        {
            var band = Mathf.Clamp(length * .24f, 9f, PriceMargin - PriceGap);
            var vertical = side is BoardSide.Left or BoardSide.Right;
            var (x, y) = side switch
            {
                BoardSide.Top => (0f, -band - PriceGap),
                BoardSide.Bottom => (0f, length + PriceGap),
                BoardSide.Left => (-band - PriceGap, 0f),
                _ => (length + PriceGap, 0f)
            };
            var strip = ui.Panel(edge, "Price strip", x, y, vertical ? band : length, vertical ? length : band, Hex(background));
            var label = ui.Label(strip, price.ToString(CultureInfo.InvariantCulture), 0, 0,
                length, band, length < 42 ? 8 : 10, Hex(ink), FontStyle.Bold, TextAnchor.MiddleCenter);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(.5f, .5f);
            label.rectTransform.anchoredPosition = Vector2.zero;
            if (vertical)
                label.rectTransform.localEulerAngles = new Vector3(0, 0, side == BoardSide.Left ? 90 : -90);
            ui.Button(strip, () => select());
        }

        public void DrawArt(RectTransform parent, BoardCell cell, BoardSkin skin, float x, float y, float width, float height)
        {
            var texture = Load(skin.CellImage(cell));
            if (texture == null) return;
            var scale = Mathf.Min(width / texture.width, height / texture.height);
            var artWidth = texture.width * scale;
            var artHeight = texture.height * scale;
            var box = ui.Box(parent, "Cell image", x + (width - artWidth) / 2, y + (height - artHeight) / 2, artWidth, artHeight);
            var image = box.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
        }

        private Texture2D Load(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) id = BoardSkin.DefaultCellImage;
            if (images.TryGetValue(id, out var cached)) return cached;

            var texture = Resources.Load<Texture2D>("BoardCellImages/" + id);
            if (texture == null && id != BoardSkin.DefaultCellImage)
                texture = Load(BoardSkin.DefaultCellImage);
            images.Add(id, texture);
            return texture;
        }

        private static BoardSide PriceSide(int x, int y, int edge)
        {
            if (y == 0) return BoardSide.Top;
            if (y == edge) return BoardSide.Bottom;
            return x == 0 ? BoardSide.Left : BoardSide.Right;
        }

        private enum BoardSide { Top, Right, Bottom, Left }
    }
}
