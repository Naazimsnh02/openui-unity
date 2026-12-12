using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests
{
    /// <summary>
    /// Runs OpenUI Lang programs the way a host does: through <see cref="OpenUIView.SetResponse"/> or
    /// <see cref="OpenUIView.AppendChunk"/> + <see cref="OpenUIView.Complete"/>, with the real
    /// <see cref="OpenUISession"/>, the standard library and the standard registry.
    /// </summary>
    internal static class Programs
    {
        /// <summary>A view over the standard library. Session continuations run on <paramref name="sync"/> when given.</summary>
        public static OpenUIView View(ComponentRegistry registry = null, SynchronizationContext sync = null) => new OpenUIView
        {
            Library = StandardLibrary.Create(),
            Components = registry ?? StandardLibrary.CreateRegistry(),
            ShowDiagnostics = false,
            AnimateEntries = false,
            SessionOptions = new SessionOptions { SynchronizationContext = sync ?? new ManualSynchronizationContext() },
        };

        /// <summary>Flushes until state changes made during rendering (defaults, validation) have been drawn.</summary>
        public static void Settle(OpenUIView view)
        {
            for (int i = 0; i < 4; i++) view.Flush();
        }

        /// <summary>The whole answer at once (a stored message).</summary>
        public static void Batch(OpenUIView view, string text)
        {
            view.SetResponse(text, false);
            Settle(view);
        }

        /// <summary>Streams <paramref name="text"/> in chunks of <paramref name="chunkSize"/>, one flush per chunk, then completes.</summary>
        public static void Stream(OpenUIView view, string text, int chunkSize, Action<int> afterChunk = null) =>
            Stream(view, Chunks(text, chunkSize), afterChunk);

        /// <summary>Streams the given chunks, one flush per chunk (one frame each), then completes.</summary>
        public static void Stream(OpenUIView view, IEnumerable<string> chunks, Action<int> afterChunk = null)
        {
            int step = 0;
            foreach (var chunk in chunks)
            {
                view.AppendChunk(chunk);
                view.Flush();
                afterChunk?.Invoke(step++);
            }
            view.Complete();
            Settle(view);
        }

        /// <summary>Random chunk sizes between 3 and 14, seeded, like a bursty network.</summary>
        public static IEnumerable<string> RandomChunks(string text, int seed)
        {
            var rng = new Random(seed);
            for (int i = 0; i < text.Length;)
            {
                int n = Math.Min(text.Length - i, 3 + rng.Next(12));
                yield return text.Substring(i, n);
                i += n;
            }
        }

        public static IEnumerable<string> Chunks(string text, int size)
        {
            for (int i = 0; i < text.Length; i += size) yield return text.Substring(i, Math.Min(size, text.Length - i));
        }

        public static void AssertNoRenderErrors(OpenUIView view, string context)
        {
            var errors = view.Tree.RenderErrors;
            Assert.That(errors, Is.Empty, context + ": " + string.Join("; ", errors.Select(e => $"{e.Component}/{e.StatementId}: {e.Message}")));
        }

        /// <summary>No errors at all: parser, runtime, query and render.</summary>
        public static void AssertNoErrors(OpenUIView view, string context)
        {
            var errors = view.Errors.Where(e => !e.IsWarning).ToList();
            Assert.That(errors, Is.Empty, context + ": " + string.Join("; ", errors.Select(e => $"{e.Code} {e.Component}/{e.StatementId}: {e.Message}")));
        }

        /// <summary>
        /// The shape of the drawn UI: element types and nesting of the content, ignoring text, values
        /// and styling. Two renders of the same program have the same shape.
        /// </summary>
        public static string Shape(VisualElement root)
        {
            var sb = new StringBuilder();
            Shape(root, sb, 0);
            return sb.ToString();
        }

        private static void Shape(VisualElement e, StringBuilder sb, int depth)
        {
            sb.Append(' ', depth).Append(e.GetType().Name).Append('\n');
            foreach (var child in e.Children()) Shape(child, sb, depth + 1);
        }

        /// <summary>The repository's tests-data folder, found from this source file; ignores the test when absent.</summary>
        public static string TestsData([CallerFilePath] string here = "")
        {
            // An installed package is compiled from Library/PackageCache with a relative path: make it
            // absolute, and stop at the root ("" would throw in Path.GetDirectoryName on Mono).
            var dir = Path.GetDirectoryName(Path.GetFullPath(here));
            while (!string.IsNullOrEmpty(dir) && !Directory.Exists(Path.Combine(dir, "tests-data"))) dir = Path.GetDirectoryName(dir);
            if (string.IsNullOrEmpty(dir)) dir = null;
            if (dir == null) Assert.Ignore("tests-data not found next to the package");
            return Path.Combine(dir, "tests-data");
        }

        /// <summary>Counts elements of <paramref name="type"/> in an evaluated tree (props included).</summary>
        public static int Count(object value, string type, int depth = 0)
        {
            if (value == null || depth > 64) return 0;
            switch (value)
            {
                case ElementNode e:
                {
                    int n = e.TypeName == type ? 1 : 0;
                    if (e.Props != null)
                        foreach (var k in e.Props.Keys) n += Count(e.Props[k], type, depth + 1);
                    return n;
                }
                case OuiList list:
                    return list.Sum(item => Count(item, type, depth + 1));
                case OuiObject obj:
                    return obj.Keys.Sum(k => Count(obj[k], type, depth + 1));
                default:
                    return 0;
            }
        }
    }

    /// <summary>Queues posted continuations until the test runs them: deterministic async in EditMode.</summary>
    internal sealed class ManualSynchronizationContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback, object)> _queue = new Queue<(SendOrPostCallback, object)>();

        public int Pending
        {
            get { lock (_queue) return _queue.Count; }
        }

        public override void Post(SendOrPostCallback d, object state)
        {
            lock (_queue) _queue.Enqueue((d, state));
        }

        public override void Send(SendOrPostCallback d, object state) => d(state);

        /// <summary>Runs every queued continuation, including the ones they queue.</summary>
        public int RunAll()
        {
            int n = 0;
            while (true)
            {
                (SendOrPostCallback d, object state) next;
                lock (_queue)
                {
                    if (_queue.Count == 0) return n;
                    next = _queue.Dequeue();
                }
                next.d(next.state);
                n++;
            }
        }
    }
}
