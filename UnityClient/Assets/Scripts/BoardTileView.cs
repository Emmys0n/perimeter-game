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
        private static readonly Color Paper = Hex("#FCF8EF");
        private static readonly Color TileInk = Hex("#19263B");
        private static Sprite[] atlasIcons;
        private static Dictionary<string, Sprite> brandIcons;
        private readonly PrototypeUi ui;
        private readonly Dictionary<string, Texture2D> images = new(StringComparer.Ordinal);

        public BoardTileView(PrototypeUi ui) => this.ui = ui;

        public (Image Border, RectTransform Art, float ArtSize, float ArtHeight) Draw(RectTransform board,
            BoardDefinition definition, int index, float step, BoardSkin skin, int? ownerSeat, bool selected,
            Action select, bool mortgaged = false, string labelOverride = null, int level = 0, string activeCorner = null,
            Action selectRest = null, string rentCaption = null, Texture2D cosmeticArt = null)
        {
            var cell = definition.Cells[index];
            var (x, y) = definition.GridPosition(index);
            if (definition.ClockwiseFromTopLeft)
                return DrawPerimeterTile(board, definition, cell, x, y, step, skin, ownerSeat, selected, select,
                    mortgaged, labelOverride, level, activeCorner, selectRest, rentCaption, cosmeticArt);

            var palette = skin.Palette;
            var edgeSize = step - 2;
            var edge = ui.Panel(board, skin.CellName(cell), x * step + 1, y * step + 1,
                edgeSize, edgeSize, Hex(selected ? palette.accent : palette.line));
            var size = edgeSize - 4;
            var tile = ui.Panel(edge, "Cell face", 2, 2, size, size, Hex(cell.IsProperty ? palette.raised : palette.special));
            if (cosmeticArt != null)
            {
                ui.FitTexture(tile, cosmeticArt, 3, 3, size - 6, size - 15);
                var caption = ui.Label(tile, skin.CellLabel(cell), 2, size - 13, size - 4, 12, 8,
                    Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
                caption.resizeTextForBestFit = true;
                caption.resizeTextMinSize = 6;
                caption.resizeTextMaxSize = 8;
                caption.verticalOverflow = VerticalWrapMode.Truncate;
            }
            else if (labelOverride != null || skin.CellImage(cell) == BoardSkin.DefaultCellImage)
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
                DrawPrice(edge, PriceSide(x, y, definition.SideLength - 1), edgeSize, edgeSize, price, priceColor,
                    Hex(palette.background), select, false);
            }

            return (edge.GetComponent<Image>(), tile, size, size);
        }

        public static float CornerDepth(float step) => step * 1.55f;

        private (Image Border, RectTransform Art, float ArtSize, float ArtHeight) DrawPerimeterTile(RectTransform board,
            BoardDefinition definition, BoardCell cell, int x, int y, float step, BoardSkin skin, int? ownerSeat,
            bool selected, Action select, bool mortgaged, string labelOverride, int level, string activeCorner, Action selectRest,
            string rentCaption, Texture2D cosmeticArt)
        {
            var last = definition.SideLength - 1;
            var cornerDepth = CornerDepth(step);
            var regular = (step * definition.SideLength - 2 * cornerDepth) / (last - 1);
            var outerWidth = Depth(x) - 1.5f;
            var outerHeight = Depth(y) - 1.5f;
            var edge = ui.Panel(board, skin.CellName(cell), Origin(x) + .75f, Origin(y) + .75f, outerWidth, outerHeight,
                Hex(selected ? skin.Palette.accent : skin.Palette.line));
            var width = outerWidth - 3;
            var height = outerHeight - 3;
            var faceColor = ownerSeat.HasValue ? Color.Lerp(Paper, Hex(skin.TokenColor(ownerSeat.Value)), .58f) : Paper;
            var tile = ui.Panel(edge, "Лицевая сторона", 1.5f, 1.5f, width, height, faceColor);

            var label = labelOverride ?? skin.CellLabel(cell);
            var brand = skin.CellBrand(cell);
            if (cosmeticArt != null)
            {
                const float labelHeight = 12f;
                ui.FitTexture(tile, cosmeticArt, 4, 4, width - 8, height - labelHeight - 6);
                TileLabel(tile, label, 2, height - labelHeight - 1, width - 4, labelHeight, 9);
            }
            else if (cell.EffectId is "penalty" or "detention" or "detention-release")
                DrawJail(tile, width, height);
            else if (cell.EffectId is "fee" or "diamond")
                DrawFee(tile, cell, width, height);
            else if (cell.EffectId == "event")
                DrawIcon(tile, cell, activeCorner, 3, 3, width - 6, height - 6);
            else if (cell.IsProperty && LoadBrandIcon(brand) is { } logo)
                DrawCenteredIcon(tile, logo, 4, 4, width - 8, height - 8, rotateWide: true);
            else if (cell.IsProperty && width > height)
            {
                var iconWidth = height - 6;
                DrawIcon(tile, cell, activeCorner, 2, 3, iconWidth, height - 6, brand);
                TileLabel(tile, label, iconWidth + 2, 1, width - iconWidth - 5, height - 2, 10);
            }
            else
            {
                var labelHeight = cell.IsProperty ? 15f : 17f;
                DrawIcon(tile, cell, activeCorner, 3, 4, width - 6, height - labelHeight - 5, brand);
                TileLabel(tile, label, 1, height - labelHeight - 1, width - 2, labelHeight,
                    width >= cornerDepth - 5 ? 11 : 9);
            }

            if (selectRest == null)
                ui.Button(edge, () => select());
            else
            {
                AddJailHalf(tile, width, height, false, select);
                AddJailHalf(tile, width, height, true, selectRest);
            }
            if (cell.IsProperty)
            {
                var price = ownerSeat.HasValue ? (mortgaged ? 0 : cell.RentAtLevel(level)) : cell.Price;
                DrawPrice(edge, PriceSide(x, y, last), outerWidth, outerHeight, price, skin.GroupColor(cell.GroupId),
                    TileInk, select, true, rentCaption);
                if (mortgaged)
                {
                    ui.Panel(tile, "Затемнение залога", 0, 0, width, height, new Color(.04f, .06f, .09f, .58f));
                    var badge = ui.Surface(tile, "Заложено", width / 2 - 10, 1, 20, 16, Hex("#4D2431"));
                    var icon = ui.Box(badge, "Замок", 5, 2, 10, 12).gameObject.AddComponent<BoardLock>();
                    icon.color = Hex("#FFE1AD");
                    icon.raycastTarget = false;
                }
            }
            return (edge.GetComponent<Image>(), tile, width, height);

            float Depth(int coordinate) => coordinate == 0 || coordinate == last ? cornerDepth : regular;
            float Origin(int coordinate) => coordinate == 0 ? 0 : cornerDepth + (coordinate - 1) * regular;
        }

        private void DrawFee(RectTransform tile, BoardCell cell, float width, float height)
        {
            var faceHeight = cell.Fee > 0 ? height - 13 : height;
            DrawFeeIcon(tile, cell, 0, 0, width, faceHeight);
            if (cell.Fee > 0) TileLabel(tile, "−" + FormatPrice(cell.Fee), 2, height - 14, width - 4, 13, 10);
        }

        public void DrawFeeIcon(RectTransform parent, BoardCell cell, float x, float y, float width, float height)
        {
            Graphic icon;
            if (cell.EffectId == "diamond")
            {
                var size = Mathf.Min(width, height) * .6f;
                icon = ui.Box(parent, "Алмаз", x + (width - size) / 2, y + (height - size) / 2, size, size)
                    .gameObject.AddComponent<BoardDiamond>();
            }
            else
            {
                var billWidth = Mathf.Min(width * .8f, height * 1.2f);
                var billHeight = billWidth * .65f;
                icon = ui.Box(parent, "Купюра", x + (width - billWidth) / 2, y + (height - billHeight) / 2,
                    billWidth, billHeight).gameObject.AddComponent<BoardBanknote>();
            }
            icon.raycastTarget = false;
        }

        private void DrawJail(RectTransform tile, float width, float height)
        {
            var face = ui.Box(tile, "Тюрьма и отдых", 0, 0, width, height).gameObject.AddComponent<BoardJail>();
            face.raycastTarget = false;
            TileLabel(tile, "ОТДЫХ", width * .43f, height * .35f, width * .55f, height * .18f, 8);
            TileLabel(tile, "ТЮРЬМА", width * .24f, height * .79f, width * .45f, height * .18f, 8);
        }

        private void AddJailHalf(RectTransform tile, float width, float height, bool rest, Action select)
        {
            var hitArea = ui.Panel(tile, rest ? "Отдых" : "Тюрьма", 0, 0, width, height, Color.clear);
            hitArea.gameObject.AddComponent<BoardJailHalf>().Rest = rest;
            ui.Button(hitArea, () => select());
        }

        private void TileLabel(RectTransform tile, string label, float x, float y, float width, float height, int size)
        {
            var caption = ui.Label(tile, label, x, y, width, height, size, TileInk, FontStyle.Bold, TextAnchor.MiddleCenter);
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 7;
            caption.resizeTextMaxSize = size;
            caption.verticalOverflow = VerticalWrapMode.Truncate;
        }

        private void DrawPrice(RectTransform edge, BoardSide side, float width, float height, int price,
            string background, Color ink, Action select, bool compactMoney, string captionOverride = null)
        {
            var vertical = side is BoardSide.Left or BoardSide.Right;
            var length = vertical ? height : width;
            var band = Mathf.Clamp(length * .24f, 9f, PriceMargin - PriceGap);
            if (compactMoney) band = Mathf.Clamp(band + 2f, 11f, PriceMargin - PriceGap);
            var (x, y) = side switch
            {
                BoardSide.Top => (0f, -band - PriceGap),
                BoardSide.Bottom => (0f, height + PriceGap),
                BoardSide.Left => (-band - PriceGap, 0f),
                _ => (width + PriceGap, 0f)
            };
            var strip = ui.Panel(edge, "Price strip", x, y, vertical ? band : length, vertical ? length : band, Hex(background));
            var caption = captionOverride ?? (compactMoney ? FormatPrice(price) : price.ToString(CultureInfo.InvariantCulture));
            var label = ui.Label(strip, caption, 0, 0,
                length, band, compactMoney ? 10 : length < 42 ? 8 : 10, ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            label.resizeTextForBestFit = compactMoney;
            label.resizeTextMinSize = 7;
            label.resizeTextMaxSize = 10;
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(.5f, .5f);
            label.rectTransform.anchoredPosition = Vector2.zero;
            if (vertical)
                label.rectTransform.localEulerAngles = new Vector3(0, 0, side == BoardSide.Left ? 90 : -90);
            ui.Button(strip, () => select());
        }

        private static string FormatPrice(int value) => value.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.') + "к";

        public void DrawBranches(RectTransform parent, int level, float x, float y, float width, float availableHeight)
        {
            if (level <= 0) return;
            var gold = level == 5;
            var count = gold ? 1 : level;
            var size = Mathf.Min(availableHeight, (width - 4 - (count - 1)) / count);
            var usedWidth = size * count + count - 1;
            var rail = ui.Surface(parent, "Уровень филиалов", x + (width - usedWidth) / 2 - 2, y, usedWidth + 4,
                size + 2, Hex("#253149"));
            for (var index = 0; index < count; index++)
            {
                var star = ui.Box(rail, gold ? "Золотая звезда" : "Белая звезда", 2 + index * (size + 1), 1, size, size);
                var graphic = star.gameObject.AddComponent<BoardStar>();
                graphic.color = gold ? Hex("#FFD070") : Color.white;
                graphic.raycastTarget = false;
            }
        }

        public void DrawIcon(RectTransform parent, BoardCell cell, string activeCorner, float x, float y, float width, float height,
            string brand = null)
        {
            var index = cell.EffectId switch
            {
                "start" => 0,
                "penalty" or "detention" or "detention-release" => 1,
                "send-to-penalty" => 2,
                "room-corner" => activeCorner switch { "roulette" => 3, "teleport" => 5, "jackpot" => 6, _ => 4 },
                "event" => 15,
                _ => cell.GroupId switch
                {
                    "fashion" => 7, "food" => 8, "auto" => 9, "air" => 10, "games" => 11,
                    "drinks" => 12, "hotels" => 13, "tech" or "media" => 14, _ => -1
                }
            };
            var icon = LoadBrandIcon(brand);
            if (icon == null && index >= 0) icon = LoadAtlasIcon(index);
            if (icon == null) return;
            DrawCenteredIcon(parent, icon, x, y, width, height);
        }

        private void DrawCenteredIcon(RectTransform parent, Sprite icon, float x, float y, float width, float height,
            bool rotateWide = false)
        {
            var rotate = rotateWide && height > width && icon.rect.width >= icon.rect.height * 1.5f;
            var area = ui.Box(parent, "Значок клетки", x, y, rotate ? height : width, rotate ? width : height);
            area.pivot = new Vector2(.5f, .5f);
            area.anchoredPosition = new Vector2(x + width / 2, -y - height / 2);
            if (rotate) area.localRotation = Quaternion.Euler(0, 0, 90);
            var image = area.gameObject.AddComponent<Image>();
            image.sprite = icon;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        private static Sprite LoadBrandIcon(string brand)
        {
            if (string.IsNullOrEmpty(brand)) return null;
            if (brandIcons == null)
            {
                brandIcons = new Dictionary<string, Sprite>(StringComparer.Ordinal);
                var file = Resources.Load<TextAsset>("InterfaceArt/BoardBrandLogos");
                var atlas = InterfaceTheme.Illustration("BrandLogos");
                if (file == null || atlas == null) return null;
                var icons = JsonUtility.FromJson<BrandIconAtlas>(file.text);
                if (icons?.slugs == null || icons.columns <= 0 || icons.rows <= 0 || icons.slugs.Length > icons.columns * icons.rows)
                    return null;
                var texture = atlas.texture;
                var width = texture.width / icons.columns;
                var height = texture.height / icons.rows;
                for (var index = 0; index < icons.slugs.Length; index++)
                {
                    const int inset = 12;
                    var rect = new Rect(index % icons.columns * width + inset,
                        (icons.rows - 1 - index / icons.columns) * height + inset, width - 2 * inset, height - 2 * inset);
                    if (icons.frames != null && index < icons.frames.Length && icons.frames[index] is { } frame)
                        rect = new Rect(frame.x, texture.height - frame.y - frame.height, frame.width, frame.height);
                    brandIcons.Add(icons.slugs[index], Sprite.Create(texture, rect, new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect));
                }
            }
            return brandIcons.TryGetValue(brand, out var icon) ? icon : null;
        }

        [Serializable]
        private sealed class BrandIconAtlas
        {
#pragma warning disable CS0649
            public int columns;
            public int rows;
            public string[] slugs;
            public BrandFrame[] frames;
#pragma warning restore CS0649
        }

        [Serializable]
        private sealed class BrandFrame
        {
#pragma warning disable CS0649
            public int x;
            public int y;
            public int width;
            public int height;
#pragma warning restore CS0649
        }

        private static Sprite LoadAtlasIcon(int index)
        {
            if (atlasIcons == null)
            {
                var atlas = InterfaceTheme.Illustration("BoardIcons");
                if (atlas == null) return null;
                var texture = atlas.texture;
                var width = texture.width / 4;
                var height = texture.height / 4;
                atlasIcons = new Sprite[16];
                for (var slot = 0; slot < atlasIcons.Length; slot++)
                    atlasIcons[slot] = Sprite.Create(texture, new Rect(slot % 4 * width, (3 - slot / 4) * height, width, height),
                        new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
            }
            return atlasIcons[index];
        }

        public void DrawArt(RectTransform parent, BoardCell cell, BoardSkin skin, float x, float y, float width, float height)
        {
            var texture = Load(skin.CellImage(cell));
            if (texture != null) ui.FitTexture(parent, texture, x, y, width, height);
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
