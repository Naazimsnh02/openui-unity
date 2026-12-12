using UnityEditor;

namespace OpenUI.Samples.Tests
{
    /// <summary>
    /// Adding a UIDocument or PanelSettings in the Editor can make Unity write a default runtime theme to
    /// Assets/UI Toolkit. The sample tests remove that folder again if it was not there before.
    /// </summary>
    internal sealed class EditorAssetGuard
    {
        private const string Folder = "Assets/UI Toolkit";
        private bool _existed;

        public void Begin() => _existed = AssetDatabase.IsValidFolder(Folder);

        public void End()
        {
            if (!_existed && AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }
    }
}
