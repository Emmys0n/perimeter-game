using System;
using System.Collections.Generic;

namespace Perimeter
{
    internal interface IBoardSkinCatalog
    {
        IReadOnlyList<string> Ids { get; }
        BoardSkin Get(string id);
    }

    internal sealed class BoardSkin
    {
        public const string DefaultId = "city";
        public const string DefaultCellImage = "placeholder";

        private readonly SkinData data;
        private readonly BoardSkin fallback;
        private readonly Dictionary<string, SkinEntry> cells;
        private readonly Dictionary<string, SkinEntry> groups;
        private readonly Dictionary<string, SkinEntry> effects;

        public BoardSkin(string id, SkinData data, BoardSkin fallback = null)
        {
            Id = id;
            this.data = data;
            this.fallback = fallback;
            cells = Index(data.cells);
            groups = Index(data.groups);
            effects = Index(data.effects);
        }

        public string Id { get; }
        public string Name => data.name;
        public SkinPalette Palette => data.palette ?? fallback.Palette;

        public string CellName(BoardCell cell) => Find(cells, cell.Id)?.name ?? fallback?.CellName(cell) ?? cell.Id;
        public string CellLabel(BoardCell cell) => Find(cells, cell.Id)?.label ?? fallback?.CellLabel(cell) ?? CellName(cell);
        public string CellBrand(BoardCell cell) => Find(cells, cell.Id)?.brand
            ?? (cell.Id.StartsWith("market-", StringComparison.Ordinal) ? fallback?.CellBrand(cell) : null);
        public string CellDescription(BoardCell cell) => Find(cells, cell.Id)?.description ?? fallback?.CellDescription(cell) ?? "";
        public string CellImage(BoardCell cell) => Find(cells, cell.Id)?.image
            ?? Find(groups, cell.GroupId)?.image ?? Find(effects, cell.EffectId)?.image
            ?? fallback?.CellImage(cell) ?? DefaultCellImage;
        public string GroupName(string id) => Find(groups, id)?.name ?? fallback?.GroupName(id) ?? id;
        public string GroupColor(string id) => Find(groups, id)?.color ?? fallback?.GroupColor(id) ?? Palette.accent;
        public string EffectName(string id) => Find(effects, id)?.name ?? fallback?.EffectName(id) ?? id;
        public string TokenColor(int index) => Palette.tokens[index % Palette.tokens.Length];

        private static SkinEntry Find(Dictionary<string, SkinEntry> entries, string id) =>
            id != null && entries.TryGetValue(id, out var entry) ? entry : null;

        private static Dictionary<string, SkinEntry> Index(SkinEntry[] entries)
        {
            var index = new Dictionary<string, SkinEntry>(StringComparer.Ordinal);
            foreach (var entry in entries ?? Array.Empty<SkinEntry>())
                if (entry == null || string.IsNullOrWhiteSpace(entry.id) || !index.TryAdd(entry.id, entry))
                    throw new ArgumentException("A skin entry has a missing or duplicate ID.");
            return index;
        }
    }

#pragma warning disable CS0649
    [Serializable]
    internal sealed class SkinData
    {
        public string name;
        public SkinPalette palette;
        public SkinEntry[] groups;
        public SkinEntry[] cells;
        public SkinEntry[] effects;
    }

    [Serializable]
    internal sealed class SkinEntry
    {
        public string id;
        public string name;
        public string label;
        public string description;
        public string color;
        public string image;
        public string brand;
    }

    [Serializable]
    internal sealed class SkinPalette
    {
        public string background;
        public string panel;
        public string raised;
        public string line;
        public string ink;
        public string muted;
        public string accent;
        public string positive;
        public string special;
        public string center;
        public string turn;
        public string[] tokens;
    }
#pragma warning restore CS0649
}
