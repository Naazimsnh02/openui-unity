using System;
using System.Collections.Generic;
using System.IO;

namespace OpenUI.Net
{
    /// <summary>
    /// Resolves API keys without ever putting them in an asset. Order:
    /// 1. environment variable (e.g. <c>ANTHROPIC_API_KEY</c>),
    /// 2. <c>UserSettings/OpenUISecrets.json</c> (git-ignored by Unity's default ignore); in a player the
    ///    folder is next to the build: <c>&lt;build folder&gt;/UserSettings</c> on Windows and Linux,
    ///    <c>&lt;Game&gt;.app/UserSettings</c> on macOS (the parent of <c>Application.dataPath</c>),
    /// 3. Editor only: <c>.env</c> at the project root (KEY=VALUE, quotes stripped).
    /// Keys are never logged; use <see cref="Mask"/> to display one.
    /// A shipped game must not hold provider keys: use <see cref="ProviderPreset.Custom"/> and your own backend.
    /// </summary>
    public static class OpenUISecrets
    {
        public const string UserSettingsFileName = "OpenUISecrets.json";

        /// <summary>The Unity project root (parent of Assets). Call on the main thread.</summary>
        public static string ProjectRoot => Directory.GetParent(UnityEngine.Application.dataPath)?.FullName ?? Directory.GetCurrentDirectory();

        public static string UserSettingsPath => Path.Combine(ProjectRoot, "UserSettings", UserSettingsFileName);

        public static string DotEnvPath => Path.Combine(ProjectRoot, ".env");

        /// <summary>Returns the value of <paramref name="variable"/>, or null when it is not set anywhere.</summary>
        public static string Resolve(string variable)
        {
#if UNITY_EDITOR
            string dotEnv = DotEnvPath;
#else
            string dotEnv = null; // never read .env in a player build
#endif
            return Resolve(variable, Environment.GetEnvironmentVariable, UserSettingsPath, dotEnv);
        }

        /// <summary>Resolution with injectable sources, for tests. <paramref name="dotEnvPath"/> null skips the .env step.</summary>
        internal static string Resolve(string variable, Func<string, string> environment, string userSettingsPath, string dotEnvPath)
        {
            if (string.IsNullOrEmpty(variable)) return null;

            var value = environment?.Invoke(variable);
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();

            if (!string.IsNullOrEmpty(userSettingsPath) && File.Exists(userSettingsPath))
            {
                try
                {
                    if (NetJson.Parse(File.ReadAllText(userSettingsPath)) is Dictionary<string, object> map
                        && map.TryGetValue(variable, out var v) && v is string s && !string.IsNullOrWhiteSpace(s))
                        return s.Trim();
                }
                catch (FormatException)
                {
                    UnityEngine.Debug.LogWarning("OpenUI: " + UserSettingsFileName + " is not valid JSON; ignoring it.");
                }
            }

            if (!string.IsNullOrEmpty(dotEnvPath) && File.Exists(dotEnvPath))
            {
                if (ParseDotEnv(File.ReadAllText(dotEnvPath)).TryGetValue(variable, out var s) && !string.IsNullOrWhiteSpace(s))
                    return s.Trim();
            }
            return null;
        }

        /// <summary>Stores a key in <c>UserSettings/OpenUISecrets.json</c> (null or empty removes it).</summary>
        public static void SaveToUserSettings(string variable, string value) => SaveToUserSettings(UserSettingsPath, variable, value);

        internal static void SaveToUserSettings(string path, string variable, string value)
        {
            if (string.IsNullOrEmpty(variable)) throw new ArgumentNullException(nameof(variable));
            var map = new Dictionary<string, object>(StringComparer.Ordinal);
            if (File.Exists(path) && NetJson.TryParse(File.ReadAllText(path), out var existing) && existing is Dictionary<string, object> d)
                map = d;
            if (string.IsNullOrEmpty(value)) map.Remove(variable);
            else map[variable] = value;
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            File.WriteAllText(path, NetJson.Serialize(map));
        }

        /// <summary>Parses KEY=VALUE lines. Ignores blanks and # comments, accepts "export ", strips matching quotes.</summary>
        internal static Dictionary<string, string> ParseDotEnv(string text)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text)) return result;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.StartsWith("export ", StringComparison.Ordinal)) line = line.Substring(7).TrimStart();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim();
                var value = line.Substring(eq + 1).Trim();
                if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[value.Length - 1] == value[0])
                    value = value.Substring(1, value.Length - 2);
                else
                {
                    int hash = value.IndexOf(" #", StringComparison.Ordinal);
                    if (hash >= 0) value = value.Substring(0, hash).TrimEnd();
                }
                result[key] = value;
            }
            return result;
        }

        /// <summary>A display form that never reveals the key: "sk-a…(108 chars)".</summary>
        public static string Mask(string key)
        {
            if (string.IsNullOrEmpty(key)) return "(none)";
            return (key.Length > 4 ? key.Substring(0, 4) : string.Empty) + "…(" + key.Length + " chars)";
        }
    }
}
