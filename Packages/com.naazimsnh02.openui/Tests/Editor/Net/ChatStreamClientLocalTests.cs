using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// Streams fixtures through the real UnityWebRequest path from an HttpListener on localhost.
    /// No external network.
    /// </summary>
    public class ChatStreamClientLocalTests
    {
        private HttpListener _listener;
        private string _url;
        private string _lastBody;
        private NameValueSnapshot _lastHeaders;
        private Func<HttpListenerContext, Task> _handler;

        private sealed class NameValueSnapshot : Dictionary<string, string> { }

        [SetUp]
        public void SetUp()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _url = $"http://localhost:{port}/";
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
                using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8)) _lastBody = reader.ReadToEnd();
                var headers = new NameValueSnapshot();
                foreach (string key in ctx.Request.Headers.AllKeys) headers[key.ToLowerInvariant()] = ctx.Request.Headers[key];
                _lastHeaders = headers;
                try { await _handler(ctx); }
                catch (Exception) { /* client aborted */ }
                finally { try { ctx.Response.Close(); } catch (Exception) { } }
            }
        }

        /// <summary>Writes the payload in small packets, cutting through multi-byte characters.</summary>
        private static Func<HttpListenerContext, Task> StreamBytes(string payload, int packet, int delayMs, int status = 200)
        {
            return async ctx =>
            {
                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = status == 200 ? "text/event-stream" : "application/json";
                ctx.Response.SendChunked = true;
                var bytes = Encoding.UTF8.GetBytes(payload);
                var output = ctx.Response.OutputStream;
                for (int i = 0; i < bytes.Length; i += packet)
                {
                    await output.WriteAsync(bytes, i, Math.Min(packet, bytes.Length - i));
                    await output.FlushAsync();
                    if (delayMs > 0) await Task.Delay(delayMs);
                }
            };
        }

        private ProviderPreset LocalAnthropic()
        {
            var p = ProviderPreset.Anthropic();
            p.Endpoint = _url + "v1/messages";
            return p;
        }

        private static IEnumerator Await(Task task, float timeoutSeconds = 20)
        {
            var start = DateTime.UtcNow;
            while (!task.IsCompleted)
            {
                if ((DateTime.UtcNow - start).TotalSeconds > timeoutSeconds) Assert.Fail("Timed out");
                yield return null;
            }
        }

        private static async Task<List<string>> Collect(ChatStreamClient client, CancellationToken ct = default)
        {
            var list = new List<string>();
            string chunk;
            while ((chunk = await client.NextAsync(ct)) != null) list.Add(chunk);
            return list;
        }

        [UnityTest]
        public IEnumerator StreamsAnthropicFixtureThroughUnityWebRequest()
        {
            _handler = StreamBytes(DeltaExtractorTests.AnthropicStream, 7, 2);
            var client = new ChatStreamClient(LocalAnthropic(), "SYS", new List<ChatMessage> { ChatMessage.User("hi") },
                apiKey: "test-key-123");
            var task = Collect(client);
            yield return Await(task);

            Assert.IsNull(task.Exception, task.Exception?.ToString());
            Assert.AreEqual(DeltaExtractorTests.AnthropicText, string.Concat(task.Result));
            Assert.AreEqual("end_turn", client.StopReason);
            Assert.AreEqual(412, client.Usage.OutputTokens);
            Assert.AreEqual("test-key-123", _lastHeaders["x-api-key"]);
            Assert.AreEqual("2026-10-21", _lastHeaders["anthropic-version"]);
            Assert.AreEqual("server-side-fallback-2026-07-01", _lastHeaders["anthropic-beta"]);
            StringAssert.StartsWith("application/json", _lastHeaders["content-type"]);
            Assert.AreEqual(client.RequestBody, _lastBody);
            client.Dispose();
        }

        [UnityTest]
        public IEnumerator HttpErrorThrowsWithoutKey()
        {
            const string key = "test-secret-key-987";
            _handler = StreamBytes("{\"type\":\"error\",\"error\":{\"type\":\"authentication_error\",\"message\":\"invalid x-api-key " + key + "\"}}", 4096, 0, 401);
            var client = new ChatStreamClient(LocalAnthropic(), "SYS", new List<ChatMessage> { ChatMessage.User("hi") }, apiKey: key);
            var task = Collect(client);
            yield return Await(task);

            Assert.IsTrue(task.IsFaulted);
            var e = (ChatStreamException)task.Exception.InnerException;
            Assert.AreEqual(401, e.StatusCode);
            Assert.AreEqual("authentication_error", e.ErrorType);
            StringAssert.Contains("HTTP 401", e.Message);
            StringAssert.DoesNotContain(key, e.Message);
            client.Dispose();
        }

        [UnityTest]
        public IEnumerator MidStreamErrorEventThrows()
        {
            _handler = StreamBytes(
                "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"root\"}}\n\n" +
                "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"Overloaded\"}}\n\n", 16, 1);
            var client = new ChatStreamClient(LocalAnthropic(), "SYS", new List<ChatMessage> { ChatMessage.User("hi") }, apiKey: "k");
            var received = new StringBuilder();
            var task = CollectInto(client, received);
            yield return Await(task);

            Assert.IsTrue(task.IsFaulted);
            var error = (ChatStreamException)task.Exception.InnerException;
            Assert.AreEqual("overloaded_error", error.ErrorType);
            Assert.AreEqual(0, error.StatusCode, "the 200 of the response headers is not the status of a mid-stream error");
            StringAssert.DoesNotContain("HTTP 200", error.Message);
            Assert.AreEqual("root", received.ToString());
            client.Dispose();
        }

        [UnityTest]
        public IEnumerator ConnectionDroppedAfter200HeadersIsATransportError()
        {
            // A raw socket: send 200 headers that promise more body, one event, then close the connection.
            var tcp = new TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            var server = Task.Run(async () =>
            {
                using (var socket = await tcp.AcceptTcpClientAsync())
                {
                    var stream = socket.GetStream();
                    var reader = new StreamReader(stream, Encoding.ASCII);
                    string line;
                    while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync())) { }
                    var body = Encoding.UTF8.GetBytes(
                        "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"root\"}}\n\n");
                    var head = Encoding.ASCII.GetBytes(
                        "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nContent-Length: 100000\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(head, 0, head.Length);
                    await stream.WriteAsync(body, 0, body.Length);
                    await stream.FlushAsync();
                    await Task.Delay(200);
                    socket.Client.LingerState = new LingerOption(true, 0);
                }
            });
            var preset = ProviderPreset.Anthropic();
            preset.Endpoint = $"http://127.0.0.1:{port}/v1/messages";
            var client = new ChatStreamClient(preset, "SYS", new List<ChatMessage> { ChatMessage.User("hi") }, apiKey: "k");
            var received = new StringBuilder();
            var task = CollectInto(client, received);
            try
            {
                yield return Await(task);
            }
            finally
            {
                tcp.Stop();
            }

            Assert.IsNull(server.Exception, server.Exception?.ToString());
            Assert.IsTrue(task.IsFaulted, "a dropped connection fails the stream");
            var error = (ChatStreamException)task.Exception.InnerException;
            Assert.AreEqual(0, error.StatusCode, "the 200 of the response headers is not the status of a transport error");
            Assert.IsNull(error.ErrorType);
            StringAssert.DoesNotContain("HTTP 200", error.Message);
            Assert.AreEqual("root", received.ToString());
            client.Dispose();
        }

        /// <summary>Sends the payload in <paramref name="parts"/> slices with a pause between them.</summary>
        private static Func<HttpListenerContext, Task> StreamInParts(string payload, int parts, int pauseMs, int stallMs = 0)
        {
            return async ctx =>
            {
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/event-stream";
                ctx.Response.SendChunked = true;
                var bytes = Encoding.UTF8.GetBytes(payload);
                var output = ctx.Response.OutputStream;
                int size = (bytes.Length + parts - 1) / parts;
                for (int i = 0; i < bytes.Length; i += size)
                {
                    await output.WriteAsync(bytes, i, Math.Min(size, bytes.Length - i));
                    await output.FlushAsync();
                    await Task.Delay(i + size < bytes.Length ? pauseMs : stallMs);
                }
            };
        }

        [UnityTest]
        public IEnumerator IdleTimeoutAbortsAStalledStream()
        {
            _handler = StreamInParts(
                "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"root\"}}\n\n",
                1, 0, stallMs: 8000);
            var client = new ChatStreamClient(LocalAnthropic(), "SYS", new List<ChatMessage> { ChatMessage.User("hi") },
                new ChatRequestOptions { IdleTimeoutSeconds = 1 }, apiKey: "k");
            var received = new StringBuilder();
            var start = DateTime.UtcNow;
            var task = CollectInto(client, received);
            yield return Await(task, 6);

            Assert.IsTrue(task.IsFaulted, "the stalled stream fails");
            var error = (ChatStreamException)task.Exception.InnerException;
            Assert.AreEqual(ChatStreamClient.IdleTimeoutErrorType, error.ErrorType);
            Assert.AreEqual(0, error.StatusCode);
            Assert.AreEqual("root", received.ToString());
            Assert.Less((DateTime.UtcNow - start).TotalSeconds, 5);
            client.Dispose();
        }

        [UnityTest]
        public IEnumerator IdleTimeoutDoesNotLimitAStreamThatKeepsSending()
        {
            // About 2.4 s in total, never more than 0.6 s without data: longer than the idle timeout, which must not fire.
            _handler = StreamInParts(DeltaExtractorTests.AnthropicStream, 5, 600);
            var client = new ChatStreamClient(LocalAnthropic(), "SYS", new List<ChatMessage> { ChatMessage.User("hi") },
                new ChatRequestOptions { IdleTimeoutSeconds = 1 }, apiKey: "k");
            var start = DateTime.UtcNow;
            var task = Collect(client);
            yield return Await(task);

            Assert.IsNull(task.Exception, task.Exception?.ToString());
            Assert.AreEqual(DeltaExtractorTests.AnthropicText, string.Concat(task.Result));
            Assert.Greater((DateTime.UtcNow - start).TotalSeconds, 1.5);
            client.Dispose();
        }

        private static async Task CollectInto(ChatStreamClient client, StringBuilder sb)
        {
            string chunk;
            while ((chunk = await client.NextAsync(CancellationToken.None)) != null) sb.Append(chunk);
        }

        [UnityTest]
        public IEnumerator RefusalThrowsAfterPartialText()
        {
            _handler = StreamBytes(
                "data: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"pa\"}}\n\n" +
                "data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"refusal\",\"stop_details\":{\"category\":\"bio\"}}}\n\n" +
                "data: {\"type\":\"message_stop\"}\n\n", 32, 0);
            var client = new ChatStreamClient(LocalAnthropic(), "SYS", new List<ChatMessage> { ChatMessage.User("hi") }, apiKey: "k");
            var received = new StringBuilder();
            var task = CollectInto(client, received);
            yield return Await(task);

            Assert.IsTrue(task.IsFaulted);
            var e = (ChatStreamException)task.Exception.InnerException;
            Assert.IsTrue(e.IsRefusal);
            Assert.AreEqual("bio", client.RefusalCategory);
            Assert.AreEqual("pa", received.ToString());
            client.Dispose();
        }

        [UnityTest]
        public IEnumerator CancellationAbortsRequest()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 400; i++)
                sb.Append("data: {\"choices\":[{\"delta\":{\"content\":\"x\"}}]}\n\n");
            _handler = StreamBytes(sb.ToString(), 64, 20); // ~8 s if not aborted
            var preset = ProviderPreset.Custom(_url + "v1/chat/completions");
            var client = new ChatStreamClient(preset, "SYS", new List<ChatMessage> { ChatMessage.User("hi") },
                new ChatRequestOptions { Model = "m" });
            var cts = new CancellationTokenSource();
            var first = client.NextAsync(cts.Token);
            yield return Await(first);
            StringAssert.StartsWith("x", first.Result);

            cts.Cancel();
            var next = Collect(client, cts.Token);
            yield return Await(next, 5);
            Assert.IsTrue(next.IsCanceled || next.IsFaulted && next.Exception.InnerException is OperationCanceledException);
            client.Dispose();
        }
    }
}
