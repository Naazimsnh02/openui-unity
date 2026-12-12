using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace OpenUI.UIToolkit.Tests.Gallery
{
    /// <summary>
    /// Regenerates the package's dynamic font assets (developer tool, not part of the runtime):
    /// <list type="bullet">
    /// <item><c>Runtime/UIToolkit/Resources/OpenUI/fonts/Inter SDF.asset</c>: the body font (Inter Regular,
    /// with Inter SemiBold as its bold weight), set on <c>.oui-view</c> in base.uss.</item>
    /// </list>
    /// Run: <c>tools/unity.ps1 -batchmode -nographics -quit -projectPath . -executeMethod OpenUI.UIToolkit.Tests.Gallery.FontAssetGenerator.Generate -logFile Logs/fonts.log</c>
    /// </summary>
    public static class FontAssetGenerator
    {
        private const string Package = "Packages/com.naazimsnh02.openui/";
        private const string InterDir = Package + "Runtime/UIToolkit/Resources/OpenUI/fonts/";

        public static void Generate()
        {
            var semiBold = Create(InterDir + "Inter-SemiBold.ttf", InterDir + "Inter-SemiBold SDF.asset");
            var regular = Create(InterDir + "Inter-Regular.ttf", InterDir + "Inter SDF.asset");
            // The getter returns the asset's own array.
            var table = regular.fontWeightTable;
            // Weight 600 (semibold) and 700 (bold, what -unity-font-style: bold asks for) use SemiBold,
            // like react-ui's 600 headings.
            table[6].regularTypeface = semiBold;
            table[7].regularTypeface = semiBold;
            EditorUtility.SetDirty(regular);
            AssetDatabase.SaveAssets();
            Debug.Log("[FontAssetGenerator] done");
        }

        private static FontAsset Create(string ttf, string path)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(ttf) ?? throw new FileNotFoundException(ttf);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (AssetDatabase.LoadAssetAtPath<FontAsset>(path) != null) AssetDatabase.DeleteAsset(path);

            var asset = FontAsset.CreateFontAsset(font);
            asset.name = Path.GetFileNameWithoutExtension(path);
            ClearDynamicData(asset);
            AssetDatabase.CreateAsset(asset, path);
            foreach (var tex in asset.atlasTextures.Where(t => t != null))
            {
                tex.name = asset.name + " Atlas";
                AssetDatabase.AddObjectToAsset(tex, asset);
            }
            asset.material.name = asset.name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            SetIfExists(asset, "clearDynamicDataOnBuild", true);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path);
            Debug.Log("[FontAssetGenerator] " + path);
            return AssetDatabase.LoadAssetAtPath<FontAsset>(path);
        }

        /// <summary>Empties the atlas so the saved asset stays small; glyphs are added at runtime.</summary>
        private static void ClearDynamicData(FontAsset asset)
        {
            var m = typeof(FontAsset).GetMethod("ClearFontAssetData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(bool) }, null);
            if (m != null) m.Invoke(asset, new object[] { true });
            else Debug.LogWarning("[FontAssetGenerator] ClearFontAssetData not found");
        }

        private static void SetIfExists(object target, string property, object value)
        {
            var p = target.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null && p.CanWrite) p.SetValue(target, value);
            else Debug.LogWarning("[FontAssetGenerator] no settable " + property);
        }
    }
}
