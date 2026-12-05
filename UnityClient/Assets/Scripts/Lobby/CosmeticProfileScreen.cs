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
        private readonly Action<IEnumerator> run;
        private readonly Action changed;
        private RectTransform root;
        private Vector2 lastSize;
        private int version;
        private bool cells;
        private bool busy;
        private bool loaded;
        private string login;
        private string diceDraft;
        private string cellDraft;
        private string notice;
        private CosmeticSelection saved;

        public CosmeticProfileScreen(PrototypeUi ui, IPlayerCosmeticsApi api, IMatchCosmeticCatalog catalog,
            IBoardCatalog boards, IBoardSkinCatalog skins, Action<IEnumerator> run, Action changed)
        {
            this.ui = ui;
            this.api = api;
            this.catalog = catalog;
            this.run = run;
            this.changed = changed;
            board = boards.Load(BoardLayout.Compact);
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
            loaded = false;
            saved = null;
            notice = null;
            busy = false;
            ClearView();
        }

        public void Render(RectTransform parent, Vector2 size)
        {
            if (!Visible || (root != null && root.parent == parent && size == lastSize)) return;
            ClearView();
            lastSize = size;
            var palette = skin.Palette;
            const float width = 866;
            root = ui.Panel(parent, "Кабинет", (size.x - width) / 2, 106, width, 496, Hex(palette.panel));
            ui.Label(root, "Личный кабинет", 24, 17, 473, 48, 28, Hex(palette.ink), FontStyle.Bold);
            ui.Label(root, login, 24, 65, 600, 31, 17, Hex(palette.muted));
            Button("Назад", width - 142, 25, 118, false, true, () => { Close(); changed(); });

            if (!loaded)
            {
                ui.Label(root, notice ?? "Загружаем выбор…", 24, 137, 640, 40, 16, Hex(palette.muted));
                if (!busy) Button("Повторить", 24, 186, 176, true, true, () => run(Change(null)));
                return;
            }

            Button("Кубики", 24, 111, 167, !cells, true, () => Switch(false));
            Button("Клетки", 201, 111, 167, cells, true, () => Switch(true));
            var options = cells ? catalog.Cells.Select(style => (style.id, style.name)) : catalog.Dice.Select(style => (style.id, style.name));
            var selected = cells ? cellDraft : diceDraft;
            var stored = cells ? saved.cells : saved.dice;
            var y = 170f;
            foreach (var (id, name) in options)
            {
                var caption = id == stored ? name + " · сохранён" : name;
                Button(caption, 24, y, 344, id == selected, !busy, () =>
                {
                    if (cells) cellDraft = id;
                    else diceDraft = id;
                    notice = null;
                    RefreshView();
                });
                y += 48;
            }

            var sample = ui.Panel(root, "Предпросмотр", 400, 111, 442, 277, Hex(palette.center));
            if (cells)
                DrawCellPreview(sample, catalog.CellsFor(cellDraft));
            else
                preview.Dice(sample, catalog.DiceFor(diceDraft), 3, 5, 221, 87, 92);

            Button(busy ? "Сохраняем…" : "Сохранить", 24, 411, 344, true,
                !busy && (saved.dice != diceDraft || saved.cells != cellDraft),
                () => run(Change(new CosmeticSelection { dice = diceDraft, cells = cellDraft })));
            if (notice != null)
                ui.Label(root, notice, 400, 410, 442, 41, 16, Hex(palette.muted));
        }

        private void DrawCellPreview(RectTransform root, CellStyle style)
        {
            var palette = skin.Palette;
            var group = board.Cells.First(cell => cell.IsProperty).GroupId;
            var entries = board.Cells.Where(cell => cell.GroupId == group).Take(3).ToArray();
            ui.Label(root, skin.GroupName(group), 20, 29, 402, 35, 20, Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
            for (var index = 0; index < entries.Length; index++)
            {
                var art = ui.Panel(root, skin.CellName(entries[index]), 33 + index * 130, 90, 116, 106, Hex(palette.raised));
                var cell = entries[index];
                if (skin.CellImage(cell) == BoardSkin.DefaultCellImage)
                    ui.Label(art, skin.CellLabel(cell), 4, 8, 108, 90, 17, Hex(palette.ink),
                        FontStyle.Bold, TextAnchor.MiddleCenter);
                else
                    tiles.DrawArt(art, cell, skin, 4, 4, 108, 98);
                ui.Panel(art, "Group color", 0, 18, 3, 70, Hex(skin.GroupColor(group)));
                preview.Cell(art, style, 116, 106);
            }
        }

        private IEnumerator Change(CosmeticSelection selection)
        {
            var epoch = ++version;
            busy = true;
            notice = null;
            RefreshView();
            ApiReply<CosmeticProfile> reply = null;
            if (selection == null)
                yield return api.ReadCosmetics(result => reply = result);
            else
                yield return api.SaveCosmetics(selection, result => reply = result);

            if (version != epoch) yield break;
            busy = false;
            if (reply?.Payload?.selection != null)
            {
                saved = reply.Payload.selection;
                diceDraft = saved.dice;
                cellDraft = saved.cells;
                loaded = true;
                notice = selection == null ? null : "Сохранено для следующей партии";
            }
            else
                notice = "Не удалось загрузить или сохранить выбор. Попробуйте снова.";
            RefreshView();
        }

        private void Switch(bool next)
        {
            cells = next;
            RefreshView();
        }

        private void Button(string title, float x, float y, float width, bool active, bool enabled, Action click)
        {
            var palette = skin.Palette;
            var panel = ui.Panel(root, title, x, y, width, 38, Hex(active ? palette.accent : palette.raised));
            ui.Label(panel, title, 0, 0, width, 38, 15, Hex(active ? palette.background : palette.ink),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(panel, () => click()).interactable = enabled;
        }

        private void RefreshView()
        {
            ClearView();
            changed();
        }

        private void ClearView()
        {
            if (root == null) return;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            root = null;
        }
    }
}
