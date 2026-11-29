using System.Numerics;

namespace Sunmeat.Prism;

internal sealed record Atom(object Data) : Value;

internal static class Scalars
{
    public static Value Write(Primitive primitive, object value)
    {
        return primitive switch
        {
            Primitive.Bytes => new Bytes((byte[])value),
            Primitive.SByte or Primitive.Byte or Primitive.Int16 or Primitive.UInt16 or
            Primitive.Int32 or Primitive.UInt32 or Primitive.Int64 or Primitive.UInt64 or
            Primitive.Int128 or Primitive.UInt128 or Primitive.NInt or Primitive.NUInt or
            Primitive.Decimal => new Scalar(Token.Number, Format(value)),
            Primitive.BigInteger => new Scalar(Token.Number, Numbers.FormatInteger((BigInteger)value)),
            Primitive.Half or Primitive.Single or Primitive.Double => Float(Format(value, "R")),
            Primitive.Boolean => new Scalar(Token.Boolean, (bool)value ? "true" : "false"),
            Primitive.DateTime or Primitive.DateTimeOffset or Primitive.DateOnly or Primitive.TimeOnly => new Scalar(Token.String, Format(value, "O")),
            Primitive.TimeSpan => new Scalar(Token.String, Format(value, "c")),
            Primitive.Uri => new Scalar(Token.String, ((Uri)value).OriginalString),
            _ => new Scalar(Token.String, Format(value))
        };
    }

    public static object Read(Primitive primitive, Value value)
    {
        if (primitive == Primitive.Bytes && value is Bytes bytes)
            return bytes.Data;
        var scalar = value as Scalar ?? throw new PrismDataException("Expected a scalar value.");
        var text = scalar.Text;
        var culture = Contracts.Invariant;
        if (primitive <= Primitive.Decimal)
            Numbers.CheckLength(text.Length);
        return primitive switch
        {
            Primitive.SByte => sbyte.Parse(text, culture),
            Primitive.Byte => byte.Parse(text, culture),
            Primitive.Int16 => short.Parse(text, culture),
            Primitive.UInt16 => ushort.Parse(text, culture),
            Primitive.Int32 => int.Parse(text, culture),
            Primitive.UInt32 => uint.Parse(text, culture),
            Primitive.Int64 => long.Parse(text, culture),
            Primitive.UInt64 => ulong.Parse(text, culture),
            Primitive.Int128 => Int128.Parse(text, culture),
            Primitive.UInt128 => UInt128.Parse(text, culture),
            Primitive.NInt => nint.Parse(text, culture),
            Primitive.NUInt => nuint.Parse(text, culture),
            Primitive.Half => CheckFloat(Half.Parse(text, culture), scalar),
            Primitive.Single => CheckFloat(float.Parse(text, culture), scalar),
            Primitive.Double => CheckFloat(double.Parse(text, culture), scalar),
            Primitive.Decimal => ReadDecimal(text),
            Primitive.Boolean => bool.Parse(text),
            Primitive.Char => char.Parse(text),
            Primitive.String when scalar.Token == Token.String => text,
            Primitive.Guid => Guid.Parse(text),
            Primitive.DateTime => DateTime.Parse(text, culture, System.Globalization.DateTimeStyles.RoundtripKind),
            Primitive.DateTimeOffset => DateTimeOffset.Parse(text, culture),
            Primitive.DateOnly => DateOnly.Parse(text, culture),
            Primitive.TimeOnly => TimeOnly.Parse(text, culture),
            Primitive.TimeSpan => TimeSpan.Parse(text, culture),
            Primitive.BigInteger => ReadBigInteger(text),
            Primitive.Uri => new Uri(text, UriKind.RelativeOrAbsolute),
            Primitive.Bytes => Convert.FromBase64String(text),
            _ => throw new PrismDataException("The scalar does not match the declared type.")
        };
    }

    private static decimal ReadDecimal(string text)
    {
        var result = decimal.Parse(text, System.Globalization.NumberStyles.Float, Contracts.Invariant);
        if (Numbers.IsNumber(text) && Numbers.Parts(text) != Numbers.Parts(result.ToString(Contracts.Invariant)))
            throw new PrismDataException("Decimal value cannot be represented exactly.");
        return result;
    }

    private static BigInteger ReadBigInteger(string text)
    {
        Numbers.CheckLength(text.Length);
        return BigInteger.Parse(text, Contracts.Invariant);
    }

    private static T CheckFloat<T>(T value, Scalar scalar) where T : IFloatingPointIeee754<T> =>
        scalar.Token == Token.Number && !T.IsFinite(value)
            ? throw new PrismDataException("Floating-point value is outside the declared range.")
            : value;

    private static Scalar Float(string text) =>
        new(text is "NaN" or "Infinity" or "-Infinity" ? Token.String : Token.Number, text);

    private static string Format(object value, string? format = null) =>
        value is IFormattable formattable ? formattable.ToString(format, Contracts.Invariant) : value.ToString()!;
}
