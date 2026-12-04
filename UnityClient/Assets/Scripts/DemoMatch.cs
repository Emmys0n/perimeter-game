using UnityEngine;

namespace Perimeter
{
    internal sealed class DemoMatch
    {
        private static readonly string[] Names =
            { "Ирина", "Марк", "Лена", "Никита", "София", "Илья", "Ада", "Лев", "Нина", "Макс" };

        private static readonly string[] Colors =
            { "#F7CC70", "#72D8BE", "#EAA28D", "#9BB7F0", "#CEACE6", "#ADD587", "#F1A6CA", "#86CADB", "#D9BE9A", "#C5C5F3" };

        private static readonly string[] Teams = { "Север", "Восток", "Юг", "Запад", "Центр" };
        private static readonly int[] Balances = { 1450, 1620, 1280, 1540, 1370, 1190, 1810, 1460, 1320, 1670 };
        private static readonly int[] CompactPositions = { 1, 1, 11, 26 };
        private static readonly int[] LargePositions = { 1, 1, 1, 1, 12, 16, 22, 30, 37, 45 };

        public DemoMatch(bool large)
        {
            Large = large;
            Board = BoardDefinition.Load(large ? "CityLarge" : "CityCompact");
            Players = new DemoPlayer[large ? LargePositions.Length : CompactPositions.Length];

            for (var i = 0; i < Players.Length; i++)
            {
                ColorUtility.TryParseHtmlString(Colors[i], out var color);
                Players[i] = new DemoPlayer(i + 1, Names[i], color, Balances[i],
                    (large ? LargePositions : CompactPositions)[i], Teams[i / 2]);
            }
        }

        public bool Large { get; }
        public BoardDefinition Board { get; }
        public DemoPlayer[] Players { get; }
        public DemoPlayer CurrentPlayer => Players[0];

        public DemoPlayer Owner(int index)
        {
            if (!Board.cells[index].IsProperty || index % 3 != 2)
                return null;

            return Players[(index / 3) % Players.Length];
        }
    }

    internal sealed class DemoPlayer
    {
        public DemoPlayer(int number, string name, Color color, int balance, int position, string team)
        {
            Number = number;
            Name = name;
            Color = color;
            Balance = balance;
            Position = position;
            Team = team;
        }

        public int Number { get; }
        public string Name { get; }
        public Color Color { get; }
        public int Balance { get; }
        public int Position { get; }
        public string Team { get; }
    }
}
