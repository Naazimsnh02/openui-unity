using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NeonOutpost.Editor
{
    /// <summary>
    /// One-time project setup, kept as code so the project can be rebuilt from a clean checkout:
    /// the URP asset (Forward+, HDR, MSAA), material templates that keep URP shaders in player builds,
    /// linear color space and the main scene. Run from <b>Neon Outpost &gt; Rebuild project setup</b> or
    /// <c>-executeMethod NeonOutpost.Editor.ProjectSetup.Run</c>.
    /// </summary>
    public static class ProjectSetup
    {
        public const string SettingsFolder = "Assets/NeonOutpost/Settings";
        public const string TemplateFolder = "Assets/NeonOutpost/Resources/NeonOutpost/Materials";
        public const string ScenePath = "Assets/Scenes/NeonOutpost.unity";

        [MenuItem("Neon Outpost/Rebuild project setup")]
        public static void Run()
        {
            Directory.CreateDirectory(SettingsFolder);
            Directory.CreateDirectory(TemplateFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));

            var pipeline = CreatePipeline();
            GraphicsSettings.defaultRenderPipeline = pipeline;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = null; // use the default above at every level
            }
            QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, false);

            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.companyName = "Naazimsnh02";
            PlayerSettings.productName = "Neon Outpost";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.runInBackground = true;

            CreateTemplates();
            CreateScene();
            AssetDatabase.SaveAssets();
            Debug.Log("NeonOutpost: project setup done.");
        }

        private static UniversalRenderPipelineAsset CreatePipeline()
        {
            const string rendererPath = SettingsFolder + "/NeonOutpost_Renderer.asset";
            const string assetPath = SettingsFolder + "/NeonOutpost_URP.asset";

            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, rendererPath);
            }
            renderer.renderingMode = RenderingMode.ForwardPlus;
            EditorUtility.SetDirty(renderer);

            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (asset == null)
            {
                asset = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(asset, assetPath);
            }
            asset.supportsHDR = true;
            asset.msaaSampleCount = 4;
            asset.shadowDistance = 90f;
            asset.shadowCascadeCount = 2;
            asset.supportsCameraDepthTexture = true;
            asset.renderScale = 1f;
            var so = new SerializedObject(asset);
            SetInt(so, "m_MainLightShadowmapResolution", 4096);
            SetInt(so, "m_AdditionalLightsShadowmapResolution", 2048);
            SetBool(so, "m_AdditionalLightShadowsSupported", true);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetInt(so, "m_AdditionalLightsPerObjectLimit", 8);
            SetInt(so, "m_ColorGradingMode", 1); // HDR grading
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void SetInt(SerializedObject so, string name, int value)
        {
            var p = so.FindProperty(name);
            if (p != null) p.intValue = value;
            else Debug.LogWarning("NeonOutpost: URP property not found: " + name);
        }

        private static void SetBool(SerializedObject so, string name, bool value)
        {
            var p = so.FindProperty(name);
            if (p != null) p.boolValue = value;
            else Debug.LogWarning("NeonOutpost: URP property not found: " + name);
        }

        /// <summary>Materials loaded from Resources at runtime, so their URP shaders ship in builds.</summary>
        private static void CreateTemplates()
        {
            Template("Lit", "Universal Render Pipeline/Lit");
            Template("Unlit", "Universal Render Pipeline/Unlit");
        }

        private static void Template(string name, string shaderName)
        {
            var path = TemplateFolder + "/" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError("NeonOutpost: shader not found: " + shaderName);
                return;
            }
            AssetDatabase.CreateAsset(new Material(shader) { name = name }, path);
        }

        private static void CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var game = new GameObject("Neon Outpost");
            game.AddComponent<OutpostGame>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
