using System;
using System.Collections.Generic;
using System.Linq;

namespace Perimeter
{
    internal enum BoardLayout
    {
        Compact,
        Large,
        Perimeter
    }

    internal interface IBoardCatalog
    {
        BoardDefinition Load(BoardLayout layout, string rulesetVersion = BoardDefinition.ClassicRuleset);
    }

    internal sealed class BoardDefinition
    {
        public const string ClassicRuleset = "classic-v1";
        public const string PerimeterLegacyRuleset = "perimeter-v2";
        public const string PerimeterEventsRuleset = "perimeter-v3";
        public const string PerimeterSplitRuleset = "perimeter-v4";
        public const string PerimeterReleaseRuleset = "perimeter-v5";
        public const string PerimeterRuleset = "perimeter-v6";

        public BoardDefinition(int sideLength, IEnumerable<string> groups, IEnumerable<BoardCell> cells,
            bool clockwiseFromTopLeft = false, bool splitJailCorner = false)
        {
            SideLength = sideLength;
            ClockwiseFromTopLeft = clockwiseFromTopLeft;
            SplitJailCorner = splitJailCorner;
            Cells = Array.AsReadOnly(cells.ToArray());

            if (sideLength < 3 || Cells.Count != ((long)sideLength - 1) * 4 + (splitJailCorner ? 1 : 0))
                throw new ArgumentException("Cell count does not match the board perimeter.", nameof(cells));
            if (splitJailCorner && (!clockwiseFromTopLeft || Cells[sideLength - 1].EffectId != "detention" ||
                Cells[sideLength].EffectId != "corner-rest"))
                throw new ArgumentException("The split corner must contain detention and rest.", nameof(cells));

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
        public bool ClockwiseFromTopLeft { get; }
        public bool SplitJailCorner { get; }
        public IReadOnlyList<BoardCell> Cells { get; }

        public (int X, int Y) GridPosition(int index)
        {
            if (index < 0 || index >= Cells.Count)
                throw new ArgumentOutOfRangeException(nameof(index));

            var edge = SideLength - 1;
            if (ClockwiseFromTopLeft)
            {
                if (SplitJailCorner && index > edge) index--;
                if (index < edge) return (index, 0);
                if (index < edge * 2) return (edge, index - edge);
                if (index < edge * 3) return (edge * 3 - index, edge);
                return (0, edge * 4 - index);
            }
            if (index < edge) return (edge - index, edge);
            if (index < edge * 2) return (0, edge * 2 - index);
            if (index < edge * 3) return (index - edge * 2, 0);
            return (edge, index - edge * 3);
        }
    }

    internal sealed class BoardCell
    {
        private readonly int[] branchRents;

        public BoardCell(string id, string groupId, int price, int rent, string effectId, int branchCost = 0, int[] branchRents = null,
            int fee = 0, bool baseDiceRent = false)
        {
            Id = id;
            GroupId = groupId;
            Price = price;
            Rent = rent;
            EffectId = effectId;
            BranchCost = branchCost;
            Fee = fee;
            BaseDiceRent = baseDiceRent;
            this.branchRents = branchRents;
        }

        public string Id { get; }
        public string GroupId { get; }
        public int Price { get; }
        public int Rent { get; }
        public string EffectId { get; }
        public int BranchCost { get; }
        public int Fee { get; }
        public bool BaseDiceRent { get; }
        public int BranchLimit => branchRents?.Length ?? 0;
        public int RentAtLevel(int level) => level > 0 && level <= BranchLimit ? branchRents[level - 1] : Rent;
        public int ValueAtLevel(int level) => Price + BranchCost * level;
        public bool IsProperty => !string.IsNullOrEmpty(GroupId);
    }
}
