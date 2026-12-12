using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace OpenUI.Net.Tests
{
    /// <summary>
    /// Dispose and cancellation while a stream is open, against a localhost server that sends one
    /// text delta and then keeps the connection alive with SSE comments.
    /// </summary>
    public class ChatStreamClientLifecycleTests
    {
        private HttpListener _listener;
        private string _url;
        private volatile bool _clientGone;

        [SetUp]
        public void SetUp()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _url = $"http://localhost:{port}/";
            _clientGone = false;
            _listener = new HttpListener();
            _listener.Prefixes.Add(_url);
            _listener.Start();
            Task.Run(ServeLoop);
        }

        [TearDown]
        public void TearDown()
        {
            try { _listener.Stop(); _listener.Close(); } catch (Exception) { }
        }

        private async Task ServeLoop()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch (Exception) { return; }
                _ = Task.Run(() => HoldOpen(ctx));
            }
        }

        private async Task HoldOpen(HttpListenerContext ctx)
        {
            try
            {
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/event-stream";
                ctx.Response.SendChunked = true;
                var output = ctx.Response.OutputStream;
                var first = Encoding.UTF8.GetBytes(
                    "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"root\"}}\n\n");
                await output.WriteAsync(first, 0, first.Length);
                await output.FlushAsync();
                var ping = Encoding.UTF8.GetBytes(": ping\n\n");
                var until = DateTime.UtcNow.AddSeconds(10);
                while (DateTime.UtcNow < until)
                {
                    await Task.Delay(40);
                    await output.WriteAsync(ping, 0, ping.Length);
                    await output.FlushAsync();
                }
            }
            catch (Exception)
            {
                _clientGone = true;
            }
            finally
            {
                try { ctx.Response.Close(); } catch (Exception) { }
            }
        }

        private ChatStreamClient Client()
        {
            var preset = ProviderPreset.Anthropic();
            preset.Endpoint = _url + "v1/messages";
            return new ChatStreamClient(preset, "SYS", new List<ChatMessage> { ChatMessage.User("hi") }, apiKey: "k");
        }

        private static IEnumerator WaitFor(Func<bool> condition, float seconds)
        {
            var start = DateTime.UtcNow;
            while (!condition() && (DateTime.UtcNow - start).TotalSeconds < seconds) yield return null;
        }

        [UnityTest]
        public IEnumerator DisposeDuringPendingNextAsyncEndsTheStream()
        {
            var client = Client();
            var first = client.NextAsync(CancellationToken.None);
            yield return WaitFor(() => first.IsCompleted, 20);
            Assert.AreEqual("root", first.Result);

            var pending = client.NextAsync(CancellationToken.None);
            yield return null;
            Assert.IsFalse(pending.IsCompleted, "only keep-alive comments arrive, so NextAsync waits");

            client.Dispose();
            yield return WaitFor(() => pending.IsCompleted, 5);
            Assert.IsTrue(pending.IsCompleted, "Dispose must wake a pending NextAsync");
            Assert.IsFalse(pending.IsFaulted, pending.Exception?.ToString());
            Assert.IsNull(pending.Result);
        }

        [UnityTest]
        public IEnumerator CancelFromAWorkerThreadAbortsOnTheMainThread()
        {
            var client = Client();
            var cts = new CancellationTokenSource();
            var first = client.NextAsync(cts.Token);
            yield return WaitFor(() => first.IsCompleted, 20);
            Assert.AreEqual("root", first.Result);

            // No NextAsync is pending: only the token registration can abort the request.
            Task.Run(() => cts.Cancel()).Wait();
            yield return WaitFor(() => _clientGone, 8);
            Assert.IsTrue(_clientGone, "the request was not aborted after a cancel from another thread");
            client.Dispose();
            cts.Dispose();
        }
    }
}
