using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Components
{
    /// <summary>Builders and a parse-evaluate-render pipeline for the Cards, DataDisplay and Tables tests.</summary>
    internal static class D3
    {
        /// <summary>A view over the standard library and the full standard registry (no stand-ins).</summary>
        public static OpenUIView View() => Programs.View();

        /// <summary>An element from a named statement.</summary>
        public static ElementNode S(string id, string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, StatementId = id, ComponentId = id, Props = Obj(props) };

        /// <summary>An inline element.</summary>
        public static ElementNode I(string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, Props = Obj(props) };

        public static OuiObject Obj(params (string, object)[] props)
        {
            var o = new OuiObject();
            foreach (var (k, v) in props) o[k] = v;
            return o;
        }

        public static OuiList List(params object[] items) => new OuiList(items);

        /// <summary>A root that renders <paramref name="child"/> (a bare root is fine: the tree draws any element).</summary>
        public static T Find<T>(OpenUIView view, string statementId) where T : class => view.Tree.Find(statementId) as T;

        public static void AssertNoRenderErrors(OpenUIView view, string context)
        {
            var errors = view.Tree.RenderErrors;
            Assert.That(errors.Count, Is.EqualTo(0),
                context + ": " + string.Join("; ", errors.Select(e => $"{e.Component}/{e.StatementId}: {e.Message}")));
        }

        /// <summary>The whole program at once through <see cref="OpenUIView.SetResponse"/> and the real session.</summary>
        public static void RenderBatch(OpenUIView view, string text) => Programs.Batch(view, text);

        /// <summary>
        /// Streams <paramref name="text"/> through <see cref="OpenUIView.AppendChunk"/> (one flush per
        /// chunk) and <see cref="OpenUIView.Complete"/>, checking render errors after each chunk.
        /// </summary>
        public static void RenderStreamed(OpenUIView view, string text, int chunkSize, System.Action<int> afterChunk = null) =>
            Programs.Stream(view, text, chunkSize, step =>
            {
                AssertNoRenderErrors(view, "chunk " + step);
                afterChunk?.Invoke(step);
            });

        /// <summary>The repository's tests-data folder, found from this source file.</summary>
        public static string TestsData([CallerFilePath] string here = "")
        {
            // An installed package is compiled from Library/PackageCache with a relative path: make it
            // absolute, and stop at the root ("" would throw in Path.GetDirectoryName on Mono).
            var dir = Path.GetDirectoryName(Path.GetFullPath(here));
            while (!string.IsNullOrEmpty(dir) && !Directory.Exists(Path.Combine(dir, "tests-data"))) dir = Path.GetDirectoryName(dir);
            if (string.IsNullOrEmpty(dir)) dir = null;
            return dir == null ? null : Path.Combine(dir, "tests-data");
        }

        public static IEnumerable<T> All<T>(VisualElement root) where T : VisualElement => root.Query<T>().ToList();
    }
}
