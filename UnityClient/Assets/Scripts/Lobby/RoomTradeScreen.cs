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
        private readonly Action<RoomCommand> execute;
        private readonly HashSet<int> offered = new HashSet<int>();
        private readonly HashSet<int> requested = new HashSet<int>();
        private int otherSeat = -1;
        private int tradeId;
        private string offeredCash = "";
        private string requestedCash = "";
        private string hint;

        public RoomTradeScreen(PrototypeUi ui, Action<RoomCommand> execute)
        {
            this.ui = ui;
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
            if (property?.seat == room.viewerSeat) Toggle(offered, position);
            else if (property?.seat == otherSeat) Toggle(requested, position);
            else hint = "Выберите свою клетку или клетку участника договора.";
        }

        private void Toggle(HashSet<int> selection, int position)
        {
            if (!selection.Add(position)) selection.Remove(position);
            hint = null;
        }

        public void Draw(RectTransform root, RoomSnapshot room, BoardDefinition board, BoardSkin skin,
            float width, float height, bool busy, string notice, Action redraw)
        {
            var palette = skin.Palette;
            var ink = Hex(palette.ink);
            var muted = Hex(palette.muted);
            var current = room.game.trades?.FirstOrDefault(trade => trade.id == tradeId);
            var draft = current == null;
            var incoming = current?.toSeat == room.viewerSeat;
            var partner = draft ? otherSeat : incoming ? current.fromSeat : current.toSeat;
            ui.Label(root, "Договор", 5, 0, width - 10, 34, 23, ink, FontStyle.Bold);
            var caption = draft ? "Выберите клетки прямо на поле" : incoming ? "Входящее предложение" : "Предложение отправлено";
            ui.Label(root, caption, 5, 35, width - 10, 22, 14, muted);

            if (draft)
            {
                offered.IntersectWith(room.game.properties.Where(property => property.seat == room.viewerSeat).Select(property => property.position));
                requested.IntersectWith(room.game.properties.Where(property => property.seat == partner).Select(property => property.position));
            }

            var given = draft ? new RoomTradeSide { properties = offered.OrderBy(position => position).ToArray() }
                : incoming ? current.request : current.offer;
            var taken = draft ? new RoomTradeSide { properties = requested.OrderBy(position => position).ToArray() }
                : incoming ? current.offer : current.request;
            var columnWidth = (width - 12) / 2;
            DrawSide(0, "Вы отдаёте", room.viewerSeat, given, offeredCash, value => offeredCash = value);
            DrawSide(columnWidth + 12, PlayerName(room, partner) + " отдаёт", partner, taken, requestedCash, value => requestedCash = value);

            var info = ui.Label(root, notice ?? hint ?? "", 5, height - 66, width - 10, 27, 13,
                Hex(palette.accent), FontStyle.Normal, TextAnchor.MiddleLeft);
            InterfaceTheme.Restrict(info);
            if (draft)
                TableButton(ui, root, skin, "Предложить", 0, height - 36, width, 36, Propose, !busy, true);
            else if (incoming)
            {
                TableButton(ui, root, skin, "Отказаться", 0, height - 36, columnWidth, 36, () => Resolve("cancel"), !busy);
                TableButton(ui, root, skin, "Принять", columnWidth + 12, height - 36, columnWidth, 36, () => Resolve("accept"), !busy, true);
            }
            else
                TableButton(ui, root, skin, "Отозвать", 0, height - 36, width, 36, () => Resolve("cancel"), !busy);

            void DrawSide(float x, string title, int seat, RoomTradeSide side, string cash, Action<string> onCash)
            {
                const float top = 66;
                var heightOfSide = height - top - 72;
                var panel = ui.Surface(root, title, x, top, columnWidth, heightOfSide, Hex(palette.panel));
                ui.Panel(panel, "Цвет участника", 0, 8, 3, 22, Hex(skin.TokenColor(seat)));
                InterfaceTheme.Restrict(ui.Label(panel, title, 11, 4, columnWidth - 20, 28, 15, ink, FontStyle.Bold));
                var total = ui.Label(panel, "", 10, heightOfSide - 30, columnWidth - 20, 26, 14, ink, FontStyle.Bold);
                if (draft)
                {
                    var input = ui.Field(panel, "Сумма", 10, 36, columnWidth - 20, 32, Hex(palette.background), ink, 10,
                        initial: cash, placeholder: "Деньги в тысячах");
                    input.contentType = InputField.ContentType.IntegerNumber;
                    input.interactable = !busy;
                    input.onValueChanged.AddListener(value => { onCash(value); UpdateTotal(value); });
                    UpdateTotal(cash);
                }
                else
                {
                    ui.Label(panel, Money(side.cash) + " наличными", 10, 36, columnWidth - 20, 32, 15, ink);
                    UpdateTotal(side.cash.ToString(CultureInfo.InvariantCulture));
                }

                var listHeight = heightOfSide - 105;
                var (_, list) = TableScroll(ui, panel, "Клетки договора", 8, 73, columnWidth - 16, listHeight, Hex(palette.panel));
                var y = 0f;
                foreach (var position in side.properties)
                {
                    var cell = board.Cells[position];
                    if (draft)
                        TableButton(ui, list, skin, skin.CellLabel(cell) + "  ×", 0, y, columnWidth - 16, 28, () =>
                        {
                            ToggleProperty(room, position);
                            redraw();
                        });
                    else
                        InterfaceTheme.Restrict(ui.Label(list, skin.CellName(cell), 4, y, columnWidth - 24, 28, 14, ink));
                    y += 32;
                }
                list.sizeDelta = new Vector2(columnWidth - 16, Mathf.Max(y, listHeight));

                void UpdateTotal(string amount)
                {
                    total.text = TryCash(amount, out var money)
                        ? "Всего " + Money(money + side.properties.Sum(position => (long)board.Cells[position].Price))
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
