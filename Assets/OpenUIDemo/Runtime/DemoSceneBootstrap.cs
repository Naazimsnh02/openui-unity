using System;
using OpenUI.Samples.ChatDemo;
using OpenUI.Samples.ComponentGallery;
using OpenUI.Samples.CustomComponent;
using OpenUI.Samples.WorldSpaceTerminal;
using UnityEngine;

namespace OpenUI.Demo
{
    /// <summary>
    /// Dev project only: adds a sample's bootstrap component when the repo's demo scene
    /// (<c>Assets/OpenUIDemo/*.unity</c>) loads. This repo mounts the samples from <c>Samples~</c>, where
    /// Unity imports their scripts without classes, so a scene here cannot reference them: a guid
    /// reference loads as a null component and an embedded MonoScript resolves only when it happens to
    /// be deserialized first. The shipped scenes in <c>Samples~</c> reference the sample scripts by guid,
    /// which is correct once Package Manager copies a sample into a project.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class DemoSceneBootstrap : MonoBehaviour
    {
        public enum Sample
        {
            ChatDemo,
            ComponentGallery,
            CustomComponent,
            WorldSpaceTerminal,
        }

        public Sample sample;

        public static Type ComponentType(Sample sample)
        {
            switch (sample)
            {
                case Sample.ChatDemo: return typeof(ChatDemoApp);
                case Sample.ComponentGallery: return typeof(GalleryApp);
                case Sample.CustomComponent: return typeof(CustomComponentApp);
                case Sample.WorldSpaceTerminal: return typeof(TerminalShowcase);
                default: throw new ArgumentOutOfRangeException(nameof(sample));
            }
        }

        private void Awake()
        {
            var type = ComponentType(sample);
            if (GetComponent(type) == null) gameObject.AddComponent(type);
        }
    }
}
