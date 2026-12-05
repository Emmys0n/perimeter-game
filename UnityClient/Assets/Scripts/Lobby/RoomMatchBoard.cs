using System;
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

        public RoomMatchBoard(PrototypeUi ui, IBoardCatalog boards, IBoardSkinCatalog skins, Action<RoomCommand> execute)
        {
            this.ui = ui;
            this.boards = boards;
            this.skins = skins;
            this.execute = execute;
        }

        public void Draw(RectTransform root, RoomSnapshot room, float width, bool busy, string notice)
        {
            var skin = skins.Get(room.theme);
            var palette = skin.Palette;
            var game = room.game;
            var playing = game != null;
            var panel = ui.Panel(root, "Board", 389, 139, width, 554, Hex(palette.panel));
            ui.Label(panel, (playing ? "Поле · " : "Предпросмотр поля · ") + skin.Name, 18, 12,
                width - 36, 34, 20, Hex(palette.ink), FontStyle.Bold);
            var ruleset = string.IsNullOrEmpty(room.rulesetVersion) ? BoardDefinition.ClassicRuleset : room.rulesetVersion;
            if (ruleset != BoardDefinition.ClassicRuleset || (room.layout != "compact" && room.layout != "large"))
            {
                ui.Label(panel, "Для этого поля нужна другая версия игры.", 18, 50, width - 36, 34, 16, Hex(palette.muted));
                return;
            }

            var definition = boards.Load(room.layout == "large" ? BoardLayout.Large : BoardLayout.Compact, ruleset);
            var size = playing ? Mathf.Min(480, width - 252) : 480;
            var left = playing ? 18 : (width - size) / 2;
            DrawField(panel, room, skin, definition, left, size);
            if (playing) DrawGameControls(panel, room, skin, definition, left + size + 16, width - size - left - 34, busy, notice);
        }

        private void DrawField(RectTransform panel, RoomSnapshot room, BoardSkin skin, BoardDefinition definition, float left, float size)
        {
            var palette = skin.Palette;
            var game = room.game;
            var board = ui.Panel(panel, "Board cells", left, 54, size, size, Hex(palette.center));
            var step = size / definition.SideLength;
            var openingCorner = room.corner == "park" ? null : room.corners?.FirstOrDefault(choice => choice.id == room.corner)?.name;
            for (var index = 0; index < definition.Cells.Count; index++)
            {
                var cell = definition.Cells[index];
                var position = definition.GridPosition(index);
                var tile = ui.Panel(board, skin.CellName(cell), position.X * step + 1, position.Y * step + 1,
                    step - 2, step - 2, Hex(cell.IsProperty ? palette.raised : palette.special));
                var property = game == null ? null : Array.Find(game.properties, item => item.position == index);
                var border = property == null ? skin.GroupColor(cell.GroupId) : skin.TokenColor(property.seat);
                ui.Panel(tile, "Cell color", 0, 0, step - 2, 3, Hex(border));
                var label = index == 0 && openingCorner != null ? openingCorner : skin.CellLabel(cell);
                var showPrice = game != null && cell.IsProperty;
                var text = ui.Label(tile, label, 0, 4, step - 2, showPrice ? 13 : step - 6, definition.SideLength > 9 ? 8 : 10,
                    Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
                text.verticalOverflow = VerticalWrapMode.Truncate;
                if (showPrice)
                    ui.Label(tile, (property == null ? cell.Price : cell.Rent).ToString(), 0, 15, step - 2, 10, 8,
                        Hex(property == null ? palette.positive : palette.accent), FontStyle.Normal, TextAnchor.MiddleCenter);
                if (game != null) DrawTokens(tile, game, skin, index, step);
            }

            var centerText = game == null ? $"{room.cellCount} клеток" : game.phase == "finished"
                ? "Партия завершена" : $"Раунд {game.round} из {room.economy.roundLimit}";
            ui.Label(board, centerText, step, size / 2 - 20, size - 2 * step, 40,
                24, Hex(palette.accent), FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        private void DrawTokens(RectTransform tile, RoomGame game, BoardSkin skin, int position, float step)
        {
            var occupants = game.players.Where(player => !player.eliminated && player.position == position).ToArray();
            var tokenSize = occupants.Length > 5 ? 5f : 7f;
            var columns = Mathf.Max(1, Mathf.FloorToInt((step - 5) / (tokenSize + 1)));
            for (var i = 0; i < occupants.Length; i++)
                ui.Panel(tile, "Player " + (occupants[i].seat + 1), 2 + i % columns * (tokenSize + 1),
                    step - tokenSize - 3 - i / columns * (tokenSize + 1), tokenSize, tokenSize, Hex(skin.TokenColor(occupants[i].seat)));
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
                var caption = player.eliminated ? "выбыл" : $"{player.balance} кр.";
                var won = game.winners.Contains(player.seat);
                var color = Hex(won ? palette.accent : player.eliminated ? palette.muted : palette.ink);
                var name = ui.Label(controls, PlayerName(room, player.seat), 14, y, width - 90, 21, 13, color,
                    won ? FontStyle.Bold : FontStyle.Normal);
                name.verticalOverflow = VerticalWrapMode.Truncate;
                ui.Label(controls, caption, width - 73, y, 73, 21, 13, color, FontStyle.Normal, TextAnchor.MiddleRight);
                y += 22;
            }

            var status = ui.Label(controls, notice ?? EventText(room, skin, board), 0, y + 12, width, 76, 14,
                Hex(palette.muted), FontStyle.Normal, TextAnchor.UpperLeft);
            status.verticalOverflow = VerticalWrapMode.Truncate;

            var viewer = Array.Find(game.players, player => player.seat == room.viewerSeat);
            if (viewer == null || viewer.eliminated || game.phase == "finished") return;
            if (game.turnSeat == room.viewerSeat)
            {
                if (game.phase == "roll") MoveButton(controls, room, skin, "Бросить кубики", "roll", 365, width, !busy);
                if (game.phase == "offer")
                {
                    MoveButton(controls, room, skin, $"Купить за {board.Cells[viewer.position].Price}", "buy", 365, width, !busy);
                    MoveButton(controls, room, skin, "Пропустить покупку", "end", 402, width, !busy);
                }
                if (game.phase == "end") MoveButton(controls, room, skin, "Завершить ход", "end", 365, width, !busy);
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
            string action, float y, float width, bool enabled)
        {
            var button = ui.Panel(parent, title, 0, y, width, 32, Hex(skin.Palette.accent));
            ui.Label(button, title, 0, 0, width, 32, 14, Hex(skin.Palette.background), FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(button, () => Send(room, action)).interactable = enabled;
        }

        private void Send(RoomSnapshot room, string action) =>
            execute(new RoomCommand(RoomAction.Move, room.code) { gameAction = action, expectedRevision = room.revision });

        private static string PlayerName(RoomSnapshot room, int seat) =>
            Array.Find(room.players, player => player.seat == seat)?.login ?? $"Игрок {seat + 1}";

        private static string EventText(RoomSnapshot room, BoardSkin skin, BoardDefinition board)
        {
            var game = room.game;
            if (game.lastEvent == null) return "Первый ход";
            var last = game.lastEvent;
            var player = PlayerName(room, last.seat);
            var tile = skin.CellName(board.Cells[last.position]);
            var dice = game.lastRoll == null ? "" : $"Кубики {game.lastRoll.first} + {game.lastRoll.second}\n";
            return dice + (last.kind switch
            {
                "roll" => player + " · " + tile + (last.amount > 0 ? $" · за круг +{last.amount} кр." : ""),
                "buy" => $"{player} купил «{tile}» за {last.amount} кр.",
                "rent" => $"{player} заплатил {last.amount} кр. аренды",
                "bankrupt" => $"{player} выбыл из-за долга",
                "forfeit" => $"{player} сдался",
                _ => ""
            });
        }
    }
}
