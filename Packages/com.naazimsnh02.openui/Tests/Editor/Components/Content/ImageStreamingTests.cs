using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenUI.Components;
using UnityEngine.Networking;

namespace OpenUI.UIToolkit.Tests.Components
{
    /// <summary>
    /// While an answer streams an image URL grows a few characters at a time: components must not
    /// request each prefix, only the final URL once the stream completes.
    /// </summary>
    public class ImageStreamingTests
    {
        private Func<string, UnityWebRequest> _factory;
        private readonly List<string> _requested = new List<string>();

        [SetUp]
        public void SetUp()
        {
            ErrorBoundary.LogExceptions = false;
            _factory = ImageLoader.Shared.RequestFactory;
            _requested.Clear();
            ImageLoader.Shared.RequestFactory = url =>
            {
                _requested.Add(url);
                // Unroutable: the request fails without touching the network.
                return new UnityWebRequest("https://127.0.0.1:9/x.png", UnityWebRequest.kHttpVerbGET);
            };
            ImageLoader.Shared.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            ImageLoader.Shared.RequestFactory = _factory;
            ErrorBoundary.LogExceptions = true;
        }

        [TestCase("root = Image(\"Harbour at dusk\", \"https://example.invalid/stream-test/harbour.jpg\")")]
        [TestCase("root = ImageBlock(\"https://example.invalid/stream-test/block.jpg\", \"A block\")")]
        [TestCase("root = ListBlock([ListItem(\"Row\", \"Sub\", {src: \"https://example.invalid/stream-test/row.jpg\", alt: \"r\"})], \"image\")")]
        [TestCase("root = VisualCardItem(BoldText(\"text\", \"Title\", \"Sub\"), \"v\", \"https://example.invalid/stream-test/card.jpg\", null, \"bg\")")]
        public void ImagesBindOnlyTheFinalUrlAfterTheStream(string program)
        {
            var library = StandardLibrary.Create();
            var view = new OpenUIView { Library = library, Components = StandardLibrary.CreateRegistry(library), AnimateEntries = false, ShowDiagnostics = false };
            for (int i = 0; i < program.Length; i += 4)
            {
                view.AppendChunk(program.Substring(i, Math.Min(4, program.Length - i)));
                view.Flush();
            }
            Assert.That(_requested, Is.Empty, "no request while streaming");
            view.Complete();
            view.Flush();
            Assert.That(_requested.Count, Is.EqualTo(1), "the final URL is requested once the stream completes: " + string.Join(", ", _requested));
            Assert.That(_requested[0], Does.EndWith(".jpg"));
            view.ClearAnswer();
        }
    }
}
