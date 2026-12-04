using System;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    internal sealed class RoomScreen
    {
        private static readonly Color Background = Hex("#101519");
        private static readonly Color Panel = Hex("#181F23");
        private static readonly Color Raised = Hex("#202A2E");
        private static readonly Color Line = Hex("#303B40");
        private static readonly Color Ink = Hex("#F3EFE4");
        private static readonly Color Muted = Hex("#A8B4B5");
        private static readonly Color Amber = Hex("#F3CB78");
        private static readonly Color Mint = Hex("#92D9BF");
        private static readonly Color Coral = Hex("#F4AC99");

        private readonly PrototypeUi ui;
        private readonly RoomController controller;
        private readonly Action<RoomCommand> execute;
        private RectTransform root;
        private RoomSnapshot displayed;
        private Vector2 displayedSize;
        private string displayedError;
        private bool displayedBusy;
        private bool displayedDisconnected;

        public RoomScreen(PrototypeUi ui, RoomController controller, Action<RoomCommand> execute)
        {
            this.ui = ui;
            this.controller = controller;
            this.execute = execute;
        }

        public void Render(RectTransform canvas, Vector2 size)
        {
            var room = controller.Current;
            if (root != null && displayed == room && displayedSize == size && displayedBusy == controller.Busy
                && displayedError == controller.Error && displayedDisconnected == controller.Disconnected)
                return;

            Hide();
            displayed = room;
            displayedSize = size;
            displayedBusy = controller.Busy;
            displayedError = controller.Error;
            displayedDisconnected = controller.Disconnected;

            root = ui.Panel(canvas, "Room screen", 0, 0, size.x, size.y, Background);
            var mode = room.modes.First(option => option.id == room.mode);
            DrawHeader(room, size);
            DrawSettings(room, mode);
            DrawParticipants(room, mode, size.x - 413);
        }

        public void Hide()
        {
            if (root == null) return;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            root = null;
        }

        private void DrawHeader(RoomSnapshot room, Vector2 size)
        {
            var header = ui.Panel(root, "Room header", 0, 0, size.x, 119, Panel);
            ui.Panel(header, "Divider", 0, 118, size.x, 1, Line);
            ui.Label(header, "ПЕРИМЕТР", 24, 17, 190, 22, 19, Amber, FontStyle.Bold);
            ui.Label(header, room.started ? "Партия началась" : "Комната", 24, 52, 275, 44, 30, Ink, FontStyle.Bold);

            ui.Label(header, "Код комнаты", 320, 35, 160, 19, 13, Muted);
            ui.Label(header, room.code, 320, 56, 158, 34, 23, Ink, FontStyle.Bold);
            var copyButton = ui.Panel(header, "Скопировать код", 456, 55, 132, 36, Raised);
            var copyLabel = ui.Label(copyButton, "Скопировать", 0, 0, 132, 36, 14, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(copyButton, () => copyLabel.text = Copy(room.code) ? "Скопировано" : "Код слева");

            var host = room.players.First(player => player.host);
            ui.Label(header, host.active ? "Хозяин" : "Хозяин вышел", 614, 34, 246, 19, 13, Muted);
            ui.Label(header, host.login, 614, 55, size.x - 842, 35, 17, Ink, FontStyle.Bold);
            ActionButton(header, room.started ? "На главный экран" : "Выйти из комнаты", size.x - 191, 55, 167, 36,
                Raised, Ink, !controller.Busy, () => execute(new RoomCommand(RoomAction.Leave, room.code)));
        }

        private void DrawSettings(RoomSnapshot room, RoomModeOption mode)
        {
            var panel = ui.Panel(root, "Room settings", 24, 139, 350, 554, Panel);
            ui.Label(panel, "Настройки партии", 16, 13, 318, 30, 22, Ink, FontStyle.Bold);
            if (!room.viewerIsHost || room.started)
            {
                Detail(panel, "Режим", mode.name + "  ·  " + mode.notation, 65);
                Detail(panel, "Тема поля", room.themes.First(choice => choice.id == room.theme).name, 139);
                Detail(panel, "Нижний правый угол", room.corners.First(choice => choice.id == room.corner).name, 213);
                Detail(panel, "Размер поля", FieldLabel(room), 287);
                return;
            }

            ui.Label(panel, "Режим", 16, 49, 318, 21, 13, Muted);
            for (var index = 0; index < room.modes.Length; index++)
            {
                var option = room.modes[index];
                var active = option.id == room.mode;
                var row = ui.Panel(panel, option.id, 16, 72 + index * 31, 318, 27, active ? Amber : Raised);
                var text = active ? Background : Ink;
                ui.Label(row, option.name, 9, 0, 195, 27, 13, text, FontStyle.Bold);
                ui.Label(row, option.notation, 202, 0, 107, 27, 13, text, FontStyle.Normal, TextAnchor.MiddleRight);
                ui.Button(row, () => execute(new RoomCommand(RoomAction.Settings, room.code) { mode = option.id })).interactable = !controller.Busy;
            }

            ui.Label(panel, "Тема поля", 16, 297, 318, 23, 13, Muted);
            for (var index = 0; index < room.themes.Length; index++)
            {
                var option = room.themes[index];
                Option(panel, option, room.theme, 16 + index * 162, 323,
                    () => execute(new RoomCommand(RoomAction.Settings, room.code) { theme = option.id }));
            }

            ui.Label(panel, "Нижний правый угол", 16, 368, 318, 23, 13, Muted);
            for (var index = 0; index < room.corners.Length; index++)
            {
                var option = room.corners[index];
                Option(panel, option, room.corner, 16 + index % 2 * 162, 394 + index / 2 * 36,
                    () => execute(new RoomCommand(RoomAction.Settings, room.code) { corner = option.id }));
            }

            ui.Panel(panel, "Divider", 16, 481, 318, 1, Line);
            ui.Label(panel, FieldLabel(room), 16, 495, 318, 36, 17, Mint, FontStyle.Bold);
        }

        private void Detail(RectTransform panel, string label, string value, float y)
        {
            ui.Label(panel, label, 16, y, 318, 21, 13, Muted);
            ui.Label(panel, value, 16, y + 23, 318, 38, 16, Ink, FontStyle.Bold);
            ui.Panel(panel, "Divider", 16, y + 64, 318, 1, Line);
        }

        private void Option(RectTransform panel, RoomChoice option, string selected, float x, float y, Action click)
        {
            var active = option.id == selected;
            ActionButton(panel, option.name, x, y, 156, 31, active ? Amber : Raised,
                active ? Background : Ink, !controller.Busy, click);
        }

        private void DrawParticipants(RoomSnapshot room, RoomModeOption mode, float width)
        {
            var panel = ui.Panel(root, "Room participants", 389, 139, width, 554, Panel);
            ui.Label(panel, room.started ? "Состав партии" : "Участники", 18, 13, width - 128, 34, 23, Ink, FontStyle.Bold);
            var count = room.started ? $"{room.players.Length} в партии" : $"{room.activeCount} / {mode.capacity}";
            ui.Label(panel, count, width - 132, 14, 114, 30,
                16, Mint, FontStyle.Bold, TextAnchor.MiddleRight);

            var unseated = room.players.Where(player => player.active && player.seat < 0).Select(player => player.login).ToArray();
            if (unseated.Length > 0)
                ui.Label(panel, "Без места · " + string.Join(", ", unseated), 18, 57, width - 36, 56,
                    14, Muted, FontStyle.Normal, TextAnchor.UpperLeft);

            for (var i = 0; i < mode.capacity; i++)
            {
                var seat = i;
                var player = Array.Find(room.players, member => member.seat == seat);
                if (room.started && player == null) continue;
                if (mode.teamCount > 0)
                {
                    var row = seat / mode.teamSize;
                    var column = seat % mode.teamSize;
                    var y = 122 + row * 58;
                    if (column == 0) ui.Label(panel, $"Команда {row + 1}", 18, y, 92, 50, 13, Muted, FontStyle.Bold);
                    var seatWidth = (width - 132 - (mode.teamSize - 1) * 8) / mode.teamSize;
                    DrawSeat(panel, room, player, seat, 114 + column * (seatWidth + 8), y, seatWidth);
                }
                else
                {
                    var seatWidth = (width - 46) / 2;
                    DrawSeat(panel, room, player, seat, 18 + seat % 2 * (seatWidth + 10), 122 + seat / 2 * 58, seatWidth);
                }
            }

            var notice = controller.Error != null ? Message(controller.Error) : controller.Disconnected ? Message("connection")
                : controller.Busy ? "Обновляем комнату…" : room.started ? null : Message(room.startBlocker);
            ui.Label(panel, notice ?? "", 18, 432, width - 36, 38, 14, controller.Error == null ? Muted : Coral);

            if (room.started) return;
            var readiness = room.viewerReady ? "Снять готовность" : "Готов";
            ActionButton(panel, readiness, 18, 481, 168, 43, room.viewerReady ? Raised : Amber,
                room.viewerReady ? Ink : Background, !controller.Busy && room.viewerSeat >= 0,
                () => execute(new RoomCommand(RoomAction.Ready, room.code) { ready = !room.viewerReady }));
            if (room.viewerIsHost)
                ActionButton(panel, "Начать партию", width - 186, 481, 168, 43, Mint, Background,
                    !controller.Busy && string.IsNullOrEmpty(room.startBlocker), () => execute(new RoomCommand(RoomAction.Start, room.code)));
        }

        private void DrawSeat(RectTransform panel, RoomSnapshot room, RoomPlayer player, int seat, float x, float y, float width)
        {
            var box = ui.Panel(panel, $"Место {seat + 1}", x, y, width, 50, Raised);
            if (player == null)
            {
                ui.Label(box, "Занять место", 9, 0, width - 18, 50, 14, Muted, FontStyle.Normal, TextAnchor.MiddleCenter);
                if (!room.started) ui.Button(box, () => execute(new RoomCommand(RoomAction.Seat, room.code) { seat = seat }))
                    .interactable = !controller.Busy;
                return;
            }

            if (player.seat == room.viewerSeat) ui.Panel(box, "Ваше место", 0, 0, 3, 50, Amber);
            var status = !player.active ? "Вышел · место сохранено" : room.started ? "В партии" : player.ready ? "Готов" : "Ожидает";
            var login = player.login;
            var label = ui.Label(box, login, 10, 4, width - 20, 22, 15, Ink, FontStyle.Bold);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 9;
            label.resizeTextMaxSize = 15;
            ui.Label(box, player.host ? "Хозяин · " + status : status, 10, 27, width - 20, 19, 12,
                player.active && (player.ready || room.started) ? Mint : Muted);
        }

        private void ActionButton(RectTransform parent, string label, float x, float y, float width, float height,
            Color background, Color ink, bool enabled, Action click)
        {
            var action = ui.Panel(parent, label, x, y, width, height, background);
            ui.Label(action, label, 0, 0, width, height, 14, ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(action, () => click()).interactable = enabled;
        }

        private static string FieldLabel(RoomSnapshot room) =>
            room.layout == "large" ? $"Большое поле · {room.cellCount} клеток" : $"Компактное поле · {room.cellCount} клетки";

        internal static string Message(string code) => code switch
        {
            null or "" => "",
            "room_not_found" => "Комната с таким кодом не найдена.",
            "room_full" => "В комнате нет свободных мест.",
            "already_in_room" => "Вы уже в комнате. Выйдите, чтобы открыть другую.",
            "room_capacity" => "В выбранном режиме меньше мест, чем участников.",
            "host_only" => "Это действие доступно хозяину комнаты.",
            "room_started" => "Партия уже началась. Настройки зафиксированы.",
            "room_changed" or "not_in_room" => "Комната изменилась. Обновляем данные.",
            "seat_taken" => "Это место уже занято.",
            "seat_required" => "Займите место перед подтверждением готовности.",
            "incomplete_teams" => "Для старта нужны полностью укомплектованные команды.",
            "player_count" => "Для старта нужно от 2 до 10 игроков.",
            "players_not_ready" => "Ждём готовности всех участников.",
            _ => "Не удалось связаться с комнатой. Попробуйте снова."
        };

        private static bool Copy(string code)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return PerimeterCopyRoomCode(code) != 0;
#else
            GUIUtility.systemCopyBuffer = code;
            return true;
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int PerimeterCopyRoomCode(string code);
#endif
    }
}
