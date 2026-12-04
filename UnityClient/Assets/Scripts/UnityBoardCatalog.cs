using System;
using System.Linq;
using UnityEngine;

namespace Perimeter
{
    internal sealed class UnityBoardCatalog : IBoardCatalog
    {
        public BoardDefinition Load(BoardLayout layout)
        {
            var resource = layout switch
            {
                BoardLayout.Compact => "CityCompact",
                BoardLayout.Large => "CityLarge",
                _ => throw new ArgumentOutOfRangeException(nameof(layout))
            };

            var asset = Resources.Load<TextAsset>(resource);
            if (asset == null)
                throw new InvalidOperationException($"Missing board configuration: {resource}");

            var config = JsonUtility.FromJson<BoardConfig>(asset.text);
            if (config?.groups == null || config.cells == null)
                throw new InvalidOperationException($"Missing groups or cells in {resource}.");

            try
            {
                return new BoardDefinition(config.title, config.theme, config.sideLength,
                    config.groups.Select(ReadGroup), config.cells.Select(ReadCell));
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException($"Invalid board configuration: {resource}.", exception);
            }
        }

        private static PropertyGroup ReadGroup(GroupConfig group)
        {
            if (group == null || string.IsNullOrEmpty(group.color) || !ColorUtility.TryParseHtmlString(group.color, out _))
                throw new ArgumentException("A group is missing or has an invalid color.");

            return new PropertyGroup(group.id, group.name, group.color);
        }

        private static BoardCell ReadCell(CellConfig cell)
        {
            if (cell == null)
                throw new ArgumentException("A cell is missing.");

            return new BoardCell(cell.name, cell.label, cell.group, cell.price, cell.rent, cell.effect, cell.description);
        }

        // Unity fills the fields of these JSON records directly.
#pragma warning disable CS0649
        [Serializable]
        private sealed class BoardConfig
        {
            public string title;
            public string theme;
            public int sideLength;
            public GroupConfig[] groups;
            public CellConfig[] cells;
        }

        [Serializable]
        private sealed class GroupConfig
        {
            public string id;
            public string name;
            public string color;
        }

        [Serializable]
        private sealed class CellConfig
        {
            public string name;
            public string label;
            public string group;
            public int price;
            public int rent;
            public string effect;
            public string description;
        }
#pragma warning restore CS0649
    }
}
