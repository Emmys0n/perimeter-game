using System;
using System.Collections.Generic;
using System.Globalization;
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
        private readonly BoardTileView tiles;
        private readonly Action<RoomCommand> execute;
        private readonly HashSet<int> offered = new HashSet<int>();
        private readonly HashSet<int> requested = new HashSet<int>();
        private int otherSeat = -1;
        private int tradeId;
        private string offeredCash = "";
        private string requestedCash = "";
        private string hint;

        public RoomTradeScreen(PrototypeUi ui, BoardTileView tiles, Action<RoomCommand> execute)
        {
            this.ui = ui;
            this.tiles = tiles;
            this.execute = execute;
        }

        public bool IsDraft => otherSeat >= 0 && tradeId == 0;

        public void Reset()
        {
            otherSeat = -1;
            tradeId = 0;
            offered.Clear();
            requested.Clear();
            offeredCash = requestedCash = "";
            hint = null;
        }

        public void Open(RoomTrade trade)
        {
            Reset();
            tradeId = trade.id;
        }

        public void OpenFor(RoomSnapshot room, int seat)
        {
            var trades = room.game.trades ?? Array.Empty<RoomTrade>();
            var existing = trades.FirstOrDefault(trade => trade.fromSeat == seat && trade.toSeat == room.viewerSeat)
                ?? trades.FirstOrDefault(trade => trade.toSeat == seat && trade.fromSeat == room.viewerSeat);
            if (existing != null) { Open(existing); return; }
            if (IsDraft && otherSeat == seat) return;
            Reset();
            otherSeat = seat;
        }

        public bool CanDisplay(RoomSnapshot room) => room.game.phase is not ("finished" or "auction") && (IsDraft
            ? room.game.players.Any(player => player.seat == otherSeat && !player.eliminated) &&
                room.game.players.Any(player => player.seat == room.viewerSeat && !player.eliminated)
            : room.game.trades?.Any(trade => trade.id == tradeId) == true);

        public bool Contains(int position) => IsDraft && (offered.Contains(position) || requested.Contains(position));

        public void ToggleProperty(RoomSnapshot room, int position)
        {
            var property = Array.Find(room.game.properties, item => item.position == position);
            if (property == null || (property.seat != room.viewerSeat && property.seat != otherSeat))
                hint = "Выберите свою клетку или клетку участника договора.";
            else if (property.tradeBlocked)
                hint = RoomScreen.Message("trade_branches");
            else
                Toggle(property.seat == room.viewerSeat ? offered : requested, position);
        }

        private void Toggle(HashSet<int> selection, int position)
        {
            if (!selection.Add(position)) selection.Remove(position);
            hint = null;
        }

        public void Draw(RectTransform root, RoomSnapshot room, BoardDefinition board, BoardSkin skin,
            float width, float height, bool busy, string notice, Action redraw, Action close)
        {
            var palette = skin.Palette;
            var ink = Hex(palette.ink);
            var muted = Hex(palette.muted);
            var current = room.game.trades?.FirstOrDefault(trade => trade.id == tradeId);
            var draft = current == null;
            var incoming = current?.toSeat == room.viewerSeat;
            var partner = draft ? otherSeat : incoming ? current.fromSeat : current.toSeat;
            var blocked = room.game.properties.Where(property => property.tradeBlocked).Select(property => property.position).ToHashSet();
            if (draft)
            {
                if (offered.Overlaps(blocked) || requested.Overlaps(blocked))
                    hint = RoomScreen.Message("trade_branches");
                offered.IntersectWith(room.game.properties.Where(property => property.seat == room.viewerSeat).Select(property => property.position));
                requested.IntersectWith(room.game.properties.Where(property => property.seat == partner).Select(property => property.position));
                offered.ExceptWith(blocked);
                requested.ExceptWith(blocked);
            }

            var given = draft ? new RoomTradeSide { properties = offered.OrderBy(position => position).ToArray() }
                : incoming ? current.request : current.offer;
            var taken = draft ? new RoomTradeSide { properties = requested.OrderBy(position => position).ToArray() }
                : incoming ? current.offer : current.request;
            var blockedOffer = !draft && (given.properties.Any(blocked.Contains) || taken.properties.Any(blocked.Contains));
            var frame = ui.Surface(root, "Договор", 0, 0, width, height, Hex(palette.panel));
            var caption = draft ? "Выберите клетки на поле" : incoming ? "Входящее предложение" : "Предложение отправлено";
            ui.Label(frame, "Договор", 12, 3, 89, 29, 18, ink, FontStyle.Bold);
            InterfaceTheme.Restrict(ui.Label(frame, caption, 105, 4, width - 148, 28, 12, muted));
            TableButton(ui, frame, skin, "×", width - 35, 4, 28, 26, close);
            ui.Panel(frame, "Разделитель заголовка", 10, 35, width - 20, 1, Hex(palette.line));

            const float padding = 10;
            const float columnGap = 14;
            const float gridY = 104;
            var columnWidth = (width - 2 * padding - columnGap) / 2;
            var totalsY = height - 64;
            var infoY = totalsY - 22;
            var gridHeight = Mathf.Max(0, infoY - gridY);
            var actionsY = height - 37;
            ui.Panel(frame, "Разделитель сторон", width / 2, 44, 1, infoY - 44, Hex(palette.line));
            ui.Panel(frame, "Разделитель итогов", 10, totalsY, width - 20, 1, Hex(palette.line));
            ui.Label(frame, "Итого", width / 2 - 38, totalsY + 1, 76, 25, 12, muted,
                FontStyle.Normal, TextAnchor.MiddleCenter);
            DrawSide(padding, "Вы", "отдаёте", room.viewerSeat, given, offeredCash, value => offeredCash = value);
            DrawSide(padding + columnWidth + columnGap, PlayerName(room, partner), "отдаёт", partner, taken, requestedCash,
                value => requestedCash = value);

            var info = ui.Label(frame, notice ?? (blockedOffer ? RoomScreen.Message("trade_branches") : hint) ?? "",
                padding, infoY, width - 2 * padding, 22, 12,
                Hex(palette.accent), FontStyle.Normal, TextAnchor.MiddleLeft);
            InterfaceTheme.Restrict(info);
            var actionWidth = Mathf.Min(126, (width - 30) / 2);
            if (draft)
                TableButton(ui, frame, skin, "Предложить", (width - actionWidth) / 2, actionsY, actionWidth, 30, Propose, !busy, true);
            else if (incoming)
            {
                TableButton(ui, frame, skin, "Отказаться", width / 2 - actionWidth - 4, actionsY, actionWidth, 30,
                    () => Resolve("cancel"), !busy);
                TableButton(ui, frame, skin, "Принять", width / 2 + 4, actionsY, actionWidth, 30,
                    () => Resolve("accept"), !busy && !blockedOffer, true);
            }
            else
                TableButton(ui, frame, skin, "Отозвать", (width - actionWidth) / 2, actionsY, actionWidth, 30,
                    () => Resolve("cancel"), !busy);

            void DrawSide(float x, string title, string verb, int seat, RoomTradeSide side, string cash, Action<string> onCash)
            {
                var header = ui.Box(frame, title, x, 38, columnWidth, 32);
                var color = Hex(skin.TokenColor(seat));
                var avatar = ui.Box(header, "Монограмма", 2, 3, 24, 24);
                var circle = avatar.gameObject.AddComponent<BoardPawn>();
                circle.color = color;
                circle.raycastTarget = false;
                var initial = StringInfo.GetNextTextElement(PlayerName(room, seat)).ToUpperInvariant();
                ui.Label(avatar, initial, 0, 0, 24, 24, 12, Hex(palette.background), FontStyle.Bold, TextAnchor.MiddleCenter);
                InterfaceTheme.Restrict(ui.Label(header, title, 33, 0, columnWidth - 34, 21, 14, color, FontStyle.Bold));
                ui.Label(header, verb, 33, 18, columnWidth - 34, 14, 11, muted);

                var total = ui.Label(frame, "", x + 18, totalsY + 1, columnWidth - 36, 25, 15, ink,
                    FontStyle.Bold, TextAnchor.MiddleCenter);
                var wallet = ui.Surface(frame, "Наличные", x, 70, columnWidth, 29, Hex(palette.raised));
                var note = ui.Box(wallet, "Купюра", 7, 7, 21, 14).gameObject.AddComponent<BoardBanknote>();
                note.raycastTarget = false;
                if (draft)
                {
                    var input = ui.Field(wallet, "Сумма в тысячах", 35, 3, columnWidth - 75, 23, Hex(palette.background), ink, 10,
                        initial: cash, placeholder: "0");
                    input.textComponent.fontSize = 13;
                    input.contentType = InputField.ContentType.IntegerNumber;
                    input.interactable = !busy;
                    ui.Label(wallet, "к", columnWidth - 34, 0, 31, 29, 12, muted, FontStyle.Normal, TextAnchor.MiddleCenter);
                    input.onValueChanged.AddListener(value => { onCash(value); UpdateTotal(value); });
                    UpdateTotal(cash);
                }
                else
                {
                    ui.Label(wallet, Money(side.cash) + " наличными", 36, 0, columnWidth - 40, 29, 13, ink);
                    UpdateTotal(side.cash.ToString(CultureInfo.InvariantCulture));
                }

                const float gap = 5;
                const float baseHeight = 39;
                var columns = columnWidth >= 192 ? 2 : 1;
                var entryWidth = (columnWidth - (columns - 1) * gap) / columns;
                var (_, list) = TableScroll(ui, frame, "Клетки договора", x, gridY, columnWidth, gridHeight, Hex(palette.panel));
                for (var index = 0; index < side.properties.Length; index++)
                {
                    var position = side.properties[index];
                    var cell = board.Cells[position];
                    var name = skin.CellName(cell);
                    var card = ui.Surface(list, name, (index % columns) * (entryWidth + gap),
                        (index / columns) * (baseHeight + gap), entryWidth, baseHeight, Hex(palette.raised));
                    var thumbnail = ui.Surface(card, "Логотип", 4, 6, 26, 26, Hex("#FCF8EF"));
                    tiles.DrawIcon(thumbnail, cell, room.corner, 3, 3, 20, 20, skin.CellBrand(cell));
                    var nameLabel = ui.Label(card, name, 35, 1, entryWidth - 40, 23, 11, ink);
                    nameLabel.verticalOverflow = VerticalWrapMode.Truncate;
                    nameLabel.resizeTextForBestFit = true;
                    nameLabel.resizeTextMinSize = 8;
                    nameLabel.resizeTextMaxSize = 11;
                    ui.Label(card, Money(cell.Price), 35, 24, entryWidth - (draft ? 51 : 39), 13, 10, muted);
                    if (draft)
                    {
                        ui.Label(card, "×", entryWidth - 14, 23, 12, 14, 12, muted, FontStyle.Normal, TextAnchor.MiddleCenter);
                        ui.Button(card, () =>
                        {
                            ToggleProperty(room, position);
                            redraw();
                        }).interactable = !busy;
                    }
                }
                var rows = (side.properties.Length + columns - 1) / columns;
                list.sizeDelta = new Vector2(columnWidth, Mathf.Max(rows * (baseHeight + gap) - gap, gridHeight));

                void UpdateTotal(string amount)
                {
                    total.text = TryCash(amount, out var money)
                        ? Money(money + side.properties.Sum(position => (long)board.Cells[position].Price))
                        : "Укажите сумму";
                }
            }

            void Propose()
            {
                if (!TryCash(offeredCash, out var cash) || !TryCash(requestedCash, out var ask))
                { info.text = "Введите целые суммы в тысячах."; return; }
                var mine = Array.Find(room.game.players, player => player.seat == room.viewerSeat);
                var other = Array.Find(room.game.players, player => player.seat == partner);
                if (cash > mine.balance || ask > other.balance)
                { info.text = "У одного из участников не хватает денег."; return; }
                if (cash == 0 && ask == 0 && offered.Count == 0 && requested.Count == 0)
                { info.text = "Добавьте деньги или клетки."; return; }
                execute(new RoomCommand(RoomAction.Trade, room.code)
                {
                    tradeAction = "propose", expectedRevision = room.revision, targetSeat = partner,
                    offer = new RoomTradeSide { cash = cash, properties = given.properties },
                    request = new RoomTradeSide { cash = ask, properties = taken.properties }
                });
            }

            void Resolve(string action) => execute(new RoomCommand(RoomAction.Trade, room.code)
                { tradeAction = action, expectedRevision = room.revision, tradeId = current.id });
        }

        public void Observe(RoomSnapshot room)
        {
            if (!IsDraft) return;
            var outgoing = room.game.trades?.FirstOrDefault(trade => trade.fromSeat == room.viewerSeat && trade.toSeat == otherSeat);
            if (outgoing != null) Open(outgoing);
        }

        private static bool TryCash(string text, out int value) =>
            int.TryParse(string.IsNullOrEmpty(text) ? "0" : text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
