using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OpenUI.Samples.ComponentGallery
{
    /// <summary>One gallery program: an OpenUI Lang answer that exercises one component.</summary>
    public sealed class GalleryEntry
    {
        public GalleryEntry(string group, string name, string source)
        {
            Group = group;
            Name = name;
            Source = source ?? string.Empty;
            Description = ReadDescription(Source, name);
        }

        public string Group { get; }
        public string Name { get; }
        public string Source { get; }

        /// <summary>From the first comment line, <c>// Name: what it shows.</c></summary>
        public string Description { get; }

        private static string ReadDescription(string source, string name)
        {
            var first = source.Split('\n').FirstOrDefault()?.Trim() ?? string.Empty;
            if (!first.StartsWith("//", StringComparison.Ordinal)) return string.Empty;
            first = first.Substring(2).Trim();
            int colon = first.IndexOf(':');
            // "// Name: text" (or "// ALL: text"): drop the one-word label.
            var text = colon > 0 && first.IndexOf(' ') > colon ? first.Substring(colon + 1).Trim() : first;
            return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text.Substring(1) : text;
        }
    }

    /// <summary>
    /// The bundled gallery programs (copied from tests-data/gallery by tools/sync-sample-gallery.ps1)
    /// under <c>Resources/OpenUISamples/ComponentGallery/&lt;Group&gt;/&lt;Component&gt;.txt</c>.
    /// </summary>
    public static class GalleryCatalog
    {
        public const string ResourceRoot = "OpenUISamples/ComponentGallery/";
        public const string ShowcaseGroup = "Showcase";

        /// <summary>Folder name and display name, in navigation order.</summary>
        public static readonly IReadOnlyList<(string Folder, string Title)> Groups = new[]
        {
            ("Layout", "Layout"),
            ("Content", "Content"),
            ("Cards", "Cards"),
            ("DataDisplay", "Data display"),
            ("Tables", "Tables"),
            ("Charts2D", "Charts · 2D"),
            ("Charts1D", "Charts · 1D"),
            ("ChartsScatter", "Charts · Scatter"),
            ("Forms", "Forms"),
            ("Buttons", "Buttons"),
        };

        public static string TitleOf(string folder)
        {
            if (folder == ShowcaseGroup) return "Showcase";
            foreach (var g in Groups) if (g.Folder == folder) return g.Title;
            return folder;
        }

        /// <summary>The showcase first, then every component grouped and sorted by name.</summary>
        public static List<GalleryEntry> Load()
        {
            var entries = new List<GalleryEntry>();
            var showcase = Resources.Load<TextAsset>(ResourceRoot + "Showcase");
            if (showcase != null) entries.Add(new GalleryEntry(ShowcaseGroup, "Operations dashboard", showcase.text));
            foreach (var (folder, _) in Groups)
            {
                var assets = Resources.LoadAll<TextAsset>(ResourceRoot + folder);
                foreach (var asset in assets.OrderBy(a => a.name, StringComparer.Ordinal))
                    entries.Add(new GalleryEntry(folder, asset.name, asset.text));
            }
            return entries;
        }
    }
}
