using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;
using static Perimeter.RoomMatchBoard;

namespace Perimeter
{
    internal sealed class RoomTradeScreen
    {
        private readonly PrototypeUi ui;
        private readonly Action<RoomCommand> execute;
        private readonly HashSet<int> offered = new HashSet<int>();
        private readonly HashSet<int> requested = new HashSet<int>();
        private int targetSeat = -1;
        private int selectedId;
        private string offeredCash = "";
        private string requestedCash = "";

        public RoomTradeScreen(PrototypeUi ui, Action<RoomCommand> execute)
        {
            this.ui = ui;
            this.execute = execute;
        }

        public void Reset()
        {
            SelectTarget(-1);
            offered.Clear();
            offeredCash = "";
            selectedId = 0;
        }

        public void Draw(RectTransform root, RoomSnapshot room, BoardDefinition board, BoardSkin skin,
            float width, bool busy, string notice, Action redraw)
        {
            var me = room.viewerSeat;
            var partners = room.game.players.Where(player => !player.eliminated && player.seat != me).ToArray();
            var index = Array.FindIndex(partners, player => player.seat == targetSeat);
            if (index == -1 && partners.Length > 0)
            {
                index = 0;
                SelectTarget(partners[0].seat);
            }

            var composerWidth = Mathf.Min(520, width * .57f);
            if (index >= 0)
            {
                DrawComposer(ui.Box(root, "New trade", 0, 0, composerWidth, 470), room, board, skin, partners,
                    index, composerWidth, busy, redraw);
            }

            var inboxWidth = width - composerWidth - 20;
            DrawInbox(ui.Box(root, "Trade inbox", composerWidth + 20, 0, inboxWidth, 470),
                room, board, skin, inboxWidth, busy, redraw);
            if (notice != null)
                ui.Label(root, notice, 0, 436, width, 44, 14, Hex(skin.Palette.accent),
                    FontStyle.Bold, TextAnchor.MiddleLeft).verticalOverflow = VerticalWrapMode.Truncate;
        }

        private void DrawComposer(RectTransform root, RoomSnapshot room, BoardDefinition board, BoardSkin skin,
            RoomMatchPlayer[] partners, int index, float width, bool busy, Action redraw)
        {
            var palette = skin.Palette;
            var target = partners[index];
            Button(root, skin, "‹", 0, 12, 38, !busy && partners.Length > 1, () => Step(-1));
            Button(root, skin, "›", width - 38, 12, 38, !busy && partners.Length > 1, () => Step(1));
            ui.Label(root, PlayerName(room, target.seat), 42, 12, width - 84, 34, 17,
                Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);

            var me = Array.Find(room.game.players, player => player.seat == room.viewerSeat);
            var half = (width - 16) / 2;
            var given = DrawSide(root, board, skin, room, 0, half, "Вы отдаёте", me.seat,
                offered, offeredCash, value => offeredCash = value);
            var received = DrawSide(root, board, skin, room, half + 16, half, "Вы получаете", target.seat,
                requested, requestedCash, value => requestedCash = value);

            var hint = ui.Label(root, "Деньги в тыс. $", 0, 351, width, 30, 13, Hex(palette.muted));
            var pending = (room.game.trades ?? Array.Empty<RoomTrade>())
                .Any(trade => trade.fromSeat == room.viewerSeat && trade.toSeat == target.seat);
            Button(root, skin, pending ? "Предложение отправлено" : "Предложить сделку", 0, 392, width, !busy && !pending, () =>
            {
                if (!ReadCash(given.text, out var cash) || !ReadCash(received.text, out var ask))
                {
                    hint.text = "Введите целые суммы в тысячах долларов.";
                    return;
                }
                if (cash > me.balance || ask > target.balance)
                {
                    hint.text = "У одного из игроков не хватает денег.";
                    return;
                }
                if (cash == 0 && ask == 0 && offered.Count == 0 && requested.Count == 0)
                {
                    hint.text = "Добавьте деньги или выберите клетки.";
                    return;
                }

                execute(new RoomCommand(RoomAction.Trade, room.code)
                {
                    tradeAction = "propose",
                    expectedRevision = room.revision,
                    targetSeat = target.seat,
                    offer = new RoomTradeSide { cash = cash, properties = offered.OrderBy(position => position).ToArray() },
                    request = new RoomTradeSide { cash = ask, properties = requested.OrderBy(position => position).ToArray() }
                });
            }, true);

            void Step(int offset)
            {
                SelectTarget(partners[(index + offset + partners.Length) % partners.Length].seat);
                redraw();
            }
        }

        private InputField DrawSide(RectTransform root, BoardDefinition board, BoardSkin skin, RoomSnapshot room,
            float x, float width, string title, int seat, HashSet<int> selection, string cash, Action<string> onCash)
        {
            var palette = skin.Palette;
            var panel = ui.Box(root, title, x, 59, width, 300);
            ui.Label(panel, title, 0, 0, width, 25, 15, Hex(palette.ink), FontStyle.Bold);
            var input = ui.Field(panel, "Сумма", 0, 30, width, 33, Hex(palette.raised), Hex(palette.ink), 10,
                initial: cash, placeholder: "Деньги · тыс. $");
            input.contentType = InputField.ContentType.IntegerNumber;
            input.onValueChanged.AddListener(value => onCash(value));

            var owned = room.game.properties.Where(property => property.seat == seat).OrderBy(property => property.position).ToArray();
            selection.IntersectWith(owned.Select(property => property.position));
            var list = Scroll(panel, skin, 0, 73, width, 212, owned.Length * 34);
            if (owned.Length == 0)
                ui.Label(list, "Нет клеток", 8, 0, width - 16, 34, 13, Hex(palette.muted));
            for (var row = 0; row < owned.Length; row++)
            {
                var property = owned[row];
                var cell = board.Cells[property.position];
                var titleText = CellNumber(board, property.position) + " · " + skin.CellName(cell);
                if (property.level > 0) titleText += $" · филиалы {property.level}";
                if (property.mortgaged) titleText += " · залог";
                var selected = selection.Contains(property.position);
                var tile = ui.Surface(list, titleText, 3, row * 34 + 2, width - 6, 30, Hex(selected ? palette.accent : palette.raised));
                var label = ui.Label(tile, titleText, 6, 0, width - 18, 30, 13,
                    Hex(selected ? palette.background : palette.ink));
                label.verticalOverflow = VerticalWrapMode.Truncate;
                ui.Button(tile, () =>
                {
                    if (!selection.Add(property.position)) selection.Remove(property.position);
                    var enabled = selection.Contains(property.position);
                    tile.GetComponent<Image>().color = Hex(enabled ? palette.accent : palette.raised);
                    label.color = Hex(enabled ? palette.background : palette.ink);
                });
            }
            return input;
        }

        private void DrawInbox(RectTransform root, RoomSnapshot room, BoardDefinition board, BoardSkin skin,
            float width, bool busy, Action redraw)
        {
            var palette = skin.Palette;
            var trades = room.game.trades ?? Array.Empty<RoomTrade>();
            ui.Label(root, "Предложения", 0, 8, width, 25, 17, Hex(palette.ink), FontStyle.Bold);
            var list = Scroll(root, skin, 0, 42, width, 110, trades.Length * 36);
            if (trades.Length == 0)
                ui.Label(list, "Пока нет предложений", 8, 4, width - 16, 30, 13, Hex(palette.muted));

            for (var row = 0; row < trades.Length; row++)
            {
                var trade = trades[row];
                var incoming = trade.toSeat == room.viewerSeat;
                var label = (incoming ? "От " : "Для ") + PlayerName(room, incoming ? trade.fromSeat : trade.toSeat);
                Button(list, skin, label, 3, row * 36 + 2, width - 6, true, () =>
                {
                    selectedId = trade.id;
                    redraw();
                }, trade.id == selectedId);
            }

            var chosen = Array.Find(trades, trade => trade.id == selectedId) ?? trades.FirstOrDefault();
            if (chosen == null) return;
            var canAccept = chosen.toSeat == room.viewerSeat;
            var detail = Scroll(root, skin, 0, 163, width, 212,
                112 + 21 * (chosen.offer.properties.Length + chosen.request.properties.Length));
            var y = DrawTerms(detail, board, skin, canAccept ? "Вы получаете" : "Вы отдаёте", chosen.offer, width, 5);
            DrawTerms(detail, board, skin, canAccept ? "Вы отдаёте" : "Вы получаете", chosen.request, width, y + 6);
            var half = (width - 8) / 2;
            if (canAccept)
                Button(root, skin, "Принять", 0, 392, half, !busy, () => Resolve("accept"), true);
            Button(root, skin, canAccept ? "Отклонить" : "Отозвать", canAccept ? half + 8 : 0, 392,
                canAccept ? half : width, !busy, () => Resolve("cancel"));

            void Resolve(string action) => execute(new RoomCommand(RoomAction.Trade, room.code)
            {
                tradeAction = action,
                tradeId = chosen.id,
                expectedRevision = room.revision
            });
        }

        private float DrawTerms(RectTransform panel, BoardDefinition board, BoardSkin skin, string title,
            RoomTradeSide side, float width, float y)
        {
            var palette = skin.Palette;
            ui.Label(panel, title, 8, y, width - 16, 22, 14, Hex(palette.ink), FontStyle.Bold);
            y += 22;
            var total = side.cash + side.properties.Sum(position => board.Cells[position].Price);
            ui.Label(panel, $"Деньги {Money(side.cash)} · всего {Money(total)}", 8, y, width - 16, 24, 13, Hex(palette.muted));
            y += 24;
            foreach (var position in side.properties)
            {
                var cell = board.Cells[position];
                ui.Label(panel, $"{CellNumber(board, position)} · {skin.CellName(cell)}", 8, y, width - 16, 21, 13,
                    Hex(palette.ink)).verticalOverflow = VerticalWrapMode.Truncate;
                y += 21;
            }
            return y;
        }

        private static int CellNumber(BoardDefinition board, int position) => board.ClockwiseFromTopLeft ? position : position + 1;

        private RectTransform Scroll(RectTransform root, BoardSkin skin, float x, float y, float width, float height, int contentHeight)
        {
            var viewport = ui.Panel(root, "Scroll area", x, y, width, height, Hex(skin.Palette.center));
            viewport.GetComponent<Image>().raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            var content = ui.Box(viewport, "Scroll content", 0, 0, width, Mathf.Max(height, contentHeight));
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30;
            scroll.verticalNormalizedPosition = 1;
            return content;
        }

        private void Button(RectTransform root, BoardSkin skin, string text, float x, float y,
            float width, bool enabled, Action action, bool primary = false)
        {
            var palette = skin.Palette;
            var panel = ui.Surface(root, text, x, y, width, 32, Hex(primary ? palette.accent : palette.raised));
            ui.Label(panel, text, 5, 0, width - 10, 32, 14, Hex(primary ? palette.background : palette.ink),
                FontStyle.Bold, TextAnchor.MiddleCenter).verticalOverflow = VerticalWrapMode.Truncate;
            ui.Button(panel, () => action()).interactable = enabled;
        }

        private void SelectTarget(int seat)
        {
            targetSeat = seat;
            requested.Clear();
            requestedCash = "";
        }

        private static bool ReadCash(string text, out int value)
        {
            value = 0;
            return string.IsNullOrEmpty(text) || (int.TryParse(text, out value) && value >= 0);
        }
    }
}
