using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    public sealed class PrototypeScreen : MonoBehaviour
    {
        private const float BoardSize = 622;
        private const float HeaderHeight = 68;
        private const float ContentTop = 82;
        private const float BoardLeft = 254;
        private const int InitialCell = 1;
        private Color Background => Hex(skin.Palette.background);
        private Color Panel => Hex(skin.Palette.panel);
        private Color Raised => Hex(skin.Palette.raised);
        private Color Line => Hex(skin.Palette.line);
        private Color Text => Hex(skin.Palette.ink);
        private Color Muted => Hex(skin.Palette.muted);
        private Color Amber => Hex(skin.Palette.accent);
        private Color Mint => Hex(skin.Palette.positive);

        private PrototypeUi ui;
        private Camera backgroundCamera;
        private IBoardSkinCatalog skins;
        private BoardSkin skin;
        private int skinIndex;
        private RectTransform canvas;
        private RectTransform screen;
        private RectTransform details;
        private Text probeStatus;
        private IConnectionProbe probe;
        private DemoMatch compact;
        private DemoMatch large;
        private DemoMatch match;
        private Image[] tileEdges;
        private int selectedCell = InitialCell;
        private float width;
        private ConnectionProbeStatus networkStatus;

        internal void Initialize(IBoardCatalog boards, IBoardSkinCatalog boardSkins, IConnectionProbe connectionProbe)
        {
            ui = new PrototypeUi();
            skins = boardSkins;
            skin = skins.Get(BoardSkin.DefaultId);
            compact = new DemoMatch(boards.Load(BoardLayout.Compact), BoardLayout.Compact);
            large = new DemoMatch(boards.Load(BoardLayout.Large), BoardLayout.Large);
            match = compact;

            backgroundCamera = new GameObject("Background Camera", typeof(Camera)).GetComponent<Camera>();
            backgroundCamera.transform.SetParent(transform, false);
            backgroundCamera.clearFlags = CameraClearFlags.SolidColor;
            backgroundCamera.backgroundColor = Background;
            backgroundCamera.cullingMask = 0;

            var root = new GameObject("Interface", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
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

            probe = connectionProbe;
            probe.StatusChanged += ShowProbeStatus;
        }

        private void OnDestroy()
        {
            if (probe != null)
                probe.StatusChanged -= ShowProbeStatus;
        }

        private void Update()
        {
            if (canvas == null) return;

            var canvasWidth = canvas.rect.width;
            if (canvasWidth < 1151 || Mathf.Abs(canvasWidth - width) < 0.5f)
                return;

            width = canvasWidth;
            Rebuild();
        }

        private void Rebuild()
        {
            Remove(screen);
            screen = ui.Panel(canvas, "Match Screen", 0, 0, width, 720, Background);
            DrawHeader();
            DrawPlayers();
            DrawBoard();
            details = null;
            DrawDetails();
        }

        private void DrawHeader()
        {
            var header = ui.Panel(screen, "Header", 0, 0, width, HeaderHeight, Panel);
            ui.Panel(header, "Divider", 0, HeaderHeight - 1, width, 1, Line);
            var logo = ui.Panel(header, "Logo", 18, 16, 34, 34, Amber);
            ui.Panel(logo, "Inset", 6, 6, 22, 22, Panel);
            ui.Panel(logo, "Center", 13, 13, 8, 8, Amber);
            ui.Label(header, "ПЕРИМЕТР", 63, 14, 174, 24, 22, Text, FontStyle.Bold);
            ui.Label(header, skin.Name, 64, 39, 174, 15, 12, Muted);

            DrawTab(header, compact, 268);
            DrawTab(header, large, 416);
            if (skins.Ids.Count > 1)
            {
                var changeSkin = ui.Panel(header, "Сменить скин", 568, 16, 154, 34, Raised);
                ui.Label(changeSkin, "Сменить скин", 0, 0, 154, 34, 13, Text, FontStyle.Bold, TextAnchor.MiddleCenter);
                ui.Button(changeSkin, () =>
                {
                    skinIndex = (skinIndex + 1) % skins.Ids.Count;
                    skin = skins.Get(skins.Ids[skinIndex]);
                    backgroundCamera.backgroundColor = Background;
                    Rebuild();
                });
            }

            probeStatus = ui.Label(header, "", width - 388, 16, 228, 34, 13, Muted,
                FontStyle.Normal, TextAnchor.MiddleRight);
            ShowProbeStatus(networkStatus);
            var button = ui.Panel(header, "Проверить связь", width - 146, 16, 128, 34, Raised);
            ui.Label(button, "Проверить связь", 0, 0, 128, 34, 13, Mint, FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(button, probe.Send);
        }

        private void DrawTab(RectTransform header, DemoMatch target, float x)
        {
            var active = match == target;
            var label = $"{(target.Large ? "Большое" : "Компактное")}  /  {target.Board.Cells.Count}";
            var tab = ui.Panel(header, label, x, 16, 140, 34, active ? Amber : Raised);
            ui.Label(tab, label, 0, 0, 140, 34, 13, active ? Background : Text, FontStyle.Bold, TextAnchor.MiddleCenter);
            ui.Button(tab, () =>
            {
                if (match == target) return;
                match = target;
                selectedCell = InitialCell;
                Rebuild();
            });
        }

        private void ShowProbeStatus(ConnectionProbeStatus status)
        {
            networkStatus = status;
            if (probeStatus == null) return;

            probeStatus.text = status.State switch
            {
                ConnectionProbeState.Pending => "Ожидаем ответ сервера…",
                ConnectionProbeState.Connected when status.ServerTime is { } time =>
                    $"Ответ сервера получен · {time.UtcDateTime:HH:mm:ss} UTC",
                ConnectionProbeState.Connected => "Ответ сервера получен",
                ConnectionProbeState.Unavailable => "Сетевой тест доступен в Web-сборке.",
                ConnectionProbeState.Timeout => "Сервер не ответил за 5 секунд.",
                ConnectionProbeState.InvalidReply => "Сервер вернул неожиданный ответ.",
                ConnectionProbeState.Disconnected => "Соединение с сервером прервано.",
                _ => "Ожидает проверки"
            };
            probeStatus.color = status.State == ConnectionProbeState.Connected ? Mint : Muted;
        }

        private void DrawPlayers()
        {
            const float sideWidth = 218;
            var panel = ui.Panel(screen, "Players", 18, ContentTop, sideWidth, BoardSize, Panel);
            ui.Label(panel, "Участники", 14, 12, 145, 26, 20, Text, FontStyle.Bold);
            ui.Label(panel, match.Players.Count.ToString(), 167, 13, 36, 24, 16, Mint,
                FontStyle.Bold, TextAnchor.MiddleRight);
            ui.Label(panel, match.Large ? "5 команд по 2" : "Каждый сам за себя", 14, 40, 190, 18, 13, Muted);
            ui.Panel(panel, "Divider", 14, 70, sideWidth - 28, 1, Line);

            var y = 84f;
            foreach (var player in match.Players)
            {
                if (match.Large && player.Number % 2 == 1)
                {
                    ui.Label(panel, player.Team, 14, y, 190, 17, 12, Muted, FontStyle.Bold);
                    y += 20;
                }

                var rowHeight = match.Large ? 30 : 70;
                var current = player == match.CurrentPlayer;
                var row = ui.Panel(panel, player.Name, 14, y, sideWidth - 28, rowHeight, current ? Hex(skin.Palette.turn) : Raised);
                if (current) ui.Panel(row, "Turn marker", 0, 0, 3, rowHeight, Amber);
                DrawToken(row, player, 11, match.Large ? 6 : 12, match.Large ? 18 : 24);
                ui.Label(row, player.Name, match.Large ? 37 : 45, match.Large ? 0 : 9, 76,
                    match.Large ? 30 : 26, match.Large ? 13 : 17, Text, FontStyle.Bold);
                ui.Label(row, Credits(player.Balance), 104, match.Large ? 0 : 9, 74,
                    match.Large ? 30 : 26, match.Large ? 12 : 15, Text, FontStyle.Bold, TextAnchor.MiddleRight);

                if (!match.Large)
                    ui.Label(row, current ? "Сейчас ходит" : "Ожидает хода", 45, 38, 134, 19, 12, current ? Amber : Muted);

                y += rowHeight + (match.Large ? (player.Number % 2 == 0 ? 12 : 3) : 10);
            }
        }

        private void DrawBoard()
        {
            var board = ui.Panel(screen, "Board", BoardLeft, ContentTop, BoardSize, BoardSize, Line);
            var step = BoardSize / match.Board.SideLength;
            var inset = step + 2;
            var centerSize = BoardSize - 2 * inset;
            DrawCenter(board, inset, centerSize);
            tileEdges = new Image[match.Board.Cells.Count];

            for (var index = 0; index < match.Board.Cells.Count; index++)
            {
                var position = match.Board.GridPosition(index);
                var edge = ui.Panel(board, $"Cell {index + 1}", 1 + position.X * step, 1 + position.Y * step,
                    step - 2, step - 2, index == selectedCell ? Amber : Line);
                tileEdges[index] = edge.GetComponent<Image>();
                DrawCell(edge, index, step - 4);
                var capturedIndex = index;
                ui.Button(edge, () => SelectCell(capturedIndex));
            }
        }

        private void DrawCell(RectTransform edge, int index, float size)
        {
            var cell = match.Board.Cells[index];
            var owner = match.Owner(index);
            var occupants = new List<DemoPlayer>();
            foreach (var player in match.Players)
                if (player.Position == index) occupants.Add(player);

            var crowded = match.Large && occupants.Count > 4;
            var accent = Hex(skin.GroupColor(cell.GroupId));
            var tile = ui.Panel(edge, skin.CellName(cell), 1, 1, size, size, cell.IsProperty ? Raised : Hex(skin.Palette.special));

            ui.Panel(tile, "Group color", 0, 0, size, match.Large ? 3 : 5, accent);
            if (owner != null)
                ui.Panel(tile, "Owner color", size - 8, match.Large ? 5 : 7, 5, 5, PlayerColor(owner));

            var labelY = match.Large ? 7 : 12;
            var priceY = crowded ? 16 : match.Large ? 20 : 29;
            ui.Label(tile, skin.CellLabel(cell), 1, labelY, size - 2, crowded ? 10 : 13, match.Large ? 9 : 11,
                Text, FontStyle.Bold, TextAnchor.MiddleCenter);
            if (cell.IsProperty)
                ui.Label(tile, Credits(owner == null ? cell.Price : cell.Rent), 1, priceY, size - 2,
                    crowded ? 11 : 12, match.Large ? 10 : 12, owner == null ? Mint : Amber, FontStyle.Bold, TextAnchor.MiddleCenter);

            if (occupants.Count == 0) return;

            var tokenSize = crowded ? 7f : match.Large ? 9f : 13f;
            var columns = Mathf.FloorToInt(size / (tokenSize + 1));
            var rows = Mathf.CeilToInt((float)occupants.Count / columns);
            for (var i = 0; i < occupants.Count; i++)
            {
                var row = i / columns;
                var tokensInRow = Mathf.Min(columns, occupants.Count - row * columns);
                var rowWidth = tokensInRow * (tokenSize + 1) - 1;
                DrawToken(tile, occupants[i], (size - rowWidth) / 2 + (i % columns) * (tokenSize + 1),
                    size - 2 - (rows - row) * (tokenSize + 1), tokenSize);
            }
        }

        private void DrawCenter(RectTransform board, float inset, float size)
        {
            var center = ui.Panel(board, "Play area", inset, inset, size, size, Hex(skin.Palette.center));
            ui.Label(center, "ХОД 07", 22, 20, size - 44, 19, 13, Amber, FontStyle.Bold);
            ui.Label(center, $"Ходит {match.CurrentPlayer.Name}", 22, 42, size - 44, 37, 29, Text, FontStyle.Bold);
            ui.Panel(center, "Divider", 22, 93, size - 44, 1, Line);

            var columnWidth = (size - 57) / 2;
            DrawFeed(center, "Журнал", 22, columnWidth, size - 171, new[]
            {
                "Марк бросил 3 и 4", $"Лена купила «{skin.CellLabel(match.Board.Cells[1])}»", "Никита заплатил 24 кр. аренды"
            });
            DrawFeed(center, "Чат", 35 + columnWidth, columnWidth, size - 171, new[]
            {
                "Лена: Всем удачи!", "Марк: Какую клетку займёте?"
            });

            var actionWidth = (size - 60) / 3;
            var actions = new[] { "Бросить кубики", "Купить", "Завершить ход" };
            for (var i = 0; i < actions.Length; i++)
            {
                var item = ui.Panel(center, actions[i], 22 + i * (actionWidth + 8), size - 57, actionWidth, 34, Panel);
                ui.Label(item, actions[i], 0, 0, actionWidth, 34, 12, Muted, FontStyle.Normal, TextAnchor.MiddleCenter);
            }
        }

        private void DrawFeed(RectTransform center, string title, float x, float width, float height, string[] entries)
        {
            var feed = ui.Panel(center, title, x, 108, width, height, Panel);
            ui.Label(feed, title, 12, 7, width - 24, 26, 17, Text, FontStyle.Bold);
            ui.Panel(feed, "Divider", 12, 39, width - 24, 1, Line);
            for (var i = 0; i < entries.Length; i++)
                ui.Label(feed, entries[i], 12, 49 + i * 40, width - 24, 33, 13, Muted, FontStyle.Normal, TextAnchor.UpperLeft);
        }

        private void DrawDetails()
        {
            Remove(details);
            var x = BoardLeft + BoardSize + 18;
            var panelWidth = width - x - 18;
            var cell = match.Board.Cells[selectedCell];
            var owner = match.Owner(selectedCell);
            details = ui.Panel(screen, "Cell details", x, ContentTop, panelWidth, BoardSize, Panel);
            ui.Label(details, $"Клетка {selectedCell + 1} из {match.Board.Cells.Count}", 14, 14, panelWidth - 28,
                22, 13, Muted);
            ui.Panel(details, "Group color", 14, 45, panelWidth - 28, 3, Hex(skin.GroupColor(cell.GroupId)));
            ui.Label(details, skin.CellName(cell), 14, 62, panelWidth - 28, 67, 26, Text, FontStyle.Bold, TextAnchor.UpperLeft);

            if (cell.IsProperty)
            {
                DrawField("Группа", skin.GroupName(cell.GroupId), 137, Text);
                DrawField("Владелец", owner?.Name ?? "Свободна", 204, owner == null ? Mint : PlayerColor(owner));
                DrawField("Цена покупки", Credits(cell.Price), 271, Mint);
                DrawField(owner == null ? "Базовая аренда" : "Текущая аренда", Credits(cell.Rent), 338, Amber);
                DrawField("Улучшения", "Нет", 405, Text);
            }
            else
            {
                DrawField("Тип клетки", skin.EffectName(cell.EffectId), 137, Amber);
                ui.Label(details, skin.CellDescription(cell), 14, 205, panelWidth - 28, 150, 16, Text,
                    FontStyle.Normal, TextAnchor.UpperLeft);
            }

            ui.Panel(details, "Legend divider", 14, BoardSize - 76, panelWidth - 28, 1, Line);
            ui.Panel(details, "Purchase legend", 14, BoardSize - 56, 8, 8, Mint);
            ui.Label(details, "Цена свободной клетки", 32, BoardSize - 63, panelWidth - 46, 22, 12, Muted);
            ui.Panel(details, "Rent legend", 14, BoardSize - 30, 8, 8, Amber);
            ui.Label(details, "Аренда занятой клетки", 32, BoardSize - 37, panelWidth - 46, 22, 12, Muted);

            void DrawField(string label, string value, float y, Color color)
            {
                ui.Label(details, label, 14, y, panelWidth - 28, 20, 13, Muted);
                ui.Label(details, value, 14, y + 23, panelWidth - 28, 31, 17, color, FontStyle.Bold);
                ui.Panel(details, "Divider", 14, y + 58, panelWidth - 28, 1, Line);
            }
        }

        private void SelectCell(int index)
        {
            if (index == selectedCell) return;
            tileEdges[selectedCell].color = Line;
            selectedCell = index;
            tileEdges[index].color = Amber;
            DrawDetails();
        }

        private void DrawToken(Transform parent, DemoPlayer player, float x, float y, float size)
        {
            var token = ui.Panel(parent, player.Name, x, y, size, size, PlayerColor(player));
            ui.Label(token, player.Number.ToString(CultureInfo.InvariantCulture), 0, 0, size, size, Mathf.FloorToInt(size * 0.64f),
                Background, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        private Color PlayerColor(DemoPlayer player) => Hex(skin.TokenColor(player.Number - 1));

        private static string Credits(int amount) => $"{amount.ToString(CultureInfo.InvariantCulture)} кр.";

        private static void Remove(RectTransform element)
        {
            if (element == null) return;
            element.gameObject.SetActive(false);
            Destroy(element.gameObject);
        }
    }
}
