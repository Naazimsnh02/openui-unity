using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace NeonOutpost
{
    /// <summary>
    /// Command-line switches, read by the game at start (they reach the editor process too, so
    /// <c>-executeMethod NeonOutpost.Editor.DemoCapture.Run</c> passes them into play mode):
    /// <list type="bullet">
    /// <item><c>-neonDirector</c>: play the scripted demo (camera, beats, captions).</item>
    /// <item><c>-neonCapture &lt;dir&gt;</c>: as above, at a fixed 60 fps of game time, writing PNG frames to dir.</item>
    /// <item><c>-neonEvery N</c>, <c>-neonFrom S</c>, <c>-neonTo S</c>: keep every Nth frame, start/stop recording at S seconds (previews).</item>
    /// <item><c>-neonWidth W</c>, <c>-neonHeight H</c>: capture size (default 1920 x 1080).</item>
    /// </list>
    /// </summary>
    public sealed class LaunchOptions
    {
        public bool Director;
        public string CaptureDirectory;
        public int Every = 1;
        public float From;
        public float To = float.MaxValue;
        public int Width = 1920;
        public int Height = 1080;

        public bool Capture => !string.IsNullOrEmpty(CaptureDirectory);

        public static LaunchOptions FromCommandLine() => Parse(Environment.GetCommandLineArgs());

        public static LaunchOptions Parse(string[] args)
        {
            var o = new LaunchOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (args[i])
                {
                    case "-neonDirector": o.Director = true; break;
                    case "-neonCapture": o.Director = true; o.CaptureDirectory = next != null ? Path.GetFullPath(next) : null; i++; break;
                    case "-neonEvery": o.Every = Math.Max(1, Int(next, 1)); i++; break;
                    case "-neonFrom": o.From = Float(next, 0f); i++; break;
                    case "-neonTo": o.To = Float(next, float.MaxValue); i++; break;
                    case "-neonWidth": o.Width = Int(next, 1920); i++; break;
                    case "-neonHeight": o.Height = Int(next, 1080); i++; break;
                }
            }
            return o;
        }

        private static int Int(string s, int fallback) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;
        private static float Float(string s, float fallback) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }
}
