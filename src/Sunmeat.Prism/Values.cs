using System.Buffers;
using System.Text.Json;

namespace Sunmeat.Prism;

internal abstract record Value;
internal enum Token : byte { String = 1, Number, Boolean, Bytes }
internal sealed record Scalar(Token Token, string Text) : Value;
internal sealed record Bytes(byte[] Data) : Value;
internal sealed record Seq(List<Value?> Items) : Value;
internal sealed record Map(Dictionary<string, Value?> Items) : Value;
internal sealed record ObjectSlots(Value?[] Items) : Value;
internal sealed record Variant(int Index, Value? Content) : Value;
internal sealed record Define(int Id, Value? Content) : Value;
internal sealed record Reference(int Id) : Value;
internal sealed record Rect(int[] Lengths, int[] LowerBounds, Seq Content) : Value;

internal sealed class Budget(PrismOptions options)
{
    private int remaining = options.MaxValues;
    private int remainingBytes = options.MaxBytes;

    public void Visit(int depth)
    {
        if (depth > options.MaxDepth)
            throw new PrismLimitException("Maximum nesting depth exceeded.");
        if (remaining-- <= 0)
            throw new PrismLimitException("Maximum value count exceeded.");
    }

    public void Count(int count)
    {
        if (count < 0 || count > options.MaxCollectionLength)
            throw new PrismLimitException("Maximum collection length exceeded.");
    }

    public void Bytes(int count)
    {
        if (count > options.MaxBytes)
            throw new PrismLimitException("Maximum document size exceeded.");
    }

    public void AddBytes(int count)
    {
        if (count > remainingBytes)
            throw new PrismLimitException("Maximum document size exceeded.");
        remainingBytes -= count;
    }

    public void Dimension(int length, int lower)
    {
        Count(length);
        if (length != 0 && (long)lower + length - 1 > int.MaxValue)
            throw new PrismDataException("Invalid array bounds.");
    }
}

internal static class JsonValues
{
    public static Map Object() => new(new(StringComparer.Ordinal));
    public static string Text(Value? value) => value is Scalar scalar
        ? scalar.Text
        : throw new PrismDataException("Expected a scalar value.");

    public static void CheckLimits(Value? value, Budget budget, int depth = 0)
    {
        budget.Visit(depth);
        IEnumerable<Value?> children;
        switch (value)
        {
            case Map map:
                budget.Count(map.Items.Count);
                children = map.Items.Values;
                break;
            case Seq sequence:
                budget.Count(sequence.Items.Count);
                children = sequence.Items;
                break;
            default:
                return;
        }
        foreach (var child in children)
            CheckLimits(child, budget, depth + 1);
    }

    public static byte[] Write(Value? value, PrismOptions options)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions
        {
            Indented = options.WriteIndented,
            MaxDepth = options.MaxDepth * 3 + 8
        });
        Write(writer, value);
        writer.Flush();
        new Budget(options).Bytes(buffer.WrittenCount);
        return buffer.WrittenSpan.ToArray();
    }

    public static JsonElement Element(Value? value, PrismOptions options)
    {
        using var document = JsonDocument.Parse(Write(value, options), new JsonDocumentOptions { MaxDepth = options.MaxDepth * 3 + 8 });
        return document.RootElement.Clone();
    }

    public static Value? Read(ref Utf8JsonReader reader, Budget budget, int depth = 0)
    {
        budget.Visit(depth);
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return null;
            case JsonTokenType.String:
                return new Scalar(Token.String, reader.GetString()!);
            case JsonTokenType.Number:
                Numbers.CheckLength(reader.ValueSpan.Length);
                return new Scalar(Token.Number, BinaryInput.Utf8.GetString(reader.ValueSpan));
            case JsonTokenType.True:
                return new Scalar(Token.Boolean, "true");
            case JsonTokenType.False:
                return new Scalar(Token.Boolean, "false");
            case JsonTokenType.StartArray:
                var list = new List<Value?>();
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndArray)
                        return new Seq(list);
                    budget.Count(list.Count + 1);
                    list.Add(Read(ref reader, budget, depth + 1));
                }
                break;
            case JsonTokenType.StartObject:
                var map = Object();
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndObject)
                        return map;
                    if (reader.TokenType != JsonTokenType.PropertyName)
                        break;
                    budget.Count(map.Items.Count + 1);
                    var name = reader.GetString()!;
                    if (!reader.Read())
                        break;
                    if (!map.Items.TryAdd(name, Read(ref reader, budget, depth + 1)))
                        throw new PrismDataException("Duplicate object key.");
                }
                break;
        }
        throw new PrismDataException("Invalid or incomplete JSON value.");
    }

    public static Value? Read(JsonElement element, Budget budget, int depth = 0)
    {
        budget.Visit(depth);
        switch (element.ValueKind)
        {
            case JsonValueKind.Null:
                return null;
            case JsonValueKind.String:
                return new Scalar(Token.String, element.GetString()!);
            case JsonValueKind.Number:
                var number = element.GetRawText();
                Numbers.CheckLength(number.Length);
                return new Scalar(Token.Number, number);
            case JsonValueKind.True:
                return new Scalar(Token.Boolean, "true");
            case JsonValueKind.False:
                return new Scalar(Token.Boolean, "false");
            case JsonValueKind.Array:
                budget.Count(element.GetArrayLength());
                return new Seq(element.EnumerateArray().Select(x => Read(x, budget, depth + 1)).ToList());
            case JsonValueKind.Object:
                var result = Object();
                foreach (var member in element.EnumerateObject())
                {
                    budget.Count(result.Items.Count + 1);
                    if (!result.Items.TryAdd(member.Name, Read(member.Value, budget, depth + 1)))
                        throw new PrismDataException("Duplicate object key.");
                }
                return result;
            default:
                throw new PrismDataException("Invalid JSON value.");
        }
    }

    private static void Write(Utf8JsonWriter writer, Value? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case Scalar { Token: Token.Number } number:
                writer.WriteRawValue(number.Text);
                break;
            case Scalar { Token: Token.Boolean } boolean:
                writer.WriteBooleanValue(boolean.Text == "true");
                break;
            case Scalar scalar:
                writer.WriteStringValue(scalar.Text);
                break;
            case Bytes bytes:
                writer.WriteBase64StringValue(bytes.Data);
                break;
            case Seq sequence:
                writer.WriteStartArray();
                foreach (var item in sequence.Items)
                    Write(writer, item);
                writer.WriteEndArray();
                break;
            case Map map:
                writer.WriteStartObject();
                foreach (var (name, item) in map.Items)
                {
                    writer.WritePropertyName(name);
                    Write(writer, item);
                }
                writer.WriteEndObject();
                break;
            default:
                throw new PrismDataException("Invalid JSON value.");
        }
    }
}
