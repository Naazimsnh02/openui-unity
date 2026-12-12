using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUI.Net;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Editor
{
    /// <summary>
    /// Project-wide OpenUI settings (no secrets): the provider preset and model the samples and editor
    /// tools use. Stored in <c>ProjectSettings/OpenUISettings.json</c>. API keys never go here: they go to
    /// <c>UserSettings/OpenUISecrets.json</c> through <see cref="OpenUISecrets"/>.
    /// </summary>
    [Serializable]
    public sealed class OpenUIProjectSettings
    {
        public const string Path = "ProjectSettings/OpenUISettings.json";

        public ProviderKind Provider = ProviderKind.Anthropic;
        public string Model = "";
        public string CustomEndpoint = "";

        private static OpenUIProjectSettings _instance;

        public static OpenUIProjectSettings Instance
        {
            get
            {
                if (_instance != null) return _instance;
                _instance = new OpenUIProjectSettings();
                if (File.Exists(Path))
                {
                    try { JsonUtility.FromJsonOverwrite(File.ReadAllText(Path), _instance); }
                    catch (ArgumentException) { Debug.LogWarning("OpenUI: " + Path + " is not valid JSON; using defaults."); }
                }
                return _instance;
            }
        }

        public void Save() => File.WriteAllText(Path, JsonUtility.ToJson(this, true) + "\n");

        /// <summary>The selected preset, with <see cref="CustomEndpoint"/> for <see cref="ProviderKind.Custom"/>.</summary>
        public ProviderPreset Preset() =>
            Provider == ProviderKind.Custom
                ? ProviderPreset.Custom(string.IsNullOrEmpty(CustomEndpoint) ? "http://localhost:8080/chat" : CustomEndpoint)
                : ProviderPreset.For(Provider);

        /// <summary>The model to request: <see cref="Model"/>, else the preset's default.</summary>
        public string EffectiveModel() => string.IsNullOrEmpty(Model) ? Preset().DefaultModel : Model;
    }

    /// <summary>Project Settings > OpenUI: provider preset, model and the API key (masked, saved per user).</summary>
    internal static class OpenUISettingsProvider
    {
        [SettingsProvider]
        public static SettingsProvider Create() => new SettingsProvider("Project/OpenUI", SettingsScope.Project)
        {
            label = "OpenUI",
            keywords = new HashSet<string> { "OpenUI", "API key", "model", "provider", "Anthropic", "Gateway", "prompt" },
            activateHandler = (_, root) => Build(root),
        };

        private static void Build(VisualElement root)
        {
            var settings = OpenUIProjectSettings.Instance;
            root.style.paddingLeft = 10;
            root.style.paddingTop = 4;
            root.Add(new Label("OpenUI") { style = { fontSize = 19, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });

            var provider = new EnumField("Provider preset", settings.Provider);
            var endpoint = new TextField("Custom endpoint") { value = settings.CustomEndpoint };
            var model = new TextField("Model") { value = settings.Model };
            var keyStatus = new Label { style = { marginLeft = 3, marginTop = 2, whiteSpace = WhiteSpace.Normal } };
            var key = new TextField("API key") { isPasswordField = true, maskChar = '•' };
            var save = new Button { text = "Save key to UserSettings" };
            var clear = new Button { text = "Remove saved key" };

            void Refresh()
            {
                var preset = settings.Preset();
                endpoint.style.display = settings.Provider == ProviderKind.Custom ? DisplayStyle.Flex : DisplayStyle.None;
                model.textEdition.placeholder = preset.DefaultModel ?? "(required for this provider)";
                var variable = preset.ApiKeyVariable;
                bool needsKey = !string.IsNullOrEmpty(variable);
                key.SetEnabled(needsKey);
                save.SetEnabled(needsKey);
                clear.SetEnabled(needsKey);
                keyStatus.text = needsKey
                    ? variable + ": " + OpenUISecrets.Mask(OpenUISecrets.Resolve(variable)) +
                      "  (resolved from the environment, then UserSettings/" + OpenUISecrets.UserSettingsFileName + ", then .env)"
                    : "This preset needs no API key.";
            }

            provider.RegisterValueChangedCallback(e =>
            {
                settings.Provider = (ProviderKind)e.newValue;
                settings.Save();
                Refresh();
            });
            endpoint.RegisterValueChangedCallback(e => { settings.CustomEndpoint = e.newValue; settings.Save(); });
            model.RegisterValueChangedCallback(e => { settings.Model = e.newValue; settings.Save(); });
            save.clicked += () =>
            {
                var variable = settings.Preset().ApiKeyVariable;
                if (string.IsNullOrEmpty(variable) || string.IsNullOrEmpty(key.value)) return;
                OpenUISecrets.SaveToUserSettings(variable, key.value.Trim());
                key.SetValueWithoutNotify("");
                Refresh();
            };
            clear.clicked += () =>
            {
                var variable = settings.Preset().ApiKeyVariable;
                if (!string.IsNullOrEmpty(variable)) OpenUISecrets.SaveToUserSettings(variable, null);
                Refresh();
            };

            root.Add(provider);
            root.Add(endpoint);
            root.Add(model);
            root.Add(key);
            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            buttons.Add(save);
            buttons.Add(clear);
            root.Add(buttons);
            root.Add(keyStatus);
            root.Add(new HelpBox(
                "Keys are stored per user in UserSettings/ (not committed) and never in assets. A shipped game must not hold a provider key: " +
                "use the Custom preset pointing at your own backend.", HelpBoxMessageType.Info) { style = { marginTop = 8 } });

            var tools = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 8 } };
            tools.Add(new Button(PlaygroundWindow.Open) { text = "Open Playground" });
            tools.Add(new Button(SpecExportMenu.ExportSystemPrompt) { text = "Export system prompt..." });
            tools.Add(new Button(SpecExportMenu.ExportSpec) { text = "Export library spec..." });
            root.Add(tools);
            Refresh();
        }
    }
}
