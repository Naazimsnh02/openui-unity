using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Net;
using UnityEditor;
using UnityEngine;

namespace OpenUI.Editor.Net
{
    /// <summary>
    /// Sends the sample prompts with the standard OpenUI system prompt to the Anthropic preset and
    /// records each answer to <c>tests-data/recordings/&lt;slug&gt;.sse.jsonl</c> plus the full text
    /// <c>&lt;slug&gt;.oui</c>, so samples replay with no API key.
    /// Batchmode (no -quit; the method exits the editor when done):
    /// <c>Unity -batchmode -nographics -projectPath . -executeMethod OpenUI.Editor.Net.RecordSampleAnswers.Run [-openuiOnly slug1,slug2]</c>
    /// </summary>
    public static class RecordSampleAnswers
    {
        public const string SystemPromptPath = "Packages/com.naazimsnh02.openui/Runtime/Components/Resources/OpenUI/standard.prompt.txt";
        public const string OutputDirectory = "tests-data/recordings";

        public static readonly (string Slug, string Prompt)[] Prompts =
        {
            ("revenue-dashboard", "Show me a dashboard of our monthly revenue for 2025 with a chart and key stats"),
            ("signup-form", "Create a signup form with name, email, password, a plan choice and terms checkbox"),
            ("laptop-compare", "Compare three laptops for a game developer in a table with a recommendation"),
            ("tokyo-trip", "Plan a 3-day trip to Tokyo with a day-by-day itinerary"),
        };

        private static bool s_running;

        [MenuItem("OpenUI/Record Sample Answers (live, costs tokens)")]
        public static void RecordFromMenu()
        {
            if (s_running) { Debug.LogWarning("OpenUI: recording already running."); return; }
            if (!EditorUtility.DisplayDialog("Record sample answers",
                    $"Sends {Prompts.Length} live requests to the Anthropic API (claude-opus-5-5) and overwrites {OutputDirectory}. Continue?",
                    "Record", "Cancel")) return;
            _ = RecordAllAsync(null, exitWhenDone: false);
        }

        /// <summary>Batchmode entry point.</summary>
        public static void Run()
        {
            HashSet<string> only = null;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-openuiOnly")
                    only = new HashSet<string>(args[i + 1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            _ = RecordAllAsync(only, exitWhenDone: Application.isBatchMode);
        }

        private static async Task RecordAllAsync(HashSet<string> only, bool exitWhenDone)
        {
            s_running = true;
            int failures = 0;
            var total = new StreamUsage();
            try
            {
                var systemPrompt = File.ReadAllText(Path.GetFullPath(SystemPromptPath), Encoding.UTF8).Replace("\r\n", "\n");
                var outDir = Path.Combine(OpenUISecrets.ProjectRoot, OutputDirectory);
                Directory.CreateDirectory(outDir);

                foreach (var (slug, prompt) in Prompts)
                {
                    if (only != null && !only.Contains(slug)) continue;
                    try
                    {
                        var usage = await RecordOneAsync(systemPrompt, slug, prompt, outDir);
                        total.Add(usage);
                    }
                    catch (Exception e)
                    {
                        failures++;
                        Debug.LogError($"OpenUI record [{slug}] failed: {e.Message}");
                    }
                }
                Debug.Log($"OpenUI record: done, {failures} failure(s). Total usage: {total}. " +
                          $"Estimated cost at Opus 5.5 prices: ${total.EstimateCostUsdOpus55():0.0000}");
            }
            catch (Exception e)
            {
                failures++;
                Debug.LogError("OpenUI record: " + e.Message);
            }
            finally
            {
                s_running = false;
                AssetDatabase.Refresh();
                if (exitWhenDone) EditorApplication.Exit(failures == 0 ? 0 : 1);
            }
        }

        private static async Task<StreamUsage> RecordOneAsync(string systemPrompt, string slug, string prompt, string outDir)
        {
            var messages = new List<ChatMessage> { ChatMessage.User(prompt) };
            var client = ChatStreamClient.Anthropic(systemPrompt, messages,
                new ChatRequestOptions { ThrowOnRefusal = true });
            var jsonlPath = Path.Combine(outDir, slug + ".sse.jsonl");
            var tmpPath = jsonlPath + ".partial";
            var started = DateTime.UtcNow;
            Debug.Log($"OpenUI record [{slug}]: requesting…");

            string text;
            using (var raw = new StreamWriter(Path.Combine(outDir, slug + ".raw.sse.txt"), false, new UTF8Encoding(false)))
            using (var cts = new CancellationTokenSource(TimeSpan.FromMinutes(10)))
            using (var recorder = StreamRecorder.ToFile(client, tmpPath))
            {
                client.RawSseCapture = raw;
                while (await recorder.NextAsync(cts.Token) != null) { }
                text = recorder.Text;
            }

            if (File.Exists(jsonlPath)) File.Delete(jsonlPath);
            File.Move(tmpPath, jsonlPath);
            File.WriteAllText(Path.Combine(outDir, slug + ".oui"), text, new UTF8Encoding(false));

            var u = client.Usage;
            Debug.Log($"OpenUI record [{slug}]: {text.Length} chars in {(DateTime.UtcNow - started).TotalSeconds:0.0}s, " +
                      $"model {client.ServedModel}, stop {client.StopReason}, fallbacks {client.FallbackCount}; usage {u}; " +
                      $"est ${u.EstimateCostUsdOpus55():0.0000}");
            return u;
        }
    }
}
