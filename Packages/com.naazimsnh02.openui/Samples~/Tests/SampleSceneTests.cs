using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenUI.Samples.ChatDemo;
using OpenUI.Samples.ComponentGallery;
using OpenUI.Samples.CustomComponent;
using OpenUI.Samples.WorldSpaceTerminal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenUI.Samples.Tests
{
    /// <summary>
    /// Each sample scene stores its bootstrap component as a guid reference to the script's .meta
    /// (<c>{fileID: 11500000, guid: ..., type: 3}</c>), not as an embedded MonoScript (which resolves
    /// only in the project that wrote it, and there only when it happens to be deserialized first), and
    /// opens with that component and no missing scripts.
    /// <para>
    /// In this repository the samples are mounted from <c>Samples~</c>, where Unity imports the scripts
    /// without their classes: there the shipped scenes are checked as YAML only, and the repo's demo
    /// copies in <c>Assets/OpenUIDemo</c> (a <c>DemoSceneBootstrap</c> that adds the sample on load) are
    /// opened instead. In a project that imported the samples, the imported scenes are opened.
    /// </para>
    /// </summary>
    public class SampleSceneTests
    {
        private const string DevDemoFolder = "Assets/OpenUIDemo/";
        private const string DevBootstrap = "DemoSceneBootstrap";

        private static readonly (string Sample, Type Component)[] Scenes =
        {
            ("ChatDemo", typeof(ChatDemoApp)),
            ("ComponentGallery", typeof(GalleryApp)),
            ("CustomComponent", typeof(CustomComponentApp)),
            ("WorldSpaceTerminal", typeof(TerminalShowcase)),
        };

        private static IEnumerable<TestCaseData> SceneCases()
        {
            foreach (var (sample, component) in Scenes)
                yield return new TestCaseData(sample, component).SetName("SampleSceneHasNoMissingScripts(" + sample + ")");
        }

        /// <summary>Every copy of the scene this project has: the package sample (wherever it was imported) and the repo demo.</summary>
        private static List<string> ScenePaths(string sample)
        {
            var paths = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets(sample + " t:Scene"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == sample) paths.Add(path);
            }
            // FindAssets does not search local packages' folders in every Unity version.
            foreach (var path in new[] { "Packages/com.naazimsnh02.openui.samples/" + sample + "/" + sample + ".unity", DevDemoFolder + sample + ".unity" })
                if (!paths.Contains(path) && File.Exists(path)) paths.Add(path);
            return paths;
        }

        [TestCaseSource(nameof(SceneCases))]
        public void SampleSceneHasNoMissingScripts(string sample, Type component)
        {
            var paths = ScenePaths(sample);
            if (paths.Count == 0) Assert.Ignore(sample + ".unity is not in this project");
            var script = FindScript(component.Name, component.Namespace);
            Assert.That(script, Is.Not.Null, "script asset of " + component.Name);
            bool classResolves = script.GetClass() == component;
            int opened = 0;

            foreach (var path in paths)
            {
                bool devDemo = path.StartsWith(DevDemoFolder, StringComparison.Ordinal);
                var expected = devDemo ? FindScript(DevBootstrap, "OpenUI.Demo") : script;
                Assert.That(expected, Is.Not.Null, "script asset referenced by " + path);
                var yaml = File.ReadAllText(path);
                Assert.That(yaml, Does.Not.Contain("MonoScript:"), path + " embeds a MonoScript");
                var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(expected));
                Assert.That(yaml, Does.Contain("m_Script: {fileID: 11500000, guid: " + guid + ", type: 3}"),
                    path + " does not reference " + AssetDatabase.GetAssetPath(expected) + " by guid");
                if (!devDemo && !classResolves) continue; // the repo's Samples~ mount: YAML only

                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    int missing = 0, nulls = 0, found = 0;
                    foreach (var root in scene.GetRootGameObjects())
                    {
                        missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(root);
                        foreach (var c in root.GetComponentsInChildren<Component>(true))
                        {
                            if (c == null) nulls++;
                            else if (devDemo ? c.GetType().Name == DevBootstrap && BootstrapSample(c) == SampleIndex(sample) : component.IsInstanceOfType(c)) found++;
                        }
                    }
                    Assert.That(missing, Is.EqualTo(0), path + ": missing scripts");
                    Assert.That(nulls, Is.EqualTo(0), path + ": components that did not load");
                    Assert.That(found, Is.EqualTo(1), path + ": " + (devDemo ? DevBootstrap + " for " + sample : component.Name));
                    opened++;
                }
                finally
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
            Assert.That(opened, Is.GreaterThan(0), "no copy of " + sample + ".unity could be opened");
        }

        /// <summary>The sample a DemoSceneBootstrap adds: its <c>sample</c> enum, declared in the order of <see cref="Scenes"/>.</summary>
        private static int BootstrapSample(Component bootstrap)
        {
            var property = new SerializedObject(bootstrap).FindProperty("sample");
            return property == null ? -1 : property.intValue;
        }

        private static int SampleIndex(string sample) => Array.FindIndex(Scenes, s => s.Sample == sample);

        private static MonoScript FindScript(string name, string ns)
        {
            foreach (var guid in AssetDatabase.FindAssets(name + " t:MonoScript"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != name) continue;
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (script != null && script.text.Contains("namespace " + ns)) return script;
            }
            return null;
        }
    }
}
