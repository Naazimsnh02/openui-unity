using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Loads remote images for <c>Image</c>-like components: http/https only, a download size
    /// cap, an LRU cache, request de-duplication, and loading/error classes on the target element.
    /// Runs on the main thread through <see cref="UnityWebRequestTexture"/>.
    /// </summary>
    public sealed class ImageLoader
    {
        public const string LoadingClassName = "oui-image--loading";
        public const string ErrorClassName = "oui-image--error";
        public const string LoadedClassName = "oui-image--loaded";

        /// <summary>The loader components use by default.</summary>
        public static ImageLoader Shared { get; } = new ImageLoader();

        /// <summary>The URL each bound Image currently wants, so a stale response never overwrites a newer one.</summary>
        private readonly ConditionalWeakTable<Image, string> _bound = new ConditionalWeakTable<Image, string>();

        private readonly Dictionary<string, LinkedListNode<KeyValuePair<string, Texture2D>>> _cache =
            new Dictionary<string, LinkedListNode<KeyValuePair<string, Texture2D>>>(StringComparer.Ordinal);
        private readonly LinkedList<KeyValuePair<string, Texture2D>> _lru = new LinkedList<KeyValuePair<string, Texture2D>>();
        private readonly Dictionary<string, Pending> _inFlight = new Dictionary<string, Pending>(StringComparer.Ordinal);

        /// <summary>Most textures kept in the cache.</summary>
        public int Capacity { get; set; } = 64;

        /// <summary>Largest accepted download, in bytes (default 8 MB).</summary>
        public long MaxBytes { get; set; } = 8 * 1024 * 1024;

        /// <summary>Largest accepted width or height after decoding.</summary>
        public int MaxDimension { get; set; } = 4096;

        public int TimeoutSeconds { get; set; } = 20;

        public int CachedCount => _cache.Count;

        /// <summary>Accept plain http URLs too. Off by default: only https images load.</summary>
        public bool AllowInsecureHttp { get; set; }

        /// <summary>Creates the GET request for a URL (the loader sets the download handler and timeout). Replaceable for tests.</summary>
        public Func<string, UnityWebRequest> RequestFactory { get; set; } = url => new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET);

        /// <summary>True for absolute https URLs; everything else (http, file:, data:, relative) is refused.</summary>
        public static bool IsAllowedUrl(string url) => IsAllowedUrl(url, false);

        /// <summary>True for absolute https URLs, and http ones when <paramref name="allowInsecureHttp"/> is set.</summary>
        public static bool IsAllowedUrl(string url, bool allowInsecureHttp)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
            return uri.Scheme == Uri.UriSchemeHttps || (allowInsecureHttp && uri.Scheme == Uri.UriSchemeHttp);
        }

        public bool TryGetCached(string url, out Texture2D texture)
        {
            texture = null;
            if (url == null || !_cache.TryGetValue(url, out var node)) return false;
            if (node.Value.Value == null)
            {
                // Destroyed elsewhere.
                _lru.Remove(node);
                _cache.Remove(url);
                return false;
            }
            _lru.Remove(node);
            _lru.AddFirst(node);
            texture = node.Value.Value;
            return true;
        }

        /// <summary>Loads <paramref name="url"/>; callbacks run on the main thread (immediately on a cache hit).</summary>
        public void Load(string url, Action<Texture2D> onLoaded, Action<string> onError = null)
        {
            if (!IsAllowedUrl(url, AllowInsecureHttp))
            {
                onError?.Invoke(AllowInsecureHttp
                    ? "Only http and https image URLs are allowed."
                    : "Only https image URLs are allowed (set AllowInsecureHttp for http).");
                return;
            }
            url = url.Trim();
            if (TryGetCached(url, out var cached))
            {
                onLoaded?.Invoke(cached);
                return;
            }
            if (_inFlight.TryGetValue(url, out var pending))
            {
                pending.Add(onLoaded, onError);
                return;
            }
            pending = new Pending();
            pending.Add(onLoaded, onError);
            _inFlight[url] = pending;

            UnityWebRequest request = null;
            try
            {
                request = RequestFactory(url);
                request.downloadHandler = new CappedDownloadHandler(MaxBytes);
                request.disposeDownloadHandlerOnDispose = true;
                request.timeout = TimeoutSeconds;
                request.SendWebRequest().completed += _ => Finish(url, request);
            }
            catch (Exception e)
            {
                // Never leave a URL stuck in flight: later loads of it would wait forever.
                _inFlight.Remove(url);
                request?.Dispose();
                pending.Complete(null, "Image request failed: " + e.Message);
            }
        }

        /// <summary>
        /// Shows <paramref name="url"/> in <paramref name="image"/>: loading class while it loads,
        /// error class on failure. A later call for the same element wins over an earlier one.
        /// </summary>
        public void Bind(Image image, string url)
        {
            if (image == null) return;
            _bound.Remove(image);
            _bound.Add(image, url ?? string.Empty);
            image.EnableInClassList(ErrorClassName, false);
            image.EnableInClassList(LoadedClassName, false);
            image.EnableInClassList(LoadingClassName, true);
            Load(url,
                tex =>
                {
                    if (!IsCurrent(image, url)) return;
                    image.image = tex;
                    image.EnableInClassList(LoadingClassName, false);
                    image.EnableInClassList(LoadedClassName, true);
                },
                _ =>
                {
                    if (!IsCurrent(image, url)) return;
                    image.image = null;
                    image.EnableInClassList(LoadingClassName, false);
                    image.EnableInClassList(ErrorClassName, true);
                });
        }

        /// <summary>
        /// Unbinds <paramref name="image"/>: a response still in flight is ignored (neither the
        /// loaded nor the error path runs), the texture reference and the loader classes are cleared.
        /// The texture stays in the cache for other elements.
        /// </summary>
        public void Release(Image image)
        {
            if (image == null) return;
            _bound.Remove(image);
            image.image = null;
            image.EnableInClassList(LoadingClassName, false);
            image.EnableInClassList(ErrorClassName, false);
            image.EnableInClassList(LoadedClassName, false);
        }

        private bool IsCurrent(Image image, string url) =>
            _bound.TryGetValue(image, out var current) && current == (url ?? string.Empty);

        /// <summary>Empties the cache; with <paramref name="destroyTextures"/> the textures are destroyed too.</summary>
        public void Clear(bool destroyTextures = false)
        {
            if (destroyTextures)
                foreach (var entry in _lru)
                    if (entry.Value != null) DestroyTexture(entry.Value);
            _lru.Clear();
            _cache.Clear();
        }

        private void Finish(string url, UnityWebRequest request)
        {
            _inFlight.TryGetValue(url, out var pending);
            _inFlight.Remove(url);
            string error = null;
            Texture2D texture = null;
            try
            {
                var handler = request.downloadHandler as CappedDownloadHandler;
                if (handler != null && handler.Exceeded)
                    error = $"Image is larger than {MaxBytes} bytes.";
                else if (request.result != UnityWebRequest.Result.Success)
                    error = request.error ?? "Image request failed.";
                else
                {
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                    if (handler == null || !texture.LoadImage(handler.Bytes, true))
                    {
                        DestroyTexture(texture);
                        texture = null;
                        error = "Not a supported image.";
                    }
                    else if (texture.width > MaxDimension || texture.height > MaxDimension)
                    {
                        DestroyTexture(texture);
                        texture = null;
                        error = $"Image is larger than {MaxDimension}px.";
                    }
                }
            }
            catch (Exception e)
            {
                error = e.Message;
            }
            finally
            {
                request.Dispose();
            }

            if (texture != null)
            {
                texture.name = url;
                Put(url, texture);
            }
            pending?.Complete(texture, error);
        }

        private static void DestroyTexture(Texture2D texture)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }

        private void Put(string url, Texture2D texture)
        {
            var node = _lru.AddFirst(new KeyValuePair<string, Texture2D>(url, texture));
            _cache[url] = node;
            // Evicted textures are not destroyed: an Image may still show them. Unity unloads them
            // once nothing references them (Resources.UnloadUnusedAssets).
            while (_cache.Count > Math.Max(1, Capacity))
            {
                var last = _lru.Last;
                _lru.RemoveLast();
                _cache.Remove(last.Value.Key);
            }
        }

        /// <summary>
        /// Buffers the response and aborts it as soon as the Content-Length header or the bytes
        /// received exceed the cap, so an oversized image is never fully downloaded.
        /// </summary>
        public sealed class CappedDownloadHandler : DownloadHandlerScript
        {
            private readonly long _maxBytes;
            private readonly System.IO.MemoryStream _data = new System.IO.MemoryStream();

            public CappedDownloadHandler(long maxBytes) : base(new byte[16 * 1024])
            {
                _maxBytes = maxBytes;
            }

            /// <summary>True once the response was found to be over the cap (the request is aborted).</summary>
            public bool Exceeded { get; private set; }

            public long ReceivedBytes => _data.Length;
            public byte[] Bytes => _data.ToArray();

            /// <summary>Checks a Content-Length header; false (and <see cref="Exceeded"/>) when over the cap.</summary>
            public bool AcceptContentLength(ulong contentLength)
            {
                if (contentLength > (ulong)Math.Max(0, _maxBytes)) Exceeded = true;
                return !Exceeded;
            }

            /// <summary>Buffers a packet; false aborts the download.</summary>
            public bool Accept(byte[] data, int length)
            {
                if (Exceeded || data == null) return false;
                if (_data.Length + length > _maxBytes)
                {
                    Exceeded = true;
                    return false;
                }
                _data.Write(data, 0, length);
                return true;
            }

            protected override void ReceiveContentLengthHeader(ulong contentLength) => AcceptContentLength(contentLength);
            protected override bool ReceiveData(byte[] data, int dataLength) => Accept(data, dataLength);
            protected override byte[] GetData() => _data.ToArray();
        }

        private sealed class Pending
        {
            private readonly List<Action<Texture2D>> _loaded = new List<Action<Texture2D>>();
            private readonly List<Action<string>> _failed = new List<Action<string>>();

            public void Add(Action<Texture2D> onLoaded, Action<string> onError)
            {
                if (onLoaded != null) _loaded.Add(onLoaded);
                if (onError != null) _failed.Add(onError);
            }

            public void Complete(Texture2D texture, string error)
            {
                if (texture != null)
                    foreach (var cb in _loaded) Invoke(() => cb(texture));
                else
                    foreach (var cb in _failed) Invoke(() => cb(error));
            }

            private static void Invoke(Action callback)
            {
                // One failing callback must not starve the others.
                try { callback(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
