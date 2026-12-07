using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    internal interface IPlayerCosmeticsApi
    {
        IEnumerator ReadCosmetics(Action<ApiReply<CosmeticProfile>> completed);
        IEnumerator SaveCosmetics(CosmeticSelection selection, Action<ApiReply<CosmeticProfile>> completed);
        IEnumerator OpenStarterBox(int expectedBoxes, Action<ApiReply<CosmeticProfile>> completed);
    }

    internal interface IMatchCosmeticCatalog
    {
        IReadOnlyList<DiceStyle> Dice { get; }
        IReadOnlyList<CellStyle> Cells { get; }
        IReadOnlyList<CellStyle> StarterCells { get; }
        string StarterBoxName { get; }
        DiceStyle DiceFor(string id);
        CellStyle CellsFor(string id);
        CosmeticRarity RarityFor(string id);
        Texture2D CellArt(CellStyle style);
    }

    internal sealed class UnityMatchCosmeticCatalog : IMatchCosmeticCatalog
    {
        private readonly CosmeticData data;
        private readonly Dictionary<string, Texture2D> art = new(StringComparer.Ordinal);

        public UnityMatchCosmeticCatalog()
        {
            var asset = Resources.Load<TextAsset>("MatchCosmetics");
            data = JsonUtility.FromJson<CosmeticData>(asset.text);
            Cells = data.cells.Concat(data.starterBox.cells).ToArray();
        }

        public IReadOnlyList<DiceStyle> Dice => data.dice;
        public IReadOnlyList<CellStyle> Cells { get; }
        public IReadOnlyList<CellStyle> StarterCells => data.starterBox.cells;
        public string StarterBoxName => data.starterBox.name;
        public DiceStyle DiceFor(string id) => Dice.FirstOrDefault(style => style.id == id) ?? Dice[0];
        public CellStyle CellsFor(string id) => Cells.FirstOrDefault(style => style.id == id) ?? Cells[0];
        public CosmeticRarity RarityFor(string id) => data.rarities.FirstOrDefault(rarity => rarity.id == id) ?? data.rarities[0];

        public Texture2D CellArt(CellStyle style)
        {
            if (string.IsNullOrEmpty(style?.image)) return null;
            if (!art.TryGetValue(style.image, out var texture))
            {
                texture = LoadResourceTexture("CellSkinArt/" + style.image, style.image);
                art.Add(style.image, texture);
            }
            return texture;
        }
    }

#pragma warning disable CS0649
    [Serializable]
    internal sealed class CosmeticData
    {
        public DiceStyle[] dice;
        public CellStyle[] cells;
        public CosmeticRarity[] rarities;
        public StarterCosmeticBox starterBox;
    }

    [Serializable]
    internal sealed class StarterCosmeticBox
    {
        public string name;
        public CellStyle[] cells;
    }

    [Serializable]
    internal sealed class CosmeticRarity
    {
        public string id;
        public string name;
        public string tint;
    }

    [Serializable]
    internal sealed class DiceStyle
    {
        public string id;
        public string name;
        public string rarity;
        public string face;
        public string ink;
        public string edge;
    }

    [Serializable]
    internal sealed class CellStyle
    {
        public string id;
        public string name;
        public string rarity;
        public string pattern;
        public string tint;
        public string image;
    }

    [Serializable]
    internal sealed class CosmeticProfile
    {
        public string login;
        public CosmeticSelection selection;
        public CosmeticItem[] inventory;
        public int starterBoxes;
        public CosmeticItem reward;
    }

    [Serializable]
    internal sealed class CosmeticItem
    {
        public string category;
        public string id;
        public string rarity;
    }

    [Serializable]
    internal sealed class CosmeticSelection
    {
        public string dice;
        public string cells;
    }
#pragma warning restore CS0649

    internal static class CompleteGroupOwners
    {
        public static int[] Resolve(BoardDefinition board, IEnumerable<RoomProperty> properties)
        {
            var owners = Enumerable.Repeat(-1, board.Cells.Count).ToArray();
            var occupied = properties.ToDictionary(property => property.position, property => property.seat);
            foreach (var group in Enumerable.Range(0, board.Cells.Count)
                .Where(index => board.Cells[index].IsProperty).GroupBy(index => board.Cells[index].GroupId))
            {
                if (!occupied.TryGetValue(group.First(), out var owner) ||
                    !group.All(index => occupied.TryGetValue(index, out var seat) && seat == owner))
                    continue;
                foreach (var index in group) owners[index] = owner;
            }
            return owners;
        }
    }

    internal sealed class MatchCosmeticView
    {
        public static readonly Color ArtBackground = Hex("#E9EDF2");
        private static readonly int[][] PipPositions =
        {
            Array.Empty<int>(), new[] { 4 }, new[] { 0, 8 }, new[] { 0, 4, 8 },
            new[] { 0, 2, 6, 8 }, new[] { 0, 2, 4, 6, 8 }, new[] { 0, 2, 3, 5, 6, 8 }
        };
        private readonly PrototypeUi ui;

        public MatchCosmeticView(PrototypeUi ui) => this.ui = ui;

        public void Dice(RectTransform root, DiceStyle style, int first, int second, float centerX, float y, float size,
            float rolledAt = -1)
        {
            Die(root, style, first, centerX - size - size / 8, y, size, rolledAt, 1);
            Die(root, style, second, centerX + size / 8, y, size, rolledAt, -1);
        }

        public void Cell(RectTransform tile, CellStyle style, float width, float height)
        {
            if (style.pattern == "none") return;
            var tint = Hex(style.tint);
            var weight = Mathf.Max(1, Mathf.Min(width, height) / 18);
            if (style.pattern == "stripe")
            {
                ui.Panel(tile, style.id, weight, weight, width - 2 * weight, 2 * weight, tint);
                return;
            }
            if (style.pattern == "outline")
            {
                ui.Panel(tile, style.id, 0, 0, width, weight, tint);
                ui.Panel(tile, style.id, 0, height - weight, width, weight, tint);
                ui.Panel(tile, style.id, 0, weight, weight, height - 2 * weight, tint);
                ui.Panel(tile, style.id, width - weight, weight, weight, height - 2 * weight, tint);
                return;
            }

            var length = Mathf.Min(width, height) / 4;
            foreach (var x in new[] { weight, width - weight - length })
            {
                ui.Panel(tile, style.id, x, weight, length, weight, tint);
                ui.Panel(tile, style.id, x == weight ? x : width - 2 * weight, weight, weight, length, tint);
            }
        }

        private void Die(RectTransform root, DiceStyle style, int value, float x, float y, float size, float rolledAt, int spin)
        {
            var die = ui.Panel(root, style.id + " " + value, x, y, size, size, Hex(style.edge));
            var inset = size / 16;
            ui.Panel(die, "Die face", inset, inset, size - 2 * inset, size - 2 * inset, Hex(style.face));
            var dot = size / 9;
            if (rolledAt < 0 || Time.unscaledTime >= rolledAt + BoardDieMotion.Duration)
            {
                foreach (var index in PipPositions[value]) Dot(index);
                return;
            }

            die.pivot = new Vector2(.5f, .5f);
            die.anchoredPosition = new Vector2(x + size / 2, -y - size / 2);
            var dots = Enumerable.Range(0, 9).Select(index => Dot(index).gameObject).ToArray();
            die.gameObject.AddComponent<BoardDieMotion>().Initialize(die, dots, PipPositions, value, rolledAt, spin);

            RectTransform Dot(int index) => ui.Panel(die, "Pip", size * (0.26f + 0.24f * (index % 3)) - dot / 2,
                size * (0.26f + 0.24f * (index / 3)) - dot / 2, dot, dot, Hex(style.ink));
        }
    }
}
