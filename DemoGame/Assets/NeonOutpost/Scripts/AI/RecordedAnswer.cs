using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.Net;
using UnityEngine;

namespace NeonOutpost
{
    /// <summary>
    /// A real model answer recorded with its chunk timing (<c>.sse.jsonl</c>: one <c>{"t": ms, "text": delta}</c>
    /// per line, metadata lines first), loaded from <c>Resources/NeonOutpost/Recordings/&lt;slug&gt;.txt</c>.
    /// </summary>
    public sealed class RecordedAnswer
    {
        public const string Folder = "NeonOutpost/Recordings/";

        public RecordedAnswer(string slug, IReadOnlyList<RecordedChunk> chunks, OuiObject meta)
        {
            Slug = slug;
            Chunks = chunks;
            Meta = meta ?? new OuiObject();
        }

        public string Slug { get; }
        public IReadOnlyList<RecordedChunk> Chunks { get; }

        /// <summary>The recording's metadata line (model, stop reason, usage), if any.</summary>
        public OuiObject Meta { get; }

        public string Model => Meta["model"] as string ?? "claude-opus-5-5";

        public string FullText
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                foreach (var c in Chunks) sb.Append(c.Text);
                return sb.ToString();
            }
        }

        public static RecordedAnswer Load(string slug)
        {
            var asset = Resources.Load<TextAsset>(Folder + slug);
            if (asset == null) return null;
            return Parse(slug, asset.text);
        }

        public static RecordedAnswer Parse(string slug, string jsonl)
        {
            OuiObject meta = null;
            foreach (var line in jsonl.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || !trimmed.StartsWith("{\"meta\"")) continue;
                if (Json.Parse(trimmed) is OuiObject o) meta = o["meta"] as OuiObject;
                break;
            }
            return new RecordedAnswer(slug, SseRecordingStream.Parse(jsonl), meta);
        }
    }
}
