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
        private const float HeaderHeight = 62;
        private readonly PrototypeUi ui;
        private readonly IBoardCatalog boards;
        private readonly IBoardSkinCatalog skins;
        private readonly Action<RoomCommand> execute;
        private readonly BoardTileView tiles;
        private readonly IMatchCosmeticCatalog cosmetics;
        private readonly MatchCosmeticView cosmeticView;
        private readonly RoomTradeScreen tradeScreen;
        private readonly Sprite cityArt;
        private readonly Sprite spaceArt;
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
            cityArt = InterfaceTheme.Illustration("NightDistrict");
            spaceArt = InterfaceTheme.Illustration("LunarQuarter");
        }

        public void Draw(RectTransform root, RoomSnapshot room, float x, float y, float width, float height, bool busy, string notice)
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
            var panel = ui.Surface(root, "Игровой стол", x, y, width, height, Hex(palette.panel));
            var heading = ui.Label(panel, "", 20, 12, width - 208, 40, 25, Hex(palette.ink), FontStyle.Bold);
            ui.Panel(panel, "Разделитель", 20, 55, width - 40, 1, Hex(palette.line));
            var ruleset = string.IsNullOrEmpty(room.rulesetVersion) ? BoardDefinition.ClassicRuleset : room.rulesetVersion;
            BoardLayout? layout = (ruleset, room.layout) switch
            {
                (BoardDefinition.ClassicRuleset, "compact") => BoardLayout.Compact,
                (BoardDefinition.ClassicRuleset, "large") => BoardLayout.Large,
                (BoardDefinition.PerimeterRuleset or BoardDefinition.PerimeterEventsRuleset or BoardDefinition.PerimeterLegacyRuleset,
                    "perimeter") => BoardLayout.Perimeter,
                _ => null
            };
            if (!layout.HasValue)
            {
                heading.text = "Поле";
                ui.Label(panel, "Для этого поля нужна другая версия игры.", 18, 50, width - 36, 34, 16, Hex(palette.muted));
                return;
            }

            var definition = boards.Load(layout.Value, ruleset);
            var fieldColumn = playing ? width * .59f : width;
            var size = Mathf.Min(height - HeaderHeight - 16, fieldColumn - 40);
            var left = (fieldColumn - size) / 2;
            var canTrade = playing && game.phase != "finished" &&
                Array.Exists(game.players, player => player.seat == room.viewerSeat && !player.eliminated);
            if (!canTrade) showTrades = false;
            Text toggleLabel = null;
            RectTransform body = null;
            if (canTrade)
            {
                var toggle = ui.Surface(panel, "Сделки", width - 172, 11, 152, 36, Hex(palette.raised));
                toggleLabel = ui.Label(toggle, "", 0, 0, 152, 36, 15, Hex(palette.ink),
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
                body = ui.Box(panel, "Содержимое партии", 0, 0, width, height);
                heading.text = showTrades ? "Сделки" : skin.Name + (playing ? "" : " · " + RoomScreen.CellCountLabel(room.cellCount));
                if (toggleLabel != null)
                {
                    var incoming = game.trades?.Count(trade => trade.toSeat == room.viewerSeat) ?? 0;
                    toggleLabel.text = showTrades ? "К полю" : incoming == 0 ? "Сделки" : $"Сделки · {incoming}";
                }
                if (showTrades)
                    tradeScreen.Draw(ui.Box(body, "Сделки", 20, HeaderHeight + 8, width - 40, height - HeaderHeight - 8), room, definition, skin,
                        width - 40, busy, notice, RenderBody);
                else
                {
                    DrawField(body, room, skin, definition, left, size, busy);
                    if (playing) DrawGameControls(body, room, skin, definition, fieldColumn + 4, width - fieldColumn - 24,
                        height - HeaderHeight - 17, busy, notice);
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
            var surround = ui.Surface(panel, "Основа поля", left, HeaderHeight, size, size, Hex(palette.background));
            var board = ui.Panel(surround, "Клетки", margin, margin, gridSize, gridSize, Hex(palette.center));
            var step = gridSize / definition.SideLength;
            var inset = (definition.ClockwiseFromTopLeft ? BoardTileView.CornerDepth(step) : step) + 8;
            var centerSize = gridSize - 2 * inset;
            var center = ui.Surface(board, "Центр поля", inset, inset, centerSize, centerSize, Hex(palette.background));
            InterfaceTheme.Cover(ui, center, room.theme == "space" ? spaceArt : cityArt, 2, 2, centerSize - 4, centerSize - 4,
                new Color(1, 1, 1, .36f), .33f);
            var borders = new Image[definition.Cells.Count];
            RectTransform content = null;
            var viewer = game == null ? null : Array.Find(game.players, player => player.seat == room.viewerSeat);
            var groupOwners = game == null ? null : CompleteGroupOwners.Resolve(definition, game.properties);
            var playerStyles = game?.players.ToDictionary(player => player.seat, player => player.skins);
            var cornerName = room.corners?.FirstOrDefault(choice => choice.id == room.corner)?.name;
            for (var index = 0; index < definition.Cells.Count; index++)
            {
                var cellIndex = index;
                var cell = definition.Cells[index];
                var splitJail = definition.SplitJailCorner && cell.EffectId == "detention";
                var property = game == null ? null : Array.Find(game.properties, item => item.position == index);
                var cornerLabel = IsSelectedCorner(cell, index) ? room.corner switch
                {
                    "teleport" => "ТЕЛЕПОРТ",
                    "roulette" => "РУЛЕТКА",
                    "jackpot" => "КАЗИНО",
                    _ => "ПАРК"
                } : null;
                var selected = index == selectedCell || (splitJail && index + 1 == selectedCell);
                var tile = tiles.Draw(board, definition, index, step, skin, property?.seat, selected,
                    () => Select(cellIndex), property?.mortgaged == true, cornerLabel, property?.level ?? 0, room.corner,
                    splitJail ? () => Select(cellIndex + 1) : null);
                borders[index] = tile.Border;
                if (game != null)
                {
                    if (groupOwners[index] >= 0 && playerStyles.TryGetValue(groupOwners[index], out var style))
                        cosmeticView.Cell(tile.Art, cosmetics.CellsFor(style?.cells), tile.ArtSize, tile.ArtHeight);
                    if (property != null)
                        tiles.DrawBranches(tile.Art, property.level, 2, 1, tile.ArtSize - 4, property.level == 5 ? 12 : 8);
                    DrawTokens(tile.Art, game, skin, index, tile.ArtSize, tile.ArtHeight,
                        splitJail || (definition.ClockwiseFromTopLeft && cell.EffectId == "penalty"), property?.level ?? 0);
                }
                if (splitJail)
                {
                    index++;
                    borders[index] = tile.Border;
                    if (game != null) DrawTokens(tile.Art, game, skin, index, tile.ArtSize, tile.ArtHeight, true, 0);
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
                    var fullGroup = owner != null && groupOwners[selectedCell] == owner.seat;
                    content = DrawCellCard(center, centerSize, room, skin, cell, selectedCell, owner, fullGroup,
                        IsSelectedCorner(cell, selectedCell) ? cornerName : null, () => Select(-1), viewer, busy, style);
                    return;
                }

                var summary = game == null ? RoomScreen.CellCountLabel(room.cellCount) : game.phase == "finished"
                    ? "Партия завершена" : $"Раунд {game.round}";
                content = ui.Box(center, "Match summary", 0, 0, centerSize, centerSize);
                var showDice = game?.lastRoll is { first: >= 1 and <= 6, second: >= 1 and <= 6 };
                var mid = centerSize / 2;
                ui.Label(content, summary, 0, mid - (showDice ? 93 : 37), centerSize, 38,
                    29, Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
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
                    : definition.ClockwiseFromTopLeft ? "Нажмите на клетку. k — тысячи игровых долларов."
                    : "Нажмите на клетку, чтобы открыть карточку. Цены в тыс. $";
                var details = ui.Surface(content, "Сведения о поле", 12, mid + (showDice ? 51 : 10), centerSize - 24, 42,
                    Hex(palette.background));
                InterfaceTheme.Restrict(ui.Label(details, hint, 8, 0, centerSize - 40, 42, 13, Hex(palette.ink),
                    FontStyle.Normal, TextAnchor.MiddleCenter));
                if (game != null && room.corner == "jackpot")
                    ui.Label(content, $"Джекпот {Money(game.jackpot)}", 0, mid + (showDice ? 96 : 62), centerSize, 28, 16,
                        Hex(palette.accent), FontStyle.Bold, TextAnchor.MiddleCenter);
            }
        }

        private static bool IsSelectedCorner(BoardCell cell, int index) =>
            cell.EffectId == "room-corner" || (index == 0 && cell.EffectId == "park");

        private RectTransform DrawCellCard(RectTransform center, float size, RoomSnapshot room, BoardSkin skin, BoardCell cell,
            int index, RoomProperty owner, bool fullGroup, string cornerName, Action close, RoomMatchPlayer viewer, bool busy, CellStyle style)
        {
            var palette = skin.Palette;
            var ink = Hex(palette.ink);
            var muted = Hex(palette.muted);
            var card = ui.Surface(center, "Карточка клетки", 0, 0, size, size, Hex(palette.panel));
            ui.Panel(card, "Cell accent", 0, 0, size, 4, Hex(skin.GroupColor(cell.GroupId)));
            var standard = room.layout == "perimeter";
            ui.Label(card, $"Клетка {(standard ? index : index + 1)}", 14, 14, size - 60, 25, 13, muted);
            var closeButton = ui.Surface(card, "Закрыть карточку", size - 43, 13, 30, 30, Hex(palette.raised));
            ui.Label(closeButton, "×", 0, 0, 30, 30, 21, ink, FontStyle.Normal, TextAnchor.MiddleCenter);
            ui.Button(closeButton, () => close());

            const float pictureWidth = 81;
            var picture = ui.Surface(card, "Изображение клетки", 14, 45, pictureWidth, 51, Hex(palette.raised));
            if (standard && cell.EffectId is not ("fee" or "corner-rest"))
                tiles.DrawIcon(picture, cell, room.corner, 3, 2, pictureWidth - 6, 47);
            else if (skin.CellImage(cell) == BoardSkin.DefaultCellImage)
                ui.Label(picture, skin.CellLabel(cell), 0, 4, pictureWidth, 43, 13, ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            else
                tiles.DrawArt(picture, cell, skin, 2, 2, pictureWidth - 4, 47);
            if (style != null) cosmeticView.Cell(picture, style, pictureWidth, 51);
            var name = ui.Label(card, cornerName ?? skin.CellName(cell), 108, 43, size - 122, 59, 20,
                ink, FontStyle.Bold, TextAnchor.MiddleLeft);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 14;
            name.resizeTextMaxSize = 20;
            ui.Panel(card, "Разделитель", 14, 108, size - 28, 1, Hex(palette.line));
            if (cell.IsProperty)
            {
                var level = owner?.level ?? 0;
                var half = (size - 44) / 2;
                Field("Группа", skin.GroupName(cell.GroupId), 14, 115, half);
                Field("Владелец", owner == null ? "Свободна" : PlayerName(room, owner.seat), 30 + half, 115, half);
                Field(owner == null ? "Цена покупки" : "Стоимость", Money(cell.ValueAtLevel(level)), 14, 153, half);
                Field(owner?.mortgaged == true ? "В залоге · аренда" : "Аренда",
                    Money(owner?.mortgaged == true ? 0 : cell.RentAtLevel(level)), 30 + half, 153, half);
                if (cell.BranchLimit > 0)
                {
                    var status = fullGroup ? $"Филиалы {level}/{cell.BranchLimit}" : $"Филиалы {level}/{cell.BranchLimit} · нужна вся группа";
                    InterfaceTheme.Restrict(ui.Label(card, status, 14, 190, size - 28, 20, 12, muted));
                    if (level > 0 && fullGroup)
                        tiles.DrawBranches(card, level, size - 92, 190, 74, level == 5 ? 14 : 10);
                }

                if (viewer != null && owner?.seat == viewer.seat && room.game.turnSeat == viewer.seat && room.game.phase != "finished")
                {
                    var value = Mathf.Max(1, cell.Price / 2);
                    var action = owner.mortgaged ? "redeem" : "mortgage";
                    var title = owner.mortgaged ? "Выкупить · " : "Залог · ";
                    var split = cell.BranchLimit > 0;
                    var actionWidth = split ? (size - 36) / 2 : size - 28;
                    var actions = ui.Box(card, "Действия клетки", 14, size - 40, size - 28, 34);
                    MoveButton(actions, room, skin, title + Thousands(value), action, 0, actionWidth,
                        !busy && (!owner.mortgaged || viewer.balance >= value), index, split);
                    if (split)
                    {
                        var build = ui.Box(actions, "Филиал", actionWidth + 8, 0, actionWidth, 34);
                        var buildTitle = level == cell.BranchLimit ? "Пять филиалов" : "Филиал · " + Thousands(cell.BranchCost);
                        MoveButton(build, room, skin, buildTitle, "improve", 0, actionWidth, !busy && fullGroup
                            && !owner.mortgaged && level < cell.BranchLimit && viewer.balance >= cell.BranchCost && viewer.debt == 0, index);
                    }
                }
            }
            else
            {
                Field("Тип клетки", cornerName == null ? skin.EffectName(cell.EffectId) : "Угловая клетка", 14, 122, size - 28);
                var description = cell.EffectId switch
                {
                    "start" => $"За полный круг начисляется {Money(room.economy.lapBonus)}.",
                    "fee" => "Сбор " + Money(room.economy.boardFee),
                    "penalty" when standard => "Верхняя половина — отдых для посетителей. Нижняя — тюрьма для задержанных.",
                    "event" when room.rulesetVersion is BoardDefinition.PerimeterRuleset or BoardDefinition.PerimeterEventsRuleset =>
                        "При остановке выпадает случайное событие. Оно может изменить баланс, переместить фишку или затронуть соперников.",
                    _ => IsSelectedCorner(cell, index) ? DescribeCorner(room) : skin.CellDescription(cell)
                };
                ui.Label(card, description, 14, 174, size - 28, size - 184, 15,
                    ink, FontStyle.Normal, TextAnchor.UpperLeft);
            }

            return card;

            void Field(string label, string value, float x, float y, float width)
            {
                ui.Label(card, label, x, y, width, 15, 12, muted);
                var text = ui.Label(card, value, x, y + 16, width, 24, 15, ink, FontStyle.Bold, TextAnchor.UpperLeft);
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

        private void DrawTokens(RectTransform tile, RoomGame game, BoardSkin skin, int position, float width, float height,
            bool jail, int level)
        {
            var occupants = game.players.Where(player => !player.eliminated && player.position == position).ToArray();
            var tokenSize = Mathf.Min(occupants.Length <= 2 ? 17f : occupants.Length <= 6 ? 12f : 9f, Mathf.Min(width, height) / 2);
            var spacing = tokenSize + 1;
            var columns = Mathf.Max(1, Mathf.FloorToInt((width - 4) / spacing));
            var top = level == 0 ? 2 : level == 5 ? 16 : 12;
            var visitors = 0;
            var inmates = 0;
            foreach (var player in occupants)
            {
                var index = jail && player.jailed ? inmates++ : visitors++;
                var (x, y) = jail ? JailPosition(index, player.jailed) :
                    (2 + index % columns * spacing, Mathf.Min(top + index / columns * spacing, height - tokenSize - 2));
                var pawn = ui.Box(tile, "Фишка " + (player.seat + 1), x, y, tokenSize, tokenSize)
                    .gameObject.AddComponent<BoardPawn>();
                pawn.color = Hex(skin.TokenColor(player.seat));
                pawn.raycastTarget = false;
            }

            (float X, float Y) JailPosition(int index, bool imprisoned)
            {
                var diagonal = 0;
                while (index > diagonal) index -= ++diagonal;
                var x = 3 + index * spacing;
                var y = (imprisoned ? 11 : 3) + (diagonal - index) * spacing;
                return imprisoned ? (x, height - tokenSize - y) : (width - tokenSize - x, y);
            }
        }

        private void DrawGameControls(RectTransform panel, RoomSnapshot room, BoardSkin skin, BoardDefinition board,
            float left, float width, float height, bool busy, string notice)
        {
            var game = room.game;
            var palette = skin.Palette;
            var sidebar = ui.Surface(panel, "Ход и участники", left, HeaderHeight, width, height, Hex(palette.center));
            width -= 30;
            height -= 25;
            var controls = ui.Box(sidebar, "Ход", 15, 12, width, height);
            var ownTurn = game.turnSeat == room.viewerSeat;
            var tied = game.players.Where(player => game.winners.Contains(player.seat))
                .Select(player => player.team).Distinct().Skip(1).Any();
            var headline = game.phase == "finished"
                ? (tied ? "Ничья · " : "Победа · ") + string.Join(", ", game.winners.Select(seat => PlayerName(room, seat)))
                : ownTurn ? "Ваш ход" : "Ходит " + PlayerName(room, game.turnSeat);
            var headlineCard = ui.Surface(controls, "Текущий ход", 0, 0, width, 57, Hex(ownTurn ? palette.turn : palette.raised));
            InterfaceTheme.Restrict(ui.Label(headlineCard, headline, 12, 0, width - 24, 57, 22,
                Hex(ownTurn ? palette.accent : palette.ink), FontStyle.Bold));

            var y = 65f;
            var rowHeight = game.players.Length > 8 ? 21f : 25f;
            foreach (var player in game.players)
            {
                var active = player.seat == game.turnSeat;
                var row = ui.Surface(controls, "Игрок", 0, y, width, rowHeight - 2, Hex(active ? palette.turn : palette.panel));
                ui.Surface(row, "Фишка", 8, (rowHeight - 12) / 2, 10, 10, Hex(skin.TokenColor(player.seat)));
                var caption = player.eliminated ? "выбыл" : Money(player.balance);
                var won = game.winners.Contains(player.seat);
                var color = Hex(won ? palette.accent : player.eliminated ? palette.muted : palette.ink);
                var marker = player.jailed ? " · Тюрьма" : player.debt > 0 ? " · Долг" : "";
                InterfaceTheme.Restrict(ui.Label(row, PlayerName(room, player.seat) + marker, 25, 0, width - 135, rowHeight - 2, 14,
                    color, won || active ? FontStyle.Bold : FontStyle.Normal));
                ui.Label(row, caption, width - 105, 0, 97, rowHeight - 2, 13, color, FontStyle.Normal, TextAnchor.MiddleRight);
                y += rowHeight;
            }

            var viewer = Array.Find(game.players, player => player.seat == room.viewerSeat);
            var canPlay = viewer != null && !viewer.eliminated && game.phase != "finished";
            var actionsY = height - 125;
            var messageY = y + 8;
            var messageHeight = Mathf.Clamp((canPlay ? actionsY : height) - messageY - 5, 44, 94);
            var message = ui.Surface(controls, "События", 0, messageY, width, messageHeight, Hex(palette.background));
            InterfaceTheme.Restrict(ui.Label(message, notice ?? EventText(room, skin, board), 10, 7, width - 20,
                Mathf.Max(30, messageHeight - 14), 14, Hex(palette.muted), FontStyle.Normal, TextAnchor.UpperLeft));
            if (!canPlay) return;
            if (ownTurn)
            {
                var alternativeY = actionsY + 42;
                if (game.phase == "roll")
                {
                    var title = game.bonusRoll ? "Бросить ещё раз" : "Бросить кубики";
                    if (viewer.jailed) title = viewer.hasReleaseRoll ? "Выйти из тюрьмы" : $"Бросить на дубль · {viewer.jailAttempts + 1}/3";
                    if (viewer.waitingForJailPayment)
                        MoveButton(controls, room, skin, "Завершить ход", "end", actionsY, width, !busy);
                    else
                        MoveButton(controls, room, skin, title, "roll", actionsY, width, !busy);
                }
                if (game.phase == "offer")
                {
                    var price = board.Cells[viewer.position].Price;
                    MoveButton(controls, room, skin, "Купить за " + Money(price), "buy", actionsY, width,
                        !busy && viewer.balance >= price && viewer.debt == 0);
                    MoveButton(controls, room, skin, "Пропустить покупку", "end", alternativeY, width, !busy, secondary: true);
                }
                if (game.phase == "end") MoveButton(controls, room, skin, "Завершить ход", "end", actionsY, width, !busy);
                if (game.phase == "roulette")
                {
                    MoveButton(controls, room, skin, "Сыграть · ±" + Money(room.economy.rouletteStake), "roulette-play", actionsY, width, !busy);
                    MoveButton(controls, room, skin, "Пропустить рулетку", "roulette-pass", alternativeY, width, !busy, secondary: true);
                }
            }

            var confirm = ui.Surface(controls, "Сдаться", 0, height - 32, width, 30, Hex(palette.panel));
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
            string action, float y, float width, bool enabled, int position = 0, bool secondary = false)
        {
            var palette = skin.Palette;
            var button = ui.Surface(parent, title, 0, y, width, 36, Hex(secondary ? palette.raised : palette.accent));
            ui.Label(button, title, 0, 0, width, 36, 16, Hex(secondary ? palette.ink : palette.background),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(button, () => Send(room, action, position)).interactable = enabled;
        }

        private void Send(RoomSnapshot room, string action, int position = 0) =>
            execute(new RoomCommand(RoomAction.Move, room.code)
                { gameAction = action, expectedRevision = room.revision, position = position });

        internal static string Money(long thousands) =>
            (thousands * 1000L).ToString("N0", CultureInfo.InvariantCulture).Replace(",", "\u00a0") + " $";

        private static string Thousands(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + "k";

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
                "chance_credit" or "chance_collect" => $"{player} · {last.title} · +{Money(last.amount)}",
                "chance_fee" or "chance_pay" => $"{player} · {last.title} · расход {Money(last.amount)}",
                "chance_payment" => $"{player} выплатил {Money(last.amount)} по событию",
                "chance_move" => $"{player} · {last.title} → «{tile}»" + (last.amount > 0 ? " · за круг +" + Money(last.amount) : ""),
                "chance_jail" => $"{player} · {last.title} → тюрьма",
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
                "improve" => $"{player} открыл филиал «{tile}» за {Money(last.amount)}",
                "bankrupt" => $"{player} выбыл из-за долга",
                "forfeit" => $"{player} сдался",
                _ => ""
            };
        }
    }
}
