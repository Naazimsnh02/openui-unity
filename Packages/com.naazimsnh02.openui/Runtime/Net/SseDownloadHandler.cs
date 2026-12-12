using UnityEngine.Networking;

namespace OpenUI.Net
{
    /// <summary>
    /// Streams a UnityWebRequest response body into an <see cref="SseByteStream"/> as packets
    /// arrive: UTF-8 decoding is stateful, so a character split across packets survives.
    /// The consumer reads events from <see cref="Stream"/> on the main thread.
    /// </summary>
    public sealed class SseDownloadHandler : DownloadHandlerScript
    {
        public SseDownloadHandler() : base(new byte[16 * 1024]) { }

        public SseByteStream Stream { get; } = new SseByteStream();

        protected override bool ReceiveData(byte[] data, int dataLength)
        {
            if (data == null || dataLength <= 0) return true;
            Stream.Feed(data, 0, dataLength);
            return true;
        }

        protected override void CompleteContent()
        {
            Stream.Complete();
        }

        protected override string GetText() => Stream.RawText;

        protected override byte[] GetData() => null;
    }
}
