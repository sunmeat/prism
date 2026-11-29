using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Parsing;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlScalar = YamlDotNet.Core.Events.Scalar;

namespace Sunmeat.Prism;

internal static class Numbers
{
    private const int MaximumLength = 4096;

    public static void CheckLength(int length)
    {
        if (length > MaximumLength)
            throw new PrismLimitException("Maximum numeric literal length exceeded.");
    }

    public static string FormatInteger(BigInteger value)
    {
        // Two's-complement storage of a 4096-digit integer fits in 1702 bytes.
        if (value.GetByteCount() > 1702)
            throw new PrismLimitException("Maximum numeric literal length exceeded.");
        var formatted = value.ToString(Contracts.Invariant);
        CheckLength(formatted.Length);
        return formatted;
    }

    private static readonly Regex JsonNumber = new(@"\A-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static bool IsNumber(string value) => JsonNumber.IsMatch(value);

    public static (BigInteger Mantissa, int Exponent) Parts(string text)
    {
        CheckLength(text.Length);
        if (!IsNumber(text))
            throw new PrismDataException("Invalid numeric value.");
        var exponentIndex = text.AsSpan().IndexOfAny('e', 'E');
        var end = exponentIndex < 0 ? text.Length : exponentIndex;
        var exponent = exponentIndex < 0 ? 0 : int.Parse(text.AsSpan(end + 1), Contracts.Invariant);
        var point = text.AsSpan(0, end).IndexOf('.');
        if (point >= 0)
            exponent = checked(exponent - (end - point - 1));
        var digits = text[..end].Replace(".", "", StringComparison.Ordinal);
        var trimmed = digits.TrimEnd('0');
        if (trimmed.Length == 0 || trimmed == "-")
            return (BigInteger.Zero, 0);
        exponent = checked(exponent + digits.Length - trimmed.Length);
        return (BigInteger.Parse(trimmed, Contracts.Invariant), exponent);
    }

    public static bool SameValue(string first, string second)
    {
        var parts = Parts(first);
        return parts == Parts(second) && (parts.Mantissa != 0 || first.StartsWith('-') == second.StartsWith('-'));
    }
}

internal static class TextCodecs
{
    public static byte[] Encode(Value? value, PrismFormat format, PrismOptions options) => format switch
    {
        PrismFormat.Json => JsonValues.Write(value, options),
        PrismFormat.Xml => WriteXml(value, options),
        PrismFormat.Yaml => WriteYaml(value, options),
        PrismFormat.Toml => WriteToml(value, options),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    public static Value? Decode(ReadOnlySpan<byte> data, PrismFormat format, PrismOptions options)
    {
        if (data.StartsWith(new byte[] { 0xef, 0xbb, 0xbf }))
            data = data[3..];
        if (format == PrismFormat.Json)
        {
            var reader = new Utf8JsonReader(data, new JsonReaderOptions { MaxDepth = options.MaxDepth + 2 });
            if (!reader.Read())
                throw new PrismDataException("Expected a JSON value.");
            var value = JsonValues.Read(ref reader, new Budget(options));
            if (reader.Read())
                throw new PrismDataException("Trailing JSON content.");
            return value;
        }

        var text = BinaryInput.Utf8.GetString(data);
        return format switch
        {
            PrismFormat.Xml => ReadXml(text, options),
            PrismFormat.Yaml => ReadYaml(text, options),
            PrismFormat.Toml => ReadToml(text, options),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
    }

    private static byte[] WriteXml(Value? value, PrismOptions options)
    {
        using var buffer = new MemoryStream();
        using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings
        {
            Encoding = BinaryInput.Utf8,
            Indent = options.WriteIndented,
            NewLineChars = "\n",
            NewLineHandling = NewLineHandling.Entitize
        }))
        {
            WriteXmlValue(writer, value);
        }
        return buffer.ToArray();
    }

    private static void WriteXmlValue(XmlWriter writer, Value? value)
    {
        switch (value)
        {
            case null:
                writer.WriteStartElement("null");
                writer.WriteEndElement();
                break;
            case Bytes bytes:
                writer.WriteStartElement("string");
                writer.WriteBase64(bytes.Data, 0, bytes.Data.Length);
                writer.WriteEndElement();
                break;
            case Scalar scalar:
                writer.WriteElementString(scalar.Token switch
                {
                    Token.Number => "number",
                    Token.Boolean => "boolean",
                    _ => "string"
                }, scalar.Text);
                break;
            case Seq sequence:
                writer.WriteStartElement("array");
                foreach (var child in sequence.Items)
                    WriteXmlValue(writer, child);
                writer.WriteEndElement();
                break;
            case Map map:
                writer.WriteStartElement("object");
                foreach (var (name, child) in map.Items)
                {
                    writer.WriteStartElement("member");
                    writer.WriteAttributeString("name", name);
                    WriteXmlValue(writer, child);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
                break;
        }
    }

    private static Value? ReadXml(string text, PrismOptions options)
    {
        using var source = new StringReader(text);
        using var reader = XmlReader.Create(source, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = options.MaxBytes,
            MaxCharactersFromEntities = 1,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true
        });
        reader.MoveToContent();
        var value = ReadXmlValue(reader, new Budget(options), 0);
        if (reader.MoveToContent() != XmlNodeType.None)
            throw new PrismDataException("Trailing XML content.");
        return value;
    }

    private static Value? ReadXmlValue(XmlReader reader, Budget budget, int depth)
    {
        budget.Visit(depth);
        if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI.Length != 0 || reader.HasAttributes)
            throw new PrismDataException("Invalid Prism XML element.");

        switch (reader.Name)
        {
            case "object":
                var map = JsonValues.Object();
                if (ReadStart(reader, "object"))
                    return map;
                while (reader.MoveToContent() == XmlNodeType.Element)
                {
                    var name = reader.GetAttribute("name");
                    if (reader.Name != "member" || reader.NamespaceURI.Length != 0 ||
                        name is null || reader.AttributeCount != 1 || reader.IsEmptyElement)
                        throw new PrismDataException("Invalid Prism XML member.");
                    budget.Count(map.Items.Count + 1);
                    reader.ReadStartElement();
                    reader.MoveToContent();
                    if (!map.Items.TryAdd(name, ReadXmlValue(reader, budget, depth + 1)))
                        throw new PrismDataException("Duplicate XML member.");
                    reader.MoveToContent();
                    reader.ReadEndElement();
                }
                reader.ReadEndElement();
                return map;
            case "array":
                var items = new List<Value?>();
                if (ReadStart(reader, "array"))
                    return new Seq(items);
                while (reader.MoveToContent() == XmlNodeType.Element)
                {
                    budget.Count(items.Count + 1);
                    items.Add(ReadXmlValue(reader, budget, depth + 1));
                }
                reader.ReadEndElement();
                return new Seq(items);
            case "null":
                if (reader.ReadElementContentAsString().Length != 0)
                    throw new PrismDataException("Invalid XML null.");
                return null;
            case "boolean":
                var boolean = reader.ReadElementContentAsString();
                if (boolean is not ("true" or "false"))
                    throw new PrismDataException("Invalid XML boolean.");
                return new Scalar(Token.Boolean, boolean);
            case "number":
                var number = reader.ReadElementContentAsString();
                Numbers.CheckLength(number.Length);
                if (!Numbers.IsNumber(number))
                    throw new PrismDataException("Invalid XML number.");
                return new Scalar(Token.Number, number);
            case "string":
                return new Scalar(Token.String, reader.ReadElementContentAsString());
            default:
                throw new PrismDataException("Unknown Prism XML element.");
        }
    }

    private static bool ReadStart(XmlReader reader, string name)
    {
        var empty = reader.IsEmptyElement;
        reader.ReadStartElement(name);
        return empty;
    }

    private static byte[] WriteYaml(Value? value, PrismOptions options)
    {
        using var writer = new StringWriter(Contracts.Invariant) { NewLine = "\n" };
        var emitter = new Emitter(writer);
        emitter.Emit(new StreamStart());
        emitter.Emit(new DocumentStart());
        EmitYaml(emitter, value, options.WriteIndented);
        emitter.Emit(new DocumentEnd(true));
        emitter.Emit(new StreamEnd());
        return BinaryInput.Utf8.GetBytes(writer.ToString());
    }

    private static void EmitYaml(IEmitter emitter, Value? value, bool indented)
    {
        switch (value)
        {
            case null:
                EmitScalar(emitter, "null", ScalarStyle.Plain);
                break;
            case Bytes bytes:
                EmitScalar(emitter, Convert.ToBase64String(bytes.Data), ScalarStyle.DoubleQuoted);
                break;
            case Scalar scalar:
                EmitScalar(emitter, scalar.Text, scalar.Token == Token.String ? ScalarStyle.DoubleQuoted : ScalarStyle.Plain);
                break;
            case Seq sequence:
                emitter.Emit(new SequenceStart(AnchorName.Empty, TagName.Empty, true, indented ? SequenceStyle.Block : SequenceStyle.Flow));
                foreach (var child in sequence.Items)
                    EmitYaml(emitter, child, indented);
                emitter.Emit(new SequenceEnd());
                break;
            case Map map:
                emitter.Emit(new MappingStart(AnchorName.Empty, TagName.Empty, true, indented ? MappingStyle.Block : MappingStyle.Flow));
                foreach (var (name, child) in map.Items)
                {
                    EmitScalar(emitter, name, ScalarStyle.DoubleQuoted);
                    EmitYaml(emitter, child, indented);
                }
                emitter.Emit(new MappingEnd());
                break;
        }
    }

    private static void EmitScalar(IEmitter emitter, string value, ScalarStyle style) =>
        emitter.Emit(new YamlScalar(AnchorName.Empty, TagName.Empty, value, style, true, true));

    private static Value? ReadYaml(string text, PrismOptions options)
    {
        using var reader = new StringReader(text);
        var parser = new Parser(reader);
        parser.Consume<StreamStart>();
        parser.Consume<DocumentStart>();
        var result = ReadYamlValue(parser, new Budget(options), 0);
        parser.Consume<DocumentEnd>();
        parser.Consume<StreamEnd>();
        return result;
    }

    private static Value? ReadYamlValue(IParser parser, Budget budget, int depth)
    {
        budget.Visit(depth);
        switch (parser.Current)
        {
            case YamlScalar scalar:
                CheckYamlNode(scalar);
                parser.MoveNext();
                if (scalar.Style != ScalarStyle.Plain)
                    return new Scalar(Token.String, scalar.Value);
                if (scalar.Value is "" or "~" or "null" or "Null" or "NULL")
                    return null;
                if (scalar.Value is "true" or "True" or "TRUE" or "false" or "False" or "FALSE")
                    return new Scalar(Token.Boolean, scalar.Value.ToLowerInvariant());
                if (!Numbers.IsNumber(scalar.Value))
                    return new Scalar(Token.String, scalar.Value);
                Numbers.CheckLength(scalar.Value.Length);
                return new Scalar(Token.Number, scalar.Value);
            case SequenceStart sequence:
                CheckYamlNode(sequence);
                parser.MoveNext();
                var items = new List<Value?>();
                while (!parser.TryConsume<SequenceEnd>(out _))
                {
                    budget.Count(items.Count + 1);
                    items.Add(ReadYamlValue(parser, budget, depth + 1));
                }
                return new Seq(items);
            case MappingStart mapping:
                CheckYamlNode(mapping);
                parser.MoveNext();
                var map = JsonValues.Object();
                while (!parser.TryConsume<MappingEnd>(out _))
                {
                    budget.Count(map.Items.Count + 1);
                    var key = parser.Consume<YamlScalar>();
                    CheckYamlNode(key);
                    if (key.Value == "<<" && key.Style == ScalarStyle.Plain)
                        throw new PrismDataException("YAML merge keys are unsupported.");
                    if (!map.Items.TryAdd(key.Value, ReadYamlValue(parser, budget, depth + 1)))
                        throw new PrismDataException("Duplicate YAML key.");
                }
                return map;
            default:
                throw new PrismDataException("YAML aliases and unsupported nodes are prohibited.");
        }
    }

    private static void CheckYamlNode(NodeEvent node)
    {
        if (!node.Anchor.IsEmpty || !node.Tag.IsEmpty)
            throw new PrismDataException("YAML anchors and explicit tags are prohibited.");
    }

    private static byte[] WriteToml(Value? value, PrismOptions options)
    {
        if (value is not Map)
            throw new PrismDataException("TOML requires an object at the root.");
        var table = (TomlTable)ToToml(value);
        return BinaryInput.Utf8.GetBytes(TomlSerializer.Serialize(table,
            new TomlSerializerOptions { MaxDepth = options.MaxDepth, WriteIndented = options.WriteIndented }));
    }

    private static object ToToml(Value? value)
    {
        switch (value)
        {
            case null:
                throw new PrismDataException("TOML cannot represent null values.");
            case Bytes bytes:
                return Convert.ToBase64String(bytes.Data);
            case Scalar { Token: Token.Boolean } scalar:
                return scalar.Text == "true";
            case Scalar { Token: Token.Number } scalar:
                Numbers.CheckLength(scalar.Text.Length);
                if (long.TryParse(scalar.Text, NumberStyles.Integer, Contracts.Invariant, out var integer))
                {
                    if (integer == 0 && scalar.Text.StartsWith('-'))
                        return -0.0;
                    return integer;
                }
                if (BigInteger.TryParse(scalar.Text, NumberStyles.Integer, Contracts.Invariant, out _))
                    throw new PrismDataException("Integer is outside TOML signed 64-bit range.");
                if (double.TryParse(scalar.Text, CultureInfo.InvariantCulture, out var number) &&
                    double.IsFinite(number) && Numbers.SameValue(scalar.Text, number.ToString("R", Contracts.Invariant)))
                    return number;
                throw new PrismDataException("TOML would lose numeric precision.");
            case Scalar scalar:
                return scalar.Text;
            case Map map:
                var table = new TomlTable();
                foreach (var (name, item) in map.Items)
                    table.Add(name, ToToml(item));
                return table;
            case Seq sequence:
                var result = new TomlArray();
                foreach (var item in sequence.Items)
                    result.Add(ToToml(item));
                return result;
            default:
                throw new PrismDataException("Unsupported TOML value.");
        }
    }

    private static Value ReadToml(string text, PrismOptions options)
    {
        var settings = new TomlSerializerOptions { MaxDepth = options.MaxDepth };
        // Tomlyn's model reader accepts duplicate keys. Its syntax validator enforces TOML redefinition rules.
        SyntaxParser.ParseStrict(text, settings);
        var table = TomlSerializer.Deserialize<TomlTable>(text, settings);
        return FromToml(table, new Budget(options), 0);
    }

    private static Value FromToml(object? value, Budget budget, int depth)
    {
        budget.Visit(depth);
        switch (value)
        {
            case TomlTable table:
                budget.Count(table.Count);
                var map = JsonValues.Object();
                foreach (var (name, item) in table)
                    map.Items.Add(name, FromToml(item, budget, depth + 1));
                return map;
            case TomlArray array:
                budget.Count(array.Count);
                return new Seq(array.Select(x => (Value?)FromToml(x, budget, depth + 1)).ToList());
            case TomlTableArray array:
                budget.Count(array.Count);
                return new Seq(array.Select(x => (Value?)FromToml(x, budget, depth + 1)).ToList());
            case string text:
                return new Scalar(Token.String, text);
            case bool boolean:
                return new Scalar(Token.Boolean, boolean ? "true" : "false");
            case long integer:
                return new Scalar(Token.Number, integer.ToString(Contracts.Invariant));
            case double number:
                return Scalars.Write(Primitive.Double, number);
            case TomlDateTime date:
                return new Scalar(Token.String, date.ToString());
            default:
                throw new PrismDataException("Unsupported TOML value.");
        }
    }
}
