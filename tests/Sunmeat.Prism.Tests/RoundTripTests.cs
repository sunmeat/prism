using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;

namespace Sunmeat.Prism.Tests;

public sealed class RoundTripTests
{
    public static TheoryData<PrismFormat> Formats => new(Enum.GetValues<PrismFormat>());
    public static TheoryData<PrismFormat> NullableFormats => new(Enum.GetValues<PrismFormat>().Where(x => x != PrismFormat.Toml));

    [Theory]
    [MemberData(nameof(Formats))]
    public void FieldsPropertiesAndNestedImmutableRecordsRoundTrip(PrismFormat format)
    {
        var original = new Person
        {
            Name = "Олександр Привіт 🌻 <&>\" ' ! \r\n \\",
            IsAdult = true,
            Password = "do-not-project",
            Age = 24,
            Details = new("Житомир", ["", "α", "日本語"])
        };
        var bytes = Prism.Serialize(original, format);
        var restored = Prism.Deserialize<Person>(bytes, format);
        Assert.Equal(original.Name, restored.Name);
        Assert.Equal(original.IsAdult, restored.IsAdult);
        Assert.Equal(original.Age, restored.Age);
        Assert.Equal(original.Details.City, restored.Details.City);
        Assert.Equal(original.Details.Aliases.AsEnumerable(), restored.Details.Aliases.AsEnumerable());
        Assert.Equal("", restored.Password);
        Assert.DoesNotContain("do-not-project", System.Text.Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(NullableFormats))]
    public void GenericCollectionsAndArraysRoundTrip(PrismFormat format)
    {
        var original = new Container<int>
        {
            ByNumber = new() { [1] = [8, null], [-7] = [] },
            Boxes = [[2], [], [3, 4]],
            Grid = (int[,])Array.CreateInstance(typeof(int), [2, 3], [-1, 0]),
            Queue = new([1, 2]),
            Stack = new([5, 6]),
            Set = [3, 4],
            Tuple = (4, "hey"),
            Fixed = ImmutableDictionary<int, string>.Empty.Add(7, "a"),
            FrozenStack = ImmutableStack.CreateRange(new[] { 1, 2, 3 })
        };
        original.Grid[-1, 2] = 7;
        var restored = Prism.Deserialize<Container<int>>(Prism.Serialize(original, format), format);
        Assert.Equal(original.ByNumber[1], restored.ByNumber[1]);
        Assert.Equal(original.ByNumber[-7], restored.ByNumber[-7]);
        Assert.Equal(original.Boxes, restored.Boxes);
        Assert.Equal(-1, restored.Grid.GetLowerBound(0));
        Assert.Equal(7, restored.Grid[-1, 2]);
        Assert.Equal(original.Queue, restored.Queue);
        Assert.Equal(original.Stack, restored.Stack);
        Assert.True(restored.Set.SetEquals(original.Set));
        Assert.Equal(original.Tuple, restored.Tuple);
        Assert.Equal("a", restored.Fixed[7]);
        Assert.Equal(original.FrozenStack.AsEnumerable(), restored.FrozenStack.AsEnumerable());
    }

    [Theory]
    [MemberData(nameof(NullableFormats))]
    public void PrecisionAndExtendedScalars(PrismFormat format)
    {
        var original = new Extended(
            Int128.MinValue, UInt128.MaxValue, BigInteger.Pow(10, 90) + 7, 1.2345678901234567890123456789m,
            (Half)0.1875, -0.0, float.PositiveInfinity, 'ї', Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"),
            new DateTime(2025, 8, 1, 8, 9, 10, DateTimeKind.Utc).AddTicks(1),
            new DateTimeOffset(2025, 8, 1, 8, 9, 10, TimeSpan.FromMinutes(330)).AddTicks(2),
            new DateOnly(2025, 11, 4), new TimeOnly(8, 1).Add(TimeSpan.FromTicks(10001)),
            TimeSpan.FromTicks(-3), new Uri("../приклад", UriKind.Relative), Flags.A | Flags.B, [0, 1, 255]);
        var options = new PrismOptions { EnumsAsStrings = true };
        var restored = Prism.Deserialize<Extended>(Prism.Serialize(original, format, options), format, options);
        Assert.Equal(original with { Data = restored.Data }, restored);
        Assert.Equal(BitConverter.DoubleToInt64Bits(original.NegativeZero), BitConverter.DoubleToInt64Bits(restored.NegativeZero));
        Assert.Equal(original.Offset.Offset, restored.Offset.Offset);
        Assert.Equal(original.Data, restored.Data);
    }

    [Theory]
    [MemberData(nameof(NullableFormats))]
    public void NullAndEmptyValues(PrismFormat format)
    {
        Assert.Null(Prism.Deserialize<string?>(Prism.Serialize<string?>(null, format), format));
        Assert.Null(Prism.Deserialize<int?>(Prism.Serialize<int?>(null, format), format));
        Assert.Equal(234, Prism.Deserialize<int?>(Prism.Serialize<int?>(234, format), format));
        Assert.Equal("", Prism.Deserialize<string>(Prism.Serialize("", format), format));
        Assert.Empty(Prism.Deserialize<int[]>(Prism.Serialize(Array.Empty<int>(), format), format));
        Assert.NotNull(Prism.Deserialize<Empty>(Prism.Serialize(new Empty(), format), format));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void PolymorphismIsAllowlisted(PrismFormat format)
    {
        Animal source = new Dog { Name = "Rex", Legs = 4, Secret = "secret" };
        var options = new PrismOptions { DerivedTypes = [new(typeof(Animal), typeof(Dog), "dog")] };
        var bytes = Prism.Serialize(source, format, options);
        var restored = Assert.IsType<Dog>(Prism.Deserialize<Animal>(bytes, format, options));
        Assert.Equal("Rex", restored.Name);
        Assert.Equal(4, restored.Legs);
        Assert.Equal("", restored.Secret);
        Assert.Throws<PrismContractException>(() => Prism.Serialize(source, format));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void ConstructorsAndNonPublicOptIn(PrismFormat format)
    {
        var original = new ReadOnlyModel("visible", 7);
        var ordinary = Prism.Deserialize<ReadOnlyModel>(Prism.Serialize(original, format), format);
        Assert.Equal("visible", ordinary.Name);
        Assert.Equal(-1, ordinary.PrivateValue);
        var options = new PrismOptions { IncludeNonPublicMembers = true };
        var secret = Prism.Deserialize<ReadOnlyModel>(Prism.Serialize(original, format, options), format, options);
        Assert.Equal(7, secret.PrivateValue);
    }

    [Theory]
    [InlineData(PrismFormat.Json, """{"name":"good","password":"forged","token":"forged"}""")]
    [InlineData(PrismFormat.Yaml, "name: good\npassword: forged\ntoken: forged")]
    [InlineData(PrismFormat.Toml, "name = 'good'\npassword = 'forged'\ntoken = 'forged'")]
    [InlineData(PrismFormat.Xml, """<object><member name="name"><string>good</string></member><member name="password"><string>forged</string></member><member name="token"><string>forged</string></member></object>""")]
    public void IgnoredMembersAreNeverRestored(PrismFormat format, string input)
    {
        var options = new PrismOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RejectUnknownMembers = true };
        var restored = Prism.Deserialize<Secrets>(input, format, options);
        Assert.Equal("good", restored.Name);
        Assert.Equal("", restored.Token);
        Assert.Equal("", restored.Password);
    }

    [Fact]
    public void CborInputCannotRestoreExcludedMembers()
    {
        var source = new Dictionary<string, string> { ["Name"] = "valid", ["Token"] = "bad", ["Password"] = "bad" };
        var restored = Prism.FromCbor<Secrets>(Prism.ToCbor(source));
        Assert.Equal("valid", restored.Name);
        Assert.Equal("", restored.Password);
        Assert.Equal("", restored.Token);
    }

    [Fact]
    public void TomlRejectsUnrepresentableValues()
    {
        Assert.Throws<PrismDataException>(() => Prism.ToToml<string?>(null));
        Assert.Throws<PrismDataException>(() => Prism.ToToml(new { Array = new int?[] { null } }));
        Assert.Throws<PrismDataException>(() => Prism.ConvertText("""{"x":18446744073709551616}""", PrismFormat.Json, PrismFormat.Toml));
        Assert.Throws<PrismDataException>(() => Prism.ToToml(new { Value = 0.123456789012345678901m }));
        var options = new PrismOptions { OmitNullMembers = true };
        Assert.DoesNotContain("Empty", Prism.ToToml(new { Empty = (string?)null, Okay = 1 }, options), StringComparison.Ordinal);
        var zero = Prism.FromToml<Dictionary<string, double>>(Prism.ToToml(new { NegativeZero = -0.0 }))["NegativeZero"];
        Assert.Equal(BitConverter.DoubleToInt64Bits(-0.0), BitConverter.DoubleToInt64Bits(zero));
    }

    [Fact]
    public void ConvertersAndExternalCodecsShareTheContract()
    {
        var options = new PrismOptions { Converters = [new CurrencyConverter()] };
        var original = new Currency("UAH", 42);
        Assert.Equal(original, Prism.Deserialize<Currency>(Prism.Serialize(original, options), options));
        Assert.Equal(original, Prism.FromJson<Currency>(Prism.ToJson(original, options), options));
        var codec = new JsonCodec();
        var model = new Person { Name = "local", Password = "omitted" };
        var bytes = Prism.SerializeWith(model, codec);
        var restored = Prism.DeserializeWith<Person>(bytes, codec);
        Assert.Equal("local", restored.Name);
        Assert.Equal("", restored.Password);
    }

    [Fact]
    public void TextConversionsAndTypedBinaryConversionWork()
    {
        var yaml = Prism.ConvertText("""{"Name":"hello","Age":8}""", PrismFormat.Json, PrismFormat.Yaml);
        var xml = Prism.ConvertText(yaml, PrismFormat.Yaml, PrismFormat.Xml);
        Assert.Equal("hello", Prism.FromXml<Secrets>(xml).Name);
        var binary = Prism.Convert<Secrets>(yaml, PrismFormat.Yaml, PrismFormat.Binary);
        Assert.Equal("hello", Prism.Deserialize<Secrets>(binary).Name);
        Assert.Equal("hello", Prism.FromCbor<Secrets>(Prism.Convert<Secrets>(binary, PrismFormat.Binary, PrismFormat.Cbor)).Name);
    }

    public sealed class Person
    {
        public string Name { get; set; } = "";
        public int Age { get; set; }
        public bool IsAdult;
        public Place Details { get; init; } = new("", []);
        [NonSerialize] public string Password { get; set; } = "";
    }

    public sealed record Place(string City, ImmutableArray<string> Aliases);

    public sealed class Container<T> where T : struct
    {
        public Dictionary<T, List<T?>> ByNumber { get; set; } = new();
        public T[][] Boxes { get; set; } = [];
        public T[,] Grid { get; set; } = new T[0, 0];
        public Queue<T> Queue { get; set; } = new();
        public Stack<T> Stack { get; set; } = new();
        public HashSet<T> Set { get; set; } = [];
        public (T, string) Tuple { get; set; }
        public ImmutableDictionary<T, string> Fixed { get; set; } = ImmutableDictionary<T, string>.Empty;
        public ImmutableStack<T> FrozenStack { get; set; } = ImmutableStack<T>.Empty;
    }

    public sealed record Extended(Int128 Int, UInt128 Uint, BigInteger Big, decimal Decimal, Half Half,
        double NegativeZero, float Infinity, char Letter, Guid Guid, DateTime Time, DateTimeOffset Offset,
        DateOnly Day, TimeOnly Clock, TimeSpan Duration, Uri Uri, Flags Enum, byte[] Data);

    [Flags] public enum Flags : byte { A = 1, B = 2 }
    public sealed class Empty;

    public abstract class Animal
    {
        public string Name { get; set; } = "";
        [NonSerialize] public virtual string Secret { get; set; } = "";
    }

    public sealed class Dog : Animal
    {
        public override string Secret { get; set; } = "";
        public int Legs { get; set; }
    }

    public sealed class ReadOnlyModel(string name, int hidden = -1)
    {
        public string Name { get; } = name;
        private int Hidden { get; set; } = hidden;
        public int PrivateValue => Hidden;
    }

    public sealed class Secrets
    {
        public string Name { get; set; } = "";
        [NonSerialize] public string Password { get; set; } = "";
        [NonSerialized] public string Token = "";
    }

    public readonly record struct Currency(string Unit, int Cents);
    private sealed class CurrencyConverter : IPrismConverter
    {
        public Type TargetType => typeof(Currency);
        public string WireId => "currency/1";
        public JsonElement Write(object value) => JsonSerializer.SerializeToElement((Currency)value);
        public object Read(JsonElement value) => value.Deserialize<Currency>();
    }

    private sealed class JsonCodec : IPrismFormatCodec
    {
        public byte[] Encode(JsonElement value, PrismOptions options) => JsonSerializer.SerializeToUtf8Bytes(value);
        public JsonElement Decode(ReadOnlySpan<byte> data, PrismOptions options)
        {
            using var document = JsonDocument.Parse(data.ToArray());
            return document.RootElement.Clone();
        }
    }
}
