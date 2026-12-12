using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;

namespace OpenUI.Editor
{
    /// <summary>
    /// Feeds the package's <c>Runtime/link.xml</c> to UnityLinker (risk R15): link.xml files inside
    /// packages are not picked up on their own, only those under Assets/.
    /// </summary>
    internal sealed class OpenUILinkerProcessor : IUnityLinkerProcessor
    {
        public int callbackOrder => 0;

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(OpenUILinkerProcessor).Assembly);
            var root = info != null ? info.resolvedPath : Path.GetFullPath("Packages/com.naazimsnh02.openui");
            var path = Path.Combine(root, "Runtime", "link.xml");
            return File.Exists(path) ? path : null;
        }
    }
}
