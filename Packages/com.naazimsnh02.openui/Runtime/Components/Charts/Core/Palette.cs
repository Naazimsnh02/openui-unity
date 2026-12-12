using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// Chart colors from the theme: <c>--oui-chart-1</c> to <c>--oui-chart-8</c> plus the grid,
    /// track, surface and hover tokens defined at the top of <c>charts.uss</c> for both themes.
    /// Read through <see cref="CustomStyleResolvedEvent"/>, so switching theme recolors in place.
    /// The defaults (dark theme) apply before styles resolve, e.g. outside a panel.
    /// </summary>
    public sealed class ChartPalette
    {
        public const int Size = 8;

        private static readonly CustomStyleProperty<Color>[] SeriesProps =
        {
            new CustomStyleProperty<Color>("--oui-chart-1"),
            new CustomStyleProperty<Color>("--oui-chart-2"),
            new CustomStyleProperty<Color>("--oui-chart-3"),
            new CustomStyleProperty<Color>("--oui-chart-4"),
            new CustomStyleProperty<Color>("--oui-chart-5"),
            new CustomStyleProperty<Color>("--oui-chart-6"),
            new CustomStyleProperty<Color>("--oui-chart-7"),
            new CustomStyleProperty<Color>("--oui-chart-8"),
        };

        private static readonly CustomStyleProperty<Color> GridProp = new CustomStyleProperty<Color>("--oui-chart-grid");
        private static readonly CustomStyleProperty<Color> TrackProp = new CustomStyleProperty<Color>("--oui-chart-track");
        private static readonly CustomStyleProperty<Color> SurfaceProp = new CustomStyleProperty<Color>("--oui-chart-surface");
        private static readonly CustomStyleProperty<Color> HoverProp = new CustomStyleProperty<Color>("--oui-chart-hover");
        private static readonly CustomStyleProperty<Color> CrosshairProp = new CustomStyleProperty<Color>("--oui-chart-crosshair");

        private readonly Color[] _series =
        {
            Hex(0x818CF8), Hex(0x34D399), Hex(0xFBBF24), Hex(0xF472B6),
            Hex(0x38BDF8), Hex(0xA78BFA), Hex(0xFB923C), Hex(0x94A3B8),
        };

        public Color Grid = new Color(1, 1, 1, 0.07f);
        public Color Track = new Color(1, 1, 1, 0.06f);
        public Color Surface = Hex(0x111113);
        public Color Hover = new Color(1, 1, 1, 0.045f);
        public Color Crosshair = new Color(1, 1, 1, 0.22f);

        /// <summary>The color of series or slice <paramref name="index"/>; cycles after eight.</summary>
        public Color Series(int index) => _series[((index % Size) + Size) % Size];

        /// <summary>Reads the tokens. Returns true when anything changed.</summary>
        public bool Resolve(ICustomStyle style)
        {
            bool changed = false;
            for (int i = 0; i < Size; i++) changed |= Read(style, SeriesProps[i], ref _series[i]);
            changed |= Read(style, GridProp, ref Grid);
            changed |= Read(style, TrackProp, ref Track);
            changed |= Read(style, SurfaceProp, ref Surface);
            changed |= Read(style, HoverProp, ref Hover);
            changed |= Read(style, CrosshairProp, ref Crosshair);
            return changed;
        }

        private static bool Read(ICustomStyle style, CustomStyleProperty<Color> prop, ref Color into)
        {
            if (!style.TryGetValue(prop, out var c) || c == into) return false;
            into = c;
            return true;
        }

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
