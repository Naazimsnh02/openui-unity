using System.IO;
using System.Text;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEditor;
using UnityEngine;

namespace OpenUI.Editor
{
    /// <summary>Tools > OpenUI > Export ...: the standard library's LibrarySpec and system prompts as files.</summary>
    public static class SpecExportMenu
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        [MenuItem("Tools/OpenUI/Export System Prompt...")]
        public static void ExportSystemPrompt() =>
            Save("Export system prompt", "openui-system-prompt", "txt", StandardLibrary.SystemPrompt());

        [MenuItem("Tools/OpenUI/Export System Prompt (OpenUI Cloud config)...")]
        public static void ExportCloudPrompt()
        {
            var options = StandardLibrary.DefaultPromptOptions();
            options.Cloud = true;
            Save("Export OpenUI Cloud config", "openui-gateway-prompt", "txt", StandardLibrary.SystemPrompt(options));
        }

        [MenuItem("Tools/OpenUI/Export Library Spec...")]
        public static void ExportSpec() =>
            Save("Export library spec", "openui-library.spec", "json", StandardLibrary.Create().ToSpecJson());

        /// <summary>Writes the files of <paramref name="library"/> (spec and prompt) into a folder; batchmode-callable.</summary>
        public static void Export(string folder, Library library = null, PromptOptions options = null)
        {
            library = library ?? StandardLibrary.Create();
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "openui-library.spec.json"), library.ToSpecJson(), Utf8);
            File.WriteAllText(Path.Combine(folder, "system-prompt.txt"), StandardLibrary.SystemPrompt(options, library), Utf8);
        }

        private static void Save(string title, string name, string extension, string content)
        {
            var path = EditorUtility.SaveFilePanel(title, "", name, extension);
            if (string.IsNullOrEmpty(path)) return;
            File.WriteAllText(path, content, Utf8);
            Debug.Log("OpenUI: wrote " + path + " (" + content.Length + " chars)");
        }
    }
}
