using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    internal sealed partial class RoomMatchBoard
    {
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
            tradeScreen = new RoomTradeScreen(ui, tiles, execute);
            cityArt = InterfaceTheme.Illustration("NightDistrict");
            spaceArt = InterfaceTheme.Illustration("LunarQuarter");
        }

        public void Draw(RectTransform root, RoomSnapshot room, float x, float y, float width, float height,
            bool busy, string notice, Action returnToLobby = null)
        {
            if (displayedRoom != room.code || displayedLayout != room.layout)
            {
                ResetTable();
                displayedRoom = room.code;
                displayedLayout = room.layout;
            }

            var skin = skins.Get(room.theme);
            var ruleset = string.IsNullOrEmpty(room.rulesetVersion) ? BoardDefinition.ClassicRuleset : room.rulesetVersion;
            BoardLayout? layout = (ruleset, room.layout) switch
            {
                (BoardDefinition.ClassicRuleset, "compact") => BoardLayout.Compact,
                (BoardDefinition.ClassicRuleset, "large") => BoardLayout.Large,
                (BoardDefinition.PerimeterRuleset or BoardDefinition.PerimeterReleaseRuleset or BoardDefinition.PerimeterSplitRuleset or
                    BoardDefinition.PerimeterEventsRuleset or BoardDefinition.PerimeterLegacyRuleset, "perimeter") => BoardLayout.Perimeter,
                _ => null
            };
            if (!layout.HasValue)
            {
                ui.Label(root, "Для этого поля нужна другая версия игры.", x, y, width, 34, 16, Hex(skin.Palette.muted));
                return;
            }

            var definition = boards.Load(layout.Value, ruleset);
            var playing = room.game != null;
            if (playing)
            {
                ObserveMatch(room, busy, notice);
                ObserveMotion(room.game, definition.Cells.Count);
            }
            const float dockGap = 18;
            var rows = playing ? (room.game.players.Length + 1) / 2 : 0;
            var dockWidth = playing && rows > 0 ? Mathf.Min(128, (height - 104 - (rows - 1) * 8) / rows) : 0;
            var size = Mathf.Min(height, width - (playing ? 2 * (dockWidth + dockGap) : 0));
            var left = (width - size) / 2;
            var top = (height - size) / 2;
            var leftPlayers = room.game?.players.Take(rows).ToArray();
            var rightPlayers = room.game?.players.Skip(rows).ToArray();
            var panel = ui.Box(root, "Игровой стол", x, y, width, height);
            RectTransform body = null;
            Redraw();

            void Redraw()
            {
                if (body != null)
                {
                    RememberInput();
                    body.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(body.gameObject);
                }
                body = ui.Box(panel, "Поле и игроки", 0, 0, width, height);
                DrawField(body, room, skin, definition, left, top, size, busy, notice, Redraw);
                if (playing)
                {
                    DrawRoster(body, room, skin, leftPlayers, left - dockGap - dockWidth, top, dockWidth, size, busy, returnToLobby, Redraw);
                    DrawRoster(body, room, skin, rightPlayers, left + size + dockGap, top, dockWidth, size, busy, returnToLobby, Redraw);
                }
            }
        }

        private void DrawField(RectTransform panel, RoomSnapshot room, BoardSkin skin, BoardDefinition definition,
            float left, float top, float size, bool busy, string notice, Action redraw)
        {
            var palette = skin.Palette;
            var game = room.game;
            const float margin = BoardTileView.PriceMargin;
            var gridSize = size - 2 * margin;
            var surround = ui.Surface(panel, "Основа поля", left, top, size, size, Hex(palette.background));
            var board = ui.Panel(surround, "Клетки", margin, margin, gridSize, gridSize, Hex(palette.center));
            var step = gridSize / definition.SideLength;
            var inset = (definition.ClockwiseFromTopLeft ? BoardTileView.CornerDepth(step) : step) + 5;
            var centerSize = gridSize - 2 * inset;
            var center = ui.Surface(board, "Центр поля", inset, inset, centerSize, centerSize, Hex(palette.center));
            var viewer = game == null ? null : Array.Find(game.players, player => player.seat == room.viewerSeat);
            var groupOwners = game == null ? null : CompleteGroupOwners.Resolve(definition, game.properties);
            var playerStyles = game?.players.ToDictionary(player => player.seat, player => player.skins);
            var cornerName = room.corners?.FirstOrDefault(choice => choice.id == room.corner)?.name;
            var faces = new RectTransform[definition.Cells.Count];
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
                var selected = index == selectedCell || (splitJail && index + 1 == selectedCell) ||
                    (section == TableSection.Trade && tradeScreen.Contains(index));
                var style = StyleFor(property);
                var tile = tiles.Draw(board, definition, index, step, skin, property?.seat, selected,
                    () => Select(cellIndex), property?.mortgaged == true, cornerLabel, property?.level ?? 0, room.corner,
                    splitJail ? () => Select(cellIndex + 1) : null,
                    property is { hasRent: true } ? RentLabel(property, cell) : null, cosmetics.CellArt(style));
                faces[index] = tile.Art;
                if (game != null)
                {
                    if (style != null) cosmeticView.Cell(tile.Art, style, tile.ArtSize, tile.ArtHeight);
                    if (property != null)
                        tiles.DrawBranches(tile.Art, property.level, 2, property.mortgaged ? tile.ArtHeight - 16 : 1,
                            tile.ArtSize - 4, property.level == 5 ? 12 : 8);
                }
                if (splitJail) faces[++index] = tile.Art;
            }
            if (game != null)
                for (var index = 0; index < faces.Length; index++)
                {
                    var effect = definition.Cells[index].EffectId;
                    var jail = definition.ClockwiseFromTopLeft && effect is "penalty" or "detention" or "corner-rest" or "detention-release";
                    var level = Array.Find(game.properties, item => item.position == index)?.level ?? 0;
                    DrawTokens(board, faces, game, skin, index, jail, level);
                }

            if (selectedCell >= 0)
            {
                var cell = definition.Cells[selectedCell];
                var owner = game == null ? null : Array.Find(game.properties, item => item.position == selectedCell);
                DrawCellCard(center, centerSize, room, skin, cell, selectedCell, owner,
                    owner != null && groupOwners[selectedCell] == owner.seat,
                    IsSelectedCorner(cell, selectedCell) ? cornerName : null, () => Select(-1), viewer, busy, StyleFor(owner));
            }
            else if (game != null)
                DrawTableCenter(center, centerSize, room, skin, definition, busy, notice, redraw);
            else
            {
                InterfaceTheme.Cover(ui, center, room.theme == "space" ? spaceArt : cityArt, 2, 2, centerSize - 4, centerSize - 4,
                    new Color(1, 1, 1, .46f), .33f);
                ui.Label(center, RoomScreen.CellCountLabel(room.cellCount), 0, centerSize / 2 - 24, centerSize, 48, 28,
                    Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
            }

            CellStyle StyleFor(RoomProperty property) =>
                property != null && playerStyles.TryGetValue(property.seat, out var selection)
                    ? cosmetics.CellsFor(selection?.cells) : null;

            void Select(int index)
            {
                if (section == TableSection.Trade && tradeScreen.IsDraft && index >= 0)
                    tradeScreen.ToggleProperty(room, index);
                else
                {
                    section = TableSection.Feed;
                    selectedCell = index;
                }
                redraw();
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
            var cosmeticArt = cosmetics.CellArt(style);
            var picture = ui.Surface(card, "Изображение клетки", 14, 45, pictureWidth, 51,
                cosmeticArt != null ? MatchCosmeticView.ArtBackground : Hex(palette.raised));
            if (cosmeticArt != null)
                ui.FitTexture(picture, cosmeticArt, 4, 4, pictureWidth - 8, 43);
            else if (standard && cell.EffectId is ("fee" or "diamond"))
                tiles.DrawFeeIcon(picture, cell, 3, 2, pictureWidth - 6, 47);
            else if (standard && cell.EffectId != "corner-rest")
                tiles.DrawIcon(picture, cell, room.corner, 3, 2, pictureWidth - 6, 47, skin.CellBrand(cell));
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
                    RentLabel(owner, cell), 30 + half, 153, half);
                if (cell.BranchLimit > 0)
                {
                    var status = fullGroup ? $"Филиалы {level}/{cell.BranchLimit}" : $"Филиалы {level}/{cell.BranchLimit} · нужна вся группа";
                    InterfaceTheme.Restrict(ui.Label(card, status, 14, 190, size - 28, 20, 12, muted));
                    if (level > 0)
                        tiles.DrawBranches(card, level, size - 92, 190, 74, level == 5 ? 14 : 10);
                    if (owner?.tradeBlocked == true)
                        ui.Label(card, RoomScreen.Message("trade_branches"), 14, 213, size - 28, 24, 13, muted);
                }

                var game = room.game;
                if (viewer != null && owner?.seat == viewer.seat && game.actionSeat == viewer.seat && game.phase is not ("start" or "finished"))
                {
                    var value = Mathf.Max(1, cell.Price / 2);
                    var action = owner.mortgaged ? "redeem" : "mortgage";
                    var title = owner.mortgaged ? "Выкупить · " : "Залог · ";
                    var split = game.phase is not ("auction" or "payment" or "jailpayment") && cell.BranchLimit > 0;
                    var actionWidth = split ? (size - 36) / 2 : size - 28;
                    var actions = ui.Box(card, "Действия клетки", 14, size - 40, size - 28, 34);
                    MoveButton(actions, room, skin, title + Thousands(value), action, 0, actionWidth,
                        !busy && (!owner.mortgaged || viewer.balance >= value), index, split);
                    if (split)
                    {
                        var build = ui.Box(actions, "Филиал", actionWidth + 8, 0, actionWidth, 34);
                        var buildTitle = level == cell.BranchLimit ? "Пять филиалов" : "Филиал · " + Thousands(cell.BranchCost);
                        MoveButton(build, room, skin, buildTitle, "improve", 0, actionWidth, !busy && fullGroup
                            && string.IsNullOrEmpty(owner.branchBuildBlocker), index);
                        if (!string.IsNullOrEmpty(owner.branchBuildBlocker) && fullGroup && level < cell.BranchLimit)
                            ui.Label(card, RoomScreen.Message(owner.branchBuildBlocker), 14, 240, size - 28, 26, 13, muted);
                    }
                    if (owner.branchSalePrice > 0)
                    {
                        var sale = ui.Box(card, "Продажа филиала", 14, size - 82, size - 28, 36);
                        MoveButton(sale, room, skin, "Продать филиал · +" + Money(owner.branchSalePrice), "sell-branch",
                            0, size - 28, !busy, index, secondary: true);
                    }
                }
            }
            else
            {
                Field("Тип клетки", cornerName == null ? skin.EffectName(cell.EffectId) : "Угловая клетка", 14, 122, size - 28);
                var description = cell.EffectId switch
                {
                    "start" => DescribeStartIncome(room),
                    "fee" or "diamond" => "Сбор " + Money(cell.Fee > 0 ? cell.Fee : room.economy.boardFee),
                    "penalty" when standard => "Верхняя половина — отдых для посетителей. Нижняя — тюрьма для задержанных.",
                    "event" when room.rulesetVersion is BoardDefinition.PerimeterRuleset or BoardDefinition.PerimeterReleaseRuleset or
                        BoardDefinition.PerimeterSplitRuleset or BoardDefinition.PerimeterEventsRuleset =>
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

        private void DrawTokens(RectTransform board, RectTransform[] faces, RoomGame game, BoardSkin skin, int position,
            bool jail, int level)
        {
            var occupants = game.players.Where(player => !player.eliminated && player.position == position).ToArray();
            if (occupants.Length == 0) return;
            var tile = faces[position];
            var width = tile.rect.width;
            var height = tile.rect.height;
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
                var point = board.InverseTransformPoint(tile.TransformPoint(new Vector3(x, -y)));
                var piece = ui.Box(board, "Фишка " + (player.seat + 1), point.x, -point.y, tokenSize, tokenSize);
                var pawn = piece.gameObject.AddComponent<BoardPawn>();
                pawn.color = Hex(skin.TokenColor(player.seat));
                pawn.raycastTarget = false;
                AnimatePawn(piece, board, faces, player.seat, tokenSize);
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

        private void MoveButton(RectTransform parent, RoomSnapshot room, BoardSkin skin, string title,
            string action, float y, float width, bool enabled, int position = 0, bool secondary = false, bool locked = false)
        {
            var palette = skin.Palette;
            var button = ui.Surface(parent, title, 0, y, width, 36, Hex(secondary || locked ? palette.raised : palette.accent));
            ui.Label(button, title, 0, 0, width, 36, 16, Hex(secondary || locked ? palette.ink : palette.background),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            if (locked)
            {
                var badge = ui.Surface(button, "Не хватает денег", width - 31, 8, 22, 20, Hex("#4D2431"));
                var icon = ui.Box(badge, "Замок", 5, 3, 12, 14).gameObject.AddComponent<BoardLock>();
                icon.color = Hex(palette.accent);
                icon.raycastTarget = false;
            }
            ui.Button(button, () => Send(room, action, position)).interactable = enabled && !locked;
        }

        private void Send(RoomSnapshot room, string action, int position = 0) =>
            execute(new RoomCommand(RoomAction.Move, room.code)
                { gameAction = action, expectedRevision = room.revision, position = position });

        internal static string Money(long thousands) =>
            thousands.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.') + "к";

        private static string RentLabel(RoomProperty property, BoardCell cell)
        {
            if (property is { mortgaged: true }) return Money(0);
            if (property is { hasRent: true }) return property.diceRent ? "×" + property.rent : Money(property.rent);
            if (cell.BaseDiceRent) return "×" + cell.Rent;
            return Money(cell.RentAtLevel(property?.level ?? 0));
        }

        private static string Thousands(int value) => Money(value);

        private static string DescribeStartIncome(RoomSnapshot room)
        {
            var lapIncome = room.economy.lapBonus;
            return room.exactStartBonus > 0
                ? $"За проход мимо «Старта» начисляется {Money(lapIncome)}. За точную остановку после круга — {Money(lapIncome + room.exactStartBonus)}."
                : $"За полный круг начисляется {Money(lapIncome)}.";
        }

        internal static string PlayerName(RoomSnapshot room, int seat) =>
            Array.Find(room.players, player => player.seat == seat)?.login ?? $"Игрок {seat + 1}";

        private static string Describe(RoomSnapshot room, BoardSkin skin, BoardDefinition board, RoomMatchEvent last)
        {
            var player = PlayerName(room, last.seat);
            var tile = skin.CellName(board.Cells[last.position]);
            return last.kind switch
            {
                "dice" when last.dice != null => $"{player} выбрасывает {last.dice.first}:{last.dice.second}" +
                    (last.extraRoll ? " и получает ещё один ход, так как выпал дубль." : "."),
                "roll" => $"{player} попадает на «{tile}»." + (last.amount > 0 ? $" За круг получает {Money(last.amount)}." : ""),
                "buy" => $"{player} покупает «{tile}» за {Money(last.amount)}.",
                "auction_start" => $"{player} отказывается от «{tile}». Стартовая ставка {Money(last.amount)}.",
                "auction_offer" => $"{player} может сделать ставку {Money(last.amount)} за «{tile}».",
                "auction_bid" => $"{player} предлагает {Money(last.amount)} за «{tile}».",
                "auction_debt_paid" => $"{player} погашает долг {Money(last.amount)} перед ставкой.",
                "debt_paid" => $"{player} погашает долг {Money(last.amount)}.",
                "birthday_due" => $"{player} должен подарить игроку «{PlayerName(room, last.recipientSeat)}» {Money(last.amount)} на день рождения.",
                "birthday_paid" => $"{player} дарит игроку «{PlayerName(room, last.recipientSeat)}» {Money(last.amount)} на день рождения.",
                "turn_started" => $"{player} начинает ход.",
                "turn_ended" => $"{player} завершает ход.",
                "auction_pass" => $"{player} пасует на аукционе.",
                "auction_win" => $"{player} выигрывает аукцион и покупает «{tile}» за {Money(last.amount)}.",
                "auction_unsold" => $"Торги по «{tile}» завершились без ставок.",
                "rent_due" => $"{player} должен заплатить {Money(last.amount)} за аренду «{tile}».",
                "payment_due" when string.IsNullOrEmpty(last.title) => $"{player} должен внести сбор {Money(last.amount)} на клетке «{tile}».",
                "payment_due" => $"{player} должен заплатить {Money(last.amount)} по событию «{last.title}».",
                "rent" => $"{player} платит за аренду «{tile}» {Money(last.amount)}.",
                "rent_debt" => $"{player} остаётся должен {Money(last.amount)} за аренду «{tile}».",
                "land_mortgaged" => $"{player} попадает на «{tile}» и ничего не платит, так как поле заложено.",
                "board_fee" => $"{player} внёс сбор {Money(last.amount)}",
                "fee_debt" => $"{player} должен {Money(last.amount)} за сбор",
                "jackpot" => $"{player} получил джекпот {Money(last.amount)}",
                "teleport" => $"{player} перенесён на «{tile}»",
                "chance_landing" => $"{player} попадает на поле «Шанс».",
                "event_due" => $"{player} ждёт подтверждения события «{last.title}».",
                "event_confirmed" => $"{player} подтверждает событие «{last.title}».",
                "chance_credit" or "chance_collect" => $"{player} получает {Money(last.amount)} по карточке «{last.title}».",
                "chance_fee" or "chance_pay" => $"{player} должен выплатить {Money(last.amount)} по карточке «{last.title}».",
                "chance_fee_paid" => $"{player} заплатил {Money(last.amount)} по карточке «{last.title}».",
                "chance_payment" => $"{player} выплатил {Money(last.amount)} по событию",
                "chance_move" => $"{player} · {last.title} → «{tile}»" + (last.amount > 0 ? " · за круг +" + Money(last.amount) : ""),
                "chance_jail" => $"{player} · {last.title} → тюрьма",
                "chance_skip" => $"{player} заснул и пропустит следующий ход.",
                "turn_skipped" => $"{player} пропускает ход.",
                "chance_repair_free" => $"{player} не платит за ремонт, так как у него нет филиалов.",
                "roulette_win" => $"{player} выиграл {Money(last.amount)}",
                "roulette_loss" => $"{player} получил штраф {Money(last.amount)}",
                "chat" => $"{player} · {last.title}",
                "trade" => $"{player} принял сделку",
                "jail_double" => $"{player} в тюрьме за второй дубль",
                "jail_tile" => $"{player} отправлен в тюрьму",
                "jail_attempt" => $"{player} остаётся в тюрьме · {last.amount}/3",
                "jail_due" => $"У {player} закончились попытки. Нужно подтвердить платёж {Money(last.amount)}.",
                "jail_fee" => $"{player} заплатил {Money(last.amount)} за выход",
                "jail_debt" => $"{player} ждёт оплаты выхода из тюрьмы",
                "jail_release" when room.rulesetVersion == BoardDefinition.PerimeterRuleset => $"{player} выходит из тюрьмы на отдых и получает один бросок.",
                "jail_release" when room.rulesetVersion == BoardDefinition.PerimeterReleaseRuleset => $"{player} вышел из тюрьмы и отдыхает",
                "jail_release" => $"{player} вышел из тюрьмы",
                "mortgage" => $"{player} заложил «{tile}»",
                "redeem" => $"{player} выкупил «{tile}»",
                "improve" => $"{player} строит филиал компании «{tile}» за {Money(last.amount)}. Аренда возрастает.",
                "sell_branch" => $"{player} продаёт филиал компании «{tile}» за {Money(last.amount)}. Аренда снижается.",
                "bankrupt" => $"{player} выбыл из-за долга",
                "forfeit" => $"{player} сдался",
                _ => ""
            };
        }
    }
}
