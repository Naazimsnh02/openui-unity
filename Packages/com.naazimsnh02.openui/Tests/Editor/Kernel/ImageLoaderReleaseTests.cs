using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Kernel
{
    public class ImageLoaderReleaseTests
    {
        [Test]
        public void ReleaseClearsTheLoaderClassesAndTexture()
        {
            var loader = new ImageLoader();
            var image = new Image();
            loader.Bind(image, "ftp://example.com/a.png"); // rejected synchronously: error path
            Assert.That(image.ClassListContains(ImageLoader.ErrorClassName), Is.True);

            image.image = Texture2D.whiteTexture;
            loader.Release(image);
            Assert.That(image.image, Is.Null);
            Assert.That(image.ClassListContains(ImageLoader.ErrorClassName), Is.False);
            Assert.That(image.ClassListContains(ImageLoader.LoadingClassName), Is.False);
            Assert.That(image.ClassListContains(ImageLoader.LoadedClassName), Is.False);
        }

        [Test]
        public void ReleaseOfAnUnboundImageIsANoOp()
        {
            var loader = new ImageLoader();
            Assert.DoesNotThrow(() => loader.Release(new Image()));
            Assert.DoesNotThrow(() => loader.Release(null));
        }

        [UnityTest]
        public IEnumerator ReleaseIgnoresAResponseStillInFlight()
        {
            // An unroutable local port: the request fails quickly, and the error path must not run.
            var loader = new ImageLoader
            {
                TimeoutSeconds = 5,
                RequestFactory = _ => new UnityWebRequest("https://127.0.0.1:9/missing.png", UnityWebRequest.kHttpVerbGET),
            };
            var image = new Image();
            bool settled = false;
            loader.Bind(image, "https://example.invalid/a.png");
            loader.Load("https://example.invalid/a.png", _ => settled = true, _ => settled = true);
            Assert.That(image.ClassListContains(ImageLoader.LoadingClassName), Is.True);

            loader.Release(image);
            float until = Time.realtimeSinceStartup + 8f;
            while (!settled && Time.realtimeSinceStartup < until) yield return null;

            Assert.That(settled, Is.True, "the request completed");
            Assert.That(image.ClassListContains(ImageLoader.ErrorClassName), Is.False);
            Assert.That(image.ClassListContains(ImageLoader.LoadingClassName), Is.False);
            Assert.That(image.image, Is.Null);
        }
    }
}
