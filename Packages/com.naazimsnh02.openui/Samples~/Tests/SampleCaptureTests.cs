using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenUI.Components.Charts;
using OpenUI.Net;
using OpenUI.Samples.ChatDemo;
using OpenUI.Samples.ComponentGallery;
using OpenUI.Samples.CustomComponent;
using OpenUI.Samples.WorldSpaceTerminal;
using OpenUI.UIToolkit;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace OpenUI.Samples.Tests
{
    /// <summary>
    /// Renders each sample into a RenderTexture and writes JPGs to Logs/sample-captures, to check
    /// the look. Explicit: needs a graphics device (no -nographics), run with
    /// <c>-testFilter OpenUI.Samples.Tests.SampleCaptureTests</c>.
    /// </summary>
    [Explicit]
    public class SampleCaptureTests
    {
        private readonly EditorAssetGuard _assets = new EditorAssetGuard();

        [OneTimeSetUp]
        public void GuardAssets() => _assets.Begin();

        [OneTimeTearDown]
        public void RestoreAssets() => _assets.End();

        private const int Width = 1920;
        private const int Height = 1080;
        private const float Scale = 1.2f; // 1600 x 900 logical pixels, like the samples' reference resolution

        private static string OutDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "sample-captures"));

        private sealed class Rig : IDisposable
        {
            public RenderTexture Texture;
            public PanelSettings Settings;
            public GameObject Go;
            public UIDocument Document;

            public Rig(string theme, int width = Width, int height = Height, float scale = Scale)
            {
                Texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                Settings = ScriptableObject.CreateInstance<PanelSettings>();
                Settings.targetTexture = Texture;
                Settings.scaleMode = PanelScaleMode.ConstantPixelSize;
                Settings.scale = scale;
                Settings.clearColor = true;
                Settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(theme);
                Assert.That(Settings.themeStyleSheet, Is.Not.Null, theme);
                Go = new GameObject("sample-capture");
                Document = Go.AddComponent<UIDocument>();
                Document.panelSettings = Settings;
            }

            public void Add(VisualElement element)
            {
                element.style.position = Position.Absolute;
                element.style.left = element.style.top = element.style.right = element.style.bottom = 0;
                Document.rootVisualElement.Add(element);
            }

            public void Dispose()
            {
                Object.DestroyImmediate(Go);
                Object.DestroyImmediate(Settings);
                Texture.Release();
                Object.DestroyImmediate(Texture);
            }
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                EditorApplication.QueuePlayerLoopUpdate();
                yield return null;
            }
        }

        private static IEnumerator Wait(Task task, int maxFrames = 2000)
        {
            for (int i = 0; i < maxFrames && !task.IsCompleted; i++)
            {
                EditorApplication.QueuePlayerLoopUpdate();
                yield return null;
            }
            if (task.IsFaulted) throw task.Exception;
        }

        private static void FinishCharts(VisualElement root) =>
            root.Query<ChartElement>().ForEach(c => c.FinishAnimations());

        private static void Save(RenderTexture rt, string file)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            Directory.CreateDirectory(OutDir);
            File.WriteAllBytes(Path.Combine(OutDir, file), tex.EncodeToJPG(88));
            Object.DestroyImmediate(tex);
        }

        [UnityTest]
        public IEnumerator ChatDemo()
        {
            using (var rig = new Rig(ChatDemoApp.ThemeResource))
            {
                var view = new ChatDemoView { AnimateAnswers = false };
                rig.Add(view);
                var controller = new ChatController(view, new ReplayBackend(speed: 0f));
                controller.ProviderHint = _ => "Offline replay: no ANTHROPIC_API_KEY found, so these are real claude-opus-5-5 answers replayed with their original streaming timing.";
                controller.Backend = controller.Backend;
                yield return Frames(8);
                Save(rig.Texture, "chat-empty.jpg");

                yield return Wait(controller.Send(ChatSuggestion.Defaults[0].Prompt));
                yield return Frames(6);
                FinishCharts(view);
                yield return Frames(6);
                Save(rig.Texture, "chat-dashboard.jpg");

                yield return Wait(controller.Send(ChatSuggestion.Defaults[2].Prompt));
                yield return Frames(6);
                FinishCharts(view);
                view.Answers.Last().ShowSource(true);
                yield return Frames(4);
                view.ScrollToBottom();
                yield return Frames(6);
                Save(rig.Texture, "chat-laptops.jpg");

                view.Theme = ThemeMode.Light;
                yield return Frames(6);
                Save(rig.Texture, "chat-laptops-light.jpg");

                // Mid-stream: half of the trip answer.
                controller.NewChat();
                view.Theme = ThemeMode.Dark;
                var trip = Resources.Load<TextAsset>(ReplayBackend.ResourceFolder + "tokyo-trip").text;
                var full = new SseRecordingStream(trip).FullText;
                var user = ChatTurn.User(ChatSuggestion.Defaults[3].Prompt);
                view.AddUserMessage(user);
                var answer = view.AddAssistantMessage();
                answer.Answer.Library = controller.Library;
                answer.Answer.Components = controller.Components;
                answer.SetWaiting(false);
                answer.SetBanner("Offline replay · real claude-opus-5-5 stream, original timing");
                answer.Answer.SetResponse(full.Substring(0, full.Length * 45 / 100), true);
                answer.SetStatus("Streaming  ·  " + (full.Length * 45 / 100).ToString("N0") + " chars  ·  3.1 s", "streaming");
                view.SetBusy(true);
                yield return Frames(8);
                Save(rig.Texture, "chat-streaming.jpg");
                view.SetBusy(false);
                controller.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator Gallery()
        {
            using (var rig = new Rig(GalleryApp.ThemeResource))
            {
                var view = new GalleryView();
                view.View.AnimateEntries = false;
                view.Select(view.Entries[0]);
                rig.Add(view);
                yield return Frames(8);
                FinishCharts(view);
                yield return Frames(4);
                Save(rig.Texture, "gallery-showcase.jpg");

                view.Select(view.Entries.First(e => e.Name == "BarChart"));
                yield return Frames(6);
                FinishCharts(view);
                yield return Frames(4);
                Save(rig.Texture, "gallery-barchart.jpg");

                view.Theme = ThemeMode.Light;
                view.Select(view.Entries.First(e => e.Name == "Form"));
                yield return Frames(8);
                Save(rig.Texture, "gallery-form-light.jpg");
                view.View.ClearAnswer();
            }
        }

        [UnityTest]
        public IEnumerator CustomComponent()
        {
            using (var rig = new Rig(CustomComponentApp.ThemeResource))
            {
                var view = new CustomComponentView();
                view.View.AnimateEntries = false;
                rig.Add(view);
                yield return Wait(view.Replay(0f));
                yield return Frames(6);
                for (int i = 0; i < 6; i++)
                {
                    ModelViewer.RenderAll();
                    yield return Frames(2);
                }
                Save(rig.Texture, "custom-component.jpg");
                view.View.ClearAnswer();
            }
        }

        [UnityTest]
        public IEnumerator TerminalScreenFlat()
        {
            using (var rig = new Rig(TerminalShowcase.ThemeResource, 1280, 800, 1f))
            {
                var components = OpenUI.Components.StandardLibrary.CreateRegistry();
                var screen = new TerminalScreen(OpenUI.Components.StandardLibrary.Create(), components);
                screen.View.AnimateEntries = false;
                rig.Add(screen);
                screen.SetPrompt(TerminalShowcase.Playlist[1].Prompt);
                var text = Resources.Load<TextAsset>("OpenUISamples/WorldSpaceTerminal/Recordings/" + TerminalShowcase.Playlist[1].Slug).text;
                screen.View.SetResponse(new SseRecordingStream(text).FullText, false);
                yield return Frames(10);
                FinishCharts(screen);
                yield return Frames(4);
                Save(rig.Texture, "terminal-flat.jpg");
            }
        }

        [UnityTest]
        public IEnumerator WorldSpaceTerminal()
        {
            var go = new GameObject("terminal-capture");
            var showcase = go.AddComponent<TerminalShowcase>();
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            try
            {
                showcase.Build();
                showcase.Screen.View.AnimateEntries = false;
                showcase.ShowNow(TerminalShowcase.Playlist[1]);
                yield return Frames(10);
                FinishCharts(showcase.Screen);
                yield return Frames(6);
                var view = showcase.Screen.View;
                File.WriteAllText(Path.Combine(OutDir, "terminal-diag.txt"),
                    "elements=" + view.Content.Query<VisualElement>().ToList().Count
                    + " view=" + view.layout + " content=" + view.Content.layout
                    + " screen=" + showcase.Screen.layout + " panel=" + (showcase.Screen.panel != null)
                    + " errors=" + view.Errors.Count + " classes=" + string.Join(",", view.GetClasses())
                    + " opacity=" + view.resolvedStyle.opacity + " color=" + view.resolvedStyle.color);
                var cam = showcase.Environment.Camera;
                cam.targetTexture = rt;
                foreach (var t in new[] { 0f, 9f })
                {
                    showcase.PlaceCamera(t);
                    cam.Render();
                    yield return Frames(2);
                    cam.Render();
                    Save(rt, "terminal-" + (int)t + ".jpg");
                }
                showcase.ShowNow(TerminalShowcase.Playlist[0]);
                yield return Frames(30);
                showcase.PlaceCamera(14f);
                cam.Render();
                Save(rt, "terminal-outfitter.jpg");
                showcase.ShowNow(TerminalShowcase.Playlist[3], streaming: true, fraction: 0.4f);
                yield return Frames(10);
                showcase.PlaceCamera(4f);
                cam.Render();
                Save(rt, "terminal-streaming.jpg");
                cam.targetTexture = null;
            }
            finally
            {
                showcase.Teardown();
                Object.DestroyImmediate(go);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }
    }
}
