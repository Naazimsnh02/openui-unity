using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    [TestFixture]
    public class EcmaTests
    {
        [TestCase(0.1 + 0.2, "0.30000000000000004")]
        [TestCase(1e21, "1e+21")]
        [TestCase(1e20, "100000000000000000000")]
        [TestCase(1e-7, "1e-7")]
        [TestCase(1e-6, "0.000001")]
        [TestCase(123e-20, "1.23e-18")]
        [TestCase(-0.0, "0")]
        [TestCase(double.NaN, "NaN")]
        [TestCase(double.PositiveInfinity, "Infinity")]
        [TestCase(double.NegativeInfinity, "-Infinity")]
        [TestCase(9007199254740993.0, "9007199254740992")]
        [TestCase(1.7976931348623157e308, "1.7976931348623157e+308")]
        [TestCase(5e-324, "5e-324")]
        [TestCase(2.5, "2.5")]
        [TestCase(-1234.5678, "-1234.5678")]
        [TestCase(100.0 * 1.1, "110.00000000000001")]
        [TestCase(1.5e300, "1.5e+300")]
        public void NumberToString(double n, string expected) =>
            Assert.That(Ecma.NumberToString(n), Is.EqualTo(expected));

        [TestCase("", 0.0)]
        [TestCase("  12  ", 12.0)]
        [TestCase("0x1F", 31.0)]
        [TestCase(".5", 0.5)]
        [TestCase("5.", 5.0)]
        [TestCase("1e3", 1000.0)]
        [TestCase("-Infinity", double.NegativeInfinity)]
        public void StringToNumber(string s, double expected) =>
            Assert.That(Ecma.StringToNumber(s), Is.EqualTo(expected));

        [TestCase("12px")]
        [TestCase("1e")]
        [TestCase("abc")]
        [TestCase("1_000")]
        public void StringToNumberNaN(string s) => Assert.That(double.IsNaN(Ecma.StringToNumber(s)), Is.True);

        [Test]
        public void ParseFloatTakesPrefix()
        {
            Assert.That(Ecma.ParseFloat("12abc"), Is.EqualTo(12));
            Assert.That(Ecma.ParseFloat("  -1.5e2x"), Is.EqualTo(-150));
            Assert.That(double.IsNaN(Ecma.ParseFloat("abc")), Is.True);
        }

        [Test]
        public void LooseEquality()
        {
            Assert.That(Ecma.LooseEquals(5.0, "5"), Is.True);
            Assert.That(Ecma.LooseEquals("", 0.0), Is.True);
            Assert.That(Ecma.LooseEquals(null, 0.0), Is.False);
            Assert.That(Ecma.LooseEquals(null, null), Is.True);
            Assert.That(Ecma.LooseEquals(true, "1"), Is.True);
            Assert.That(Ecma.LooseEquals(new OuiList(), new OuiList()), Is.False);
            Assert.That(Ecma.LooseEquals(new OuiList { 1.0, 2.0 }, "1,2"), Is.True);
            Assert.That(Ecma.LooseEquals(double.NaN, double.NaN), Is.False);
        }

        [Test]
        public void MathRoundHalfUp()
        {
            Assert.That(Ecma.MathRound(2.5), Is.EqualTo(3));
            Assert.That(Ecma.MathRound(-2.5), Is.EqualTo(-2));
            Assert.That(Ecma.IsNegativeZero(Ecma.MathRound(-0.5)), Is.True);
            Assert.That(Ecma.MathRound(0.49999999999999994), Is.EqualTo(0));
        }

        [Test]
        public void LocaleCompareMatchesFixtureSort()
        {
            var sorted = Ecma.Sort(new OuiList { "b", "B", "a", "\u00e9", "Z" }, (a, b) => Ecma.LocaleCompare((string)a, (string)b));
            Assert.That(string.Join(",", sorted), Is.EqualTo("a,b,B,\u00e9,Z"));
        }

        [Test]
        public void ToJsStringJoinsArrays()
        {
            Assert.That(Ecma.ToJsString(new OuiList { null, 1.0, new OuiList { 2.0, "x" } }), Is.EqualTo(",1,2,x"));
            Assert.That(Ecma.ToJsString(new OuiObject()), Is.EqualTo("[object Object]"));
            Assert.Throws<EcmaTypeError>(() => Ecma.ToJsString(new OuiObject { ["toString"] = 1.0 }));
        }
    }

    [TestFixture]
    public class JsonTests
    {
        [TestCase("{\"b\":1,\"a\":[true,false,null],\"c\":{\"x\":\"y\"}}")]
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("\"\\u0000\\n\\\"\\\\\"")]
        [TestCase("[0.1,-5,1e+21,1e-7,123456789012]")]
        public void RoundTrips(string json) => Assert.That(Json.Stringify(Json.Parse(json)), Is.EqualTo(json));

        [Test]
        public void KeepsKeyOrder()
        {
            var o = (OuiObject)Json.Parse("{\"z\":1,\"a\":2,\"m\":3}");
            Assert.That(string.Join(",", o.Keys), Is.EqualTo("z,a,m"));
        }

        [Test]
        public void NonFiniteNumbersWriteNull()
        {
            Assert.That(Json.Stringify(new OuiList { double.NaN, double.PositiveInfinity, -0.0 }), Is.EqualTo("[null,null,0]"));
        }

        [Test]
        public void PrettyPrintsLikeJsonStringify()
        {
            var v = Json.Parse("{\"a\":[1,{\"b\":null}],\"c\":{}}");
            Assert.That(Json.Stringify(v, 2), Is.EqualTo("{\n  \"a\": [\n    1,\n    {\n      \"b\": null\n    }\n  ],\n  \"c\": {}\n}"));
        }

        [TestCase("{\"a\":1,}")]
        [TestCase("[1 2]")]
        [TestCase("\"\\x\"")]
        [TestCase("01")]
        [TestCase("\"a\nb\"")]
        public void RejectsInvalid(string json) => Assert.That(Json.TryParse(json, out _), Is.False);

        [Test]
        public void StringLiteralUnescapes()
        {
            Assert.That(Json.TryParseStringLiteral("\"q\\\"d\\u0041\"", out var s), Is.True);
            Assert.That(s, Is.EqualTo("q\"dA"));
            Assert.That(Json.TryParseStringLiteral("\"bad\\x\"", out _), Is.False);
        }
    }
}
