using System;
using System.Collections.Generic;
using UnityEngine;

namespace Perimeter
{
    [Serializable]
    internal sealed class BoardDefinition
    {
        public string title;
        public string theme;
        public int sideLength;
        public PropertyGroup[] groups;
        public BoardCell[] cells;

        public static BoardDefinition Load(string resource)
        {
            var asset = Resources.Load<TextAsset>(resource);
            if (asset == null)
                throw new InvalidOperationException($"Missing board configuration: {resource}");

            var board = JsonUtility.FromJson<BoardDefinition>(asset.text);
            if (board == null || board.sideLength < 3 || board.cells == null
                || board.cells.Length != (board.sideLength - 1) * 4 || board.groups == null)
                throw new InvalidOperationException($"Invalid perimeter in {resource}");

            var groups = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in board.groups)
            {
                if (group == null || string.IsNullOrEmpty(group.id) || !groups.Add(group.id)
                    || !ColorUtility.TryParseHtmlString(group.color, out _))
                    throw new InvalidOperationException($"Invalid group in {resource}");
            }

            foreach (var cell in board.cells)
            {
                if (cell == null || string.IsNullOrEmpty(cell.name) || string.IsNullOrEmpty(cell.label)
                    || (cell.IsProperty && (!groups.Contains(cell.group) || cell.price <= 0 || cell.rent < 0)))
                    throw new InvalidOperationException($"Invalid cell in {resource}");
            }

            return board;
        }

        public PropertyGroup GetGroup(BoardCell cell) => Array.Find(groups, group => group.id == cell.group);

        public Vector2Int GridPosition(int index)
        {
            var edge = sideLength - 1;
            if (index < edge) return new Vector2Int(edge - index, edge);
            if (index < edge * 2) return new Vector2Int(0, edge * 2 - index);
            if (index < edge * 3) return new Vector2Int(index - edge * 2, 0);
            return new Vector2Int(edge, index - edge * 3);
        }
    }

    [Serializable]
    internal sealed class PropertyGroup
    {
        public string id;
        public string name;
        public string color;
    }

    [Serializable]
    internal sealed class BoardCell
    {
        public string name;
        public string label;
        public string group;
        public int price;
        public int rent;
        public string effect;
        public string description;

        public bool IsProperty => !string.IsNullOrEmpty(group);
    }
}
