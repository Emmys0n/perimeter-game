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
        BoardDefinition Load(BoardLayout layout, string rulesetVersion = BoardDefinition.ClassicRuleset);
    }

    internal sealed class BoardDefinition
    {
        public const string ClassicRuleset = "classic-v1";

        public BoardDefinition(int sideLength, IEnumerable<string> groups, IEnumerable<BoardCell> cells)
        {
            SideLength = sideLength;
            Cells = Array.AsReadOnly(cells.ToArray());

            if (sideLength < 3 || Cells.Count != ((long)sideLength - 1) * 4)
                throw new ArgumentException("Cell count does not match the board perimeter.", nameof(cells));

            var groupIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in groups)
            {
                if (string.IsNullOrWhiteSpace(group) || !groupIds.Add(group))
                    throw new ArgumentException($"Missing or duplicate group ID '{group}'.", nameof(groups));
            }

            var cellIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cell in Cells)
            {
                if (string.IsNullOrWhiteSpace(cell.Id) || !cellIds.Add(cell.Id))
                    throw new ArgumentException($"Missing or duplicate cell ID '{cell.Id}'.", nameof(cells));
                if (cell.IsProperty
                    ? !groupIds.Contains(cell.GroupId) || cell.Price <= 0 || cell.Rent < 0 || !string.IsNullOrEmpty(cell.EffectId)
                    : string.IsNullOrWhiteSpace(cell.EffectId) || cell.Price != 0 || cell.Rent != 0)
                    throw new ArgumentException($"Invalid rules for cell '{cell.Id}'.", nameof(cells));
            }
        }

        public int SideLength { get; }
        public IReadOnlyList<BoardCell> Cells { get; }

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

    internal sealed class BoardCell
    {
        public BoardCell(string id, string groupId, int price, int rent, string effectId)
        {
            Id = id;
            GroupId = groupId;
            Price = price;
            Rent = rent;
            EffectId = effectId;
        }

        public string Id { get; }
        public string GroupId { get; }
        public int Price { get; }
        public int Rent { get; }
        public string EffectId { get; }
        public bool IsProperty => !string.IsNullOrEmpty(GroupId);
    }
}
