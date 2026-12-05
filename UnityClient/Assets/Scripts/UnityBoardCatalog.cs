using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Perimeter
{
    internal sealed class UnityBoardCatalog : IBoardCatalog
    {
        private readonly Dictionary<(BoardLayout Layout, string Version), BoardDefinition> boards = new();

        public BoardDefinition Load(BoardLayout layout, string rulesetVersion = BoardDefinition.ClassicRuleset)
        {
            var key = (layout, rulesetVersion);
            if (boards.TryGetValue(key, out var board)) return board;

            var resource = key switch
            {
                (BoardLayout.Compact, BoardDefinition.ClassicRuleset) => "BoardCompact",
                (BoardLayout.Large, BoardDefinition.ClassicRuleset) => "BoardLarge",
                (BoardLayout.Perimeter, BoardDefinition.PerimeterLegacyRuleset) => "BoardPerimeter",
                (BoardLayout.Perimeter, BoardDefinition.PerimeterEventsRuleset) => "BoardPerimeterEvents",
                (BoardLayout.Perimeter, BoardDefinition.PerimeterSplitRuleset) => "BoardPerimeterSplitCorner",
                (BoardLayout.Perimeter, BoardDefinition.PerimeterReleaseRuleset) => "BoardPerimeterReleaseCorner",
                (BoardLayout.Perimeter, BoardDefinition.PerimeterRuleset) => "BoardMarket",
                _ => throw new NotSupportedException($"Unsupported board ruleset: {layout}/{rulesetVersion}")
            };

            var asset = Resources.Load<TextAsset>(resource);
            if (asset == null)
                throw new InvalidOperationException($"Missing board configuration: {resource}");

            var config = JsonUtility.FromJson<BoardConfig>(asset.text);
            if (config?.groups == null || config.cells == null)
                throw new InvalidOperationException($"Missing groups or cells in {resource}.");

            try
            {
                board = new BoardDefinition(config.sideLength, config.groups, config.cells.Select(cell => ReadCell(cell, config.groupRents)),
                    config.clockwiseFromTopLeft, config.splitJailCorner);
                boards.Add(key, board);
                return board;
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException($"Invalid board configuration: {resource}.", exception);
            }
        }

        private static BoardCell ReadCell(CellConfig cell, GroupRentConfig[] rents)
        {
            if (cell == null)
                throw new ArgumentException("A cell is missing.");

            var terms = rents?.FirstOrDefault(rule => rule.group == cell.group);
            var baseRent = terms?.amounts?.FirstOrDefault() ?? cell.rent;
            return new BoardCell(cell.id, cell.group, cell.price, baseRent, cell.effectId, cell.branchCost, cell.branchRents, cell.fee,
                terms?.multiplyByDice == true);
        }

        // Unity fills the fields of these JSON records directly.
#pragma warning disable CS0649
        [Serializable]
        private sealed class BoardConfig
        {
            public int sideLength;
            public bool clockwiseFromTopLeft;
            public bool splitJailCorner;
            public string[] groups;
            public CellConfig[] cells;
            public GroupRentConfig[] groupRents;
        }

        [Serializable]
        private sealed class GroupRentConfig
        {
            public string group;
            public bool multiplyByDice;
            public int[] amounts;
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
            public int fee;
            public string effectId;
        }
#pragma warning restore CS0649
    }
}
