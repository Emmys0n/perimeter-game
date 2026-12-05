using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Perimeter
{
    internal sealed class UnityBoardCatalog : IBoardCatalog
    {
        private readonly Dictionary<BoardLayout, BoardDefinition> boards = new();

        public BoardDefinition Load(BoardLayout layout, string rulesetVersion = BoardDefinition.ClassicRuleset)
        {
            var expectedVersion = layout == BoardLayout.Perimeter ? BoardDefinition.PerimeterRuleset : BoardDefinition.ClassicRuleset;
            if (rulesetVersion != expectedVersion)
                throw new NotSupportedException($"Unsupported board ruleset: {rulesetVersion}");
            if (boards.TryGetValue(layout, out var board)) return board;

            var resource = layout switch
            {
                BoardLayout.Compact => "BoardCompact",
                BoardLayout.Large => "BoardLarge",
                BoardLayout.Perimeter => "BoardPerimeter",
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
                board = new BoardDefinition(config.sideLength, config.groups, config.cells.Select(ReadCell), config.clockwiseFromTopLeft);
                boards.Add(layout, board);
                return board;
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException($"Invalid board configuration: {resource}.", exception);
            }
        }

        private static BoardCell ReadCell(CellConfig cell)
        {
            if (cell == null)
                throw new ArgumentException("A cell is missing.");

            return new BoardCell(cell.id, cell.group, cell.price, cell.rent, cell.effectId, cell.branchCost, cell.branchRents);
        }

        // Unity fills the fields of these JSON records directly.
#pragma warning disable CS0649
        [Serializable]
        private sealed class BoardConfig
        {
            public int sideLength;
            public bool clockwiseFromTopLeft;
            public string[] groups;
            public CellConfig[] cells;
        }

        [Serializable]
        private sealed class CellConfig
        {
            public string id;
            public string group;
            public int price;
            public int rent;
            public int branchCost;
            public int[] branchRents;
            public string effectId;
        }
#pragma warning restore CS0649
    }
}
