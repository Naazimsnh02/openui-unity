using UnityEngine;

namespace NeonOutpost
{
    /// <summary>The outpost's colors: a few neon hues over deep night blues.</summary>
    public static class Palette
    {
        public static readonly Color Cyan = Hex(0x22E5FF);
        public static readonly Color Magenta = Hex(0xFF2E9A);
        public static readonly Color Amber = Hex(0xFFAA22);
        public static readonly Color Lime = Hex(0x7CFF4F);
        public static readonly Color Violet = Hex(0x8B5CFF);
        public static readonly Color Alert = Hex(0xFF1E32);
        public static readonly Color Warm = Hex(0xFFC98A);

        public static readonly Color Asphalt = Hex(0x15171F);
        public static readonly Color Steel = Hex(0x2A2F3D);
        public static readonly Color DarkSteel = Hex(0x171A24);
        public static readonly Color Concrete = Hex(0x3A3D47);
        public static readonly Color Rock = Hex(0x0E0C18);

        /// <summary>A neon color by its loadout name ("cyan", "magenta", "amber", "lime"); cyan when unknown.</summary>
        public static Color Named(string name)
        {
            switch ((name ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "magenta": case "pink": case "red": return Magenta;
                case "amber": case "orange": case "gold": case "yellow": return Amber;
                case "lime": case "green": return Lime;
                case "violet": case "purple": return Violet;
                default: return Cyan;
            }
        }

        public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        /// <summary>An HDR version of <paramref name="c"/>, for emission and additive glow.</summary>
        public static Color Hdr(Color c, float intensity) => new Color(c.r * intensity, c.g * intensity, c.b * intensity, c.a);
    }
}
