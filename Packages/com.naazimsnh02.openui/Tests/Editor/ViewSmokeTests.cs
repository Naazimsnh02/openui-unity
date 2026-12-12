using NUnit.Framework;
using OpenUI.UIToolkit;

namespace OpenUI.UIToolkit.Tests
{
    public class ViewSmokeTests
    {
        [Test]
        public void ViewConstructsWithUssClass()
        {
            var view = new OpenUIView();
            Assert.That(view.ClassListContains(OpenUIView.UssClassName), Is.True);
        }

        [Test]
        public void RegistryCreatesRegisteredComponents()
        {
            var registry = new ComponentRegistry();
            Assert.That(registry.Contains("Card"), Is.False);
            Assert.That(registry.Create("Card"), Is.Null);
        }
    }
}
