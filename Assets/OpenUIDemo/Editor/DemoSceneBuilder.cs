using System.Collections.Generic;
using System.IO;
using OpenUI.Demo;
using OpenUI.Samples.ChatDemo;
using OpenUI.Samples.ComponentGallery;
using OpenUI.Samples.CustomComponent;
using OpenUI.Samples.WorldSpaceTerminal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenUI.Demo.Editor
{
    /// <summary>
    /// Dev-only: writes the four sample scenes, each a camera plus one bootstrap component (the
    /// samples build their UI in code), into Samples~ (what Package Manager users import) and into
    /// Assets/OpenUIDemo (this repo's demo project and build). Batchmode:
    /// <c>Unity -batchmode -quit -projectPath . -executeMethod OpenUI.Demo.Editor.DemoSceneBuilder.BuildAll</c>
    /// </summary>
    public static class DemoSceneBuilder
    {
        public const string SamplesRoot = "Packages/com.naazimsnh02.openui.samples";
        public const string DemoRoot = "Assets/OpenUIDemo";

        [MenuItem("OpenUI/Dev/Rebuild Sample Scenes")]
        public static void BuildAll()
        {
            var demoScenes = new List<EditorBuildSettingsScene>();
            demoScenes.Add(Build<ChatDemoApp>("ChatDemo", "Chat Demo", worldScene: false, DemoSceneBootstrap.Sample.ChatDemo));
            demoScenes.Add(Build<GalleryApp>("ComponentGallery", "Component Gallery", worldScene: false, DemoSceneBootstrap.Sample.ComponentGallery));
            demoScenes.Add(Build<CustomComponentApp>("CustomComponent", "Custom Component", worldScene: false, DemoSceneBootstrap.Sample.CustomComponent));
            demoScenes.Add(Build<TerminalShowcase>("WorldSpaceTerminal", "World Space Terminal", worldScene: true, DemoSceneBootstrap.Sample.WorldSpaceTerminal));
            EditorBuildSettings.scenes = demoScenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("OpenUI: sample scenes rebuilt.");
        }

        private static EditorBuildSettingsScene Build<T>(string sample, string objectName, bool worldScene, DemoSceneBootstrap.Sample demoSample) where T : MonoBehaviour
        {
            string demoPath = null;
            foreach (var path in new[] { SamplesRoot + "/" + sample + "/" + sample + ".unity", DemoRoot + "/" + sample + ".unity" })
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
                var camera = cameraGo.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = worldScene ? new Color(0.015f, 0.025f, 0.04f) : new Color(0.035f, 0.035f, 0.043f);
                cameraGo.AddComponent<AudioListener>();
                if (worldScene) cameraGo.transform.position = new Vector3(0f, 2.5f, -4f);
                // The shipped scene references the sample's script asset; the repo's demo copy cannot (see
                // LinkScriptAsset) and adds the sample at load time through DemoSceneBootstrap instead.
                bool shipped = path.StartsWith(SamplesRoot + "/", System.StringComparison.Ordinal);
                var go = new GameObject(objectName);
                MonoBehaviour component;
                if (shipped) component = go.AddComponent<T>();
                else
                {
                    var bootstrap = go.AddComponent<DemoSceneBootstrap>();
                    bootstrap.sample = demoSample;
                    component = bootstrap;
                }
                var script = shipped ? LinkScriptAsset(component) : MonoScript.FromMonoBehaviour(component);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException("OpenUI: could not save " + path);
                VerifyScriptReference(path, script);
                demoPath = path;
            }
            return new EditorBuildSettingsScene(demoPath, true);
        }

        /// <summary>
        /// Points the component at its script asset (<c>Samples~/.../Scripts/T.cs</c>). In this repo the
        /// samples are mounted from a folder ending in <c>~</c> (Packages/manifest.json), and Unity imports
        /// those scripts without their class (MonoScript m_Type 2, empty m_ClassName), so
        /// <see cref="MonoScript.FromMonoBehaviour"/> returns a temporary MonoScript and a saved scene embeds
        /// it (<c>--- !u!115 MonoScript</c>, no guid). Package Manager copies the sample into the user's
        /// Assets, where only a guid reference is right: setting <c>m_Script</c> to the asset makes the scene
        /// store <c>{fileID: 11500000, guid: &lt;script .meta guid&gt;, type: 3}</c>.
        /// In this project such a guid reference loads as a null component, and an embedded MonoScript
        /// resolves only when it is deserialized before the component (it depends on the random fileIDs),
        /// so the repo's own demo copies (<c>Assets/OpenUIDemo</c>, never shipped) hold a
        /// <see cref="DemoSceneBootstrap"/> instead, an ordinary Assets script that adds the sample on load.
        /// </summary>
        private static MonoScript LinkScriptAsset(MonoBehaviour component)
        {
            var type = component.GetType();
            MonoScript script = null;
            foreach (var guid in AssetDatabase.FindAssets(type.Name + " t:MonoScript", new[] { SamplesRoot }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != type.Name) continue;
                var candidate = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (candidate != null && candidate.text.Contains("namespace " + type.Namespace)) script = candidate;
            }
            if (script == null) throw new FileNotFoundException("OpenUI: no script asset for " + type.FullName + " under " + SamplesRoot);
            var so = new SerializedObject(component);
            so.FindProperty("m_Script").objectReferenceValue = script;
            so.ApplyModifiedPropertiesWithoutUndo();
            return script;
        }

        /// <summary>Fails the rebuild if the saved scene does not reference the script asset by guid.</summary>
        private static void VerifyScriptReference(string scenePath, MonoScript script)
        {
            var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
            var yaml = File.ReadAllText(scenePath);
            if (yaml.Contains("MonoScript:") || !yaml.Contains("m_Script: {fileID: 11500000, guid: " + guid + ", type: 3}"))
                throw new InvalidDataException("OpenUI: " + scenePath + " does not reference " + script.name + ".cs by guid " + guid);
        }
    }
}
