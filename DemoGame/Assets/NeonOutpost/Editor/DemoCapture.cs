using UnityEditor;
using UnityEditor.SceneManagement;

namespace NeonOutpost.Editor
{
    /// <summary>
    /// Records the demo video's frames: opens the main scene and enters play mode; the game reads
    /// <c>-neonCapture &lt;dir&gt;</c> (and the other <see cref="LaunchOptions"/>) from the command line, runs the
    /// director at a fixed 60 fps of game time, writes PNGs, and exits the editor when done.
    /// <code>Unity.exe -projectPath DemoGame -executeMethod NeonOutpost.Editor.DemoCapture.Run -neonCapture Recordings/frames</code>
    /// </summary>
    public static class DemoCapture
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene(ProjectSetup.ScenePath);
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("Neon Outpost/Play scripted demo")]
        public static void PlayScripted()
        {
            EditorSceneManager.OpenScene(ProjectSetup.ScenePath);
            var game = UnityEngine.Object.FindAnyObjectByType<OutpostGame>();
            if (game != null)
            {
                var so = new SerializedObject(game);
                so.FindProperty("scriptedDemo").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorApplication.EnterPlaymode();
        }
    }
}
