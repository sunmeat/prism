using System.Numerics;
using System.Text.Json;
using Sunmeat.Prism.Extensions;

namespace Sunmeat.Prism.Tests;

public sealed class ContractEdgeTests
{
    [Fact]
    public void SignedUnsignedAndNativeScalarsRoundTrip()
    {
        var value = new ScalarBounds(sbyte.MinValue, byte.MaxValue, short.MinValue, ushort.MaxValue, uint.MaxValue,
            long.MinValue, ulong.MaxValue, nint.MinValue, nuint.MaxValue, BigInteger.MinusOne);
        Assert.Equal(value, Prism.Deserialize<ScalarBounds>(value.ToPrism()));
        Assert.Equal(value, Prism.FromJson<ScalarBounds>(value.ToJson()));
        Assert.Equal(value, Prism.FromYaml<ScalarBounds>(value.ToYaml()));
        Assert.Equal(value, value.ToPrism().FromPrism<ScalarBounds>());
        Assert.Equal('\ud800', Prism.Deserialize<char>(Prism.Serialize('\ud800')));
        Assert.Throws<PrismDataException>(() => Prism.ToJson('\ud800'));
        Assert.Throws<PrismDataException>(() => Prism.ToJson("\ud800"));
    }

    [Fact]
    public void BinaryReferenceIdentityAndDictionaryKeepAliases()
    {
        var bytes = new byte[] { 3, 255 };
        var value = new Dictionary<string, byte[]> { ["first"] = bytes, ["second"] = bytes };
        var options = new PrismOptions { PreserveReferences = true };
        var data = Prism.Serialize(value, options);
        var actual = Prism.Deserialize<Dictionary<string, byte[]>>(data.AsMemory(), options);
        Assert.Equal(bytes, actual["first"]);
        Assert.Same(actual["first"], actual["second"]);
        Assert.Equal(bytes, Prism.Deserialize<Dictionary<string, byte[]>>(data.AsSpan(), options)["first"]);
        Assert.Throws<ArgumentException>(() => Prism.ToJson(value, options));
    }

    [Fact]
    public void ModelNamingAndExclusionOptionsApplyInBothDirections()
    {
        var options = new PrismOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            RejectUnknownMembers = true,
            ExcludeMember = (_, member) => member.Name == nameof(Example.Number)
        };
        var model = new Example { Text = "visible", Number = 17 };
        var document = Prism.ToJson(model, options);
        Assert.Contains("\"text\"", document, StringComparison.Ordinal);
        Assert.DoesNotContain("number", document, StringComparison.Ordinal);
        var rebound = Prism.FromJson<Example>("""{"TEXT":"read","NUMBER":123}""", options);
        Assert.Equal("read", rebound.Text);
        Assert.Equal(0, rebound.Number);
        Assert.Throws<PrismDataException>(() => Prism.FromJson<Example>("""{"extra":1}""", options));
        Assert.Throws<PrismDataException>(() => Prism.FromJson<Example>("""{"text":"a","TEXT":"b"}""", options));
        Assert.Throws<PrismContractException>(() => Prism.Serialize(new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1 }));
        Assert.Throws<PrismContractException>(() => Prism.Serialize(new MissingConstructor("lost")));
        Assert.Throws<PrismContractException>(() => Prism.Serialize<Action>(() => { }));
    }

    [Fact]
    public void PolymorphicUntrustedInputUsesOnlyRegisteredDiscriminators()
    {
        var options = new PrismOptions
        {
            DerivedTypes = [new(typeof(Example), typeof(DetailedExample), "detailed")]
        };
        Assert.Throws<PrismDataException>(() => Prism.FromJson<Example>(
            """{"$type":"unregistered","$value":{"Text":"ignored"}}""", options));
        Assert.Throws<PrismDataException>(() => Prism.FromJson<Example>("""{"Text":"missing envelope"}""", options));
        var common = new Example { Text = "base" };
        Assert.IsType<Example>(Prism.FromJson<Example>(Prism.ToJson(common, options), options));
        Assert.Throws<PrismLimitException>(() => Prism.ToJson<Example>(new DetailedExample(),
            new PrismOptions { DerivedTypes = options.DerivedTypes, MaxDepth = 1 }));
        Assert.Throws<PrismContractException>(() => Prism.Serialize(common,
            new PrismOptions { DerivedTypes = [new(typeof(Example), typeof(string), "invalid")] }));
    }

    [Fact]
    public void TomlSupportsTablesOfObjectsAndRejectsDuplicateKeys()
    {
        var source = new[] { new Example { Text = "first", Number = 1 }, new Example { Text = "second", Number = 2 } };
        var table = new Dictionary<string, Example[]> { ["objects"] = source };
        var restored = Prism.FromToml<Dictionary<string, Example[]>>(Prism.ToToml(table));
        Assert.Equal(source.Select(x => (x.Text, x.Number)), restored["objects"].Select(x => (x.Text, x.Number)));
        Assert.Equal(new DateOnly(2026, 11, 29), Prism.FromToml<Dictionary<string, DateOnly>>("date = 2026-11-29")["date"]);
        Assert.Throws<PrismDataException>(() => Prism.FromToml<Dictionary<string, int>>("a = 1\na = 2"));
    }

    [Fact]
    public void StringToBinaryAndMemoryToCborRespectDifferentOptions()
    {
        var source = new PrismOptions { PropertyNameCaseInsensitive = true };
        var destination = new PrismOptions { EncryptionKey = new byte[16] };
        var binary = Prism.Convert<Example>("""{"text":"available","number":42}""", PrismFormat.Json,
            PrismFormat.Binary, source, destination);
        var cbor = Prism.Convert<Example>(binary, PrismFormat.Binary, PrismFormat.Cbor, destination, new PrismOptions());
        var value = Prism.FromCbor<Example>(cbor);
        Assert.Equal("available", value.Text);
        Assert.Equal(42, value.Number);
        Assert.Throws<ArgumentException>(() => Prism.Convert(binary, PrismFormat.Binary, PrismFormat.Cbor));
        Assert.Throws<ArgumentException>(() => Prism.SerializeText(value, PrismFormat.Cbor));
        Assert.Throws<ArgumentOutOfRangeException>(() => Prism.Serialize(value, (PrismFormat)120));
        Assert.Throws<ArgumentOutOfRangeException>(() => Prism.Serialize(value, new PrismOptions { MaxDepth = 999 }));
        Assert.Throws<ArgumentException>(() => Prism.Serialize(value, new PrismOptions { EncryptionKey = new byte[11] }));
    }

    [Fact]
    public void XmlAndYamlRetainWhitespaceAndSpecialKeys()
    {
        var source = new Dictionary<string, string> { ["a\r\n\t&'"] = "\t\r\n   ", ["<<"] = "# not a comment", ["~"] = "null" };
        Assert.Equal(source, Prism.FromXml<Dictionary<string, string>>(Prism.ToXml(source)));
        Assert.Equal(source, Prism.FromYaml<Dictionary<string, string>>(Prism.ToYaml(source, new PrismOptions { WriteIndented = false })));
        Assert.Throws<PrismDataException>(() => Prism.FromYaml<Dictionary<string, string>>("same: one\nsame: two"));
        Assert.Throws<PrismDataException>(() => Prism.FromXml<string>("<string xmlns=\"unknown\">test</string>"));
    }

    [Fact]
    public void BinaryCanReadDataCompressedWithEachEffort()
    {
        var content = new string('x', 8000);
        foreach (var level in Enum.GetValues<System.IO.Compression.CompressionLevel>())
        {
            var data = Prism.Serialize(content, new PrismOptions { Compress = true, CompressionLevel = level });
            Assert.Equal(content, Prism.Deserialize<string>(data));
            Assert.Equal(level != System.IO.Compression.CompressionLevel.NoCompression, (data[5] & 1) != 0);
        }
        Assert.Throws<PrismLimitException>(() => Prism.Serialize(content, new PrismOptions { MaxBytes = 100 }));
        using var stream = new MemoryStream(new byte[80]);
        Assert.Throws<PrismLimitException>(() => Prism.Deserialize<int>(stream, options: new PrismOptions { MaxBytes = 50 }));
    }

    public sealed record ScalarBounds(sbyte A, byte B, short C, ushort D, uint E, long F, ulong G, nint H, nuint I, BigInteger J);

    public class Example
    {
        public string Text { get; set; } = "";
        public int Number { get; set; }
    }

    public sealed class DetailedExample : Example
    {
        public bool Flag { get; set; }
    }

    public sealed class MissingConstructor(string unavailable)
    {
        public int Number => unavailable.Length;
    }
}
