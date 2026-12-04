using System;
using System.Collections.Generic;
using System.Linq;

namespace Perimeter
{
    internal enum BoardLayout
    {
        Compact,
        Large
    }

    internal interface IBoardCatalog
    {
        BoardDefinition Load(BoardLayout layout);
    }

    internal sealed class BoardDefinition
    {
        private readonly Dictionary<string, PropertyGroup> groupsById = new(StringComparer.Ordinal);

        public BoardDefinition(string title, string theme, int sideLength,
            IEnumerable<PropertyGroup> groups, IEnumerable<BoardCell> cells)
        {
            Title = title;
            Theme = theme;
            SideLength = sideLength;
            Cells = Array.AsReadOnly(cells.ToArray());

            if (sideLength < 3 || Cells.Count != ((long)sideLength - 1) * 4)
                throw new ArgumentException("Cell count does not match the board perimeter.", nameof(cells));

            foreach (var group in groups)
            {
                if (string.IsNullOrWhiteSpace(group.Id) || !groupsById.TryAdd(group.Id, group))
                    throw new ArgumentException($"Missing or duplicate group ID '{group.Id}'.", nameof(groups));
            }

            foreach (var cell in Cells)
            {
                if (string.IsNullOrWhiteSpace(cell.Name) || string.IsNullOrWhiteSpace(cell.Label)
                    || (cell.IsProperty && (!groupsById.ContainsKey(cell.GroupId) || cell.Price <= 0 || cell.Rent < 0)))
                    throw new ArgumentException($"Invalid cell '{cell.Name}'.", nameof(cells));
            }
        }

        public string Title { get; }
        public string Theme { get; }
        public int SideLength { get; }
        public IReadOnlyList<BoardCell> Cells { get; }

        public PropertyGroup GetGroup(BoardCell cell) => cell.IsProperty ? groupsById[cell.GroupId] : null;

        public (int X, int Y) GridPosition(int index)
        {
            if (index < 0 || index >= Cells.Count)
                throw new ArgumentOutOfRangeException(nameof(index));

            var edge = SideLength - 1;
            if (index < edge) return (edge - index, edge);
            if (index < edge * 2) return (0, edge * 2 - index);
            if (index < edge * 3) return (index - edge * 2, 0);
            return (edge, index - edge * 3);
        }
    }

    internal sealed class PropertyGroup
    {
        public PropertyGroup(string id, string name, string color)
        {
            Id = id;
            Name = name;
            Color = color;
        }

        public string Id { get; }
        public string Name { get; }
        public string Color { get; }
    }

    internal sealed class BoardCell
    {
        public BoardCell(string name, string label, string groupId, int price, int rent, string effect, string description)
        {
            Name = name;
            Label = label;
            GroupId = groupId;
            Price = price;
            Rent = rent;
            Effect = effect;
            Description = description;
        }

        public string Name { get; }
        public string Label { get; }
        public string GroupId { get; }
        public int Price { get; }
        public int Rent { get; }
        public string Effect { get; }
        public string Description { get; }
        public bool IsProperty => !string.IsNullOrEmpty(GroupId);
    }
}
