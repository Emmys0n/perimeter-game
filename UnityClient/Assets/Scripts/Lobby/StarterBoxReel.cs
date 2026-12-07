using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static Perimeter.PrototypeUi;

namespace Perimeter
{
    internal sealed class StarterBoxReel
    {
        private const float Duration = 4.2f;
        private const float Hold = .85f;
        private const int StartIndex = 3;
        private const int PrizeIndex = 26;
        private const float Width = 818;
        private const float CardWidth = 128;
        private const float CardHeight = 126;
        private const float Step = 138;

        private readonly PrototypeUi ui;
        private readonly IMatchCosmeticCatalog catalog;
        private readonly CellStyle prize;
        private readonly CosmeticRarity rarity;
        private readonly AudioSource audio;
        private readonly AudioClip tick = Resources.Load<AudioClip>("LootBoxAudio/ReelTick");
        private readonly AudioClip reveal = Resources.Load<AudioClip>("LootBoxAudio/RewardReveal");
        private readonly CellStyle[] sequence = new CellStyle[PrizeIndex + 5];
        private readonly float startedAt;
        private float position = StartIndex;
        private int lastTick = StartIndex;
        private bool landed;
        private RectTransform strip;
        private RectTransform highlight;
        private Text status;

        public StarterBoxReel(PrototypeUi ui, IMatchCosmeticCatalog catalog, CellStyle prize, AudioSource audio, float now)
        {
            this.ui = ui;
            this.catalog = catalog;
            this.prize = prize;
            this.audio = audio;
            rarity = catalog.RarityFor(prize.rarity);
            startedAt = now;

            var decoys = catalog.StarterCells.Where(style => style.id != prize.id).ToArray();
            var index = 0;
            for (var slot = 0; slot < sequence.Length; slot++)
            {
                if (slot == PrizeIndex || decoys.Length == 0)
                    sequence[slot] = prize;
                else
                {
                    // Pick a different illustration from the previous decoy.
                    index = (index + UnityEngine.Random.Range(1, decoys.Length)) % decoys.Length;
                    sequence[slot] = decoys[index];
                }
            }
        }

        public void Draw(RectTransform root)
        {
            ui.Label(root, catalog.StarterBoxName, 24, 17, 650, 48, 28, InterfaceTheme.Ink, FontStyle.Bold);
            var frame = ui.Surface(root, "Рулетка", 24, 144, Width, 174, InterfaceTheme.Recess);
            var window = ui.Box(frame, "Окно рулетки", 0, 0, Width, 174);
            window.gameObject.AddComponent<RectMask2D>();
            strip = ui.Box(window, "Лента карточек", 0, 24, Step * sequence.Length, CardHeight);
            for (var index = 0; index < sequence.Length; index++)
                DrawCard(index);

            for (var index = 0; index < 8; index++)
            {
                var shade = InterfaceTheme.Recess;
                shade.a = .86f * (1f - index / 8f);
                ui.Panel(window, "Затемнение края", index * 6, 0, 6, 174, shade);
                ui.Panel(window, "Затемнение края", Width - (index + 1) * 6, 0, 6, 174, shade);
            }
            Pointer(frame, 11);
            Pointer(frame, 163);
            status = ui.Label(root, "", 24, 335, Width, 55, 20, InterfaceTheme.Muted, FontStyle.Bold, TextAnchor.MiddleCenter);
            Paint();
        }

        public bool Advance(float now)
        {
            var elapsed = now - startedAt;
            if (elapsed < Duration)
            {
                var remaining = 1f - Mathf.Clamp01(elapsed / Duration);
                position = Mathf.Lerp(StartIndex, PrizeIndex, 1f - remaining * remaining * remaining);
                var passing = Mathf.FloorToInt(position + .5f);
                if (passing > lastTick)
                {
                    if (tick != null) audio.PlayOneShot(tick, .48f);
                    lastTick = passing;
                }
            }
            else if (!landed)
            {
                position = PrizeIndex;
                landed = true;
                if (reveal != null) audio.PlayOneShot(reveal, .7f);
            }

            Paint();
            return elapsed < Duration + Hold;
        }

        private void DrawCard(int index)
        {
            var style = sequence[index];
            var tint = Hex(catalog.RarityFor(style.rarity).tint);
            var x = index * Step;
            if (index == PrizeIndex)
                highlight = ui.Surface(strip, "Рамка выигрыша", x - 3, -3, CardWidth + 6, CardHeight + 6, tint);

            var card = ui.Surface(strip, style.name, x, 0, CardWidth, CardHeight, InterfaceTheme.Raised);
            var art = ui.Surface(card, "Иллюстрация", 7, 7, CardWidth - 14, 81, MatchCosmeticView.ArtBackground);
            if (catalog.CellArt(style) is { } texture)
                ui.FitTexture(art, texture, 5, 5, CardWidth - 24, 71);

            var name = ui.Label(card, style.name, 5, 90, CardWidth - 10, 25, 13,
                InterfaceTheme.Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 10;
            name.resizeTextMaxSize = 13;
            name.verticalOverflow = VerticalWrapMode.Truncate;
            ui.Panel(card, "Цвет редкости", 8, 118, CardWidth - 16, 3, tint);
        }

        private void Pointer(RectTransform parent, float centerY)
        {
            var marker = ui.Panel(parent, "Указатель", Width / 2 - 5, centerY - 5, 10, 10, InterfaceTheme.Amber);
            marker.pivot = new Vector2(.5f, .5f);
            marker.anchoredPosition = new Vector2(Width / 2, -centerY);
            marker.localRotation = Quaternion.Euler(0, 0, 45);
        }

        private void Paint()
        {
            if (strip == null) return;
            strip.anchoredPosition = new Vector2(Width / 2 - CardWidth / 2 - position * Step, -24);
            highlight.gameObject.SetActive(landed);
            status.text = landed ? $"{prize.name} · {rarity.name}" : "Прокручиваем карточки…";
            status.color = landed ? Hex(rarity.tint) : InterfaceTheme.Muted;
        }
    }
}
