using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    /// <summary>
    /// Locates test data without Assembly.Location (it is "" in Unity). The package ships the
    /// conformance fixtures in Tests/Lang/Fixtures~/1.0 (a tilde folder: no .meta, and it is
    /// included in git-URL installs), found from this file's compile-time path, which works under
    /// dotnet test, for an embedded package and from the PackageCache.
    /// </summary>
    public static class Fixtures
    {
        public const string RelativePath = "spec/fixtures/1.0";
        public const string PackagedPath = "Fixtures~/1.0";

        private static string _root;
        private static bool _located;

        /// <summary>Folder of this source file (Tests/Lang), or null if the path is not available.</summary>
        public static string TestsDir => SourceDir();

        private static string SourceDir([CallerFilePath] string path = "")
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(path));
                return Directory.Exists(dir) ? dir : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The package root (Packages/com.naazimsnh02.openui or its PackageCache copy), or null.</summary>
        public static string PackageRoot
        {
            get
            {
                var tests = TestsDir;
                if (tests == null) return null;
                var root = Directory.GetParent(tests)?.Parent?.FullName;
                return root != null && File.Exists(Path.Combine(root, "package.json")) ? root : null;
            }
        }

        /// <summary>
        /// Walks up from the working directory and the package for <paramref name="relative"/>;
        /// returns the first match accepted by <paramref name="accept"/>, or null.
        /// </summary>
        public static string FindUp(string relative, Func<string, bool> accept)
        {
            var starts = new List<string> { Directory.GetCurrentDirectory() };
            if (PackageRoot != null) starts.Add(PackageRoot);
            foreach (var start in starts)
                for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    var candidate = Path.Combine(dir.FullName, relative);
                    if (accept(candidate)) return candidate;
                }
            return null;
        }

        private static bool HasLibrary(string dir) => dir != null && File.Exists(Path.Combine(dir, "library.json"));

        /// <summary>
        /// The fixture folder: OPENUI_FIXTURES if set, else the packaged Fixtures~/1.0, else the
        /// repo's spec/fixtures/1.0. Null if none is found.
        /// </summary>
        public static string Root
        {
            get
            {
                if (_located) return _root;
                _located = true;
                var env = Environment.GetEnvironmentVariable("OPENUI_FIXTURES");
                if (!string.IsNullOrEmpty(env))
                    return _root = HasLibrary(env) ? Path.GetFullPath(env) : null;
                var packaged = TestsDir == null ? null : Path.Combine(TestsDir, PackagedPath);
                if (HasLibrary(packaged)) return _root = packaged;
                return _root = FindUp(RelativePath, HasLibrary);
            }
        }

        /// <summary>The repo's spec/fixtures/1.0, or null when spec/ is absent (an installed package).</summary>
        public static string SpecRoot => FindUp(RelativePath, HasLibrary);

        /// <summary>The fixture folder; ignores the calling test if the fixtures are not found.</summary>
        public static string RequireRoot()
        {
            if (Root == null)
                Assert.Ignore("Conformance fixtures not found (Tests/Lang/" + PackagedPath + ", " + RelativePath + " or OPENUI_FIXTURES).");
            return Root;
        }

        public static string LibraryJson => File.ReadAllText(Path.Combine(RequireRoot(), "library.json"));

        /// <summary>Every case folder: an area subfolder with expected.json, or validation.json for the validation-rules case. Empty if the fixtures are not found.</summary>
        public static IEnumerable<string> AllCases() =>
            Root == null
                ? Enumerable.Empty<string>()
                : Directory.GetDirectories(Root)
                    .SelectMany(Directory.GetDirectories)
                    .Where(d => File.Exists(Path.Combine(d, "expected.json")) || File.Exists(Path.Combine(d, "validation.json")))
                    .OrderBy(d => d, StringComparer.Ordinal);

        /// <summary>Level 2 cases: those with an interactions.json.</summary>
        public static IEnumerable<string> InteractionCases() =>
            AllCases().Where(d => File.Exists(Path.Combine(d, "interactions.json")));

        /// <summary>A placeholder case for a TestCaseSource when the data is missing, so the run shows it as ignored.</summary>
        public static TestCaseData Missing(string what) =>
            new TestCaseData("").SetName(what + " (data not found)").Ignore(what + ": test data not found.");

        /// <summary>Case name for test output, e.g. "grammar/004-comment-strip".</summary>
        public static string Name(string caseDir) =>
            Path.GetFileName(Path.GetDirectoryName(caseDir)) + "/" + Path.GetFileName(caseDir);

        /// <summary>The standard library spec shipped in the package (Runtime/Components/Resources).</summary>
        public static string StandardSpecPath
        {
            get
            {
                const string rel = "Runtime/Components/Resources/OpenUI/openui-library.spec.json";
                if (PackageRoot != null && File.Exists(Path.Combine(PackageRoot, rel))) return Path.Combine(PackageRoot, rel);
                var found = FindUp("Packages/com.naazimsnh02.openui/" + rel, File.Exists);
                if (found == null) Assert.Ignore("Standard library spec not found.");
                return found;
            }
        }
    }
}
