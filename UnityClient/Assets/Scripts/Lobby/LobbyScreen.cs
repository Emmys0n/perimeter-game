using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    public sealed class LobbyScreen : MonoBehaviour
    {
        private const float HeartbeatInterval = 2;
        private const float RowHeight = 48;
        private static readonly Color Background = Hex("#101519");
        private static readonly Color Panel = Hex("#181F23");
        private static readonly Color Raised = Hex("#202A2E");
        private static readonly Color Line = Hex("#303B40");
        private static readonly Color Ink = Hex("#F3EFE4");
        private static readonly Color Muted = Hex("#A8B4B5");
        private static readonly Color Amber = Hex("#F3CB78");
        private static readonly Color Mint = Hex("#92D9BF");
        private static readonly Color Coral = Hex("#F4AC99");

        private LobbyController controller;
        private RoomController rooms;
        private RoomScreen roomScreen;
        private CosmeticProfileScreen profileScreen;
        private RectTransform directory;
        private PrototypeUi ui;
        private RectTransform canvas;
        private RectTransform pageRoot;
        private Vector2 size;
        private LobbyPage renderedPage;
        private InputField loginInput;
        private InputField passwordInput;
        private Button loginTab;
        private Button registerTab;
        private Button submit;
        private Button logout;
        private Text loginTabText;
        private Text registerTabText;
        private Text submitText;
        private Text logoutText;
        private Text passwordHint;
        private Text message;
        private Text count;
        private ScrollRect scroll;
        private RectTransform rows;
        private OnlineUserData[] renderedPlayers;
        private float nextHeartbeat;
        private bool heartbeatRunning;
        private bool joinOpen;
        private InputField roomCode;
        private Button createRoom;
        private Button showJoin;
        private Button joinRoom;
        private Text roomError;

        internal void Initialize(LobbyController lobby, RoomController roomController, IBoardCatalog boards, IBoardSkinCatalog skins,
            IPlayerCosmeticsApi cosmeticsApi, IMatchCosmeticCatalog cosmetics)
        {
            Application.runInBackground = true;
            controller = lobby;
            rooms = roomController;
            ui = new PrototypeUi();
            roomScreen = new RoomScreen(ui, rooms, boards, skins, cosmetics, command => StartCoroutine(rooms.Execute(command)));
            profileScreen = new CosmeticProfileScreen(ui, cosmeticsApi, cosmetics, boards, skins, routine => StartCoroutine(routine), Render);

            var camera = new GameObject("Lobby Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(transform, false);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            camera.cullingMask = 0;

            var root = new GameObject("Lobby Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1152, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            canvas = root.GetComponent<RectTransform>();

            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(transform, false);
            }

            controller.Changed += LobbyChanged;
            rooms.Changed += Render;
            StartCoroutine(controller.Restore());
        }

        private void OnDestroy()
        {
            if (controller != null) controller.Changed -= LobbyChanged;
            if (rooms != null) rooms.Changed -= Render;
        }

        private void LobbyChanged()
        {
            rooms.SetSession(controller.Login);
            Render();
        }

        private void Update()
        {
            if (canvas == null) return;
            if ((canvas.rect.size - size).sqrMagnitude > 0.25f) Render();

            if (controller.Page == LobbyPage.Online && !controller.Busy
                && !heartbeatRunning && Time.unscaledTime >= nextHeartbeat)
                StartCoroutine(PollOnline());
        }

        private System.Collections.IEnumerator PollOnline()
        {
            heartbeatRunning = true;
            try
            {
                yield return controller.RefreshOnline();
                yield return rooms.Refresh();
            }
            finally
            {
                nextHeartbeat = Time.unscaledTime + HeartbeatInterval;
                heartbeatRunning = false;
            }
        }

        private void Render()
        {
            var area = canvas.rect.size;
            if (area.x < 1151 || area.y < 719) return;

            if (pageRoot == null || renderedPage != controller.Page || (area - size).sqrMagnitude > 0.25f)
            {
                var keepForm = renderedPage == LobbyPage.Guest && controller.Page == LobbyPage.Guest;
                var login = keepForm ? loginInput?.text : null;
                var password = keepForm ? passwordInput?.text : null;
                if (pageRoot != null)
                {
                    pageRoot.gameObject.SetActive(false);
                    Destroy(pageRoot.gameObject);
                }

                size = area;
                renderedPage = controller.Page;
                pageRoot = ui.Panel(canvas, "Lobby", 0, 0, size.x, size.y, Background);
                DrawHeader();
                switch (renderedPage)
                {
                    case LobbyPage.Guest: DrawAuthCard(login, password); break;
                    case LobbyPage.Online: DrawDirectory(); break;
                    default:
                        ui.Label(pageRoot, "Проверяем сессию…", 0, size.y / 2 - 18, size.x, 36, 19,
                            Muted, FontStyle.Normal, TextAnchor.MiddleCenter);
                        break;
                }
            }

            var showRoom = renderedPage == LobbyPage.Online && rooms.Current != null;
            pageRoot.gameObject.SetActive(!showRoom);
            if (showRoom)
                roomScreen.Render(canvas, size);
            else
                roomScreen.Hide();

            if (profileScreen.Visible && (showRoom || renderedPage != LobbyPage.Online)) profileScreen.Close();
            if (renderedPage == LobbyPage.Guest) UpdateForm();
            if (renderedPage == LobbyPage.Online)
            {
                directory.gameObject.SetActive(!profileScreen.Visible);
                if (profileScreen.Visible) profileScreen.Render(pageRoot, size);
                UpdateDirectory();
            }
        }

        private void DrawHeader()
        {
            var header = ui.Panel(pageRoot, "Header", 0, 0, size.x, 68, Panel);
            ui.Panel(header, "Divider", 0, 67, size.x, 1, Line);
            var mark = ui.Panel(header, "Logo", 26, 17, 34, 34, Amber);
            ui.Panel(mark, "Inset", 6, 6, 22, 22, Panel);
            ui.Panel(mark, "Center", 13, 13, 8, 8, Amber);
            ui.Label(header, "ПЕРИМЕТР", 72, 15, 210, 24, 22, Ink, FontStyle.Bold);
            ui.Label(header, "Экономическая настольная игра", 73, 40, 250, 15, 12, Muted);
            if (renderedPage != LobbyPage.Online) return;

            ui.Label(header, controller.Login, size.x - 554, 16, 266, 36, 16, Ink, FontStyle.Bold, TextAnchor.MiddleRight);
            var account = ui.Panel(header, "Кабинет", size.x - 272, 16, 132, 36, Raised);
            ui.Label(account, "Кабинет", 0, 0, 132, 36, 14, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(account, () => profileScreen.Open(controller.Login));
            var exit = ui.Panel(header, "Выйти", size.x - 124, 16, 98, 36, Raised);
            logoutText = ui.Label(exit, "Выйти", 0, 0, 98, 36, 14, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            logout = ui.Button(exit, () => StartCoroutine(controller.Logout()));
        }

        private void DrawAuthCard(string previousLogin, string previousPassword)
        {
            const float cardWidth = 432;
            const float cardHeight = 416;
            var card = ui.Panel(pageRoot, "Account form", (size.x - cardWidth) / 2, (size.y - cardHeight) / 2 + 20,
                cardWidth, cardHeight, Panel);
            ui.Panel(card, "Accent", 0, 0, cardWidth, 3, Amber);
            ui.Label(card, "Аккаунт", 24, 18, 384, 44, 31, Ink, FontStyle.Bold);

            loginTab = DrawModeTab(card, AccountMode.Login, "Вход", 24, out loginTabText);
            registerTab = DrawModeTab(card, AccountMode.Register, "Регистрация", 220, out registerTabText);
            ui.Label(card, "Логин", 24, 128, 220, 24, 15, Ink, FontStyle.Bold);
            ui.Label(card, "Пароль", 24, 215, 220, 24, 15, Ink, FontStyle.Bold);
            passwordHint = ui.Label(card, "", 218, 215, 190, 24, 13, Muted, FontStyle.Normal, TextAnchor.MiddleRight);
            loginInput = DrawInput(card, "Логин", 156, false, previousLogin);
            passwordInput = DrawInput(card, "Пароль", 243, true, previousPassword);
            loginInput.onEndEdit.AddListener(SubmitOnEnter);
            passwordInput.onEndEdit.AddListener(SubmitOnEnter);
            message = ui.Label(card, "", 24, 299, 384, 28, 14, Coral);

            var action = ui.Panel(card, "Submit", 24, 341, 384, 48, Amber);
            submitText = ui.Label(action, "", 0, 0, 384, 48, 17, Background, FontStyle.Bold, TextAnchor.MiddleCenter);
            submit = ui.Button(action, Submit);
        }

        private Button DrawModeTab(RectTransform card, AccountMode mode, string title, float x, out Text label)
        {
            var tab = ui.Panel(card, title, x, 77, 188, 38, Raised);
            label = ui.Label(tab, title, 0, 0, 188, 38, 15, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            return ui.Button(tab, () => controller.SelectMode(mode));
        }

        private InputField DrawInput(RectTransform card, string name, float y, bool password, string initial)
            => ui.Field(card, name, 24, y, 384, 46, Raised, Ink, password ? 128 : 24, password, initial);

        private void SubmitOnEnter(string value)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Submit();
        }

        private void Submit() => StartCoroutine(controller.Authenticate(loginInput.text, passwordInput.text));

        private void UpdateForm()
        {
            var registration = controller.Mode == AccountMode.Register;
            loginTab.GetComponent<Image>().color = registration ? Raised : Amber;
            registerTab.GetComponent<Image>().color = registration ? Amber : Raised;
            loginTabText.color = registration ? Ink : Background;
            registerTabText.color = registration ? Background : Ink;
            passwordHint.text = registration ? "8–128 символов" : "";
            loginTab.interactable = registerTab.interactable = !controller.Busy;
            loginInput.interactable = passwordInput.interactable = submit.interactable = !controller.Busy;
            submitText.text = controller.Busy
                ? (registration ? "Создаём аккаунт…" : "Входим…")
                : (registration ? "Создать аккаунт" : "Войти");
            message.text = ErrorMessage(controller.Error);
        }

        private void DrawDirectory()
        {
            const float panelWidth = 866;
            var height = Mathf.Min(556, size.y - 138);
            var panel = ui.Panel(pageRoot, "Online directory", (size.x - panelWidth) / 2, 106, panelWidth, height, Panel);
            directory = panel;
            ui.Label(panel, "Игроки онлайн", 24, 16, 530, 46, 31, Ink, FontStyle.Bold);
            count = ui.Label(panel, "", 629, 22, 212, 32, 17, Mint, FontStyle.Bold, TextAnchor.MiddleRight);
            DrawRoomActions(panel);
            message = ui.Label(panel, "", 24, 140, panelWidth - 48, 24, 14, Muted);
            var headings = ui.Panel(panel, "Columns", 24, 172, panelWidth - 48, 38, Raised);
            ui.Label(headings, "Логин", 14, 0, 400, 38, 14, Muted, FontStyle.Bold);
            ui.Label(headings, "Статус", 550, 0, 235, 38, 14, Muted, FontStyle.Bold);

            var listHeight = height - 232;
            var viewport = ui.Panel(panel, "Online players", 24, 210, panelWidth - 48, listHeight, Panel);
            viewport.GetComponent<Image>().raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            rows = ui.Box(viewport, "Players", 0, 0, panelWidth - 48, listHeight);
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = rows;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 34;
            renderedPlayers = null;
        }

        private void DrawRoomActions(RectTransform panel)
        {
            var create = ui.Panel(panel, "Создать комнату", 24, 76, 172, 42, Amber);
            ui.Label(create, "Создать комнату", 0, 0, 172, 42, 15, Background, FontStyle.Bold, TextAnchor.MiddleCenter);
            createRoom = ui.Button(create, () => StartCoroutine(rooms.Execute(new RoomCommand(RoomAction.Create))));

            var join = ui.Panel(panel, "Войти по коду", 204, 76, 151, 42, Raised);
            ui.Label(join, "Войти по коду", 0, 0, 151, 42, 15, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            showJoin = ui.Button(join, () =>
            {
                joinOpen = !joinOpen;
                rooms.ClearError();
                UpdateRoomActions();
                if (joinOpen) roomCode.ActivateInputField();
            });

            roomCode = ui.Field(panel, "Код комнаты", 369, 76, 182, 42, Raised, Ink, 8, placeholder: "Код комнаты");
            roomCode.onEndEdit.AddListener(_ =>
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) JoinRoom();
            });
            var submitCode = ui.Panel(panel, "Войти в комнату", 559, 76, 96, 42, Amber);
            ui.Label(submitCode, "Войти", 0, 0, 96, 42, 15, Background, FontStyle.Bold, TextAnchor.MiddleCenter);
            joinRoom = ui.Button(submitCode, JoinRoom);
            roomError = ui.Label(panel, "", 24, 118, 818, 22, 14, Coral);
        }

        private void JoinRoom() => StartCoroutine(rooms.Execute(new RoomCommand(RoomAction.Join, roomCode.text)));

        private void UpdateRoomActions()
        {
            var enabled = rooms.Loaded && !rooms.Busy && !controller.Busy;
            createRoom.interactable = showJoin.interactable = joinRoom.interactable = roomCode.interactable = enabled;
            roomCode.gameObject.SetActive(joinOpen);
            joinRoom.gameObject.SetActive(joinOpen);
            roomError.rectTransform.anchoredPosition = new Vector2(joinOpen ? 369 : 24, -118);
            roomError.rectTransform.sizeDelta = new Vector2(joinOpen ? 473 : 818, 22);
            roomError.text = rooms.Busy ? "Подключаемся к комнате…"
                : rooms.Disconnected ? RoomScreen.Message("connection") : RoomScreen.Message(rooms.Error);
            roomError.color = rooms.Busy ? Muted : Coral;
        }

        private void UpdateDirectory()
        {
            UpdateRoomActions();
            logout.interactable = !controller.Busy;
            logoutText.text = controller.Busy ? "Выходим…" : "Выйти";
            var snapshot = controller.Online;
            count.text = snapshot == null ? "" : $"{snapshot.count} онлайн";
            message.text = controller.Error != null ? ErrorMessage(controller.Error)
                : snapshot == null ? "Загружаем список игроков…" : "";
            message.color = controller.Error == null ? Muted : Coral;

            var players = snapshot?.players ?? Array.Empty<OnlineUserData>();
            if (renderedPlayers != null && renderedPlayers.Length == players.Length
                && renderedPlayers.Zip(players, (a, b) => a.login == b.login && a.status == b.status).All(same => same))
                return;

            renderedPlayers = players;
            var scrollY = rows.anchoredPosition.y;
            foreach (Transform oldRow in rows)
            {
                oldRow.gameObject.SetActive(false);
                Destroy(oldRow.gameObject);
            }

            var listWidth = scroll.viewport.rect.width;
            var listHeight = scroll.viewport.rect.height;
            var contentHeight = Mathf.Max(listHeight, players.Length * RowHeight);
            rows.sizeDelta = new Vector2(listWidth, contentHeight);
            rows.anchoredPosition = new Vector2(0, Mathf.Clamp(scrollY, 0, contentHeight - listHeight));
            for (var index = 0; index < players.Length; index++)
            {
                var player = players[index];
                var row = ui.Panel(rows, player.login, 0, index * RowHeight, listWidth, RowHeight, index % 2 == 0 ? Panel : Raised);
                ui.Panel(row, "Divider", 0, RowHeight - 1, listWidth, 1, Line);
                ui.Label(row, player.login, 14, 0, 490, RowHeight, 16, Ink, FontStyle.Bold);
                ui.Panel(row, "Online", 550, 20, 8, 8, Mint);
                ui.Label(row, Activity(player.status), 567, 0, 218, RowHeight, 15, Muted);
            }
        }

        private static string Activity(string status) => status switch
        {
            "lobby" => "На главном экране",
            "room" => "В комнате",
            "game" => "В партии",
            _ => "Онлайн"
        };

        private static string ErrorMessage(string code) => code switch
        {
            null => "",
            "invalid_login" => "Введите от 3 до 24 букв, цифр, дефисов или подчёркиваний.",
            "invalid_password" => "Пароль должен содержать 8–128 символов.",
            "login_taken" => "Этот логин уже занят.",
            "invalid_credentials" => "Неверный логин или пароль.",
            "too_many_attempts" => "Слишком много попыток. Попробуйте через минуту.",
            "session_ended" => "Сессия завершилась. Войдите снова.",
            "presence_offline" => "Связь прервалась. Переподключаемся…",
            _ => "Сервер недоступен. Попробуйте ещё раз."
        };
    }
}
