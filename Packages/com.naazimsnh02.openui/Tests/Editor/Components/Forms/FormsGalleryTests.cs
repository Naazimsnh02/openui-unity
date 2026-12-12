using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using OpenUI.Components.Forms;
using OpenUI.Lang;
using UnityEngine;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Forms.F;

namespace OpenUI.UIToolkit.Tests.Forms
{
    /// <summary>
    /// Renders every tests-data/gallery/Forms program and the recorded signup answer through
    /// OpenUIView and the real session, batch (SetResponse) and streamed in small chunks
    /// (AppendChunk + Complete), with the standard registry.
    /// </summary>
    public class FormsGalleryTests
    {
        private static string RepoRoot([CallerFilePath] string path = "")
        {
            // .../Packages/com.naazimsnh02.openui/Tests/Editor/Components/Forms/FormsGalleryTests.cs
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++) dir = Path.GetDirectoryName(dir);
            return dir;
        }

        public static IEnumerable<string> GalleryFiles()
        {
            var dir = Path.Combine(RepoRoot() ?? "", "tests-data", "gallery", "Forms");
            if (!Directory.Exists(dir)) return new[] { "(missing)" };
            return Directory.GetFiles(dir, "*.oui").Select(Path.GetFileName).OrderBy(n => n);
        }

        private static string Read(params string[] parts)
        {
            var path = Path.Combine(new[] { RepoRoot() }.Concat(parts).ToArray());
            if (!File.Exists(path)) Assert.Ignore("tests-data not found: " + path);
            return File.ReadAllText(path);
        }

        private static OpenUIView StreamingView() => Programs.View(Registry());

        private static void AssertNoErrors(OpenUIView view, string context) =>
            Assert.That(view.Tree.RenderErrors, Is.Empty, context + ": " + string.Join("; ", view.Tree.RenderErrors.Select(e => e.Message)));

        [SetUp]
        public void SetUp() => ErrorBoundary.LogExceptions = false;

        [TearDown]
        public void TearDown() => ErrorBoundary.LogExceptions = true;

        [TestCaseSource(nameof(GalleryFiles))]
        public void GalleryProgramRendersBatchAndStreamed(string file)
        {
            var text = Read("tests-data", "gallery", "Forms", file);

            var batch = Programs.View(Registry());
            Programs.Batch(batch, text);
            AssertNoErrors(batch, "batch");
            Assert.That(batch.Tree.MountCount, Is.GreaterThan(1), "something rendered");
            int expectedFields = batch.Query<FieldElement>().ToList().Count;

            var streamed = StreamingView();
            Programs.Stream(streamed, text, 7, i => AssertNoErrors(streamed, "chunk " + i));
            AssertNoErrors(streamed, "complete");
            Assert.That(streamed.Tree.MountCount, Is.EqualTo(batch.Tree.MountCount), "streamed tree matches batch");
            var fields = streamed.Query<FieldElement>().ToList();
            Assert.That(fields.Count, Is.EqualTo(expectedFields));
            Assert.That(fields.All(f => f.enabledInHierarchy), "fields re-enable after the stream completes");
        }

        [Test]
        public void RecordedSignupAnswerValidatesAndSubmits()
        {
            var text = Read("tests-data", "recordings", "signup-form.oui");
            var view = StreamingView();
            var events = new List<ActionEvent>();
            view.ActionTriggered += e => events.Add(e);
            var window = Attach(view); // change events (typing) need a panel
            try
            {
            Programs.Stream(view, text, 11);
            AssertNoErrors(view, "signup");

            var submit = (OpenUI.Components.ButtonComponent)view.Tree.Find("submitBtn");
            submit.Click();
            view.Flush();
            Assert.That(events, Is.Empty, "required fields are empty");
            var form = view.Q<FormElement>();
            Assert.That(form.FormName, Is.EqualTo("signup"));
            var errors = form.Errors();
            Assert.That(errors.Keys, Is.EquivalentTo(new[] { "name", "email", "password", "terms" }), "plan has a default");

            var byName = form.Fields().ToDictionary(f => f.FieldName, f => f.Component);
            ((InputComponent)byName["name"]).TextField.value = "Jane Doe";
            ((InputComponent)byName["email"]).TextField.value = "jane@example.com";
            ((InputComponent)byName["password"]).TextField.value = "hunter2hunter2";
            ((CheckBoxGroupComponent)byName["terms"]).Rows[0].Click();
            ((OptionCardsComponent)byName["plan"]).Items[1].Activate();
            view.Flush();

            submit.Click();
            Assert.That(events, Has.Count.EqualTo(1));
            var e0 = events[0];
            Assert.That(e0.FormName, Is.EqualTo("signup"));
            Assert.That(e0.HumanFriendlyMessage, Is.EqualTo("Submit signup"));
            var signup = (OuiObject)e0.FormState["signup"];
            Assert.That(((OuiObject)signup["email"])["value"], Is.EqualTo("jane@example.com"));
            Assert.That(((OuiObject)signup["plan"])["value"], Is.EqualTo("pro"));
            Assert.That(((OuiObject)((OuiObject)signup["terms"])["value"])["acceptTerms"], Is.EqualTo(true));
            }
            finally
            {
                window.Close();
            }
        }
    }
}
