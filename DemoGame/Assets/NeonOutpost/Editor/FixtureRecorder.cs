using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OpenUI.Lang;
using OpenUI.Net;
using UnityEditor;
using UnityEngine;

namespace NeonOutpost.Editor
{
    /// <summary>
    /// Records the quartermaster's answers from the live model into replay fixtures
    /// (<c>Resources/NeonOutpost/Recordings/&lt;slug&gt;.txt</c>: a metadata line, then one
    /// <c>{"t": ms, "text": delta}</c> line per streamed chunk). Uses the package's Anthropic preset and
    /// <see cref="ChatStreamClient"/> with its default model, effort and fallback settings, and the game's
    /// system prompt. Each request is sent with the conversation so far, as the game does.
    /// <para>
    /// The key is read from the <c>ANTHROPIC_API_KEY</c> environment variable of the editor process only.
    /// <code>Unity.exe -batchmode -projectPath DemoGame -executeMethod NeonOutpost.Editor.FixtureRecorder.Record -neonRecord briefing,loadout</code>
    /// <c>FixtureRecorder.WritePrompt</c> writes the system prompt to <c>Logs/quartermaster-prompt.txt</c> (no API call).
    /// </para>
    /// </summary>
    public static class FixtureRecorder
    {
        public const string Folder = "Assets/NeonOutpost/Resources/" + RecordedAnswer.Folder;

        public static void WritePrompt()
        {
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/quartermaster-prompt.txt", QuartermasterPrompt.SystemPrompt(), new UTF8Encoding(false));
            Debug.Log("NeonOutpost: system prompt written (" + QuartermasterPrompt.SystemPrompt().Length + " chars).");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Validates every recording: parses it and reports errors and the components used.</summary>
        public static void Check()
        {
            bool ok = true;
            foreach (var r in QuartermasterRequest.Script)
            {
                var path = Folder + r.Slug + ".txt";
                if (!File.Exists(path))
                {
                    Debug.LogWarning("NeonOutpost: missing " + path);
                    ok = false;
                    continue;
                }
                ok &= Validate(r.Slug, RecordedAnswer.Parse(r.Slug, File.ReadAllText(path)).FullText);
            }
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        public static void Record()
        {
            var key = Environment.GetEnvironmentVariable(Quartermaster.KeyVariable);
            if (string.IsNullOrWhiteSpace(key))
            {
                Debug.LogError("NeonOutpost: set ANTHROPIC_API_KEY in the editor's environment to record fixtures.");
                if (Application.isBatchMode) EditorApplication.Exit(2);
                return;
            }
            var only = Arg("-neonRecord");
            var slugs = string.IsNullOrEmpty(only) ? null : new HashSet<string>(only.Split(','));
            var task = RecordAll(slugs);
            EditorApplication.update += Poll;

            void Poll()
            {
                if (!task.IsCompleted) return;
                EditorApplication.update -= Poll;
                if (task.IsFaulted) Debug.LogError("NeonOutpost: recording failed: " + task.Exception?.GetBaseException().Message);
                AssetDatabase.Refresh();
                if (Application.isBatchMode) EditorApplication.Exit(task.IsFaulted || !task.Result ? 1 : 0);
            }
        }

        private static async Task<bool> RecordAll(HashSet<string> slugs)
        {
            Directory.CreateDirectory(Folder);
            var history = new List<ChatMessage>();
            bool ok = true;
            foreach (var r in QuartermasterRequest.Script)
            {
                var path = Folder + r.Slug + ".txt";
                string answer;
                if (slugs == null || slugs.Contains(r.Slug))
                {
                    var messages = new List<ChatMessage>(history) { ChatMessage.User(r.Prompt) };
                    answer = await RecordOne(r, messages, path);
                    ok &= Validate(r.Slug, answer);
                }
                else
                {
                    answer = File.Exists(path) ? RecordedAnswer.Parse(r.Slug, File.ReadAllText(path)).FullText : null;
                    if (answer == null) throw new InvalidOperationException("Record '" + r.Slug + "' first: later answers are recorded with it in the history.");
                }
                history.Add(ChatMessage.User(r.Prompt));
                history.Add(ChatMessage.Assistant(answer));
            }
            return ok;
        }

        private static async Task<string> RecordOne(QuartermasterRequest r, List<ChatMessage> messages, string path)
        {
            CountCall();
            var client = ChatStreamClient.Anthropic(QuartermasterPrompt.SystemPrompt(), messages, new ChatRequestOptions
            {
                IdleTimeoutSeconds = 90,
                TimeoutSeconds = 600,
            });
            using (var recorder = new StreamRecorder(client))
            {
                while (await recorder.NextAsync(default) != null) { }
                var u = client.Usage;
                var meta = new JsonObjectBuilder()
                    .Add("slug", r.Slug)
                    .Add("prompt", r.Prompt)
                    .Add("model", client.ServedModel ?? client.Preset.DefaultModel)
                    .Add("stop_reason", client.StopReason ?? "")
                    .Add("fallbacks", client.FallbackCount)
                    .Add("history_turns", messages.Count - 1)
                    .Add("input_tokens", u?.InputTokens ?? 0)
                    .Add("output_tokens", u?.OutputTokens ?? 0)
                    .Add("recorded", DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                    .Build();
                var sb = new StringBuilder();
                sb.Append("{\"meta\":").Append(meta).Append("}\n");
                sb.Append(recorder.ToJsonl());
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                Debug.Log($"NeonOutpost: recorded {r.Slug}: {recorder.Chunks.Count} chunks, {recorder.Text.Length} chars, " +
                          $"{(recorder.Chunks.Count > 0 ? recorder.Chunks[recorder.Chunks.Count - 1].TimeMs : 0)} ms, model {client.ServedModel}, stop {client.StopReason}");
                return recorder.Text;
            }
        }

        private static bool Validate(string slug, string program)
        {
            var session = new OpenUISession(OpenUI.Components.StandardLibrary.Create());
            session.SetResponse(program, false);
            var errors = session.Errors.Where(e => !e.IsWarning).ToList();
            var types = new SortedSet<string>();
            Collect(session.Root, types);
            Debug.Log($"NeonOutpost: {slug}: {program.Length} chars, {errors.Count} errors; components: {string.Join(", ", types)}");
            foreach (var e in session.Errors) Debug.Log($"NeonOutpost:   {(e.IsWarning ? "warning" : "error")} {e.Code}: {e.Message}");
            session.Dispose();
            return errors.Count == 0;
        }

        private static void Collect(object value, SortedSet<string> types)
        {
            switch (value)
            {
                case ElementNode n:
                    types.Add(n.TypeName);
                    foreach (var kv in n.Props) Collect(kv.Value, types);
                    break;
                case OuiList list:
                    foreach (var v in list) Collect(v, types);
                    break;
                case OuiObject o:
                    foreach (var kv in o) Collect(kv.Value, types);
                    break;
            }
        }

        /// <summary>Keeps a running count of live calls in Logs/api-calls.txt (the recording budget).</summary>
        private static void CountCall()
        {
            Directory.CreateDirectory("Logs");
            const string file = "Logs/api-calls.txt";
            int n = File.Exists(file) && int.TryParse(File.ReadAllText(file).Trim(), out var c) ? c : 0;
            File.WriteAllText(file, (n + 1).ToString(CultureInfo.InvariantCulture));
            Debug.Log("NeonOutpost: live API call #" + (n + 1));
        }

        private static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        /// <summary>A tiny ordered JSON object writer for the metadata line.</summary>
        private sealed class JsonObjectBuilder
        {
            private readonly OuiObject _o = new OuiObject();
            public JsonObjectBuilder Add(string key, object value)
            {
                _o[key] = value is int i ? (double)i : value is long l ? (double)l : value;
                return this;
            }
            public string Build() => Json.Stringify(_o);
        }
    }
}
