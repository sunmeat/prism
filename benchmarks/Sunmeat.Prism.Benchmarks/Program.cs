using System.Formats.Cbor;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Serialization;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using MemoryPack;
using MessagePack;
using ProtoBuf;
using YamlDotNet.Serialization;

namespace Sunmeat.Prism.Benchmarks;

internal static class Program
{
    private static void Main(string[] args)
    {
        if (!args.SequenceEqual(["--sizes"]))
        {
            BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
            return;
        }

        Console.WriteLine("Scenario,Codec,Bytes");
        foreach (var scenario in Benchmarks.Scenarios)
        {
            var value = Specimen.Create(scenario);
            foreach (var (name, codec) in Codecs.All)
            {
                var payload = codec.Write(value);
                Specimen.Verify(value, codec.Read(payload));
                Console.WriteLine($"{scenario},{name},{payload.Length}");
            }
        }
    }
}

[MemoryDiagnoser]
public class Benchmarks
{
    public static string[] Scenarios => ["Small", "Large", "100000Items", "LongStrings", "RepeatedStrings", "Numbers", "Deep"];
    public IEnumerable<string> Names => Codecs.All.Keys;

    [ParamsSource(nameof(Scenarios))]
    public string Scenario { get; set; } = "";

    [ParamsSource(nameof(Names))]
    public string Codec { get; set; } = "";

    private Specimen value = null!;
    private byte[] bytes = null!;
    private CodecPair codec = null!;

    [GlobalSetup]
    public void Setup()
    {
        value = Specimen.Create(Scenario);
        codec = Codecs.All[Codec];
        bytes = codec.Write(value);
        Specimen.Verify(value, codec.Read(bytes));
    }

    [Benchmark]
    public byte[] Serialize() => codec.Write(value);

    [Benchmark]
    public Specimen Deserialize() => codec.Read(bytes);
}

[MessagePackObject]
[ProtoContract]
[MemoryPackable]
public partial class Specimen
{
    [Key(0), ProtoMember(1)]
    public int Id { get; set; }
    [Key(1), ProtoMember(2)]
    public string Text { get; set; } = "";
    [Key(2), ProtoMember(3)]
    public int[] Values { get; set; } = [];
    [Key(3), ProtoMember(4)]
    public Specimen[] Children { get; set; } = [];

    internal static Specimen Create(string scenario) => scenario switch
    {
        "Small" => Leaf(42, "Prism"),
        "Large" => new() { Id = 1, Text = "batch", Children = Enumerable.Range(0, 1000).Select(i => Leaf(i, $"document-{i}")).ToArray() },
        "100000Items" => new() { Id = 1, Text = "items", Children = Enumerable.Range(0, 100_000).Select(i => Leaf(i, "")).ToArray() },
        "LongStrings" => Leaf(42, string.Concat(Enumerable.Range(0, 8000).Select(i => $"Sunmeat #{i:D5} Привіт\n"))),
        "RepeatedStrings" => new() { Id = 2, Text = "tags", Children = Enumerable.Range(0, 1500).Select(i => Leaf(i, "a repeated string repeated many times")).ToArray() },
        "Numbers" => new() { Id = 3, Text = "numbers", Values = Enumerable.Range(0, 100_000).Select(i => unchecked(i * 40784029)).ToArray() },
        "Deep" => Enumerable.Range(0, 20).Aggregate(Leaf(1, "bottom"), (previous, i) =>
            new Specimen { Id = i, Text = "parent", Children = [previous], Values = [i] }),
        _ => throw new ArgumentOutOfRangeException(nameof(scenario))
    };

    private static Specimen Leaf(int id, string text) => new() { Id = id, Text = text, Values = [id, -id, 42] };

    internal static void Verify(Specimen expected, Specimen actual)
    {
        if (expected.Id != actual.Id || expected.Text != actual.Text || !expected.Values.SequenceEqual(actual.Values) ||
            expected.Children.Length != actual.Children.Length)
            throw new InvalidOperationException("The codec did not round-trip the benchmark input.");
        for (var i = 0; i < expected.Children.Length; i++)
            Verify(expected.Children[i], actual.Children[i]);
    }
}

internal sealed record CodecPair(Func<Specimen, byte[]> Write, Func<byte[], Specimen> Read);

internal static class Codecs
{
    private static readonly PrismOptions Compressed = new() { Compress = true };
    private static readonly JsonSerializerOptions JsonSettings = new() { MaxDepth = 128 };
    private static readonly XmlSerializer Xml = new(typeof(Specimen));
    private static readonly ISerializer YamlWriter = new SerializerBuilder().DisableAliases().Build();
    private static readonly IDeserializer YamlReader = new DeserializerBuilder().Build();

    internal static IReadOnlyDictionary<string, CodecPair> All { get; } = new Dictionary<string, CodecPair>
    {
        ["Prism Binary"] = new(x => Prism.Serialize(x), x => Prism.Deserialize<Specimen>(x)),
        ["Prism Brotli"] = new(x => Prism.Serialize(x, Compressed), x => Prism.Deserialize<Specimen>(x)),
        ["System.Text.Json"] = new(x => JsonSerializer.SerializeToUtf8Bytes(x, JsonSettings), x => JsonSerializer.Deserialize<Specimen>(x, JsonSettings)!),
        ["Newtonsoft.Json"] = new(x => Encoding.UTF8.GetBytes(Newtonsoft.Json.JsonConvert.SerializeObject(x)),
            x => Newtonsoft.Json.JsonConvert.DeserializeObject<Specimen>(Encoding.UTF8.GetString(x), new Newtonsoft.Json.JsonSerializerSettings { MaxDepth = 128 })!),
        ["XmlSerializer"] = new(WriteXml, x => ReadStream(x, stream => (Specimen)Xml.Deserialize(stream)!)),
        ["YamlDotNet"] = new(x => Encoding.UTF8.GetBytes(YamlWriter.Serialize(x)), x => YamlReader.Deserialize<Specimen>(Encoding.UTF8.GetString(x))),
        ["MessagePack"] = new(x => MessagePackSerializer.Serialize(x), x => MessagePackSerializer.Deserialize<Specimen>(x)),
        ["protobuf-net"] = new(x => WriteStream(stream => ProtoBuf.Serializer.Serialize(stream, x)), x => ReadStream(x, ProtoBuf.Serializer.Deserialize<Specimen>)),
        ["MemoryPack"] = new(x => MemoryPackSerializer.Serialize(x), x => MemoryPackSerializer.Deserialize<Specimen>(x)!),
        ["System.Formats.Cbor"] = new(WriteCbor, x => ReadCborValue(new CborReader(x, CborConformanceMode.Strict)))
    };

    private static byte[] WriteXml(Specimen value) => WriteStream(stream =>
    {
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        Xml.Serialize(writer, value);
    });

    private static byte[] WriteStream(Action<Stream> write)
    {
        using var stream = new MemoryStream();
        write(stream);
        return stream.ToArray();
    }

    private static Specimen ReadStream(byte[] data, Func<Stream, Specimen> read)
    {
        using var stream = new MemoryStream(data, writable: false);
        return read(stream);
    }

    private static byte[] WriteCbor(Specimen value)
    {
        var writer = new CborWriter(CborConformanceMode.Strict);
        WriteCborValue(writer, value);
        return writer.Encode();
    }

    private static void WriteCborValue(CborWriter writer, Specimen value)
    {
        writer.WriteStartArray(4);
        writer.WriteInt32(value.Id);
        writer.WriteTextString(value.Text);
        writer.WriteStartArray(value.Values.Length);
        foreach (var number in value.Values)
            writer.WriteInt32(number);
        writer.WriteEndArray();
        writer.WriteStartArray(value.Children.Length);
        foreach (var child in value.Children)
            WriteCborValue(writer, child);
        writer.WriteEndArray();
        writer.WriteEndArray();
    }

    private static Specimen ReadCborValue(CborReader reader)
    {
        if (reader.ReadStartArray() != 4)
            throw new InvalidOperationException("Invalid benchmark input.");
        var value = new Specimen { Id = reader.ReadInt32(), Text = reader.ReadTextString() };
        value.Values = new int[reader.ReadStartArray()!.Value];
        for (var i = 0; i < value.Values.Length; i++)
            value.Values[i] = reader.ReadInt32();
        reader.ReadEndArray();
        value.Children = new Specimen[reader.ReadStartArray()!.Value];
        for (var i = 0; i < value.Children.Length; i++)
            value.Children[i] = ReadCborValue(reader);
        reader.ReadEndArray();
        reader.ReadEndArray();
        return value;
    }
}
