using UnityEditor;
using UnityEngine;

namespace OpenUI.Editor
{
    internal static class OpenUIMenu
    {
        private const string Repo = "https://github.com/Naazimsnh02/openui-unity";

        [MenuItem("Tools/OpenUI/Documentation")]
        private static void OpenDocumentation() => Application.OpenURL(Repo + "#readme");

        [MenuItem("Tools/OpenUI/OpenUI Lang Spec")]
        private static void OpenSpec() => Application.OpenURL("https://www.openui.com/docs/openui-lang/syntax");
    }
}
