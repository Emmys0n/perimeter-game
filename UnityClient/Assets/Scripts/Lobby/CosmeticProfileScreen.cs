using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    internal sealed class CosmeticProfileScreen
    {
        private readonly PrototypeUi ui;
        private readonly IPlayerCosmeticsApi api;
        private readonly IMatchCosmeticCatalog catalog;
        private readonly MatchCosmeticView preview;
        private readonly BoardTileView tiles;
        private readonly BoardDefinition board;
        private readonly BoardSkin skin;
        private readonly AudioSource boxAudio;
        private readonly Action<IEnumerator> run;
        private readonly Action changed;
        private RectTransform root;
        private ScrollRect inventoryScroll;
        private float inventoryOffset;
        private Vector2 lastSize;
        private int version;
        private bool cells;
        private bool busy;
        private string login;
        private string diceDraft;
        private string cellDraft;
        private string notice;
        private CosmeticRarity rewardRarity;
        private CosmeticProfile profile;
        private StarterBoxReel reel;

        public CosmeticProfileScreen(PrototypeUi ui, IPlayerCosmeticsApi api, IMatchCosmeticCatalog catalog,
            IBoardCatalog boards, IBoardSkinCatalog skins, AudioSource boxAudio, Action<IEnumerator> run, Action changed)
        {
            this.ui = ui;
            this.api = api;
            this.catalog = catalog;
            this.boxAudio = boxAudio;
            this.run = run;
            this.changed = changed;
            board = boards.Load(BoardLayout.Perimeter, BoardDefinition.PerimeterRuleset);
            skin = skins.Get(BoardSkin.DefaultId);
            preview = new MatchCosmeticView(ui);
            tiles = new BoardTileView(ui);
        }

        public bool Visible => login != null;

        public void Open(string account)
        {
            Close();
            login = account;
            cells = false;
            run(Change(null));
        }

        public void Close()
        {
            version++;
            login = null;
            profile = null;
            notice = null;
            rewardRarity = null;
            reel = null;
            boxAudio.Stop();
            busy = false;
            ClearView();
            inventoryOffset = 0;
        }

        public void Render(RectTransform parent, Vector2 size)
        {
            if (!Visible || (root != null && root.parent == parent && size == lastSize)) return;
            ClearView();
            lastSize = size;
            var palette = skin.Palette;
            const float width = 866;
            root = ui.Surface(parent, "Кабинет", (size.x - width) / 2, 99, width, 516, InterfaceTheme.Panel);
            if (reel != null)
            {
                reel.Draw(root);
                Button("Назад", width - 142, 25, 118, false, true, () => { Close(); changed(); });
                return;
            }

            ui.Label(root, "Инвентарь", 24, 17, 473, 48, 28, Hex(palette.ink), FontStyle.Bold);
            ui.Label(root, login, 24, 65, 600, 31, 17, Hex(palette.muted));
            Button("Назад", width - 142, 25, 118, false, true, () => { Close(); changed(); });

            if (profile == null)
            {
                ui.Label(root, notice ?? "Загружаем выбор…", 24, 137, 640, 40, 16, Hex(palette.muted));
                if (!busy) Button("Повторить", 24, 186, 176, true, true, () => run(Change(null)));
                return;
            }

            var saved = profile.selection;
            Button("Кубики", 24, 111, 167, !cells, true, () => Switch(false));
            Button("Клетки", 201, 111, 167, cells, true, () => Switch(true));
            var options = cells ? catalog.Cells.Select(style => (style.id, style.name, style.rarity, Style: style))
                : catalog.Dice.Select(style => (style.id, style.name, style.rarity, Style: (CellStyle)null));
            var selected = cells ? cellDraft : diceDraft;
            var stored = cells ? saved.cells : saved.dice;
            const float listHeight = 204;
            const float rowStep = 45;
            var (scroll, list) = RoomMatchBoard.TableScroll(ui, root, "Карточки инвентаря", 24, 162, 344,
                listHeight, InterfaceTheme.Panel);
            inventoryScroll = scroll;
            var y = 0f;
            var selectedY = 0f;
            foreach (var (id, name, rarity, style) in options)
            {
                var owned = id == stored || profile.inventory?.Any(item => item.id == id &&
                    item.category == (cells ? "cells" : "dice")) == true;
                if (!owned && string.IsNullOrEmpty(style?.image)) continue;
                var status = id == stored ? "Применён" : owned ? "В инвентаре" : "Из лутбокса";
                if (id == selected) selectedY = y;
                StyleButton(list, name, status, catalog.RarityFor(rarity), catalog.CellArt(style),
                    y, id == selected, !busy && owned, () =>
                {
                    if (cells) cellDraft = id;
                    else diceDraft = id;
                    notice = null;
                    rewardRarity = null;
                    RefreshView();
                });
                y += rowStep;
            }
            list.sizeDelta = new Vector2(344, Mathf.Max(listHeight, y));
            var offset = rewardRarity != null ? selectedY - (listHeight - rowStep) / 2 : inventoryOffset;
            list.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, list.sizeDelta.y - listHeight));

            var sample = ui.Surface(root, "Предпросмотр", 400, 111, 442, 277, InterfaceTheme.Recess);
            if (cells)
                DrawCellPreview(sample, catalog.CellsFor(cellDraft));
            else
                preview.Dice(sample, catalog.DiceFor(diceDraft), 3, 5, 221, 87, 92);

            Button("Применить для следующей партии", 24, 372, 344, true,
                !busy && (saved.dice != diceDraft || saved.cells != cellDraft),
                () => run(Change(new CosmeticSelection { dice = diceDraft, cells = cellDraft })));

            ui.Panel(root, "Разделитель", 24, 428, 818, 1, InterfaceTheme.Line);
            Button(busy ? "Подождите…" : $"Открыть «{catalog.StarterBoxName}» · {profile.starterBoxes}", 24, 450, 344, true,
                !busy && profile.starterBoxes > 0, () => run(Change(null, openBox: true)));
            ui.Label(root, profile.starterBoxes > 0
                    ? "Бесплатный случайный скин из оставшихся. Без повторов."
                    : "Все скины стартовой коллекции собраны.",
                400, 446, 442, 44, 15, Hex(palette.muted));
            if (rewardRarity != null)
            {
                ui.Label(sample, notice, 17, 211, 408, 29, 16, Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
                RarityBadge(sample, rewardRarity, 144, 241, 154);
            }
            else if (notice != null)
                ui.Label(root, notice, 417, 337, 408, 45, 16, Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        private void DrawCellPreview(RectTransform root, CellStyle style)
        {
            if (catalog.CellArt(style) is { } texture)
            {
                var art = ui.Surface(root, style.name, 69, 23, 304, 177, MatchCosmeticView.ArtBackground);
                ui.FitTexture(art, texture, 12, 12, 280, 153);
                preview.Cell(art, style, 304, 177);
                if (rewardRarity == null)
                {
                    ui.Label(root, style.name, 17, 211, 408, 29, 16, InterfaceTheme.Ink,
                        FontStyle.Bold, TextAnchor.MiddleCenter);
                    RarityBadge(root, catalog.RarityFor(style.rarity), 144, 241, 154);
                }
                return;
            }

            var palette = skin.Palette;
            var group = board.Cells.First(cell => cell.IsProperty).GroupId;
            var entries = board.Cells.Where(cell => cell.GroupId == group).Take(3).ToArray();
            ui.Label(root, skin.GroupName(group), 20, 29, 402, 35, 20, Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
            for (var index = 0; index < entries.Length; index++)
            {
                var art = ui.Panel(root, skin.CellName(entries[index]), 33 + index * 130, 90, 116, 106, Hex(palette.raised));
                var cell = entries[index];
                tiles.DrawIcon(art, cell, null, 16, 9, 84, 62);
                ui.Label(art, skin.CellLabel(cell), 4, 73, 108, 26, 14, Hex(palette.ink),
                    FontStyle.Bold, TextAnchor.MiddleCenter);
                ui.Panel(art, "Group color", 0, 18, 3, 70, Hex(skin.GroupColor(group)));
                preview.Cell(art, style, 116, 106);
            }
        }

        private IEnumerator Change(CosmeticSelection selection, bool openBox = false)
        {
            var epoch = ++version;
            busy = true;
            notice = null;
            rewardRarity = null;
            RefreshView();
            ApiReply<CosmeticProfile> reply = null;
            if (openBox)
                yield return api.OpenStarterBox(profile.starterBoxes, result => reply = result);
            else if (selection == null)
                yield return api.ReadCosmetics(result => reply = result);
            else
                yield return api.SaveCosmetics(selection, result => reply = result);

            if (version != epoch) yield break;
            // A response can be lost after the server grants the reward, or another tab can open a box.
            if (openBox && reply?.Payload == null)
                yield return api.ReadCosmetics(result => reply = result);
            if (version != epoch) yield break;

            if (openBox && reply?.Payload is { selection: not null, reward: { category: "cells" } } opened &&
                catalog.StarterCells.FirstOrDefault(style => style.id == opened.reward.id) is { } prize)
            {
                reel = new StarterBoxReel(ui, catalog, prize, boxAudio, Time.unscaledTime);
                RefreshView();
                while (version == epoch && reel.Advance(Time.unscaledTime))
                    yield return null;
                if (version != epoch) yield break;
                reel = null;
            }

            busy = false;
            if (reply?.Payload?.selection != null)
            {
                profile = reply.Payload;
                if (!openBox)
                {
                    diceDraft = profile.selection.dice;
                    cellDraft = profile.selection.cells;
                    notice = selection == null ? null : "Сохранено для следующей партии";
                }
                else if (profile.reward is { } reward && !string.IsNullOrEmpty(reward.id))
                {
                    cells = reward.category == "cells";
                    if (cells) cellDraft = reward.id;
                    else diceDraft = reward.id;
                    var name = cells ? catalog.CellsFor(reward.id).name : catalog.DiceFor(reward.id).name;
                    notice = $"Выпал скин «{name}»";
                    var rarity = cells ? catalog.CellsFor(reward.id).rarity : catalog.DiceFor(reward.id).rarity;
                    rewardRarity = catalog.RarityFor(reward.rarity ?? rarity);
                }
                else
                    notice = "Инвентарь обновлён. Проверьте полученные скины.";
            }
            else
                notice = openBox ? "Не удалось открыть лутбокс. Попробуйте снова."
                    : "Не удалось загрузить или сохранить выбор. Попробуйте снова.";
            RefreshView();
        }

        private void Switch(bool next)
        {
            if (cells == next) return;
            cells = next;
            notice = null;
            rewardRarity = null;
            ClearView();
            inventoryOffset = 0;
            changed();
        }

        private void Button(string title, float x, float y, float width, bool active, bool enabled, Action click)
        {
            var panel = ui.Surface(root, title, x, y, width, 38, active ? InterfaceTheme.Amber : InterfaceTheme.Raised);
            ui.Label(panel, title, 0, 0, width, 38, 15, active ? InterfaceTheme.Background : InterfaceTheme.Ink,
                FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(panel, () => click()).interactable = enabled;
        }

        private void StyleButton(RectTransform list, string title, string status, CosmeticRarity rarity, Texture2D texture,
            float y, bool active, bool enabled, Action click)
        {
            var panel = ui.Surface(list, title, 0, y, 344, 38, active ? InterfaceTheme.Amber : InterfaceTheme.Raised);
            var ink = active ? InterfaceTheme.Background : InterfaceTheme.Ink;
            ui.Panel(panel, "Цвет редкости", 0, 3, 4, 32, Hex(rarity.tint));
            if (texture != null)
            {
                var thumb = ui.Surface(panel, title, 8, 3, 36, 32, MatchCosmeticView.ArtBackground);
                ui.FitTexture(thumb, texture, 2, 2, 32, 28);
            }
            var labelX = texture != null ? 51 : 12;
            var name = ui.Label(panel, title, labelX, 1, 182 - labelX, 20, 15, ink, FontStyle.Bold);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 10;
            name.resizeTextMaxSize = 15;
            name.verticalOverflow = VerticalWrapMode.Truncate;
            ui.Label(panel, status, labelX, 19, 182 - labelX, 16, 11, active ? ink : InterfaceTheme.Muted);
            RarityBadge(panel, rarity, 185, 7, 152);
            ui.Button(panel, () => click()).interactable = enabled;
        }

        private void RarityBadge(RectTransform parent, CosmeticRarity rarity, float x, float y, float width)
        {
            var badge = ui.Surface(parent, rarity.name, x, y, width, 24, InterfaceTheme.Recess);
            ui.Label(badge, rarity.name, 0, 0, width, 24, 13, Hex(rarity.tint), FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        private void RefreshView()
        {
            ClearView();
            changed();
        }

        private void ClearView()
        {
            if (root == null) return;
            if (inventoryScroll != null)
            {
                inventoryOffset = inventoryScroll.content.anchoredPosition.y;
                inventoryScroll = null;
            }
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            root = null;
        }
    }
}
