using System.Buffers;
using System.Formats.Cbor;
using System.Reflection;
using System.Text.Json;
using System.Xml;
using Tomlyn;
using YamlDotNet.Core;

namespace Sunmeat.Prism;

/// <summary>Serializes CLR models to Prism Binary, JSON, XML, YAML, TOML and CBOR.</summary>
public static class Prism
{
    /// <summary>Serializes a value as Prism Binary.</summary>
    public static byte[] Serialize<T>(T value, PrismOptions? options = null) => Serialize(value, PrismFormat.Binary, options);

    /// <summary>Serializes a value to bytes. Text formats use UTF-8.</summary>
    public static byte[] Serialize<T>(T value, PrismFormat format, PrismOptions? options = null)
    {
        var contracts = Configure(format, options);
        return Encode(format, contracts, () => new ObjectMapper(contracts, format == PrismFormat.Binary).Project(typeof(T), value), typeof(T));
    }

    /// <summary>Serializes a value to a text format.</summary>
    public static string SerializeText<T>(T value, PrismFormat format, PrismOptions? options = null)
    {
        RequireText(format);
        return BinaryInput.Utf8.GetString(Serialize(value, format, options));
    }

    /// <summary>Deserializes byte-array input.</summary>
    public static T Deserialize<T>(byte[] data, PrismFormat format = PrismFormat.Binary, PrismOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Deserialize<T>(data.AsSpan(), format, options);
    }

    /// <summary>Deserializes byte-array input with Prism Binary options.</summary>
    public static T Deserialize<T>(byte[] data, PrismOptions? options) => Deserialize<T>(data, PrismFormat.Binary, options);

    /// <summary>Deserializes span input with Prism Binary options.</summary>
    public static T Deserialize<T>(ReadOnlySpan<byte> data, PrismOptions? options) => Deserialize<T>(data, PrismFormat.Binary, options);

    /// <summary>Deserializes byte-span input.</summary>
    public static T Deserialize<T>(ReadOnlySpan<byte> data, PrismFormat format = PrismFormat.Binary, PrismOptions? options = null)
    {
        var contracts = Configure(format, options);
        try
        {
            var value = Decode(data, format, contracts, typeof(T));
            return (T)new ObjectMapper(contracts, format == PrismFormat.Binary).Bind(typeof(T), value)!;
        }
        catch (Exception ex) when (IsCodecFailure(ex))
        {
            throw new PrismDataException("Input is invalid for the selected format or declared type.");
        }
    }

    /// <summary>Deserializes memory input.</summary>
    public static T Deserialize<T>(ReadOnlyMemory<byte> data, PrismFormat format = PrismFormat.Binary, PrismOptions? options = null) =>
        Deserialize<T>(data.Span, format, options);

    /// <summary>Deserializes memory input with Prism Binary options.</summary>
    public static T Deserialize<T>(ReadOnlyMemory<byte> data, PrismOptions? options) => Deserialize<T>(data.Span, options);

    /// <summary>Deserializes text in the selected format.</summary>
    public static T Deserialize<T>(string data, PrismFormat format, PrismOptions? options = null)
    {
        RequireText(format);
        return Deserialize<T>(TextBytes(data, options), format, options);
    }

    /// <summary>Serializes a value as JSON.</summary>
    public static string ToJson<T>(T value, PrismOptions? options = null) => SerializeText(value, PrismFormat.Json, options);
    /// <summary>Deserializes a JSON document.</summary>
    public static T FromJson<T>(string data, PrismOptions? options = null) => Deserialize<T>(data, PrismFormat.Json, options);
    /// <summary>Serializes a value as Prism XML.</summary>
    public static string ToXml<T>(T value, PrismOptions? options = null) => SerializeText(value, PrismFormat.Xml, options);
    /// <summary>Deserializes a Prism XML document.</summary>
    public static T FromXml<T>(string data, PrismOptions? options = null) => Deserialize<T>(data, PrismFormat.Xml, options);
    /// <summary>Serializes a value as YAML.</summary>
    public static string ToYaml<T>(T value, PrismOptions? options = null) => SerializeText(value, PrismFormat.Yaml, options);
    /// <summary>Deserializes a YAML document.</summary>
    public static T FromYaml<T>(string data, PrismOptions? options = null) => Deserialize<T>(data, PrismFormat.Yaml, options);
    /// <summary>Serializes a value as TOML.</summary>
    public static string ToToml<T>(T value, PrismOptions? options = null) => SerializeText(value, PrismFormat.Toml, options);
    /// <summary>Deserializes a TOML document.</summary>
    public static T FromToml<T>(string data, PrismOptions? options = null) => Deserialize<T>(data, PrismFormat.Toml, options);
    /// <summary>Serializes a value as precise CBOR.</summary>
    public static byte[] ToCbor<T>(T value, PrismOptions? options = null) => Serialize(value, PrismFormat.Cbor, options);
    /// <summary>Deserializes CBOR data.</summary>
    public static T FromCbor<T>(ReadOnlySpan<byte> data, PrismOptions? options = null) => Deserialize<T>(data, PrismFormat.Cbor, options);

    /// <summary>Writes an encoded document to a buffer writer.</summary>
    public static void Serialize<T>(T value, IBufferWriter<byte> destination, PrismFormat format = PrismFormat.Binary, PrismOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.Write(Serialize(value, format, options));
    }

    /// <summary>Writes a document at the stream's current position. The stream stays open.</summary>
    public static void Serialize<T>(T value, Stream destination, PrismFormat format = PrismFormat.Binary, PrismOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.Write(Serialize(value, format, options));
    }

    /// <summary>Reads a document from the current stream position to EOF. The stream stays open.</summary>
    public static T Deserialize<T>(Stream source, PrismFormat format = PrismFormat.Binary, PrismOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var settings = Configure(format, options).Options;
        return Deserialize<T>(ReadStream(source, settings.MaxBytes, false, default).GetAwaiter().GetResult(), format, options);
    }

    /// <summary>Writes a document using asynchronous stream I/O. The stream stays open.</summary>
    public static async Task SerializeAsync<T>(T value, Stream destination, PrismFormat format = PrismFormat.Binary,
        PrismOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var data = Serialize(value, format, options);
        cancellationToken.ThrowIfCancellationRequested();
        await destination.WriteAsync(data, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads a document to EOF using asynchronous stream I/O. The stream stays open.</summary>
    public static async Task<T> DeserializeAsync<T>(Stream source, PrismFormat format = PrismFormat.Binary,
        PrismOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = Configure(format, options).Options;
        var data = await ReadStream(source, settings.MaxBytes, true, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var value = Deserialize<T>(data, format, options);
        cancellationToken.ThrowIfCancellationRequested();
        return value;
    }

    /// <summary>Saves a document, inferring format from the extension unless given explicitly.</summary>
    public static void Save<T>(T value, string path, PrismFormat? format = null, PrismOptions? options = null)
    {
        var bytes = Serialize(value, format ?? FormatForPath(path), options);
        WriteFile(path, bytes, false, default).GetAwaiter().GetResult();
    }

    /// <summary>Loads a document, inferring format from the extension unless given explicitly.</summary>
    public static T Load<T>(string path, PrismFormat? format = null, PrismOptions? options = null)
    {
        var selected = format ?? FormatForPath(path);
        using var file = File.OpenRead(path);
        return Deserialize<T>(file, selected, options);
    }

    /// <summary>Saves a document using asynchronous file I/O.</summary>
    public static async Task SaveAsync<T>(T value, string path, PrismFormat? format = null, PrismOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bytes = Serialize(value, format ?? FormatForPath(path), options);
        await WriteFile(path, bytes, true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a document using asynchronous file I/O.</summary>
    public static async Task<T> LoadAsync<T>(string path, PrismFormat? format = null, PrismOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var selected = format ?? FormatForPath(path);
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return await DeserializeAsync<T>(file, selected, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Converts between text formats using their shared value model.</summary>
    public static string ConvertText(string data, PrismFormat source, PrismFormat destination, PrismOptions? options = null)
    {
        RequireText(source);
        RequireText(destination);
        return BinaryInput.Utf8.GetString(Convert(TextBytes(data, options), source, destination, options));
    }

    /// <summary>Converts between self-describing formats. Use a typed overload for Prism Binary.</summary>
    public static byte[] Convert(ReadOnlySpan<byte> data, PrismFormat source, PrismFormat destination, PrismOptions? options = null)
    {
        if (source == PrismFormat.Binary || destination == PrismFormat.Binary)
            throw new ArgumentException("Prism Binary conversion requires a declared model type.");
        var contracts = Configure(source, options);
        Configure(destination, options);
        Value? value;
        try
        {
            value = Decode(data, source, contracts, typeof(object));
        }
        catch (Exception ex) when (IsCodecFailure(ex))
        {
            throw new PrismDataException("Input is invalid for the source format.");
        }
        return Encode(destination, contracts, () => value, typeof(object));
    }

    /// <summary>Converts a typed text document to the destination encoding.</summary>
    public static byte[] Convert<T>(string data, PrismFormat source, PrismFormat destination,
        PrismOptions? sourceOptions = null, PrismOptions? destinationOptions = null) =>
        Serialize(Deserialize<T>(data, source, sourceOptions), destination, destinationOptions ?? sourceOptions);

    /// <summary>Converts a typed byte document to the destination encoding.</summary>
    public static byte[] Convert<T>(ReadOnlySpan<byte> data, PrismFormat source, PrismFormat destination,
        PrismOptions? sourceOptions = null, PrismOptions? destinationOptions = null) =>
        Serialize(Deserialize<T>(data, source, sourceOptions), destination, destinationOptions ?? sourceOptions);

    /// <summary>Encodes a value using an application-provided format codec.</summary>
    public static byte[] SerializeWith<T>(T value, IPrismFormatCodec codec, PrismOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(codec);
        var contracts = Configure(PrismFormat.Json, options);
        try
        {
            var element = JsonValues.Element(new ObjectMapper(contracts, false).Project(typeof(T), value), contracts.Options);
            var output = codec.Encode(element, contracts.Options);
            new Budget(contracts.Options).Bytes(output.Length);
            return output;
        }
        catch (Exception ex) when (IsCodecFailure(ex))
        {
            throw new PrismDataException("The custom codec could not encode the value.");
        }
    }

    /// <summary>Decodes a value using an application-provided format codec.</summary>
    public static T DeserializeWith<T>(ReadOnlySpan<byte> data, IPrismFormatCodec codec, PrismOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(codec);
        var contracts = Configure(PrismFormat.Json, options);
        var budget = new Budget(contracts.Options);
        budget.Bytes(data.Length);
        try
        {
            var element = codec.Decode(data, contracts.Options);
            var value = JsonValues.Read(element, budget);
            return (T)new ObjectMapper(contracts, false).Bind(typeof(T), value)!;
        }
        catch (Exception ex) when (IsCodecFailure(ex))
        {
            throw new PrismDataException("The custom codec could not decode the value.");
        }
    }

    private static Contracts Configure(PrismFormat format, PrismOptions? options)
    {
        if (!Enum.IsDefined(format))
            throw new ArgumentOutOfRangeException(nameof(format));
        var contracts = Contracts.For(options);
        if (format != PrismFormat.Binary && (!contracts.Options.EncryptionKey.IsEmpty || contracts.Options.PreserveReferences))
            throw new ArgumentException("Encryption and reference preservation require Prism Binary.", nameof(options));
        return contracts;
    }

    private static byte[] Encode(PrismFormat format, Contracts contracts, Func<Value?> project, Type type)
    {
        try
        {
            var value = project();
            if (format != PrismFormat.Binary)
                JsonValues.CheckLimits(value, new Budget(contracts.Options));
            var bytes = format switch
            {
                PrismFormat.Binary => new BinaryCodec(contracts).Encode(type, value),
                PrismFormat.Cbor => CborCodec.Encode(value),
                _ => TextCodecs.Encode(value, format, contracts.Options)
            };
            new Budget(contracts.Options).Bytes(bytes.Length);
            return bytes;
        }
        catch (Exception ex) when (IsCodecFailure(ex))
        {
            throw new PrismDataException("A value cannot be encoded in the selected format.");
        }
    }

    private static Value? Decode(ReadOnlySpan<byte> data, PrismFormat format, Contracts contracts, Type type)
    {
        new Budget(contracts.Options).Bytes(data.Length);
        return format switch
        {
            PrismFormat.Binary => new BinaryCodec(contracts).Decode(type, data),
            PrismFormat.Cbor => CborCodec.Decode(data, contracts.Options),
            _ => TextCodecs.Decode(data, format, contracts.Options)
        };
    }

    private static bool IsCodecFailure(Exception ex) => ex is JsonException or XmlException or YamlException or
        TomlException or CborContentException or FormatException or ArgumentException or ArithmeticException or
        InvalidOperationException or TargetInvocationException or NotSupportedException;

    private static byte[] TextBytes(string data, PrismOptions? options)
    {
        ArgumentNullException.ThrowIfNull(data);
        try
        {
            var settings = Contracts.For(options).Options;
            new Budget(settings).Bytes(BinaryInput.Utf8.GetByteCount(data));
            return BinaryInput.Utf8.GetBytes(data);
        }
        catch (System.Text.EncoderFallbackException)
        {
            throw new PrismDataException("Input contains invalid Unicode.");
        }
    }

    private static void RequireText(PrismFormat format)
    {
        if (format is not (PrismFormat.Json or PrismFormat.Xml or PrismFormat.Yaml or PrismFormat.Toml))
            throw new ArgumentException("The selected format does not use text.", nameof(format));
    }

    private static PrismFormat FormatForPath(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".prism" => PrismFormat.Binary,
        ".json" => PrismFormat.Json,
        ".xml" => PrismFormat.Xml,
        ".yaml" or ".yml" => PrismFormat.Yaml,
        ".toml" => PrismFormat.Toml,
        ".cbor" => PrismFormat.Cbor,
        _ => throw new ArgumentException("Unknown file extension. Specify a Prism format explicitly.", nameof(path))
    };

    private static async Task<byte[]> ReadStream(Stream source, int maximum, bool async, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = ArrayPool<byte>.Shared.Rent(Math.Min(maximum, 81920));
        try
        {
            while (true)
            {
                var next = (int)Math.Min(chunk.Length, (long)maximum - buffer.Length + 1);
                var count = async
                    ? await source.ReadAsync(chunk.AsMemory(0, next), cancellationToken).ConfigureAwait(false)
                    : source.Read(chunk, 0, next);
                if (count == 0)
                    return buffer.ToArray();
                if (count > maximum - buffer.Length)
                    throw new PrismLimitException("Maximum document size exceeded.");
                buffer.Write(chunk, 0, count);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk, clearArray: true);
        }
    }

    private static async Task WriteFile(string path, byte[] data, bool async, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".prism-{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096,
                async ? FileOptions.Asynchronous : FileOptions.None))
            {
                created = true;
                if (async)
                    await file.WriteAsync(data, cancellationToken).ConfigureAwait(false);
                else
                    file.Write(data);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
            created = false;
        }
        finally
        {
            if (created)
                File.Delete(temporary);
        }
    }
}
