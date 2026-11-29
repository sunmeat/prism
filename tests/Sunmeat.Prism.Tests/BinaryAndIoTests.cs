using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Sunmeat.Prism.Tests;

public sealed class BinaryAndIoTests
{
    [Fact]
    public void HeaderAndFixtureAreStable()
    {
        var original = new Fixture { Z = true, A = -2 };
        var actual = Prism.Serialize(original);
        Assert.Equal("PRSM"u8.ToArray(), actual[..4]);
        Assert.Equal((byte)1, actual[4]);
        Assert.Equal(new byte[] { 0xa4, 0xa6, 0xa4 }, actual[30..]);

        var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "v1.prism");
        var expected = File.ReadAllBytes(fixturePath);
        Assert.Equal(expected, actual);
        var copy = Prism.Deserialize<Reordered>(expected);
        Assert.Equal(-2, copy.A);
        Assert.True(copy.Z);
        Assert.Throws<PrismDataException>(() => Prism.Deserialize<Renamed>(expected));
        Assert.Throws<PrismDataException>(() => Prism.Deserialize<Added>(expected));
        Assert.Throws<PrismDataException>(() => Prism.Deserialize<Removed>(expected));
        Assert.Throws<PrismDataException>(() => Prism.Deserialize<ChangedType>(expected));
    }

    [Fact]
    public void UnknownVersionsCorruptionAndTrailingBytesFail()
    {
        var data = Prism.Serialize(42);
        byte[] version = [.. data];
        version[4] = 2;
        Assert.Contains("version", Assert.Throws<PrismDataException>(() => Prism.Deserialize<int>(version)).Message);
        byte[] flags = [.. data];
        flags[5] = 128;
        Assert.Throws<PrismDataException>(() => Prism.Deserialize<int>(flags));
        for (var i = 0; i < data.Length; i++)
            Assert.Throws<PrismDataException>(() => Prism.Deserialize<int>(data.AsSpan(0, i)));
        byte[] corrupt = [.. data];
        corrupt[^1] ^= 1;
        Assert.Throws<PrismDataException>(() => Prism.Deserialize<int>(corrupt));
        Assert.Throws<PrismDataException>(() => Prism.Deserialize<int>([.. data.AsSpan(), 0]));
    }

    [Fact]
    public void BinaryStringsAreTransformedAndBrotliIsBounded()
    {
        var words = string.Concat(Enumerable.Repeat("Bilingual Українська 日本語 🌻", 4000));
        var plain = Prism.Serialize(words);
        Assert.Equal(-1, plain.AsSpan().IndexOf(Encoding.UTF8.GetBytes(words[..128])));
        Assert.Equal(-1, plain.AsSpan().IndexOf(Encoding.Unicode.GetBytes(words[..128])));
        var options = new PrismOptions { Compress = true };
        var compressed = Prism.Serialize(words, options);
        Assert.True(compressed.Length * 10 < plain.Length);
        Assert.Equal(words, Prism.Deserialize<string>(compressed));
        Assert.Throws<PrismLimitException>(() => Prism.Deserialize<string>(compressed, new PrismOptions { MaxBytes = 2048 }));
    }

    [Fact]
    public void EncryptionAuthenticatesPayloadAndHeader()
    {
        var options = new PrismOptions { EncryptionKey = RandomNumberGenerator.GetBytes(32), Compress = true };
        const string original = "Секрет";
        var first = Prism.Serialize(original, options);
        var second = Prism.Serialize(original, options);
        Assert.False(first.AsSpan(30, 12).SequenceEqual(second.AsSpan(30, 12)));
        Assert.Equal(original, Prism.Deserialize<string>(first, options));
        Assert.Throws<PrismAuthenticationException>(() => Prism.Deserialize<string>(first));
        Assert.Throws<PrismAuthenticationException>(() =>
            Prism.Deserialize<string>(first, new PrismOptions { EncryptionKey = RandomNumberGenerator.GetBytes(32) }));
        first[6] ^= 1;
        Assert.Throws<PrismAuthenticationException>(() => Prism.Deserialize<string>(first, options));
        first[6] ^= 1;
        first[^1] ^= 1;
        Assert.Throws<PrismAuthenticationException>(() => Prism.Deserialize<string>(first, options));
    }

    [Fact]
    public void MutableReferencesCyclesAndStackOrderArePreserved()
    {
        var graph = new Node { Name = "root" };
        var node = new Node { Name = "child", Next = graph };
        graph.Next = node;
        graph.Children.Push(node);
        graph.Children.Push(node);
        Assert.Throws<PrismContractException>(() => Prism.Serialize(graph));
        Assert.Throws<PrismContractException>(() => Prism.ToJson(graph));
        var options = new PrismOptions { PreserveReferences = true };
        var bytes = Prism.Serialize(graph, options);
        var restored = Prism.Deserialize<Node>(bytes, options);
        Assert.Same(restored, restored.Next!.Next);
        Assert.Same(restored.Next, restored.Children.Pop());
        Assert.Same(restored.Next, restored.Children.Pop());
        Assert.Throws<PrismDataException>(() => Prism.Deserialize<Node>(bytes));
    }

    [Fact]
    public async Task SyncAndAsyncFilesStreamsAndBuffersRoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            foreach (var extension in new[] { "prism", "json", "XML", "yaml", "yml", "toml", "cbor" })
            {
                var file = Path.Combine(path, "fixture." + extension);
                await Prism.SaveAsync(new Fixture { A = 10, Z = true }, file);
                Assert.Equal(10, Prism.Load<Fixture>(file).A);
                Prism.Save(new Fixture { A = 11 }, file);
                Assert.Equal(11, (await Prism.LoadAsync<Fixture>(file)).A);
            }
            var custom = Path.Combine(path, "value.unknown");
            await Prism.SaveAsync(9, custom, PrismFormat.Json);
            Assert.Equal(9, await Prism.LoadAsync<int>(custom, PrismFormat.Json));
            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Prism.SaveAsync(10, custom, PrismFormat.Json, cancellationToken: canceled.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Prism.LoadAsync<int>(custom, PrismFormat.Json, cancellationToken: canceled.Token));
            Assert.Equal(9, Prism.Load<int>(custom, PrismFormat.Json));
            Assert.Throws<ArgumentException>(() => Prism.Load<int>(custom));
            Assert.Empty(Directory.EnumerateFiles(path, "*.tmp"));

            using var sink = new MemoryStream();
            await Prism.SerializeAsync(101, sink);
            sink.Position = 0;
            Assert.Equal(101, await Prism.DeserializeAsync<int>(sink));
            sink.Position = 0;
            Assert.Equal(101, Prism.Deserialize<int>(sink));
            sink.Position = 0;
            Prism.Serialize(103, sink);
            sink.Position = 0;
            Assert.Equal(103, Prism.Deserialize<int>(sink));
            var writer = new ArrayBufferWriter<byte>();
            Prism.Serialize(102, writer);
            Assert.Equal(102, Prism.Deserialize<int>(writer.WrittenMemory));
            Assert.Equal(102, Prism.Deserialize<int>(writer.WrittenSpan));
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public void ParallelOperationsShareContractsSafely()
    {
        var options = new PrismOptions { Compress = true };
        Parallel.For(0, 512, i =>
        {
            var bytes = Prism.Serialize(new Fixture { A = i, Z = (i & 1) != 0 }, options);
            Assert.Equal(i, Prism.Deserialize<Fixture>(bytes, options).A);
        });
    }

    [Fact]
    public void IntegerRoundTripsAcrossRandomAndBoundaryValues()
    {
        var random = new Random(12345);
        Span<byte> randomBytes = stackalloc byte[16];
        for (var i = 0; i < 4000; i++)
        {
            random.NextBytes(randomBytes);
            var value = BinaryPrimitives.ReadInt128LittleEndian(randomBytes);
            Assert.Equal(value, Prism.Deserialize<Int128>(Prism.Serialize(value)));
        }

        foreach (var value in new Int128[] { 0, 1, -1, 63, -64, 64, -65, Int128.MaxValue, Int128.MinValue })
            Assert.Equal(value, Prism.Deserialize<Int128>(Prism.Serialize(value)));
    }

    [Fact]
    public void SeededFuzzExercisesPayloadParserWithValidChecksums()
    {
        var random = new Random(9184);
        var options = new PrismOptions { MaxBytes = 4096, MaxCollectionLength = 128, MaxValues = 512 };
        var seeds = new[] { Prism.Serialize(new Fixture { A = 5, Z = true }), Prism.Serialize(new List<int> { -3, 123, int.MaxValue }) };
        for (var i = 0; i < 3000; i++)
        {
            var seed = seeds[i % seeds.Length];
            var length = random.Next(0, 128);
            var data = new byte[30 + length];
            seed.AsSpan(0, 30).CopyTo(data);
            var payload = data.AsSpan(30);
            random.NextBytes(payload);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(22), length);
            SHA256.HashData(payload).AsSpan(0, 4).CopyTo(data.AsSpan(26));
            for (var j = 0; j < payload.Length; j++)
                payload[j] ^= 0xa5;
            var error = Record.Exception(() =>
            {
                if (i % 2 == 0)
                    Prism.Deserialize<Fixture>(data, options);
                else
                    Prism.Deserialize<List<int>>(data, options);
            });
            Assert.True(error is null or PrismException);
        }
    }

    [Fact]
    public void ParserLimitsAndSafeErrors()
    {
        Assert.Throws<PrismDataException>(() => Prism.FromXml<string>("""<!DOCTYPE x [<!ENTITY secret SYSTEM "file:///x">]><string>&secret;</string>"""));
        Assert.Throws<PrismDataException>(() => Prism.FromYaml<string>("!Clr secret-value"));
        Assert.Throws<PrismDataException>(() => Prism.FromYaml<Dictionary<string, string>>("a: &one text\nb: *one"));
        Assert.Throws<PrismLimitException>(() => Prism.FromJson<int[]>("[1,2,3]", new PrismOptions { MaxCollectionLength = 2 }));
        Assert.Throws<PrismLimitException>(() => Prism.FromYaml<int[][][]>("[[[1]]]", new PrismOptions { MaxDepth = 2 }));
        Assert.Throws<PrismLimitException>(() => Prism.FromJson<string>("\"0123456789\"", new PrismOptions { MaxBytes = 10 }));
        var error = Assert.Throws<PrismDataException>(() => Prism.FromJson<int>("\"secret-value\""));
        Assert.DoesNotContain("secret-value", error.ToString(), StringComparison.Ordinal);
        Assert.Throws<PrismDataException>(() => Prism.FromJson<Dictionary<string, int>>("""{"a":1,"a":2}"""));
        Assert.Throws<PrismDataException>(() => Prism.FromCbor<int>([0x01, 0x02]));
        Assert.Throws<PrismLimitException>(() => Prism.FromJson<System.Numerics.BigInteger>(new string('9', 4097)));
        Assert.Throws<PrismLimitException>(() => Prism.FromJson<int[][][]>("[[[1]]]", new PrismOptions { MaxDepth = 2 }));
        Assert.Throws<PrismDataException>(() => Prism.FromJson<decimal>("0.123456789012345678901234567899"));
        Assert.Throws<PrismDataException>(() => Prism.FromJson<int>("-"));
        Assert.Throws<PrismDataException>(() => Prism.FromJson<int>("1 2"));
        Assert.Throws<PrismDataException>(() => Prism.FromJson<int[]>("[1,"));
        Assert.Throws<PrismDataException>(() => Prism.FromJson<Fixture>("{} {}"));
    }

    public sealed class Fixture
    {
        public bool Z { get; set; }
        public int A { get; set; }
    }

    public sealed class Reordered
    {
        public int A { get; set; }
        public bool Z { get; set; }
    }

    public sealed record Renamed(int B, bool Z);
    public sealed record Added(int A, bool Z, int Extra);
    public sealed record Removed(int A);
    public sealed record ChangedType(long A, bool Z);

    public sealed class Node
    {
        public string Name { get; set; } = "";
        public Node? Next { get; set; }
        public Stack<Node> Children { get; set; } = new();
    }
}
