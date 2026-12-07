using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;
using static Perimeter.InterfaceTheme;

namespace Perimeter
{
    public sealed class LobbyScreen : MonoBehaviour
    {
        private const float HeartbeatInterval = 2;
        private const float RowHeight = 54;
        private Sprite nightDistrict;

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
        private Text authHeading;
        private Text message;
        private Text count;
        private ScrollRect scroll;
        private RectTransform rows;
        private OnlineUserData[] renderedPlayers;
        private float nextHeartbeat;
        private bool heartbeatRunning;
        private string joinDraft = "";
        private InputField roomCode;
        private Button createRoom;
        private Text createRoomText;
        private Button joinRoom;
        private Text roomError;
        private RoomSnapshot lastRoom;
        private bool matchOpen;
        private bool resumingMatch;

        internal void Initialize(LobbyController lobby, RoomController roomController, IBoardCatalog boards, IBoardSkinCatalog skins,
            IPlayerCosmeticsApi cosmeticsApi, IMatchCosmeticCatalog cosmetics)
        {
            Application.runInBackground = true;
            controller = lobby;
            rooms = roomController;
            ui = new PrototypeUi();
            nightDistrict = Illustration("NightDistrict");
            roomScreen = new RoomScreen(ui, rooms, boards, skins, cosmetics, command => StartCoroutine(rooms.Execute(command)), ReturnToLobby);
            var boxAudio = gameObject.AddComponent<AudioSource>();
            boxAudio.playOnAwake = false;
            profileScreen = new CosmeticProfileScreen(ui, cosmeticsApi, cosmetics, boards, skins, boxAudio,
                routine => StartCoroutine(routine), Render);

            var camera = new GameObject("Lobby Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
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
            if (controller.Page != LobbyPage.Online) joinDraft = "";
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

            var room = rooms.Current;
            if (room == null || room.code != lastRoom?.code || rooms.Disconnected) matchOpen = false;
            if (room is { started: true } && lastRoom is { started: false } && room.code == lastRoom.code)
                matchOpen = true;
            lastRoom = room;
            var showRoom = renderedPage == LobbyPage.Online && room != null && (!room.started || matchOpen);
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
            var header = ui.Panel(pageRoot, "Шапка лобби", 0, 0, size.x, 72, Recess);
            ui.Panel(header, "Разделитель", 0, 71, size.x, 1, Line);
            Brand(ui, header, 32, 18);
            if (renderedPage != LobbyPage.Online) return;

            var login = ui.Label(header, controller.Login, size.x - 548, 17, 258, 38, 16, Ink, FontStyle.Bold, TextAnchor.MiddleRight);
            Restrict(login);
            var account = ui.Surface(header, "Кабинет", size.x - 274, 17, 128, 38, Raised);
            ui.Label(account, "Кабинет", 0, 0, 128, 38, 15, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(account, () => profileScreen.Open(controller.Login));
            var exit = ui.Surface(header, "Выйти", size.x - 134, 17, 102, 38, Raised);
            logoutText = ui.Label(exit, "Выйти", 0, 0, 102, 38, 15, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            logout = ui.Button(exit, () => StartCoroutine(controller.Logout()));
        }

        private void DrawAuthCard(string previousLogin, string previousPassword)
        {
            const float cardWidth = 414;
            const float cardHeight = 450;
            const float artX = 32;
            const float artY = 96;
            var artHeight = size.y - artY - 30;
            var artWidth = size.x - cardWidth - 96;
            var art = ui.Surface(pageRoot, "Городской квартал", artX, artY, artWidth, artHeight, Line);
            Cover(ui, art, nightDistrict, 2, 2, artWidth - 4, artHeight - 4, Color.white, .27f);

            var card = ui.Surface(pageRoot, "Форма входа", artX + artWidth + 32,
                artY + (artHeight - cardHeight) / 2, cardWidth, cardHeight, Panel);
            authHeading = ui.Label(card, "", 28, 20, 358, 56, 37, Ink, FontStyle.Bold);
            loginTab = DrawModeTab(card, AccountMode.Login, "Вход", 28, out loginTabText);
            registerTab = DrawModeTab(card, AccountMode.Register, "Регистрация", 210, out registerTabText);
            ui.Label(card, "Логин", 28, 137, 218, 25, 15, Muted, FontStyle.Bold);
            ui.Label(card, "Пароль", 28, 227, 218, 25, 15, Muted, FontStyle.Bold);
            passwordHint = ui.Label(card, "", 192, 227, 194, 25, 13, Muted, FontStyle.Normal, TextAnchor.MiddleRight);
            loginInput = DrawInput(card, "Логин", 166, false, previousLogin);
            passwordInput = DrawInput(card, "Пароль", 256, true, previousPassword);
            loginInput.onEndEdit.AddListener(SubmitOnEnter);
            passwordInput.onEndEdit.AddListener(SubmitOnEnter);
            message = ui.Label(card, "", 28, 310, 358, 36, 14, Coral);

            var action = ui.Surface(card, "Подтвердить", 28, 361, 358, 54, Amber);
            submitText = ui.Label(action, "", 0, 0, 358, 54, 18, Background, FontStyle.Bold, TextAnchor.MiddleCenter);
            submit = ui.Button(action, Submit);
        }

        private Button DrawModeTab(RectTransform card, AccountMode mode, string title, float x, out Text label)
        {
            var tab = ui.Surface(card, title, x, 83, 176, 40, Raised);
            label = ui.Label(tab, title, 0, 0, 176, 40, 15, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            return ui.Button(tab, () => controller.SelectMode(mode));
        }

        private InputField DrawInput(RectTransform card, string name, float y, bool password, string initial)
        {
            var field = ui.Field(card, name, 28, y, 358, 48, Recess, Ink, password ? 128 : 24, password, initial);
            StyleSurface(field.GetComponent<Image>());
            return field;
        }

        private void SubmitOnEnter(string value)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Submit();
        }

        private void Submit() => StartCoroutine(controller.Authenticate(loginInput.text, passwordInput.text));

        private void UpdateForm()
        {
            var registration = controller.Mode == AccountMode.Register;
            authHeading.text = registration ? "Создать аккаунт" : "Войти в игру";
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
            const float margin = 32;
            const float top = 96;
            const float gap = 24;
            var width = size.x - 2 * margin;
            var height = size.y - top - 30;
            var playWidth = Mathf.Clamp(width * .39f, 390, 500);
            var listWidth = width - playWidth - gap;
            directory = ui.Box(pageRoot, "Лобби", margin, top, width, height);
            DrawRoomActions(directory, playWidth, height);

            var panel = ui.Surface(directory, "Игроки онлайн", playWidth + gap, 0, listWidth, height, Panel);
            ui.Label(panel, "Игроки онлайн", 24, 19, listWidth - 180, 44, 31, Ink, FontStyle.Bold);
            var online = ui.Surface(panel, "Счётчик онлайна", listWidth - 143, 23, 119, 34, Raised);
            count = ui.Label(online, "", 0, 0, 119, 34, 15, Mint, FontStyle.Bold, TextAnchor.MiddleCenter);
            message = ui.Label(panel, "", 24, 64, listWidth - 48, 28, 14, Muted);
            ui.Panel(panel, "Разделитель", 24, 93, listWidth - 48, 1, Line);

            var listHeight = height - 130;
            var viewport = ui.Panel(panel, "Список игроков", 24, 105, listWidth - 48, listHeight, Panel);
            viewport.GetComponent<Image>().raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            rows = ui.Box(viewport, "Players", 0, 0, listWidth - 48, listHeight);
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = rows;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 34;
            renderedPlayers = null;
        }

        private void DrawRoomActions(RectTransform parent, float width, float height)
        {
            const float inset = 22;
            const float controlsHeight = 218;
            var panel = ui.Surface(parent, "Комнаты", 0, 0, width, height, Panel);
            var artHeight = height - controlsHeight;
            Cover(ui, panel, nightDistrict, 2, 2, width - 4, artHeight, Color.white, .12f);
            ui.Label(panel, "Комнаты", inset, artHeight + 15, width - 2 * inset, 40, 29, Ink, FontStyle.Bold);

            var actionWidth = width - 2 * inset;
            var create = ui.Surface(panel, "Создать комнату", inset, artHeight + 62, actionWidth, 48, Amber);
            createRoomText = ui.Label(create, "Создать комнату", 0, 0, actionWidth, 48, 17, Background, FontStyle.Bold, TextAnchor.MiddleCenter);
            createRoom = ui.Button(create, () =>
            {
                if (rooms.Current is { started: true }) StartCoroutine(ResumeMatch());
                else StartCoroutine(rooms.Execute(new RoomCommand(RoomAction.Create)));
            });

            const float joinWidth = 102;
            const float joinGap = 8;
            var codeWidth = actionWidth - joinWidth - joinGap;
            roomCode = ui.Field(panel, "Код комнаты", inset, artHeight + 123, codeWidth, 43, Recess, Ink, 8,
                initial: joinDraft, placeholder: "Код комнаты");
            StyleSurface(roomCode.GetComponent<Image>());
            roomCode.onValueChanged.AddListener(value =>
            {
                joinDraft = value;
                UpdateRoomActions();
            });
            roomCode.onEndEdit.AddListener(_ =>
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) JoinRoom();
            });
            var submitCode = ui.Surface(panel, "Войти в комнату", width - inset - joinWidth, artHeight + 123,
                joinWidth, 43, Raised);
            ui.Label(submitCode, "Войти", 0, 0, joinWidth, 43, 15, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            joinRoom = ui.Button(submitCode, JoinRoom);
            roomError = ui.Label(panel, "", inset, artHeight + 171, actionWidth, 37, 14, Coral);
            Restrict(roomError);
        }

        private void JoinRoom()
        {
            if (joinRoom.interactable)
                StartCoroutine(rooms.Execute(new RoomCommand(RoomAction.Join, roomCode.text)));
        }

        private void UpdateRoomActions()
        {
            var enabled = rooms.Loaded && !rooms.Busy && !controller.Busy;
            var hasMatch = rooms.Current is { started: true };
            createRoomText.text = hasMatch ? "Переподключиться" : "Создать комнату";
            createRoom.interactable = enabled && !resumingMatch;
            roomCode.interactable = enabled && !hasMatch;
            joinRoom.interactable = roomCode.interactable && roomCode.text.Trim().Length == 8;
            roomError.text = rooms.Busy || resumingMatch ? "Подключаемся к комнате…"
                : rooms.Disconnected ? RoomScreen.Message("connection") : RoomScreen.Message(rooms.Error);
            roomError.color = rooms.Busy ? Muted : Coral;
        }

        private void ReturnToLobby()
        {
            matchOpen = false;
            Render();
        }

        private System.Collections.IEnumerator ResumeMatch()
        {
            if (resumingMatch) yield break;
            resumingMatch = true;
            UpdateRoomActions();
            yield return rooms.Refresh();
            resumingMatch = false;
            matchOpen = !rooms.Disconnected && rooms.Current is { started: true };
            Render();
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
                var own = player.login == controller.Login;
                var row = ui.Surface(rows, player.login, 0, index * RowHeight, listWidth, RowHeight - 6,
                    own ? Raised : Recess);
                var avatar = ui.Surface(row, "Игрок", 9, 7, 34, 34, own ? Amber : Line);
                ui.Label(avatar, player.login.Substring(0, 1).ToUpperInvariant(), 0, 0, 34, 34, 17,
                    own ? Background : Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
                Restrict(ui.Label(row, player.login, 55, 0, listWidth - 218, 48, 16, Ink, FontStyle.Bold));
                var status = ui.Surface(row, "Статус", listWidth - 152, 10, 142, 28, Panel);
                ui.Surface(status, "В сети", 8, 10, 8, 8, player.status == "game" ? Amber : Mint);
                ui.Label(status, Activity(player.status), 23, 0, 114, 28, 13, Muted);
            }
        }

        private static string Activity(string status) => status switch
        {
            "lobby" => "В лобби",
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
