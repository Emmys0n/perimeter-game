using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Perimeter
{
    internal sealed class UnityBoardSkinCatalog : IBoardSkinCatalog
    {
        private readonly Dictionary<string, TextAsset> assets = Resources.LoadAll<TextAsset>("BoardSkins")
            .ToDictionary(asset => asset.name, StringComparer.Ordinal);
        private readonly Dictionary<string, BoardSkin> skins = new(StringComparer.Ordinal);

        public IReadOnlyList<string> Ids { get; }

        public UnityBoardSkinCatalog()
        {
            Ids = Array.AsReadOnly(assets.Keys.OrderBy(id => id != BoardSkin.DefaultId)
                .ThenBy(id => id, StringComparer.Ordinal).ToArray());
        }

        public BoardSkin Get(string id)
        {
            if (string.IsNullOrEmpty(id) || !assets.TryGetValue(id, out var asset))
            {
                if (id == BoardSkin.DefaultId)
                    throw new InvalidOperationException("The default board skin is missing.");
                return Get(BoardSkin.DefaultId);
            }
            if (skins.TryGetValue(id, out var cached)) return cached;

            var fallback = id == BoardSkin.DefaultId ? null : Get(BoardSkin.DefaultId);
            BoardSkin skin;
            try
            {
                var data = JsonUtility.FromJson<SkinData>(asset.text);
                if (data == null || string.IsNullOrWhiteSpace(data.name) ||
                    (data.palette == null ? fallback == null : !ValidPalette(data.palette)))
                    throw new ArgumentException("The skin name or palette is invalid.");
                if (data.groups != null && data.groups.Any(group => !string.IsNullOrEmpty(group?.color)
                    && !ColorUtility.TryParseHtmlString(group.color, out _)))
                    throw new ArgumentException("A group color is invalid.");
                skin = new BoardSkin(id, data, fallback);
            }
            catch (ArgumentException exception)
            {
                if (fallback == null)
                    throw new InvalidOperationException("The default board skin has invalid presentation data.", exception);
                Debug.LogWarning($"Invalid presentation data for board skin '{id}': {exception.Message}");
                skin = fallback;
            }

            skins.Add(id, skin);
            return skin;
        }

        private static bool ValidPalette(SkinPalette palette)
        {
            var colors = new[] { palette.background, palette.panel, palette.raised, palette.line, palette.ink,
                palette.muted, palette.accent, palette.positive, palette.special, palette.center, palette.turn };
            return palette.tokens is { Length: > 0 } && colors.Concat(palette.tokens)
                .All(value => value != null && ColorUtility.TryParseHtmlString(value, out _));
        }
    }
}
