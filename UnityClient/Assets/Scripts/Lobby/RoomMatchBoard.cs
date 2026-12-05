using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    internal sealed class RoomMatchBoard
    {
        private readonly PrototypeUi ui;
        private readonly IBoardCatalog boards;
        private readonly IBoardSkinCatalog skins;
        private readonly Action<RoomCommand> execute;
        private readonly BoardTileView tiles;
        private readonly IMatchCosmeticCatalog cosmetics;
        private readonly MatchCosmeticView cosmeticView;
        private readonly RoomTradeScreen tradeScreen;
        private string displayedRoom;
        private string displayedLayout;
        private int selectedCell = -1;
        private bool showTrades;

        public RoomMatchBoard(PrototypeUi ui, IBoardCatalog boards, IBoardSkinCatalog skins, IMatchCosmeticCatalog cosmetics,
            Action<RoomCommand> execute)
        {
            this.ui = ui;
            this.boards = boards;
            this.skins = skins;
            this.execute = execute;
            tiles = new BoardTileView(ui);
            this.cosmetics = cosmetics;
            cosmeticView = new MatchCosmeticView(ui);
            tradeScreen = new RoomTradeScreen(ui, execute);
        }

        public void Draw(RectTransform root, RoomSnapshot room, float width, bool busy, string notice)
        {
            if (displayedRoom != room.code || displayedLayout != room.layout)
            {
                selectedCell = -1;
                showTrades = false;
                tradeScreen.Reset();
                displayedRoom = room.code;
                displayedLayout = room.layout;
            }

            var skin = skins.Get(room.theme);
            var palette = skin.Palette;
            var game = room.game;
            var playing = game != null;
            var panel = ui.Panel(root, "Board", 389, 139, width, 554, Hex(palette.panel));
            var heading = ui.Label(panel, "", 18, 12, width - 200, 34, 20, Hex(palette.ink), FontStyle.Bold);
            var ruleset = string.IsNullOrEmpty(room.rulesetVersion) ? BoardDefinition.ClassicRuleset : room.rulesetVersion;
            if (ruleset != BoardDefinition.ClassicRuleset || (room.layout != "compact" && room.layout != "large"))
            {
                heading.text = "Поле";
                ui.Label(panel, "Для этого поля нужна другая версия игры.", 18, 50, width - 36, 34, 16, Hex(palette.muted));
                return;
            }

            var definition = boards.Load(room.layout == "large" ? BoardLayout.Large : BoardLayout.Compact, ruleset);
            var size = playing ? Mathf.Min(480, width - 252) : 480;
            var left = playing ? 18 : (width - size) / 2;
            var canTrade = playing && game.phase != "finished" &&
                Array.Exists(game.players, player => player.seat == room.viewerSeat && !player.eliminated);
            if (!canTrade) showTrades = false;
            Text toggleLabel = null;
            RectTransform body = null;
            if (canTrade)
            {
                var toggle = ui.Panel(panel, "Trade toggle", width - 171, 12, 153, 34, Hex(palette.raised));
                toggleLabel = ui.Label(toggle, "", 0, 0, 153, 34, 14, Hex(palette.ink),
                    FontStyle.Bold, TextAnchor.MiddleCenter);
                ui.Button(toggle, () => { showTrades = !showTrades; RenderBody(); });
            }
            RenderBody();

            void RenderBody()
            {
                if (body != null)
                {
                    body.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(body.gameObject);
                }
                body = ui.Box(panel, "Match body", 0, 0, width, 554);
                heading.text = showTrades ? "Сделки" : (playing ? "Поле · " : "Предпросмотр поля · ") + skin.Name;
                if (toggleLabel != null)
                {
                    var incoming = game.trades?.Count(trade => trade.toSeat == room.viewerSeat) ?? 0;
                    toggleLabel.text = showTrades ? "К полю" : incoming == 0 ? "Сделки" : $"Сделки · {incoming}";
                }
                if (showTrades)
                    tradeScreen.Draw(ui.Box(body, "Trades", 18, 54, width - 36, 480), room, definition, skin,
                        width - 36, busy, notice, RenderBody);
                else
                {
                    DrawField(body, room, skin, definition, left, size, busy);
                    if (playing) DrawGameControls(body, room, skin, definition, left + size + 16, width - size - left - 34, busy, notice);
                }
            }
        }

        private void DrawField(RectTransform panel, RoomSnapshot room, BoardSkin skin, BoardDefinition definition,
            float left, float size, bool busy)
        {
            var palette = skin.Palette;
            var game = room.game;
            const float margin = BoardTileView.PriceMargin;
            var gridSize = size - 2 * margin;
            var board = ui.Panel(panel, "Board cells", left + margin, 54 + margin, gridSize, gridSize, Hex(palette.center));
            var step = gridSize / definition.SideLength;
            var inset = step + 8;
            var centerSize = gridSize - 2 * inset;
            var center = ui.Box(board, "Board center", inset, inset, centerSize, centerSize);
            var borders = new Image[definition.Cells.Count];
            RectTransform content = null;
            var viewer = game == null ? null : Array.Find(game.players, player => player.seat == room.viewerSeat);
            var groupOwners = game == null ? null : CompleteGroupOwners.Resolve(definition, game.properties);
            var playerStyles = game?.players.ToDictionary(player => player.seat, player => player.skins);
            var openingCorner = room.corner == "park" ? null : room.corners?.FirstOrDefault(choice => choice.id == room.corner)?.name;
            for (var index = 0; index < definition.Cells.Count; index++)
            {
                var cellIndex = index;
                var property = game == null ? null : Array.Find(game.properties, item => item.position == index);
                var cornerLabel = index != 0 ? null : room.corner switch
                {
                    "teleport" => "ТЕЛЕП.",
                    "roulette" => "ШАНС",
                    "jackpot" => "ДЖЕКПОТ",
                    _ => null
                };
                var tile = tiles.Draw(board, definition, index, step, skin, property?.seat, index == selectedCell,
                    () => Select(cellIndex), property?.mortgaged == true, cornerLabel);
                borders[index] = tile.Border;
                if (game != null)
                {
                    if (groupOwners[index] >= 0 && playerStyles.TryGetValue(groupOwners[index], out var style))
                        cosmeticView.Cell(tile.Art, cosmetics.CellsFor(style?.cells), tile.ArtSize, tile.ArtSize);
                    DrawTokens(tile.Art, game, skin, index, tile.ArtSize);
                }
            }
            RenderCenter();

            void Select(int index)
            {
                if (selectedCell >= 0) borders[selectedCell].color = Hex(palette.line);
                selectedCell = index;
                if (selectedCell >= 0) borders[selectedCell].color = Hex(palette.accent);
                RenderCenter();
            }

            void RenderCenter()
            {
                if (content != null)
                {
                    content.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(content.gameObject);
                }

                if (selectedCell >= 0)
                {
                    var cell = definition.Cells[selectedCell];
                    var owner = game == null ? null : Array.Find(game.properties, item => item.position == selectedCell);
                    var style = groupOwners != null && playerStyles.TryGetValue(groupOwners[selectedCell], out var selection)
                        ? cosmetics.CellsFor(selection?.cells) : null;
                    content = DrawCellCard(center, centerSize, room, skin, cell, selectedCell, owner,
                        selectedCell == 0 ? openingCorner : null, () => Select(-1), viewer, busy, style);
                    return;
                }

                var summary = game == null ? $"{room.cellCount} клеток" : game.phase == "finished"
                    ? "Партия завершена" : $"Раунд {game.round}";
                content = ui.Box(center, "Match summary", 0, 0, centerSize, centerSize);
                var showDice = game?.lastRoll is { first: >= 1 and <= 6, second: >= 1 and <= 6 };
                var mid = centerSize / 2;
                ui.Label(content, summary, 0, mid - (showDice ? 93 : 37), centerSize, 38,
                    24, Hex(palette.accent), FontStyle.Bold, TextAnchor.MiddleCenter);
                if (showDice)
                {
                    playerStyles.TryGetValue(game.lastRollSeat, out var roller);
                    cosmeticView.Dice(content, cosmetics.DiceFor(roller?.dice), game.lastRoll.first, game.lastRoll.second,
                        centerSize / 2, mid - 36, 50);
                    if (game.lastRollSeat >= 0)
                        ui.Label(content, PlayerName(room, game.lastRollSeat), 0, mid + 20, centerSize, 25, 13,
                            Hex(palette.ink), FontStyle.Normal, TextAnchor.MiddleCenter);
                }
                var hint = viewer != null && viewer.debt > 0
                    ? $"Ваш долг {Money(viewer.debt)} до конца своего хода в раунде {viewer.debtDueRound}"
                    : "Нажмите на клетку, чтобы открыть карточку. Цены в тыс. $";
                ui.Label(content, hint, 10, mid + (showDice ? 47 : 5), centerSize - 20, 48,
                    13, Hex(palette.muted), FontStyle.Normal, TextAnchor.MiddleCenter);
                if (game != null && room.corner == "jackpot")
                    ui.Label(content, $"Джекпот {Money(game.jackpot)}", 0, mid + (showDice ? 96 : 62), centerSize, 28, 16,
                        Hex(palette.accent), FontStyle.Bold, TextAnchor.MiddleCenter);
            }
        }

        private RectTransform DrawCellCard(RectTransform center, float size, RoomSnapshot room, BoardSkin skin, BoardCell cell,
            int index, RoomProperty owner, string cornerName, Action close, RoomMatchPlayer viewer, bool busy, CellStyle style)
        {
            var palette = skin.Palette;
            var ink = Hex(palette.ink);
            var muted = Hex(palette.muted);
            var card = ui.Panel(center, "Cell details", 0, 0, size, size, Hex(palette.panel));
            ui.Panel(card, "Cell accent", 0, 0, size, 4, Hex(skin.GroupColor(cell.GroupId)));
            ui.Label(card, $"Клетка {index + 1}", 14, 14, size - 60, 25, 13, muted);
            var closeButton = ui.Panel(card, "Закрыть карточку", size - 43, 13, 30, 30, Hex(palette.raised));
            ui.Label(closeButton, "×", 0, 0, 30, 30, 21, ink, FontStyle.Normal, TextAnchor.MiddleCenter);
            ui.Button(closeButton, () => close());

            var picture = ui.Box(card, "Cell picture", 14, 47, 98, 60);
            tiles.DrawArt(picture, cell, skin, 0, 0, 98, 60);
            if (style != null) cosmeticView.Cell(picture, style, 98, 60);
            ui.Label(card, cornerName ?? skin.CellName(cell), 125, 45, size - 139, 73, 21,
                ink, FontStyle.Bold, TextAnchor.UpperLeft);
            ui.Panel(card, "Divider", 14, 126, size - 28, 1, Hex(palette.line));
            if (cell.IsProperty)
            {
                var half = (size - 44) / 2;
                Field("Группа", skin.GroupName(cell.GroupId), 14, 136, half);
                Field("Владелец", owner == null ? "Свободна" : PlayerName(room, owner.seat), 30 + half, 136, half);
                Field("Цена покупки", Money(cell.Price), 14, 195, half);
                Field(owner?.mortgaged == true ? "В залоге · аренда" : "Аренда", Money(owner?.mortgaged == true ? 0 : cell.Rent),
                    30 + half, 195, half);
                if (viewer != null && owner?.seat == viewer.seat && room.game.turnSeat == viewer.seat)
                {
                    var value = Mathf.Max(1, cell.Price / 2);
                    var action = owner.mortgaged ? "redeem" : "mortgage";
                    var title = owner.mortgaged ? "Выкупить за " : "Заложить за ";
                    var actions = ui.Box(card, "Property actions", 14, 0, size - 28, size);
                    MoveButton(actions, room, skin, title + Money(value), action, size - 45, size - 28,
                        !busy && (!owner.mortgaged || viewer.balance >= value), index);
                }
            }
            else
            {
                Field("Тип клетки", cornerName == null ? skin.EffectName(cell.EffectId) : "Угловая клетка", 14, 140, size - 28);
                var description = index == 0 ? DescribeCorner(room) : cell.EffectId == "fee"
                    ? "Сбор " + Money(room.economy.boardFee) : skin.CellDescription(cell);
                ui.Label(card, description, 14, 220, size - 28, size - 232, 15,
                    ink, FontStyle.Normal, TextAnchor.UpperLeft);
            }

            return card;

            void Field(string label, string value, float x, float y, float width)
            {
                ui.Label(card, label, x, y, width, 20, 12, muted);
                var text = ui.Label(card, value, x, y + 23, width, 50, 16, ink, FontStyle.Bold, TextAnchor.UpperLeft);
                text.verticalOverflow = VerticalWrapMode.Truncate;
            }
        }

        private static string DescribeCorner(RoomSnapshot room) => room.corner switch
        {
            "roulette" => $"Можно сыграть на {Money(room.economy.rouletteStake)}. Шансы выигрыша и штрафа равны.",
            "jackpot" => "При остановке получите все средства, накопленные из уплаченных сборов.",
            "teleport" => "Случайная клетка. После перемещения срабатывает её обычное действие.",
            _ => "Остановка без дополнительного действия."
        };

        private void DrawTokens(RectTransform tile, RoomGame game, BoardSkin skin, int position, float size)
        {
            var occupants = game.players.Where(player => !player.eliminated && player.position == position).ToArray();
            var tokenSize = occupants.Length > 5 ? 5f : 7f;
            var columns = Mathf.Max(1, Mathf.FloorToInt((size - 4) / (tokenSize + 1)));
            for (var i = 0; i < occupants.Length; i++)
                ui.Panel(tile, "Player " + (occupants[i].seat + 1), 2 + i % columns * (tokenSize + 1),
                    size - tokenSize - 2 - i / columns * (tokenSize + 1), tokenSize, tokenSize, Hex(skin.TokenColor(occupants[i].seat)));
        }

        private void DrawGameControls(RectTransform panel, RoomSnapshot room, BoardSkin skin, BoardDefinition board,
            float left, float width, bool busy, string notice)
        {
            var game = room.game;
            var palette = skin.Palette;
            var controls = ui.Box(panel, "Turn controls", left, 54, width, 480);
            var tied = game.players.Where(player => game.winners.Contains(player.seat))
                .Select(player => player.team).Distinct().Skip(1).Any();
            var headline = game.phase == "finished"
                ? (tied ? "Ничья · " : "Победа · ") + string.Join(", ", game.winners.Select(seat => PlayerName(room, seat)))
                : "Ходит " + PlayerName(room, game.turnSeat);
            var heading = ui.Label(controls, headline, 0, 0, width, 43, 16, Hex(palette.ink), FontStyle.Bold, TextAnchor.UpperLeft);
            heading.verticalOverflow = VerticalWrapMode.Truncate;

            var y = 47f;
            foreach (var player in game.players)
            {
                ui.Panel(controls, "Player token", 0, y + 6, 8, 8, Hex(skin.TokenColor(player.seat)));
                var caption = player.eliminated ? "выбыл" : Money(player.balance);
                var won = game.winners.Contains(player.seat);
                var color = Hex(won ? palette.accent : player.eliminated ? palette.muted : palette.ink);
                var marker = player.jailed ? " · Тюрьма" : player.debt > 0 ? " · Долг" : "";
                var name = ui.Label(controls, PlayerName(room, player.seat) + marker, 14, y, width - 99, 21, 13, color,
                    won ? FontStyle.Bold : FontStyle.Normal);
                name.verticalOverflow = VerticalWrapMode.Truncate;
                ui.Label(controls, caption, width - 83, y, 83, 21, 13, color, FontStyle.Normal, TextAnchor.MiddleRight);
                y += 22;
            }

            var status = ui.Label(controls, notice ?? EventText(room, skin, board), 0, y + 12, width, 76, 14,
                Hex(palette.muted), FontStyle.Normal, TextAnchor.UpperLeft);
            status.verticalOverflow = VerticalWrapMode.Truncate;

            var viewer = Array.Find(game.players, player => player.seat == room.viewerSeat);
            if (viewer == null || viewer.eliminated || game.phase == "finished") return;
            if (game.turnSeat == room.viewerSeat)
            {
                if (game.phase == "roll")
                {
                    var title = game.bonusRoll ? "Бросить ещё раз" : "Бросить кубики";
                    if (viewer.jailed) title = viewer.hasReleaseRoll ? "Выйти из тюрьмы" : $"Бросить на дубль · {viewer.jailAttempts + 1}/3";
                    if (viewer.waitingForJailPayment)
                        MoveButton(controls, room, skin, "Завершить ход", "end", 365, width, !busy);
                    else
                        MoveButton(controls, room, skin, title, "roll", 365, width, !busy);
                }
                if (game.phase == "offer")
                {
                    var price = board.Cells[viewer.position].Price;
                    MoveButton(controls, room, skin, "Купить за " + Money(price), "buy", 365, width,
                        !busy && viewer.balance >= price && viewer.debt == 0);
                    MoveButton(controls, room, skin, "Пропустить покупку", "end", 402, width, !busy);
                }
                if (game.phase == "end") MoveButton(controls, room, skin, "Завершить ход", "end", 365, width, !busy);
                if (game.phase == "roulette")
                {
                    MoveButton(controls, room, skin, "Сыграть · ±" + Money(room.economy.rouletteStake), "roulette-play", 365, width, !busy);
                    MoveButton(controls, room, skin, "Пропустить рулетку", "roulette-pass", 402, width, !busy);
                }
            }

            var confirm = ui.Panel(controls, "Forfeit", 0, 447, width, 30, Hex(palette.raised));
            var label = ui.Label(confirm, "Сдаться", 0, 0, width, 30, 13, Hex(palette.muted), FontStyle.Normal, TextAnchor.MiddleCenter);
            var confirmed = false;
            ui.Button(confirm, () =>
            {
                if (confirmed) Send(room, "forfeit");
                else
                {
                    confirmed = true;
                    label.text = "Подтвердить сдачу";
                }
            }).interactable = !busy;
        }

        private void MoveButton(RectTransform parent, RoomSnapshot room, BoardSkin skin, string title,
            string action, float y, float width, bool enabled, int position = 0)
        {
            var button = ui.Panel(parent, title, 0, y, width, 32, Hex(skin.Palette.accent));
            ui.Label(button, title, 0, 0, width, 32, 14, Hex(skin.Palette.background), FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(button, () => Send(room, action, position)).interactable = enabled;
        }

        private void Send(RoomSnapshot room, string action, int position = 0) =>
            execute(new RoomCommand(RoomAction.Move, room.code)
                { gameAction = action, expectedRevision = room.revision, position = position });

        internal static string Money(long thousands) =>
            (thousands * 1000L).ToString("N0", CultureInfo.InvariantCulture).Replace(",", "\u00a0") + " $";

        internal static string PlayerName(RoomSnapshot room, int seat) =>
            Array.Find(room.players, player => player.seat == seat)?.login ?? $"Игрок {seat + 1}";

        private static string EventText(RoomSnapshot room, BoardSkin skin, BoardDefinition board)
        {
            var game = room.game;
            if (game.lastEvent == null || string.IsNullOrEmpty(game.lastEvent.kind)) return "Первый ход";
            var dice = game.lastRoll == null || game.lastRoll.first == 0 ? "" : $"Кубики {game.lastRoll.first} + {game.lastRoll.second}\n";
            var events = game.recentEvents == null || game.recentEvents.Length == 0 ? new[] { game.lastEvent } : game.recentEvents;
            var recent = events.Where(entry => entry.kind != "roll" || entry.amount > 0).Reverse().Take(2).Reverse().ToArray();
            if (recent.Length == 0) recent = new[] { game.lastEvent };
            return dice + string.Join("\n", recent.Select(entry => Describe(room, skin, board, entry)));
        }

        private static string Describe(RoomSnapshot room, BoardSkin skin, BoardDefinition board, RoomMatchEvent last)
        {
            var player = PlayerName(room, last.seat);
            var tile = skin.CellName(board.Cells[last.position]);
            return last.kind switch
            {
                "roll" => player + " · " + tile + (last.amount > 0 ? " · за круг +" + Money(last.amount) : ""),
                "buy" => $"{player} купил «{tile}» за {Money(last.amount)}",
                "rent" => $"{player} заплатил {Money(last.amount)} аренды",
                "rent_debt" => $"{player} должен {Money(last.amount)} за аренду",
                "board_fee" => $"{player} внёс сбор {Money(last.amount)}",
                "fee_debt" => $"{player} должен {Money(last.amount)} за сбор",
                "jackpot" => $"{player} получил джекпот {Money(last.amount)}",
                "teleport" => $"{player} перенесён на «{tile}»",
                "roulette_win" => $"{player} выиграл {Money(last.amount)}",
                "roulette_loss" => $"{player} получил штраф {Money(last.amount)}",
                "trade" => $"{player} принял сделку",
                "jail_double" => $"{player} в тюрьме за второй дубль",
                "jail_tile" => $"{player} отправлен в тюрьму",
                "jail_attempt" => $"{player} остаётся в тюрьме · {last.amount}/3",
                "jail_fee" => $"{player} заплатил {Money(last.amount)} за выход",
                "jail_debt" => $"{player} ждёт оплаты выхода из тюрьмы",
                "jail_release" => $"{player} вышел из тюрьмы",
                "mortgage" => $"{player} заложил «{tile}»",
                "redeem" => $"{player} выкупил «{tile}»",
                "bankrupt" => $"{player} выбыл из-за долга",
                "forfeit" => $"{player} сдался",
                _ => ""
            };
        }
    }
}
