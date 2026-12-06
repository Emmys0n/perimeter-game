using System;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;
using static Perimeter.InterfaceTheme;

namespace Perimeter
{
    internal sealed class RoomScreen
    {
        private const float Margin = 24;
        private const float BodyTop = 112;
        private const float SettingsWidth = 350;

        private readonly PrototypeUi ui;
        private readonly RoomController controller;
        private readonly RoomMatchBoard matchBoard;
        private readonly IBoardSkinCatalog skins;
        private readonly Action<RoomCommand> execute;
        private readonly Action returnToLobby;
        private RectTransform root;
        private ScrollRect settingsScroll;
        private RoomSnapshot displayed;
        private Vector2 displayedSize;
        private string displayedError;
        private bool displayedBusy;
        private bool displayedDisconnected;
        private bool showPreview;
        private bool displayedPreview;
        private bool showEconomy;
        private bool displayedEconomy;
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
            IMatchCosmeticCatalog cosmetics, Action<RoomCommand> execute, Action returnToLobby)
        {
            this.ui = ui;
            this.controller = controller;
            this.skins = skins;
            this.execute = execute;
            this.returnToLobby = returnToLobby;
            matchBoard = new RoomMatchBoard(ui, boards, skins, cosmetics, execute);
        }

        public void Render(RectTransform canvas, Vector2 size)
        {
            var room = controller.Current;
            if (root != null && displayed == room && displayedSize == size && displayedBusy == controller.Busy
                && displayedError == controller.Error && displayedDisconnected == controller.Disconnected
                && displayedPreview == showPreview && displayedEconomy == showEconomy)
                return;

            if (displayed?.code != room.code)
            {
                showPreview = false;
                showEconomy = false;
                settingsPosition = 1;
            }
            else if (displayedEconomy != showEconomy)
                settingsPosition = 1;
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
            displayedEconomy = showEconomy;

            root = ui.Panel(canvas, "Room screen", 0, 0, size.x, size.y, Background);
            if (room.game != null)
            {
                matchBoard.Draw(root, room, Margin, 16, size.x - 2 * Margin, size.y - 32,
                    controller.Busy || controller.Disconnected, RoomNotice(), returnToLobby);
                return;
            }

            var mode = room.modes.FirstOrDefault(option => option.id == room.mode);
            var height = size.y - BodyTop - Margin;
            var contentX = Margin + SettingsWidth + 18;
            var contentWidth = size.x - contentX - Margin;
            DrawHeader(room, size);
            DrawSettings(room, mode, height);
            if (showPreview)
                matchBoard.Draw(root, room, contentX, BodyTop, contentWidth, height,
                    controller.Busy || controller.Disconnected, RoomNotice());
            else if (mode != null)
                DrawParticipants(room, mode, contentX, contentWidth, height);
        }

        public void Hide()
        {
            if (root == null) return;
            matchBoard.RememberInput();
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            root = null;
            settingsScroll = null;
            cashInput = bonusInput = roundsInput = jailFeeInput = debtRoundsInput = boardFeeInput = rouletteStakeInput = null;
        }

        private void DrawHeader(RoomSnapshot room, Vector2 size)
        {
            var header = ui.Panel(root, "Шапка комнаты", 0, 0, size.x, 94, Recess);
            ui.Panel(header, "Разделитель", 0, 93, size.x, 1, Line);
            Brand(ui, header, Margin, 12);
            ui.Label(header, "Комната", 73, 49, 266, 34, 27, Ink, FontStyle.Bold);

            var invitation = ui.Surface(header, "Код комнаты", 343, 18, 269, 59, Panel);
            ui.Label(invitation, "Код комнаты", 13, 5, 130, 19, 13, Muted);
            ui.Label(invitation, room.code, 13, 21, 135, 32, 22, Amber, FontStyle.Bold);
            var copyButton = ui.Surface(invitation, "Скопировать код", 139, 11, 118, 37, Raised);
            var copyLabel = ui.Label(copyButton, "Скопировать", 0, 0, 118, 37, 14, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(copyButton, () => copyLabel.text = Copy(room.code) ? "Скопировано" : "Код слева");

            var host = room.players.First(player => player.host);
            var hostWidth = size.x - 838;
            ui.Label(header, host.active ? "Хозяин" : "Хозяин вышел", 637, 23, hostWidth, 19, 13, Muted);
            Restrict(ui.Label(header, host.login, 637, 45, hostWidth, 30, 17, Ink, FontStyle.Bold));
            ActionButton(header, "Выйти из комнаты", size.x - 191, 30, 167, 42,
                Raised, Ink, !controller.Busy, () => execute(new RoomCommand(RoomAction.Leave, room.code)));
        }

        private void DrawSettings(RoomSnapshot room, RoomModeOption mode, float height)
        {
            var panel = ui.Surface(root, "Настройки партии", Margin, BodyTop, SettingsWidth, height, Panel);
            ui.Label(panel, "Настройки партии", 16, 13, 318, 35, 25, Ink, FontStyle.Bold);
            if (room.viewerIsHost && !room.started)
                DrawEditableSettings(panel, room, height);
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
                        + (room.rulesetVersion == BoardDefinition.PerimeterRuleset ? "Сборы · доллар 2.000к, алмаз 1.000к\n" : $"Сбор с клетки · {room.economy.boardFee} тыс. $\n")
                        + (room.corner == "roulette" ? $"Рулетка · ±{room.economy.rouletteStake} тыс. $\n" : "")
                        + limit, 16, 391, 318, 124, 15, Ink, FontStyle.Bold, TextAnchor.UpperLeft);
                }
            }

            if (room.game != null) return;
            ActionButton(panel, showPreview ? "Показать участников" : "Посмотреть поле", 16, height - 55, 318, 39,
                Raised, Ink, true, () =>
                {
                    showPreview = !showPreview;
                    Render((RectTransform)root.parent, displayedSize);
                });
        }

        private void DrawEditableSettings(RectTransform panel, RoomSnapshot room, float height)
        {
            ActionButton(panel, "Игра", 16, 58, 154, 33, showEconomy ? Raised : Amber,
                showEconomy ? Ink : Background, !controller.Busy, () => SelectSettingsTab(false));
            ActionButton(panel, "Экономика", 180, 58, 154, 33, showEconomy ? Amber : Raised,
                showEconomy ? Background : Ink, !controller.Busy && room.economy != null, () => SelectSettingsTab(true));
            var viewportHeight = height - 166;
            var viewport = ui.Panel(panel, "Область настроек", 16, 101, 318, viewportHeight, Panel);
            viewport.GetComponent<Image>().raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = ui.Box(viewport, "Настройки", 0, 0, 318, viewportHeight);
            var contentHeight = showEconomy && room.economy != null ? DrawEconomy(content, room, 0) : DrawGameSettings(content, room);
            content.sizeDelta = new Vector2(318, Mathf.Max(viewportHeight, contentHeight));

            settingsScroll = viewport.gameObject.AddComponent<ScrollRect>();
            settingsScroll.viewport = viewport;
            settingsScroll.content = content;
            settingsScroll.horizontal = false;
            settingsScroll.movementType = ScrollRect.MovementType.Clamped;
            settingsScroll.scrollSensitivity = 34;
            if (contentHeight > viewportHeight)
                settingsScroll.verticalScrollbar = DrawSettingsScrollbar(panel, viewportHeight);
            settingsScroll.verticalNormalizedPosition = Mathf.Clamp01(settingsPosition);
        }

        private void SelectSettingsTab(bool economy)
        {
            showEconomy = economy;
            Render((RectTransform)root.parent, displayedSize);
        }

        private float DrawGameSettings(RectTransform content, RoomSnapshot room)
        {
            ui.Label(content, "Режим", 0, 2, 318, 21, 14, Muted, FontStyle.Bold);
            var index = 0;
            foreach (var option in room.modes)
            {
                var active = option.id == room.mode;
                ActionButton(content, option.name, index % 2 * 162, 29 + index / 2 * 34, 156, 29, active ? Amber : Raised,
                    active ? Background : Ink, !controller.Busy, () => execute(new RoomCommand(RoomAction.Settings, room.code) { mode = option.id }));
                index++;
            }

            var y = 30 + (index + 1) / 2 * 34f;
            y = DrawChoices(content, "Скин поля", room.themes, room.theme, y, id =>
                execute(new RoomCommand(RoomAction.Settings, room.code) { theme = id }));
            y = DrawChoices(content, "Нижний правый угол", room.corners, room.corner, y, id =>
                execute(new RoomCommand(RoomAction.Settings, room.code) { corner = id }));
            ui.Label(content, FieldLabel(room), 0, y + 3, 318, 28, 15, Mint, FontStyle.Bold);
            return y + 34;
        }

        private Scrollbar DrawSettingsScrollbar(RectTransform panel, float height)
        {
            var track = ui.Panel(panel, "Прокрутка настроек", 337, 101, 9, height, Line);
            track.GetComponent<Image>().raycastTarget = true;
            var handle = ui.Surface(track, "Ползунок", 0, 0, 9, height, Muted);
            handle.sizeDelta = Vector2.zero;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handle.GetComponent<Image>();
            return scrollbar;
        }

        private float DrawEconomy(RectTransform panel, RoomSnapshot room, float y)
        {
            ui.Label(panel, "Суммы в тысячах игровых долларов", 0, y + 4, 318, 25, 14, Muted);
            cashInput = EconomyField(panel, "Стартовый баланс (100–100000)", cashDraft ?? room.economy.startingCash.ToString(), y + 36, 6);
            bonusInput = EconomyField(panel, "За круг (0–3000)", bonusDraft ?? room.economy.lapBonus.ToString(), y + 72, 4);
            roundsInput = EconomyField(panel, "Лимит раундов (0 — до победы)", roundsDraft ?? room.economy.roundLimit.ToString(), y + 108, 3);
            jailFeeInput = EconomyField(panel, "Выход из тюрьмы (0–10000)", jailFeeDraft ?? room.economy.jailFee.ToString(), y + 144, 5);
            debtRoundsInput = EconomyField(panel, "Ходы на погашение (5–20)", debtRoundsDraft ?? room.economy.debtGraceRounds.ToString(), y + 180, 2);
            if (room.rulesetVersion == BoardDefinition.PerimeterRuleset)
                ui.Label(panel, "Сборы поля · доллар 2.000к, алмаз 1.000к", 0, y + 216, 318, 32, 14, Muted);
            else
                boardFeeInput = EconomyField(panel, "Сбор с клетки (0–10000)", boardFeeDraft ?? room.economy.boardFee.ToString(), y + 216, 5);
            rouletteStakeInput = EconomyField(panel, "Ставка рулетки (1–10000)", rouletteStakeDraft ?? room.economy.rouletteStake.ToString(), y + 252, 5);
            var hint = ui.Label(panel, "", 0, y + 287, 318, 32, 13, Coral);
            ActionButton(panel, "Сохранить параметры", 0, y + 319, 318, 34, Amber, Background, !controller.Busy, () =>
            {
                var boardFee = room.economy.boardFee;
                if (!int.TryParse(cashInput.text, out var cash) || cash < 100 || cash > 100000
                    || !int.TryParse(bonusInput.text, out var bonus) || bonus < 0 || bonus > 3000
                    || !int.TryParse(roundsInput.text, out var rounds) || rounds < 0 || rounds > 100
                    || !int.TryParse(jailFeeInput.text, out var fee) || fee < 0 || fee > 10000
                    || !int.TryParse(debtRoundsInput.text, out var grace) || grace < 5 || grace > 20
                    || (boardFeeInput != null && (!int.TryParse(boardFeeInput.text, out boardFee) || boardFee < 0 || boardFee > 10000))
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
            var field = ui.Field(panel, title, 238, y, 80, 30, Recess, Ink, digits, initial: initial);
            StyleSurface(field.GetComponent<Image>());
            field.contentType = InputField.ContentType.IntegerNumber;
            field.interactable = !controller.Busy;
            return field;
        }

        private float DrawChoices(RectTransform panel, string title, RoomChoice[] choices, string selected, float y, Action<string> select)
        {
            if (choices == null || choices.Length == 0) return y;
            ui.Label(panel, title, 0, y + 4, 318, 23, 14, Muted, FontStyle.Bold);
            for (var index = 0; index < choices.Length; index++)
            {
                var option = choices[index];
                var active = option.id == selected;
                ActionButton(panel, option.name, index % 2 * 162, y + 28 + index / 2 * 32, 156, 28, active ? Amber : Raised,
                    active ? Background : Ink, !controller.Busy, () => select(option.id));
            }
            return y + 30 + (choices.Length + 1) / 2 * 32;
        }

        private void Detail(RectTransform panel, string label, string value, float y)
        {
            ui.Label(panel, label, 16, y, 318, 21, 13, Muted);
            ui.Label(panel, value, 16, y + 23, 318, 38, 16, Ink, FontStyle.Bold);
            ui.Panel(panel, "Divider", 16, y + 64, 318, 1, Line);
        }

        private static string ChoiceName(RoomChoice[] choices, string id, string fallback) =>
            choices?.FirstOrDefault(choice => choice.id == id)?.name ?? fallback;

        private void DrawParticipants(RoomSnapshot room, RoomModeOption mode, float x, float width, float height)
        {
            var panel = ui.Surface(root, "Участники", x, BodyTop, width, height, Panel);
            ui.Label(panel, room.started ? "Состав партии" : "Участники", 20, 15, width - 160, 42, 29, Ink, FontStyle.Bold);
            var count = room.started ? $"{room.players.Length} в партии" : $"{room.activeCount} / {mode.capacity}";
            var capacity = ui.Surface(panel, "Вместимость", width - 137, 20, 116, 34, Recess);
            ui.Label(capacity, count, 0, 0, 116, 34, 16, Mint, FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Panel(panel, "Разделитель", 20, 66, width - 40, 1, Line);

            var unseated = room.players.Where(player => player.active && player.seat < 0).Select(player => player.login).ToArray();
            if (unseated.Length > 0)
                Restrict(ui.Label(panel, "Без места · " + string.Join(", ", unseated), 20, 77, width - 40, 32,
                    14, Muted, FontStyle.Normal, TextAnchor.UpperLeft));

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
            ui.Panel(panel, "Разделитель", 20, height - 112, width - 40, 1, Line);
            Restrict(ui.Label(panel, notice ?? "", 20, height - 106, width - 40, 35, 15, controller.Error == null ? Muted : Coral));

            if (room.started) return;
            var readiness = room.viewerReady ? "Снять готовность" : "Готов";
            ActionButton(panel, readiness, 20, height - 60, 168, 43, room.viewerReady ? Raised : Amber,
                room.viewerReady ? Ink : Background, !controller.Busy && room.viewerSeat >= 0,
                () => execute(new RoomCommand(RoomAction.Ready, room.code) { ready = !room.viewerReady }));
            if (room.viewerIsHost)
                ActionButton(panel, "Начать партию", width - 188, height - 60, 168, 43, Mint, Background,
                    !controller.Busy && string.IsNullOrEmpty(room.startBlocker), () => execute(new RoomCommand(RoomAction.Start, room.code)));
        }

        private void DrawSeat(RectTransform panel, RoomSnapshot room, RoomPlayer player, int seat, float x, float y, float width)
        {
            var box = ui.Surface(panel, $"Место {seat + 1}", x, y, width, 50, player == null ? Recess : Raised);
            if (player == null)
            {
                ui.Label(box, "+  Занять место", 9, 0, width - 18, 50, 14, Muted, FontStyle.Normal, TextAnchor.MiddleCenter);
                if (!room.started) ui.Button(box, () => execute(new RoomCommand(RoomAction.Seat, room.code) { seat = seat }))
                    .interactable = !controller.Busy;
                return;
            }

            var token = ui.Surface(box, "Фишка", 10, 11, 28, 28, Hex(skins.Get(room.theme).TokenColor(seat)));
            ui.Label(token, (seat + 1).ToString(), 0, 0, 28, 28, 13, Background, FontStyle.Bold, TextAnchor.MiddleCenter);
            if (player.seat == room.viewerSeat) ui.Surface(box, "Ваше место", width - 10, 19, 5, 12, Amber);
            var status = !player.active ? "Вышел · место сохранено" : room.started ? "В партии" : player.ready ? "Готов" : "Ожидает";
            var login = player.login;
            var label = ui.Label(box, login, 47, 4, width - 59, 22, 15, Ink, FontStyle.Bold);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 9;
            label.resizeTextMaxSize = 15;
            Restrict(ui.Label(box, player.host ? "Хозяин · " + status : status, 47, 27, width - 59, 19, 12,
                player.active && (player.ready || room.started) ? Mint : Muted));
        }

        private void ActionButton(RectTransform parent, string label, float x, float y, float width, float height,
            Color background, Color ink, bool enabled, Action click)
        {
            var action = ui.Surface(parent, label, x, y, width, height, background);
            ui.Label(action, label, 0, 0, width, height, 14, ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(action, () => click()).interactable = enabled;
        }

        private static string FieldLabel(RoomSnapshot room) => room.layout switch
        {
            "perimeter" => "Поле · " + CellCountLabel(room.cellCount),
            "large" => "Большое поле · " + CellCountLabel(room.cellCount),
            _ => "Компактное поле · " + CellCountLabel(room.cellCount)
        };

        internal static string CellCountLabel(int count)
        {
            var unit = count % 100 is >= 11 and <= 14 ? "клеток" : (count % 10) switch
            {
                1 => "клетка",
                2 or 3 or 4 => "клетки",
                _ => "клеток"
            };
            return $"{count} {unit}";
        }

        private string RoomNotice() => controller.Error != null ? Message(controller.Error) : controller.Disconnected ? Message("connection")
            : controller.Busy ? "Обновляем комнату…" : null;

        internal static string Message(string code) => code switch
        {
            null or "" => "",
            "room_not_found" => "Комната с таким кодом не найдена.",
            "room_full" => "В комнате нет свободных мест.",
            "already_in_room" => "Вы уже в комнате. Выйдите, чтобы открыть другую.",
            "invalid_room_message" => "Введите сообщение длиной до 240 символов.",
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
            "invalid_branch" => "На этой клетке сейчас нельзя открыть филиал.",
            "invalid_branch_sale" => "На этой клетке нет филиала для продажи.",
            "branch_group_required" => "Для филиала нужно владеть всей группой.",
            "branch_debt" => "Сначала погасите долг.",
            "branch_limit" => "На клетке уже пять уровней филиалов.",
            "branch_turn_limit" => "В этой группе за ход уже открыт филиал.",
            "branch_even_build" => "Сначала улучшите компании этой группы с меньшим уровнем.",
            "trade_branches" => "Для обмена продайте все филиалы в этой группе.",
            "insufficient_funds" => "На это действие не хватает денег.",
            "jail_payment_due" => "Погасите плату за выход из тюрьмы.",
            "auction_in_progress" => "Дождитесь завершения аукциона.",
            "not_auction_bidder" => "Сейчас очередь другого участника аукциона.",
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
