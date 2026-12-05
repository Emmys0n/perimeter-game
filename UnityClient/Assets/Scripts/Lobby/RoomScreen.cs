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
        private readonly RoomMatchBoard matchBoard;
        private readonly IBoardSkinCatalog skins;
        private readonly Action<RoomCommand> execute;
        private RectTransform root;
        private ScrollRect settingsScroll;
        private RoomSnapshot displayed;
        private Vector2 displayedSize;
        private string displayedError;
        private bool displayedBusy;
        private bool displayedDisconnected;
        private bool showPreview;
        private bool displayedPreview;
        private float settingsPosition = 1;
        private InputField cashInput;
        private InputField bonusInput;
        private InputField roundsInput;
        private InputField jailFeeInput;
        private InputField debtRoundsInput;
        private InputField boardFeeInput;
        private InputField rouletteStakeInput;
        private string cashDraft;
        private string bonusDraft;
        private string roundsDraft;
        private string jailFeeDraft;
        private string debtRoundsDraft;
        private string boardFeeDraft;
        private string rouletteStakeDraft;

        public RoomScreen(PrototypeUi ui, RoomController controller, IBoardCatalog boards, IBoardSkinCatalog skins,
            IMatchCosmeticCatalog cosmetics, Action<RoomCommand> execute)
        {
            this.ui = ui;
            this.controller = controller;
            this.skins = skins;
            this.execute = execute;
            matchBoard = new RoomMatchBoard(ui, boards, skins, cosmetics, execute);
        }

        public void Render(RectTransform canvas, Vector2 size)
        {
            var room = controller.Current;
            if (root != null && displayed == room && displayedSize == size && displayedBusy == controller.Busy
                && displayedError == controller.Error && displayedDisconnected == controller.Disconnected
                && displayedPreview == showPreview)
                return;

            if (displayed?.code != room.code)
            {
                showPreview = false;
                settingsPosition = 1;
            }
            else if (settingsScroll != null)
                settingsPosition = settingsScroll.verticalNormalizedPosition;

            var oldEconomy = displayed?.economy;
            var economy = room.economy;
            var preserveEconomy = displayed?.code == room.code && oldEconomy != null && economy != null
                && oldEconomy.startingCash == economy.startingCash && oldEconomy.lapBonus == economy.lapBonus
                && oldEconomy.roundLimit == economy.roundLimit && oldEconomy.jailFee == economy.jailFee
                && oldEconomy.debtGraceRounds == economy.debtGraceRounds && oldEconomy.boardFee == economy.boardFee
                && oldEconomy.rouletteStake == economy.rouletteStake;
            cashDraft = preserveEconomy ? cashInput?.text ?? cashDraft : null;
            bonusDraft = preserveEconomy ? bonusInput?.text ?? bonusDraft : null;
            roundsDraft = preserveEconomy ? roundsInput?.text ?? roundsDraft : null;
            jailFeeDraft = preserveEconomy ? jailFeeInput?.text ?? jailFeeDraft : null;
            debtRoundsDraft = preserveEconomy ? debtRoundsInput?.text ?? debtRoundsDraft : null;
            boardFeeDraft = preserveEconomy ? boardFeeInput?.text ?? boardFeeDraft : null;
            rouletteStakeDraft = preserveEconomy ? rouletteStakeInput?.text ?? rouletteStakeDraft : null;

            Hide();
            displayed = room;
            displayedSize = size;
            displayedBusy = controller.Busy;
            displayedError = controller.Error;
            displayedDisconnected = controller.Disconnected;
            displayedPreview = showPreview;

            root = ui.Panel(canvas, "Room screen", 0, 0, size.x, size.y, Background);
            var mode = room.modes.FirstOrDefault(option => option.id == room.mode);
            DrawHeader(room, size);
            DrawSettings(room, mode);
            if (showPreview || room.game != null)
                matchBoard.Draw(root, room, size.x - 413, controller.Busy || controller.Disconnected, RoomNotice());
            else if (mode != null)
                DrawParticipants(room, mode, size.x - 413);
        }

        public void Hide()
        {
            if (root == null) return;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            root = null;
            settingsScroll = null;
            cashInput = bonusInput = roundsInput = jailFeeInput = debtRoundsInput = boardFeeInput = rouletteStakeInput = null;
        }

        private void DrawHeader(RoomSnapshot room, Vector2 size)
        {
            var header = ui.Panel(root, "Room header", 0, 0, size.x, 119, Panel);
            ui.Panel(header, "Divider", 0, 118, size.x, 1, Line);
            ui.Label(header, "ПЕРИМЕТР", 24, 17, 190, 22, 19, Amber, FontStyle.Bold);
            var title = room.game?.phase == "finished" ? "Партия завершена" : room.started ? "Партия" : "Комната";
            ui.Label(header, title, 24, 52, 275, 44, 30, Ink, FontStyle.Bold);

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
            if (room.viewerIsHost && !room.started)
                DrawEditableSettings(panel, room);
            else
            {
                Detail(panel, "Режим", mode == null ? room.mode : mode.name + "  ·  " + mode.notation, 65);
                Detail(panel, "Скин поля", skins.Get(room.theme).Name, 139);
                Detail(panel, "Нижний правый угол", ChoiceName(room.corners, room.corner, room.corner), 213);
                Detail(panel, "Размер поля", FieldLabel(room), 287);
                if (room.economy != null)
                {
                    ui.Label(panel, "Экономика и длительность", 16, 363, 318, 24, 13, Muted);
                    var limit = room.economy.roundLimit == 0 ? "До победы" : $"Лимит · {room.economy.roundLimit} раундов";
                    ui.Label(panel, $"Старт {room.economy.startingCash} тыс. $ · круг +{room.economy.lapBonus} тыс. $\n"
                        + $"Выход из тюрьмы · {room.economy.jailFee} тыс. $\n"
                        + $"На погашение долга · {room.economy.debtGraceRounds} своих ходов\n"
                        + $"Сбор с клетки · {room.economy.boardFee} тыс. $\n"
                        + (room.corner == "roulette" ? $"Рулетка · ±{room.economy.rouletteStake} тыс. $\n" : "")
                        + limit, 16, 391, 318, 124, 15, Ink, FontStyle.Bold, TextAnchor.UpperLeft);
                }
            }

            if (room.game != null) return;
            ActionButton(panel, showPreview ? "Показать участников" : "Посмотреть поле", 16, 501, 318, 36,
                Raised, Ink, true, () =>
                {
                    showPreview = !showPreview;
                    Render((RectTransform)root.parent, displayedSize);
                });
        }

        private void DrawEditableSettings(RectTransform panel, RoomSnapshot room)
        {
            const float viewportHeight = 438;
            var viewport = ui.Panel(panel, "Settings viewport", 16, 50, 318, viewportHeight, Panel);
            viewport.GetComponent<Image>().raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = ui.Box(viewport, "Settings choices", 0, 0, 318, viewportHeight);
            ui.Label(content, "Режим", 0, 0, 318, 21, 13, Muted);
            var y = 23f;
            foreach (var option in room.modes)
            {
                var active = option.id == room.mode;
                var row = ui.Panel(content, option.id, 0, y, 318, 27, active ? Amber : Raised);
                var text = active ? Background : Ink;
                ui.Label(row, option.name, 9, 0, 195, 27, 13, text, FontStyle.Bold);
                ui.Label(row, option.notation, 202, 0, 107, 27, 13, text, FontStyle.Normal, TextAnchor.MiddleRight);
                ui.Button(row, () => execute(new RoomCommand(RoomAction.Settings, room.code) { mode = option.id })).interactable = !controller.Busy;
                y += 31;
            }

            y = DrawChoices(content, "Размер поля", room.layouts, room.layoutPreference, y, id =>
                execute(new RoomCommand(RoomAction.Settings, room.code) { layoutPreference = id }));
            y = DrawChoices(content, "Скин поля", room.themes, room.theme, y, id =>
                execute(new RoomCommand(RoomAction.Settings, room.code) { theme = id }));
            y = DrawChoices(content, "Нижний правый угол", room.corners, room.corner, y, id =>
                execute(new RoomCommand(RoomAction.Settings, room.code) { corner = id }));
            ui.Label(content, FieldLabel(room), 0, y + 4, 318, 29, 15, Mint, FontStyle.Bold);
            y += 36;
            if (room.economy != null) y = DrawEconomy(content, room, y);
            content.sizeDelta = new Vector2(318, Mathf.Max(viewportHeight, y));

            settingsScroll = viewport.gameObject.AddComponent<ScrollRect>();
            settingsScroll.viewport = viewport;
            settingsScroll.content = content;
            settingsScroll.horizontal = false;
            settingsScroll.movementType = ScrollRect.MovementType.Clamped;
            settingsScroll.scrollSensitivity = 34;
            settingsScroll.verticalScrollbar = DrawSettingsScrollbar(panel, viewportHeight);
            settingsScroll.verticalNormalizedPosition = Mathf.Clamp01(settingsPosition);
        }

        private Scrollbar DrawSettingsScrollbar(RectTransform panel, float height)
        {
            var track = ui.Panel(panel, "Прокрутка настроек", 337, 50, 10, height, Line);
            track.GetComponent<Image>().raycastTarget = true;
            var handle = ui.Panel(track, "Ползунок", 0, 0, 10, height, Muted);
            handle.sizeDelta = Vector2.zero;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handle.GetComponent<Image>();
            return scrollbar;
        }

        private float DrawEconomy(RectTransform panel, RoomSnapshot room, float y)
        {
            ui.Label(panel, "Экономика и длительность · суммы в тыс. $", 0, y + 6, 318, 25, 13, Muted);
            cashInput = EconomyField(panel, "Стартовый баланс (100–10000)", cashDraft ?? room.economy.startingCash.ToString(), y + 36, 5);
            bonusInput = EconomyField(panel, "За круг (0–3000)", bonusDraft ?? room.economy.lapBonus.ToString(), y + 72, 4);
            roundsInput = EconomyField(panel, "Лимит раундов (0 — до победы)", roundsDraft ?? room.economy.roundLimit.ToString(), y + 108, 3);
            jailFeeInput = EconomyField(panel, "Выход из тюрьмы (0–10000)", jailFeeDraft ?? room.economy.jailFee.ToString(), y + 144, 5);
            debtRoundsInput = EconomyField(panel, "Ходы на погашение (5–20)", debtRoundsDraft ?? room.economy.debtGraceRounds.ToString(), y + 180, 2);
            boardFeeInput = EconomyField(panel, "Сбор с клетки (0–10000)", boardFeeDraft ?? room.economy.boardFee.ToString(), y + 216, 5);
            rouletteStakeInput = EconomyField(panel, "Ставка рулетки (1–10000)", rouletteStakeDraft ?? room.economy.rouletteStake.ToString(), y + 252, 5);
            var hint = ui.Label(panel, "", 0, y + 287, 318, 32, 13, Coral);
            ActionButton(panel, "Сохранить параметры", 0, y + 319, 318, 34, Amber, Background, !controller.Busy, () =>
            {
                if (!int.TryParse(cashInput.text, out var cash) || cash < 100 || cash > 10000
                    || !int.TryParse(bonusInput.text, out var bonus) || bonus < 0 || bonus > 3000
                    || !int.TryParse(roundsInput.text, out var rounds) || rounds < 0 || rounds > 100
                    || !int.TryParse(jailFeeInput.text, out var fee) || fee < 0 || fee > 10000
                    || !int.TryParse(debtRoundsInput.text, out var grace) || grace < 5 || grace > 20
                    || !int.TryParse(boardFeeInput.text, out var boardFee) || boardFee < 0 || boardFee > 10000
                    || !int.TryParse(rouletteStakeInput.text, out var stake) || stake < 1 || stake > 10000)
                {
                    hint.text = "Проверьте диапазоны значений.";
                    return;
                }

                execute(new RoomCommand(RoomAction.Economy, room.code)
                    {
                        startingCash = cash, lapBonus = bonus, roundLimit = rounds, jailFee = fee,
                        debtGraceRounds = grace, boardFee = boardFee, rouletteStake = stake
                    });
            });
            return y + 366;
        }

        private InputField EconomyField(RectTransform panel, string title, string initial, float y, int digits)
        {
            ui.Label(panel, title, 0, y, 238, 30, 13, Ink);
            var field = ui.Field(panel, title, 238, y, 80, 30, Raised, Ink, digits, initial: initial);
            field.contentType = InputField.ContentType.IntegerNumber;
            field.interactable = !controller.Busy;
            return field;
        }

        private float DrawChoices(RectTransform panel, string title, RoomChoice[] choices, string selected, float y, Action<string> select)
        {
            if (choices == null || choices.Length == 0) return y;
            ui.Label(panel, title, 0, y + 6, 318, 23, 13, Muted);
            for (var index = 0; index < choices.Length; index++)
            {
                var option = choices[index];
                var active = option.id == selected;
                ActionButton(panel, option.name, index % 2 * 162, y + 32 + index / 2 * 36, 156, 31, active ? Amber : Raised,
                    active ? Background : Ink, !controller.Busy, () => select(option.id));
            }
            return y + 32 + (choices.Length + 1) / 2 * 36;
        }

        private void Detail(RectTransform panel, string label, string value, float y)
        {
            ui.Label(panel, label, 16, y, 318, 21, 13, Muted);
            ui.Label(panel, value, 16, y + 23, 318, 38, 16, Ink, FontStyle.Bold);
            ui.Panel(panel, "Divider", 16, y + 64, 318, 1, Line);
        }

        private static string ChoiceName(RoomChoice[] choices, string id, string fallback) =>
            choices?.FirstOrDefault(choice => choice.id == id)?.name ?? fallback;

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

            var notice = RoomNotice() ?? (room.started ? null : Message(room.startBlocker));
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

        private string RoomNotice() => controller.Error != null ? Message(controller.Error) : controller.Disconnected ? Message("connection")
            : controller.Busy ? "Обновляем комнату…" : null;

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
            "invalid_economy" => "Проверьте значения параметров экономики.",
            "match_changed" => "Состояние партии изменилось. Обновляем поле.",
            "not_your_turn" => "Сейчас ход другого игрока.",
            "invalid_match_action" => "Это действие недоступно на текущем шаге.",
            "match_not_started" => "Партия ещё не началась.",
            "match_finished" => "Партия завершена.",
            "match_eliminated" => "Игрок уже выбыл.",
            "invalid_mortgage" => "Эта клетка недоступна для залога или выкупа.",
            "insufficient_funds" => "На это действие не хватает денег.",
            "jail_payment_due" => "Погасите плату за выход из тюрьмы.",
            "invalid_trade" => "Проверьте деньги и клетки обеих сторон.",
            "trade_player_unavailable" => "Игрок больше не может участвовать в сделке.",
            "trade_already_pending" => "Сначала отзовите своё предложение этому игроку.",
            "trade_not_found" => "Предложение уже закрыто.",
            "trade_recipient_only" => "Принять сделку может её получатель.",
            "trade_property_changed" => "Владелец одной из клеток изменился. Сделка не проведена.",
            "unbalanced_trade" => "У соперников стоимости сторон должны отличаться максимум вдвое.",
            "too_many_attempts" => "Слишком много запросов. Попробуйте позже.",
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
