using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace OpenUI.Net.Tests
{
    public class ChatRequestBuilderTests
    {
        private static readonly List<ChatMessage> Messages = new List<ChatMessage>
        {
            ChatMessage.User("Show \"stats\"\nplease"),
            ChatMessage.Assistant("root = Stack([])"),
            ChatMessage.User("more"),
        };

        [Test]
        public void AnthropicBodyHasExactKeys()
        {
            var body = ChatRequestBuilder.BuildBody(ProviderPreset.Anthropic(), "SYS", Messages);
            Assert.AreEqual(
                "{\"model\":\"claude-opus-5-5\",\"max_tokens\":16000,\"stream\":true," +
                "\"system\":[{\"type\":\"text\",\"text\":\"SYS\",\"cache_control\":{\"type\":\"ephemeral\"}}]," +
                "\"messages\":[{\"role\":\"user\",\"content\":\"Show \\\"stats\\\"\\nplease\"}," +
                "{\"role\":\"assistant\",\"content\":\"root = Stack([])\"},{\"role\":\"user\",\"content\":\"more\"}]," +
                "\"output_config\":{\"effort\":\"low\"},\"fallbacks\":\"default\"}",
                body);
            StringAssert.DoesNotContain("temperature", body);
            StringAssert.DoesNotContain("top_p", body);
            StringAssert.DoesNotContain("thinking", body);
        }

        [Test]
        public void AnthropicOptionsAreApplied()
        {
            var body = ChatRequestBuilder.BuildBody(ProviderPreset.Anthropic(), "SYS", Messages, new ChatRequestOptions
            {
                Model = "claude-sonnet-5-5", MaxTokens = 2000, Effort = "medium", CacheSystemPrompt = false, ServerSideFallbacks = false,
            });
            StringAssert.StartsWith("{\"model\":\"claude-sonnet-5-5\",\"max_tokens\":2000,", body);
            StringAssert.Contains("\"system\":[{\"type\":\"text\",\"text\":\"SYS\"}]", body);
            StringAssert.Contains("\"output_config\":{\"effort\":\"medium\"}", body);
            StringAssert.DoesNotContain("fallbacks", body);
            StringAssert.DoesNotContain("cache_control", body);
        }

        [Test]
        public void AnthropicPresetHeaders()
        {
            var p = ProviderPreset.Anthropic();
            Assert.AreEqual("https://api.anthropic.com/v1/messages", p.Endpoint);
            Assert.AreEqual("2026-10-21", p.Headers["anthropic-version"]);
            Assert.AreEqual("server-side-fallback-2026-07-01", p.Headers["anthropic-beta"]);
            Assert.AreEqual(AuthStyle.XApiKey, p.Auth);
            Assert.AreEqual("ANTHROPIC_API_KEY", p.ApiKeyVariable);
        }

        [Test]
        public void ChatCompletionsBodyPutsSystemFirst()
        {
            var body = ChatRequestBuilder.BuildBody(ProviderPreset.OpenUIGateway(), "SYS",
                new List<ChatMessage> { ChatMessage.User("hi") }, new ChatRequestOptions { Model = "m" });
            Assert.AreEqual(
                "{\"model\":\"m\",\"stream\":true,\"messages\":[{\"role\":\"system\",\"content\":\"SYS\"},{\"role\":\"user\",\"content\":\"hi\"}]}",
                body);
        }

        [Test]
        public void OpenAIAsksForUsage()
        {
            var body = ChatRequestBuilder.BuildBody(ProviderPreset.OpenAI(), null, new List<ChatMessage> { ChatMessage.User("hi") });
            StringAssert.EndsWith(",\"stream_options\":{\"include_usage\":true}}", body);
        }

        [Test]
        public void ResponsesBody()
        {
            var preset = ProviderPreset.Custom("http://localhost/v1/responses", StreamFormat.OpenAIResponses);
            var body = ChatRequestBuilder.BuildBody(preset, "SYS", new List<ChatMessage> { ChatMessage.User("hi") }, new ChatRequestOptions { Model = "m" });
            Assert.AreEqual("{\"model\":\"m\",\"stream\":true,\"instructions\":\"SYS\",\"input\":[{\"role\":\"user\",\"content\":\"hi\"}]}", body);
        }

        [Test]
        public void GatewayWithoutModelThrows()
        {
            Assert.Throws<ArgumentException>(() =>
                ChatRequestBuilder.BuildBody(ProviderPreset.OpenUIGateway(), "S", new List<ChatMessage> { ChatMessage.User("x") }));
        }

        [Test]
        public void NetJsonRoundTripsEscapes()
        {
            const string s = "quote \" backslash \\ newline \n tab \t ctrl \u0001 emoji 🙂 cjk 日本";
            var json = NetJson.Quote(s);
            Assert.AreEqual(s, NetJson.Parse(json));
            var obj = (Dictionary<string, object>)NetJson.Parse("{\"a\":[1,2.5,-3e2,true,false,null,\"x\"],\"b\":{}}");
            var a = (List<object>)obj["a"];
            Assert.AreEqual(1L, a[0]);
            Assert.AreEqual(2.5, a[1]);
            Assert.AreEqual(-300.0, a[2]);
            Assert.AreEqual(true, a[3]);
            Assert.IsNull(a[5]);
            Assert.IsFalse(NetJson.TryParse("{\"a\":", out _));
        }
    }

    public class OpenUISecretsTests
    {
        private string _dir;
        private string _userSettings;
        private string _dotEnv;
        private const string Var = "OPENUI_TEST_KEY";

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "openui-secrets-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _userSettings = Path.Combine(_dir, "UserSettings", "OpenUISecrets.json");
            _dotEnv = Path.Combine(_dir, ".env");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private static Func<string, string> Env(string value) => name => name == Var ? value : null;

        [Test]
        public void EnvironmentWinsOverUserSettingsAndDotEnv()
        {
            OpenUISecrets.SaveToUserSettings(_userSettings, Var, "from-settings");
            File.WriteAllText(_dotEnv, Var + "=from-dotenv\n");
            Assert.AreEqual("from-env", OpenUISecrets.Resolve(Var, Env("from-env"), _userSettings, _dotEnv));
        }

        [Test]
        public void UserSettingsWinsOverDotEnv()
        {
            OpenUISecrets.SaveToUserSettings(_userSettings, Var, "from-settings");
            File.WriteAllText(_dotEnv, Var + "=from-dotenv\n");
            Assert.AreEqual("from-settings", OpenUISecrets.Resolve(Var, Env(null), _userSettings, _dotEnv));
            Assert.AreEqual("from-settings", OpenUISecrets.Resolve(Var, Env("   "), _userSettings, _dotEnv));
        }

        [Test]
        public void DotEnvIsLastAndOptional()
        {
            File.WriteAllText(_dotEnv, "# comment\nOTHER=x\nexport " + Var + " = \"from-dotenv\"\n");
            Assert.AreEqual("from-dotenv", OpenUISecrets.Resolve(Var, Env(null), _userSettings, _dotEnv));
            // A null .env path (player builds) skips the step.
            Assert.IsNull(OpenUISecrets.Resolve(Var, Env(null), _userSettings, null));
        }

        [Test]
        public void SaveAndRemove()
        {
            OpenUISecrets.SaveToUserSettings(_userSettings, Var, "v1");
            OpenUISecrets.SaveToUserSettings(_userSettings, "OTHER", "v2");
            Assert.AreEqual("v1", OpenUISecrets.Resolve(Var, Env(null), _userSettings, null));
            OpenUISecrets.SaveToUserSettings(_userSettings, Var, null);
            Assert.IsNull(OpenUISecrets.Resolve(Var, Env(null), _userSettings, null));
            Assert.AreEqual("v2", OpenUISecrets.Resolve("OTHER", _ => null, _userSettings, null));
        }

        [Test]
        public void ParseDotEnvVariants()
        {
            var map = OpenUISecrets.ParseDotEnv("A=1\r\nB='two words'\nC=\"q\" \nD=plain # trailing\n=bad\nnoequals\n  E = spaced  \n");
            Assert.AreEqual("1", map["A"]);
            Assert.AreEqual("two words", map["B"]);
            Assert.AreEqual("q", map["C"]);
            Assert.AreEqual("plain", map["D"]);
            Assert.AreEqual("spaced", map["E"]);
            Assert.AreEqual(5, map.Count);
        }

        [Test]
        public void MaskNeverRevealsKey()
        {
            var masked = OpenUISecrets.Mask("key0-SECRETSECRETSECRET");
            StringAssert.DoesNotContain("SECRET", masked);
        }
    }
}
