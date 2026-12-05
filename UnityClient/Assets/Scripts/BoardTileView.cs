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
        private readonly PrototypeUi ui;
        private readonly Dictionary<string, Texture2D> images = new(StringComparer.Ordinal);

        public BoardTileView(PrototypeUi ui) => this.ui = ui;

        public (Image Border, RectTransform Art, float ArtWidth, float ArtHeight) Draw(RectTransform board,
            BoardDefinition definition, int index, float step, BoardSkin skin, int? ownerSeat, bool selected, Action select)
        {
            var cell = definition.Cells[index];
            var (x, y) = definition.GridPosition(index);
            var palette = skin.Palette;
            var edge = ui.Panel(board, skin.CellName(cell), x * step + 1, y * step + 1,
                step - 2, step - 2, Hex(selected ? palette.accent : palette.line));
            var size = step - 6;
            var tile = ui.Panel(edge, "Cell face", 2, 2, size, size, Hex(cell.IsProperty ? palette.raised : palette.special));
            var side = cell.IsProperty ? PriceSide(x, y, definition.SideLength - 1) : BoardSide.None;
            var price = cell.IsProperty ? cell.Price : (int?)null;
            if (ownerSeat.HasValue && cell.IsProperty) price = cell.Rent;

            var band = side == BoardSide.None ? 0f : Mathf.Clamp(size * .26f, 9f, 14f);
            var vertical = side is BoardSide.Left or BoardSide.Right;
            var artWidth = vertical ? size - band : size;
            var artHeight = vertical ? size : size - band;
            var art = ui.Box(tile, "Cell artwork", side == BoardSide.Left ? band : 0, side == BoardSide.Top ? band : 0,
                artWidth, artHeight);
            DrawArt(art, cell, skin, 2, 2, artWidth - 4, artHeight - 4);

            if (price.HasValue)
            {
                var priceColor = ownerSeat.HasValue ? skin.TokenColor(ownerSeat.Value) : skin.GroupColor(cell.GroupId);
                var priceX = side == BoardSide.Right ? size - band : 0;
                var priceY = side == BoardSide.Bottom ? size - band : 0;
                var strip = ui.Panel(tile, "Price strip", priceX, priceY, vertical ? band : size, vertical ? size : band,
                    Hex(priceColor));
                var label = ui.Label(strip, price.Value.ToString(CultureInfo.InvariantCulture), 0, 0,
                    size, band, size < 42 ? 8 : 10, Hex(palette.background), FontStyle.Bold, TextAnchor.MiddleCenter);
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(.5f, .5f);
                label.rectTransform.anchoredPosition = Vector2.zero;
                if (vertical)
                    label.rectTransform.localEulerAngles = new Vector3(0, 0, side == BoardSide.Left ? 90 : -90);
            }

            ui.Button(edge, () => select());
            return (edge.GetComponent<Image>(), art, artWidth, artHeight);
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

        private enum BoardSide { None, Top, Right, Bottom, Left }
    }
}
