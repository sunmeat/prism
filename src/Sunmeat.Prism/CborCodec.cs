using System.Formats.Cbor;
using System.Numerics;

namespace Sunmeat.Prism;

internal static class CborCodec
{
    public static byte[] Encode(Value? value)
    {
        var writer = new CborWriter(CborConformanceMode.Strict);
        Write(writer, value);
        return writer.Encode();
    }

    public static Value? Decode(ReadOnlySpan<byte> data, PrismOptions options)
    {
        var reader = new CborReader(data.ToArray(), CborConformanceMode.Strict);
        var result = Read(reader, new Budget(options), 0);
        if (reader.BytesRemaining != 0)
            throw new PrismDataException("Trailing CBOR content.");
        return result;
    }

    private static void Write(CborWriter writer, Value? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNull();
                break;
            case Scalar { Token: Token.Boolean } boolean:
                writer.WriteBoolean(boolean.Text == "true");
                break;
            case Scalar { Token: Token.Number } number:
                WriteNumber(writer, number.Text);
                break;
            case Scalar scalar:
                writer.WriteTextString(scalar.Text);
                break;
            case Bytes bytes:
                writer.WriteByteString(bytes.Data);
                break;
            case Seq sequence:
                writer.WriteStartArray(sequence.Items.Count);
                foreach (var child in sequence.Items)
                    Write(writer, child);
                writer.WriteEndArray();
                break;
            case Map map:
                writer.WriteStartMap(map.Items.Count);
                foreach (var (name, child) in map.Items)
                {
                    writer.WriteTextString(name);
                    Write(writer, child);
                }
                writer.WriteEndMap();
                break;
        }
    }

    private static void WriteNumber(CborWriter writer, string number)
    {
        Numbers.CheckLength(number.Length);
        if (BigInteger.TryParse(number, System.Globalization.NumberStyles.Integer, Contracts.Invariant, out var integer) &&
            (!integer.IsZero || !number.StartsWith('-')))
        {
            WriteInteger(writer, integer);
            return;
        }

        var (mantissa, exponent) = Numbers.Parts(number);
        if (mantissa.IsZero && number.StartsWith('-'))
        {
            writer.WriteHalf((Half)(-0.0));
            return;
        }
        writer.WriteTag(CborTag.DecimalFraction);
        writer.WriteStartArray(2);
        writer.WriteInt32(exponent);
        WriteInteger(writer, mantissa);
        writer.WriteEndArray();
    }

    private static void WriteInteger(CborWriter writer, BigInteger value)
    {
        if (value >= 0 && value <= ulong.MaxValue)
            writer.WriteUInt64((ulong)value);
        else if (value < 0 && -value - 1 <= ulong.MaxValue)
            writer.WriteCborNegativeIntegerRepresentation((ulong)(-value - 1));
        else
            writer.WriteBigInteger(value);
    }

    private static Value? Read(CborReader reader, Budget budget, int depth)
    {
        budget.Visit(depth);
        switch (reader.PeekState())
        {
            case CborReaderState.Null:
                reader.ReadNull();
                return null;
            case CborReaderState.Boolean:
                return new Scalar(Token.Boolean, reader.ReadBoolean() ? "true" : "false");
            case CborReaderState.TextString:
                return new Scalar(Token.String, reader.ReadTextString());
            case CborReaderState.ByteString:
                return new Bytes(reader.ReadByteString());
            case CborReaderState.UnsignedInteger:
            case CborReaderState.NegativeInteger:
                return new Scalar(Token.Number, ReadInteger(reader).ToString(Contracts.Invariant));
            case CborReaderState.HalfPrecisionFloat:
                return Scalars.Write(Primitive.Half, reader.ReadHalf());
            case CborReaderState.SinglePrecisionFloat:
                return Scalars.Write(Primitive.Single, reader.ReadSingle());
            case CborReaderState.DoublePrecisionFloat:
                return Scalars.Write(Primitive.Double, reader.ReadDouble());
            case CborReaderState.Tag:
                return ReadTagged(reader);
            case CborReaderState.StartArray:
                var items = new List<Value?>();
                budget.Count(RequireLength(reader.ReadStartArray()));
                while (reader.PeekState() != CborReaderState.EndArray)
                    items.Add(Read(reader, budget, depth + 1));
                reader.ReadEndArray();
                return new Seq(items);
            case CborReaderState.StartMap:
                var map = JsonValues.Object();
                budget.Count(RequireLength(reader.ReadStartMap()));
                while (reader.PeekState() != CborReaderState.EndMap)
                {
                    var key = reader.ReadTextString();
                    if (!map.Items.TryAdd(key, Read(reader, budget, depth + 1)))
                        throw new PrismDataException("Duplicate CBOR key.");
                }
                reader.ReadEndMap();
                return map;
            default:
                throw new PrismDataException("Unsupported CBOR value.");
        }
    }

    private static int RequireLength(int? length) =>
        length ?? throw new PrismDataException("Indefinite-length CBOR containers are unsupported.");

    private static Value ReadTagged(CborReader reader)
    {
        var tag = reader.PeekTag();
        if (tag is CborTag.UnsignedBigNum or CborTag.NegativeBigNum)
            return new Scalar(Token.Number, Numbers.FormatInteger(reader.ReadBigInteger()));
        if (tag == CborTag.DecimalFraction)
        {
            reader.ReadTag();
            if (reader.ReadStartArray() != 2)
                throw new PrismDataException("Invalid CBOR decimal fraction.");
            var exponent = reader.ReadInt32();
            var mantissa = ReadInteger(reader);
            reader.ReadEndArray();
            var text = $"{Numbers.FormatInteger(mantissa)}e{exponent.ToString(Contracts.Invariant)}";
            Numbers.CheckLength(text.Length);
            return new Scalar(Token.Number, text);
        }
        throw new PrismDataException("Unsupported CBOR tag.");
    }

    private static BigInteger ReadInteger(CborReader reader) => reader.PeekState() switch
    {
        CborReaderState.UnsignedInteger => reader.ReadUInt64(),
        CborReaderState.NegativeInteger => -new BigInteger(reader.ReadCborNegativeIntegerRepresentation()) - 1,
        CborReaderState.Tag when reader.PeekTag() is CborTag.UnsignedBigNum or CborTag.NegativeBigNum => reader.ReadBigInteger(),
        _ => throw new PrismDataException("Invalid CBOR integer.")
    };
}
