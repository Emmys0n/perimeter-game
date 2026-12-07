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
        private enum TableSection { Feed, Statistics, Rules, Trade }
        private TableSection section;
        private int selectedPlayer = -1;
        private int seenIncoming;
        private bool confirmForfeit;
        private (string Phase, int Roll, int Amount)? shownPrompt;
        private InputField chatInput;
        private ScrollRect feedScroll;
        private bool restoreChatFocus;
        private float feedPosition;
        private string chatDraft = "";
        private string pendingChat;

        public void RememberInput()
        {
            if (chatInput != null)
            {
                restoreChatFocus |= chatInput.isFocused;
                chatInput = null;
            }
            if (feedScroll != null)
            {
                if (pendingChat == null) feedPosition = feedScroll.verticalNormalizedPosition;
                feedScroll = null;
            }
        }

        private void ResetTable()
        {
            selectedCell = selectedPlayer = -1;
            seenIncoming = 0;
            confirmForfeit = false;
            shownPrompt = null;
            section = TableSection.Feed;
            chatDraft = "";
            pendingChat = null;
            restoreChatFocus = false;
            feedPosition = 0;
            tradeScreen.Reset();
            ResetMotion();
        }

        private void ObserveMatch(RoomSnapshot room, bool busy, string notice)
        {
            tradeScreen.Observe(room);
            if (!busy && pendingChat != null)
            {
                if (notice == null && pendingChat == chatDraft) chatDraft = "";
                pendingChat = null;
            }
            if (section == TableSection.Trade && !tradeScreen.CanDisplay(room))
                section = TableSection.Feed;
            var game = room.game;
            if (game.actionSeat == room.viewerSeat && game.phase is "auction" or "payment" or "jailpayment" or "event")
            {
                var prompt = (game.phase, game.rollNumber, game.auction?.nextBid ?? game.paymentAmount);
                if (shownPrompt != prompt)
                {
                    shownPrompt = prompt;
                    selectedCell = selectedPlayer = -1;
                    section = TableSection.Feed;
                    feedPosition = 0;
                }
                return;
            }
            shownPrompt = null;
            if (game.phase == "auction") return;

            var incoming = IncomingTrade(room);
            if (incoming == null || incoming.id <= seenIncoming) return;
            seenIncoming = incoming.id;
            if (section == TableSection.Trade || selectedCell >= 0) return;
            tradeScreen.Open(incoming);
            section = TableSection.Trade;
        }

        private static RoomTrade IncomingTrade(RoomSnapshot room) => room.game.trades?
            .Where(trade => trade.toSeat == room.viewerSeat).OrderByDescending(trade => trade.id).FirstOrDefault();

        private void DrawTableCenter(RectTransform center, float size, RoomSnapshot room, BoardSkin skin,
            BoardDefinition board, bool busy, string notice, Action redraw)
        {
            var palette = skin.Palette;
            var ink = Hex(palette.ink);
            var muted = Hex(palette.muted);
            var bar = ui.Panel(center, "Панель стола", 0, size - 45, size, 45, Hex(palette.panel));
            var statsX = size - 49;
            var rulesX = statsX - 79;
            var sendX = rulesX - 91;
            var statsTitle = section == TableSection.Statistics ? "↓" : "↑";
            TableButton(bar, skin, statsTitle, statsX, 6, 40, 33, () => Toggle(TableSection.Statistics));
            TableButton(bar, skin, "Правила", rulesX, 6, 74, 33, () => Toggle(TableSection.Rules));

            if (section is TableSection.Feed or TableSection.Trade)
            {
                chatInput = ui.Field(bar, "Сообщение", 8, 6, sendX - 12, 33, Hex(palette.background), ink, 240,
                    initial: chatDraft, placeholder: "Сообщение всем");
                chatInput.onValueChanged.AddListener(value => chatDraft = value);
                chatInput.onEndEdit.AddListener(_ =>
                {
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) SendChat();
                });
                TableButton(bar, skin, "Отправить", sendX, 6, 84, 33, SendChat, !busy);
                if (restoreChatFocus && !busy)
                {
                    chatInput.ActivateInputField();
                    restoreChatFocus = false;
                }
            }
            else
            {
                TableButton(bar, skin, "К журналу", 8, 6, 99, 33, () => Toggle(TableSection.Feed));
            }

            const float padding = 10;
            var contentWidth = size - 2 * padding;
            var contentHeight = size - 45 - padding * 2;
            var content = ui.Box(center, "Содержимое стола", padding, padding, contentWidth, contentHeight);

            if (section == TableSection.Statistics)
                DrawStatistics(content, contentWidth, contentHeight, room, skin, board);
            else if (section == TableSection.Rules)
                DrawRules(content, contentWidth, contentHeight, room, skin);
            else
            {
                float feedY;
                if (section == TableSection.Trade)
                {
                    var tradeHeight = contentHeight - Mathf.Clamp(contentHeight * .21f, 50, 112) - 7;
                    tradeScreen.Draw(content, room, board, skin, contentWidth, tradeHeight, busy, notice, redraw,
                        () => Toggle(TableSection.Feed));
                    feedY = tradeHeight + 7;
                }
                else
                {
                    feedY = DrawTurn(content, contentWidth, room, skin, board, busy);
                    if (!string.IsNullOrEmpty(notice))
                    {
                        ui.Label(content, notice, 6, feedY, contentWidth - 12, 22, 13, Hex(palette.accent));
                        feedY += 23;
                    }
                }
                var journalHeight = contentHeight - feedY;
                var (scroll, entries) = TableScroll(content, "Журнал партии", 0, feedY, contentWidth, journalHeight, Hex(palette.background));
                feedScroll = scroll;
                var events = room.game.recentEvents is { Length: > 0 } recent ? recent :
                    room.game.lastEvent == null ? Array.Empty<RoomMatchEvent>() : new[] { room.game.lastEvent };
                var y = 5f;
                if (events.Length == 0)
                    ui.Label(entries, "Партия началась", 10, y, contentWidth - 20, 23, 14, muted);
                for (var index = 0; index < events.Length; index++)
                {
                    var entry = events[index];
                    if (entry.kind == "roll" && entry.amount == 0 && index + 1 < events.Length)
                    {
                        var outcome = events[index + 1];
                        if (outcome.seat == entry.seat && outcome.position == entry.position &&
                            outcome.kind is "chance_landing" or "land_mortgaged") continue;
                    }
                    var line = Describe(room, skin, board, entry);
                    if (string.IsNullOrEmpty(line)) continue;
                    var dot = ui.Box(entries, "Цвет игрока", 10, y + 5, 6, 6).gameObject.AddComponent<BoardPawn>();
                    dot.color = Hex(skin.TokenColor(entry.seat));
                    dot.raycastTarget = false;
                    var text = ui.Label(entries, line, 24, y, contentWidth - 35, 23, 14,
                        entry.kind == "chat" ? ink : muted, FontStyle.Normal, TextAnchor.UpperLeft);
                    text.supportRichText = false;
                    y += Mathf.Max(22, text.preferredHeight + 6);
                }
                entries.sizeDelta = new Vector2(contentWidth, Mathf.Max(y + 4, journalHeight));
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = Mathf.Clamp01(feedPosition);
            }

            void Toggle(TableSection next)
            {
                selectedCell = -1;
                section = section == next ? TableSection.Feed : next;
                redraw();
                if (section != TableSection.Feed) restoreChatFocus = false;
            }

            void SendChat()
            {
                var message = chatDraft.Trim();
                if (busy || message.Length == 0) return;
                pendingChat = chatDraft;
                feedPosition = 0;
                execute(new RoomCommand(RoomAction.Chat, room.code) { message = message });
            }
        }

        private float DrawTurn(RectTransform content, float width, RoomSnapshot room, BoardSkin skin, BoardDefinition board, bool busy)
        {
            var game = room.game;
            if (game.phase == "auction")
                return game.auction != null && game.auction.bidderSeat == room.viewerSeat
                    ? DrawAuction(content, width, room, skin, board, busy) : 0;
            var palette = skin.Palette;
            var viewer = Array.Find(game.players, player => player.seat == room.viewerSeat);
            var finished = game.phase == "finished";
            var canAct = !finished && game.actionSeat == room.viewerSeat && viewer is { eliminated: false };
            if (canAct && game.phase == "event" && game.pendingEvent != null)
                return DrawPendingEvent(content, width, room, skin, board, busy);
            var canOfferBuyout = canAct && game.phase == "roll" && viewer.jailed && !viewer.hasReleaseRoll;
            var twoActions = canAct && (game.phase is "offer" or "roulette" || canOfferBuyout);
            var canPayDebt = canAct && viewer.debt > 0 && room.rulesetVersion == BoardDefinition.PerimeterRuleset;
            var height = canAct ? 94 + (twoActions ? 41 : 0) + (canPayDebt ? 41 : 0) : 53;
            var card = ui.Surface(content, "Текущий ход", 0, 0, width, height, Hex(canAct ? palette.turn : palette.panel));
            var headline = finished
                ? "Итог · " + string.Join(", ", game.winners.Select(seat => PlayerName(room, seat)))
                : game.phase == "payment" && !canAct ? "Ожидаем оплату от игрока «" + PlayerName(room, game.actionSeat) + "»"
                : !canAct ? "Ходит " + PlayerName(room, game.turnSeat) : game.phase switch
                {
                    "jailpayment" => "Попытки закончились",
                    "payment" when game.actionSeat != game.turnSeat => game.paymentTitle + " · «" + PlayerName(room, game.paymentRecipientSeat) + "»",
                    "payment" when !string.IsNullOrEmpty(game.paymentTitle) => game.paymentTitle,
                    _ => "Ваш ход"
                };
            var heading = ui.Label(card, headline, 13, 4, width - 96, 42, 22, Hex(canAct ? palette.accent : palette.ink), FontStyle.Bold);
            InterfaceTheme.Restrict(heading);

            DrawLastDice(card, width, game);
            if (!canAct) return height + 8;

            var controls = ui.Box(card, "Действия хода", 12, 45, width - 24, height - 45);
            width -= 24;
            switch (game.phase)
            {
                case "start":
                    MoveButton(controls, room, skin, "Начать ход", "start-turn", 0, width, !busy);
                    break;
                case "roll":
                    var roll = game.afterJailMove ? "Бросить после выхода" : game.bonusRoll ? "Бросить ещё раз" : "Бросить кубики";
                    if (viewer.jailed) roll = viewer.hasReleaseRoll ? "Выйти из тюрьмы" : $"Бросить на дубль · {viewer.jailAttempts + 1}/3";
                    MoveButton(controls, room, skin, viewer.waitingForJailPayment ? "Завершить ход" : roll,
                        viewer.waitingForJailPayment ? "end" : "roll", 0, width, !busy);
                    if (canOfferBuyout)
                        MoveButton(controls, room, skin, "Выйти за " + Money(room.economy.jailFee), "jail-buyout", 41, width,
                            !busy && viewer.debt == 0, secondary: true, locked: viewer.balance < room.economy.jailFee);
                    break;
                case "offer":
                    var price = board.Cells[viewer.position].Price;
                    MoveButton(controls, room, skin, "Купить за " + Money(price), "buy", 0, width,
                        !busy && viewer.balance >= price && viewer.debt == 0);
                    MoveButton(controls, room, skin, room.rulesetVersion == BoardDefinition.PerimeterRuleset
                        ? "Отказаться · выставить на аукцион" : "Пропустить покупку", "end", 41, width, !busy, secondary: true);
                    break;
                case "jailpayment":
                    DrawPayment(room.economy.jailFee, "jail-pay");
                    break;
                case "payment":
                    DrawPayment(game.paymentAmount, "pay");
                    break;
                case "roulette":
                    MoveButton(controls, room, skin, "Сыграть · ±" + Money(room.economy.rouletteStake), "roulette-play", 0, width, !busy);
                    MoveButton(controls, room, skin, "Пропустить рулетку", "roulette-pass", 41, width, !busy, secondary: true);
                    break;
                case "end":
                    MoveButton(controls, room, skin, "Завершить ход", "end", 0, width, !busy);
                    break;
            }
            if (canPayDebt)
                MoveButton(controls, room, skin, "Погасить долг · " + Money(viewer.debt), "pay-debt",
                    twoActions ? 82 : 41, width, !busy, secondary: true, locked: viewer.balance < viewer.debt);
            return height + 8;

            void DrawPayment(int amount, string action) =>
                MoveButton(controls, room, skin, "Заплатить " + Money(amount), action, 0, width, !busy,
                    locked: viewer.balance < amount);
        }

        private float DrawPendingEvent(RectTransform content, float width, RoomSnapshot room, BoardSkin skin,
            BoardDefinition board, bool busy)
        {
            const float height = 118;
            var palette = skin.Palette;
            var pending = room.game.pendingEvent;
            var card = ui.Surface(content, "Подтверждение события", 0, 0, width, height, Hex(palette.turn));
            InterfaceTheme.Restrict(ui.Label(card, pending.title, 12, 5, width - 96, 34, 22,
                Hex(palette.accent), FontStyle.Bold));
            DrawLastDice(card, width, room.game);
            var (description, button) = pending.kind switch
            {
                "credit" or "jackpot" or "roulette_win" => ("Деньги поступят на ваш счёт.", "Получить " + Money(pending.amount)),
                "collect" => ("Каждый соперник по очереди подтвердит перевод " + Money(pending.amount) + ".", "Запросить подарки"),
                "teleport" => ("Следующая клетка — «" + skin.CellName(board.Cells[pending.destination]) + "».", "Переместиться"),
                "reverse" => ($"Пройдите {Math.Abs(pending.steps)} кл. против часовой стрелки.", "Пойти назад"),
                "move" => ($"Перемещение на {Math.Abs(pending.steps)} кл.", "Переместиться"),
                "jail" or "jail_tile" or "jail_double" => ("Фишка отправится в тюрьму. Затем завершите ход.", "В тюрьму"),
                "skip" => ("Вы пропустите следующий ход.", "Подтвердить пропуск"),
                "repair_free" => ("У вас нет филиалов для ремонта.", "Продолжить"),
                _ => ("", "Продолжить")
            };
            if (description.Length > 0)
                InterfaceTheme.Restrict(ui.Label(card, description, 12, 38, width - 24, 25, 14, Hex(palette.ink)));
            var actions = ui.Box(card, "Действие события", 12, 70, width - 24, 36);
            MoveButton(actions, room, skin, button, "confirm-event", 0, width - 24, !busy);
            return height + 8;
        }

        private void DrawLastDice(RectTransform card, float width, RoomGame game)
        {
            if (game.lastRoll is not { first: >= 1 and <= 6, second: >= 1 and <= 6 }) return;
            var roller = Array.Find(game.players, player => player.seat == game.lastRollSeat);
            cosmeticView.Dice(card, cosmetics.DiceFor(roller?.skins?.dice),
                game.lastRoll.first, game.lastRoll.second, width - 47, 8, 32, diceStartedAt);
        }

        private float DrawAuction(RectTransform content, float width, RoomSnapshot room, BoardSkin skin, BoardDefinition board, bool busy)
        {
            var auction = room.game.auction;
            var bidder = Array.Find(room.game.players, player => player.seat == room.viewerSeat);
            var shortfall = Math.Max(0, auction.nextBid - bidder.balance);
            var locked = shortfall > 0 || bidder.debt > 0;
            var actionsY = locked ? 105 : 85;
            var height = actionsY + (bidder.debt > 0 ? 86 : 47);
            var palette = skin.Palette;
            var card = ui.Surface(content, "Аукцион", 0, 0, width, height, Hex(palette.turn));
            var property = skin.CellName(board.Cells[auction.position]);
            InterfaceTheme.Restrict(ui.Label(card, "Аукцион · " + property, 12, 3, width - 24, 34, 20,
                Hex(palette.accent), FontStyle.Bold));
            var leading = auction.highestBid > 0 ? "Лидирует " + PlayerName(room, auction.highestSeat) + " · " + Money(auction.highestBid)
                : "Стартовая цена " + Money(auction.nextBid);
            ui.Label(card, leading, 12, 36, width - 24, 25, 14, Hex(palette.ink));
            if (locked)
            {
                var status = bidder.debt > 0 ? "Перед ставкой погасите долг." : "Для ставки не хватает " + Money(shortfall) + ".";
                ui.Label(card, status + "\nНажмите на свою клетку, чтобы заложить её или продать филиал.",
                    12, 63, width - 24, 37, 13, Hex(palette.muted), alignment: TextAnchor.UpperLeft);
            }
            var actionWidth = (width - 32) / 2;
            var actions = ui.Box(card, "Действия на аукционе", 12, actionsY, width - 24, 36);
            MoveButton(actions, room, skin, "Ставка " + Money(auction.nextBid), "auction-bid", 0, actionWidth, !busy,
                locked: locked);
            var pass = ui.Box(actions, "Пропустить", actionWidth + 8, 0, actionWidth, 36);
            MoveButton(pass, room, skin, "Отказаться", "auction-pass", 0, actionWidth, !busy, secondary: true);
            if (bidder.debt > 0)
                MoveButton(actions, room, skin, "Погасить долг · " + Money(bidder.debt), "pay-debt", 41, width - 24, !busy,
                    secondary: true, locked: bidder.balance < bidder.debt);
            return height + 8;
        }

        private void DrawRoster(RectTransform parent, RoomSnapshot room, BoardSkin skin, RoomMatchPlayer[] players,
            float x, float y, float size, float height, bool busy, Action returnToLobby, Action redraw)
        {
            if (players.Length == 0) return;
            var palette = skin.Palette;
            var game = room.game;
            var root = ui.Box(parent, "Игроки партии", x, y, size, height);
            var me = Array.Find(game.players, player => player.seat == room.viewerSeat);
            var incoming = IncomingTrade(room);
            var index = 0;
            foreach (var player in players)
            {
                var seat = player.seat;
                var user = Array.Find(room.players, member => member.seat == seat);
                var name = PlayerName(room, seat);
                var playerColor = Hex(skin.TokenColor(seat));
                var card = ui.Panel(root, name, 0, index++ * (size + 8), size, size, playerColor);
                var turnSeat = game.actionSeat;
                var emphasized = seat == selectedPlayer || seat == turnSeat;
                var inset = emphasized ? 4 : 2;
                var face = ui.Panel(card, "Карточка", inset, inset, size - 2 * inset, size - 2 * inset,
                    Hex(seat == turnSeat ? palette.turn : palette.panel));
                var iconSize = size * .36f;
                var icon = ui.Box(face, "Монограмма", (size - 2 * inset - iconSize) / 2, size * .10f, iconSize, iconSize);
                var circle = icon.gameObject.AddComponent<BoardPawn>();
                circle.color = playerColor;
                circle.raycastTarget = false;
                ui.Label(icon, StringInfo.GetNextTextElement(name).ToUpperInvariant(), 0, 0, iconSize, iconSize,
                    19, Hex(palette.background), FontStyle.Bold, TextAnchor.MiddleCenter);
                var captionX = user?.host == true ? 19 : 4;
                var nameLine = ui.Label(face, name, captionX, size * .51f - inset, size - 2 * inset - captionX - 4, 24, 16,
                    Hex(palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
                nameLine.resizeTextForBestFit = true;
                nameLine.resizeTextMinSize = 9;
                nameLine.resizeTextMaxSize = 16;
                InterfaceTheme.Restrict(nameLine);
                if (user?.host == true)
                {
                    var crown = ui.Box(face, "Хозяин комнаты", 5, size * .51f + 7 - inset, 12, 10)
                        .gameObject.AddComponent<BoardCrown>();
                    crown.color = Hex(palette.accent);
                    crown.raycastTarget = false;
                }
                var balance = player.eliminated ? "Выбыл" : Money(player.balance);
                var balanceLine = ui.Label(face, balance, 3, size * .70f - inset, size - 2 * inset - 6, 26, 20,
                    Hex(player.eliminated ? palette.muted : palette.ink), FontStyle.Bold, TextAnchor.MiddleCenter);
                balanceLine.resizeTextForBestFit = true;
                balanceLine.resizeTextMinSize = 13;
                balanceLine.resizeTextMaxSize = 20;
                var marker = user is { active: false } ? "Не в комнате" : player.jailed ? "Тюрьма" :
                    player.debt > 0 ? "Долг " + Money(player.debt) : player.turnsToSkip > 0 ? "Пропуск хода" :
                    seat == room.viewerSeat ? "Вы" : "";
                if (!player.eliminated && marker.Length != 0)
                    ui.Label(face, marker, 3, size - 18 - inset, size - 2 * inset - 6, 15, 10,
                        Hex(palette.muted), FontStyle.Normal, TextAnchor.MiddleCenter);
                ui.Button(card, () =>
                {
                    selectedPlayer = selectedPlayer == seat ? -1 : seat;
                    confirmForfeit = false;
                    redraw();
                });
                if (seat == selectedPlayer)
                    DrawPlayerMenu(card, player, name);
                else if (section != TableSection.Trade && game.phase != "auction" && incoming?.fromSeat == seat)
                    TableButton(card, skin, "Договор", 6, size - 34, size - 12, 28, () => OpenTrade(seat), !busy, true);
            }

            void DrawPlayerMenu(RectTransform card, RoomMatchPlayer target, string playerName)
            {
                var menu = ui.Surface(card, "Действия игрока", 4, 4, size - 8, size - 8, Hex(palette.raised));
                var title = ui.Label(menu, playerName, 6, 4, size - 40, 24, 13, Hex(palette.ink), FontStyle.Bold);
                title.resizeTextForBestFit = true;
                title.resizeTextMinSize = 9;
                title.resizeTextMaxSize = 13;
                InterfaceTheme.Restrict(title);
                TableButton(menu, skin, "×", size - 32, 4, 20, 22, () =>
                {
                    selectedPlayer = -1;
                    confirmForfeit = false;
                    redraw();
                });

                const float actionX = 5;
                var actionWidth = size - 18;
                if (target.seat == room.viewerSeat)
                {
                    if (!target.eliminated && game.phase != "finished")
                        TableButton(menu, skin, confirmForfeit ? "Подтвердить сдачу" : "Сдаться", actionX, 32, actionWidth, 27, () =>
                        {
                            if (confirmForfeit) Send(room, "forfeit");
                            else { confirmForfeit = true; redraw(); }
                        }, !busy);
                    TableButton(menu, skin, game.phase == "finished" ? "Закрыть партию" : "В лобби", actionX, 63, actionWidth, 27,
                        game.phase == "finished" ? () => execute(new RoomCommand(RoomAction.Leave, room.code)) : returnToLobby, !busy);
                }
                else if (!target.eliminated && me is { eliminated: false } && game.phase is not ("finished" or "auction"))
                    TableButton(menu, skin, "Договор", actionX, size - 53, actionWidth, 32,
                        () => OpenTrade(target.seat), !busy, true);
            }

            void OpenTrade(int seat)
            {
                tradeScreen.OpenFor(room, seat);
                selectedCell = selectedPlayer = -1;
                section = TableSection.Trade;
                redraw();
            }
        }

        private void DrawStatistics(RectTransform root, float width, float height, RoomSnapshot room, BoardSkin skin, BoardDefinition board)
        {
            var game = room.game;
            var palette = skin.Palette;
            var ink = Hex(palette.ink);
            var muted = Hex(palette.muted);
            ui.Label(root, "Статистика партии", 5, 0, width - 10, 31, 22, ink, FontStyle.Bold);
            var mode = room.modes.FirstOrDefault(option => option.id == room.mode);
            ui.Label(root, mode == null ? room.mode : mode.name + " · " + mode.notation, 5, 33, width - 10, 21, 14, muted);
            var column = (width - 8) / 3;
            var timer = Metric("Время игры", "", 0);
            timer.gameObject.AddComponent<MatchClockLabel>().Initialize(timer, game.startedAt, game.finishedAt, game.phase == "finished");
            Metric("Раунд", game.round.ToString(CultureInfo.InvariantCulture), column + 4);
            Metric("За круг", Money(room.economy.lapBonus), 2 * (column + 4));
            var (scroll, rows) = TableScroll(root, "Активы игроков", 0, 147, width, height - 147, Hex(palette.background));
            scroll.verticalNormalizedPosition = 1;
            ui.Label(rows, "Игрок", 10, 0, width * .44f, 28, 13, muted);
            ui.Label(rows, "Активы", width * .48f, 0, width * .24f, 28, 13, muted, FontStyle.Normal, TextAnchor.MiddleRight);
            ui.Label(rows, "Баланс", width * .73f, 0, width * .24f, 28, 13, muted, FontStyle.Normal, TextAnchor.MiddleRight);
            var y = 28f;
            foreach (var player in game.players)
            {
                var assets = (long)player.balance + game.properties.Where(property => property.seat == player.seat)
                    .Sum(property => (long)board.Cells[property.position].ValueAtLevel(property.level)
                        - (property.mortgaged ? Mathf.Max(1, board.Cells[property.position].Price / 2) : 0));
                ui.Panel(rows, "Строка", 8, y, width - 16, 1, Hex(palette.line));
                InterfaceTheme.Restrict(ui.Label(rows, PlayerName(room, player.seat), 10, y, width * .45f - 10, 28, 14,
                    Hex(skin.TokenColor(player.seat)), FontStyle.Bold));
                ui.Label(rows, Money(assets), width * .48f, y, width * .24f, 28, 14, ink, FontStyle.Bold, TextAnchor.MiddleRight);
                ui.Label(rows, Money(player.balance), width * .73f, y, width * .24f, 28, 14, ink, FontStyle.Normal, TextAnchor.MiddleRight);
                y += 28;
            }
            rows.sizeDelta = new Vector2(width, Mathf.Max(y, height - 147));

            Text Metric(string label, string value, float x)
            {
                var metric = ui.Surface(root, label, x, 61, column, 72, Hex(palette.raised));
                ui.Label(metric, label, 4, 7, column - 8, 20, 13, muted, FontStyle.Normal, TextAnchor.MiddleCenter);
                return ui.Label(metric, value, 4, 28, column - 8, 36, 21, ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            }
        }

        private void DrawRules(RectTransform root, float width, float height, RoomSnapshot room, BoardSkin skin)
        {
            var palette = skin.Palette;
            ui.Label(root, "Правила партии", 7, 0, width - 14, 36, 22, Hex(palette.ink), FontStyle.Bold);
            var economy = room.economy;
            var limit = economy.roundLimit == 0 ? "Партия до победы" : "Лимит " + economy.roundLimit + " раундов";
            var market = room.rulesetVersion == BoardDefinition.PerimeterRuleset;
            var prison = market
                ? "Тюрьма на 10-м шаге. После освобождения фишка переходит на отдых и получает один бросок в этот ход."
                : "Зона тюрьмы и отдыха указана в карточке угловой клетки.";
            var lines = new[]
            {
                (limit, $"Стартовый баланс {Money(economy.startingCash)}. {DescribeStartIncome(room)}"),
                ("Ход", market
                    ? "Начните ход, бросьте кубики и завершите ход кнопкой после разрешения клетки. Первый дубль даёт ещё один бросок, второй отправляет в тюрьму."
                    : "Первый дубль даёт дополнительный бросок. Второй дубль подряд отправляет в тюрьму."),
                ("Шанс", market ? "Подтвердите выпавшее событие. На день рождения соперники по очереди подтверждают перевод 500к." : "На этой клетке может выпасть случайное событие."),
                ("Тюрьма", $"{prison} В свой ход можно выкупиться за {Money(economy.jailFee)} или бросить на дубль. После третьей неудачной попытки нужно оплатить выход."),
                ("Платежи и аукцион", market
                    ? "Для оплаты нужна вся сумма. После отказа от покупки другим игрокам предлагают клетку на 100к дороже. На аукционе можно заложить свою клетку, продать филиал или отказаться. Каждая принятая ставка повышает следующую на 100к."
                    : "Свободную клетку можно купить при остановке на ней."),
                ("Клетки и сделки", market
                    ? "За ход можно построить один филиал в каждой полной группе. Начинайте с компаний с меньшим уровнем. Перед обменом продайте все свои филиалы в группе."
                    : "Соберите всю группу, чтобы строить филиалы. Заложенные клетки не приносят аренду."),
                ("Долги", $"На погашение даётся {economy.debtGraceRounds} своих ходов.")
            };
            var (_, content) = TableScroll(root, "Правила", 0, 43, width, height - 43, Hex(palette.background));
            var y = 9f;
            foreach (var (title, detail) in lines)
            {
                ui.Label(content, title, 10, y, width - 20, 24, 15, Hex(palette.accent), FontStyle.Bold);
                var text = ui.Label(content, detail, 10, y + 25, width - 20, 50, 15,
                    Hex(palette.ink), FontStyle.Normal, TextAnchor.UpperLeft);
                y += 37 + text.preferredHeight;
            }
            content.sizeDelta = new Vector2(width, Mathf.Max(y, height - 43));
        }

        internal static (ScrollRect Scroll, RectTransform Content) TableScroll(PrototypeUi ui, RectTransform root,
            string title, float x, float y, float width, float height, Color color)
        {
            var viewport = ui.Panel(root, title, x, y, width, height, color);
            viewport.GetComponent<Image>().raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = ui.Box(viewport, "Прокрутка", 0, 0, width, height);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36;
            return (scroll, content);
        }

        private (ScrollRect Scroll, RectTransform Content) TableScroll(RectTransform root, string title,
            float x, float y, float width, float height, Color color) => TableScroll(ui, root, title, x, y, width, height, color);

        internal static Button TableButton(PrototypeUi ui, RectTransform root, BoardSkin skin, string title,
            float x, float y, float width, float height, Action action, bool enabled = true, bool highlight = false)
        {
            var palette = skin.Palette;
            var box = ui.Surface(root, title, x, y, width, height, Hex(highlight ? palette.accent : palette.raised));
            var caption = ui.Label(box, title, 4, 0, width - 8, height, 14, Hex(highlight ? palette.background : palette.ink),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 10;
            caption.resizeTextMaxSize = 14;
            var button = ui.Button(box, () => action?.Invoke());
            button.interactable = enabled && action != null;
            return button;
        }

        private Button TableButton(RectTransform root, BoardSkin skin, string title, float x, float y, float width, float height,
            Action action, bool enabled = true, bool highlight = false) =>
            TableButton(ui, root, skin, title, x, y, width, height, action, enabled, highlight);
    }

    internal sealed class MatchClockLabel : MonoBehaviour
    {
        private Text label;
        private long start;
        private long end;
        private bool finished;
        private long displayed = -1;

        public void Initialize(Text text, long startedAt, long finishedAt, bool isFinished)
        {
            label = text;
            start = startedAt;
            end = finishedAt;
            finished = isFinished;
            Update();
        }

        private void Update()
        {
            if (label == null) return;
            if (start == 0 || (finished && end == 0)) { label.text = "—"; enabled = false; return; }
            var elapsed = Math.Max(0, (finished ? end : DateTimeOffset.UtcNow.ToUnixTimeSeconds()) - start);
            if (elapsed == displayed) return;
            displayed = elapsed;
            var time = TimeSpan.FromSeconds(elapsed);
            label.text = $"{(long)time.TotalMinutes}:{time.Seconds:00}";
        }
    }
}
