using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace Sunmeat.Prism;

internal sealed class BinaryCodec(Contracts contracts)
{
    private const int HeaderSize = 30;
    private const byte Compressed = 1;
    private const byte Encrypted = 2;
    private const byte References = 4;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private static readonly ConditionalWeakTable<Contracts, ConcurrentDictionary<Type, byte[]>> Schemas = new();
    private readonly Budget budget = new(contracts.Options);
    private PrismOptions Options => contracts.Options;

    public byte[] Encode(Type type, Value? value)
    {
        var schema = Schema(type);
        var writer = new BinaryOutput(Options.MaxBytes);
        Write(writer, type, value, 0);
        var raw = writer.Span;
        byte flags = Options.PreserveReferences ? References : (byte)0;
        var encryption = !Options.EncryptionKey.IsEmpty;
        if (encryption)
            flags |= Encrypted;

        byte[]? compressed = null;
        ReadOnlySpan<byte> payload = raw;
        if (Options.Compress && Options.CompressionLevel != CompressionLevel.NoCompression && raw.Length > 1)
        {
            compressed = ArrayPool<byte>.Shared.Rent(raw.Length - 1);
            var quality = Options.CompressionLevel switch
            {
                CompressionLevel.Fastest => 1,
                CompressionLevel.SmallestSize => 11,
                _ => 4
            };
            if (BrotliEncoder.TryCompress(raw, compressed.AsSpan(0, raw.Length - 1), out var count, quality, 22))
            {
                flags |= Compressed;
                payload = compressed.AsSpan(0, count);
            }
        }

        try
        {
            var overhead = HeaderSize + (encryption ? NonceSize + TagSize : 0);
            if (payload.Length > Options.MaxBytes - overhead)
                throw new PrismLimitException("Maximum document size exceeded.");
            var result = new byte[payload.Length + overhead];
            var header = result.AsSpan(0, HeaderSize);
            "PRSM"u8.CopyTo(header);
            header[4] = 1;
            header[5] = flags;
            schema.CopyTo(header[6..]);
            BinaryPrimitives.WriteUInt32LittleEndian(header[22..], (uint)raw.Length);
            if (encryption)
            {
                var nonce = result.AsSpan(HeaderSize, NonceSize);
                RandomNumberGenerator.Fill(nonce);
                using var aes = new AesGcm(Options.EncryptionKey.Span, TagSize);
                aes.Encrypt(nonce, payload, result.AsSpan(overhead), result.AsSpan(HeaderSize + NonceSize, TagSize), header);
            }
            else
            {
                Fingerprint(payload, header[26..]);
                Transform(payload, result.AsSpan(overhead));
            }
            return result;
        }
        finally
        {
            if (compressed is not null)
                ArrayPool<byte>.Shared.Return(compressed, clearArray: true);
        }
    }

    public Value? Decode(Type type, ReadOnlySpan<byte> input)
    {
        budget.Bytes(input.Length);
        if (input.Length < HeaderSize || !input[..4].SequenceEqual("PRSM"u8))
            throw new PrismDataException("Invalid Prism Binary signature or header.");
        if (input[4] != 1)
            throw new PrismDataException("Unsupported Prism Binary version.");
        var flags = input[5];
        if ((flags & ~(Compressed | Encrypted | References)) != 0)
            throw new PrismDataException("Unknown Prism Binary flags.");
        var encryption = (flags & Encrypted) != 0;
        if (encryption != !Options.EncryptionKey.IsEmpty)
            throw new PrismAuthenticationException("The binary encryption mode and supplied key do not match.");
        var overhead = HeaderSize + (encryption ? NonceSize + TagSize : 0);
        if (input.Length < overhead)
            throw new PrismDataException("Truncated Prism Binary header.");
        var payload = new byte[input.Length - overhead];
        if (encryption)
        {
            try
            {
                using var aes = new AesGcm(Options.EncryptionKey.Span, TagSize);
                aes.Decrypt(input.Slice(HeaderSize, NonceSize), input[overhead..],
                    input.Slice(HeaderSize + NonceSize, TagSize), payload, input[..HeaderSize]);
            }
            catch (CryptographicException)
            {
                throw new PrismAuthenticationException("Prism Binary authentication failed.");
            }
            if (BinaryPrimitives.ReadUInt32LittleEndian(input[26..]) != 0)
                throw new PrismDataException("Invalid encrypted header.");
        }
        else
        {
            Transform(input[overhead..], payload);
            Span<byte> digest = stackalloc byte[4];
            Fingerprint(payload, digest);
            if (!digest.SequenceEqual(input.Slice(26, 4)))
                throw new PrismDataException("Prism Binary payload checksum mismatch.");
        }

        if (((flags & References) != 0) != Options.PreserveReferences || !input.Slice(6, 16).SequenceEqual(Schema(type)))
            throw new PrismDataException("Prism Binary schema or reference mode does not match.");
        var length = BinaryPrimitives.ReadUInt32LittleEndian(input[22..]);
        if (length > Options.MaxBytes)
            throw new PrismLimitException("Maximum expanded binary payload size exceeded.");
        if ((flags & Compressed) != 0)
        {
            if (payload.Length >= length)
                throw new PrismDataException("Invalid compressed payload length.");
            var expanded = new byte[length];
            using var decoder = new BrotliDecoder();
            if (decoder.Decompress(payload, expanded, out var consumed, out var written) != OperationStatus.Done ||
                consumed != payload.Length || written != expanded.Length)
                throw new PrismDataException("Invalid Brotli payload.");
            payload = expanded;
        }
        else if (length != payload.Length)
        {
            throw new PrismDataException("Invalid binary payload length.");
        }

        var reader = new BinaryInput(payload);
        var value = Read(ref reader, type, 0);
        if (!reader.Done)
            throw new PrismDataException("Trailing Prism Binary payload.");
        return value;
    }

    private byte[] Schema(Type type) => Schemas.GetOrCreateValue(contracts).GetOrAdd(type, root =>
    {
        var schema = new BinaryOutput(8 * 1024 * 1024);
        Describe(schema, root, new Dictionary<Type, int>(), 0);
        return SHA256.HashData(schema.Span)[..16];
    });

    private void Describe(BinaryOutput output, Type type, Dictionary<Type, int> known, int depth)
    {
        if (known.TryGetValue(type, out var ordinal))
        {
            output.Byte(0);
            output.Var((uint)ordinal);
            return;
        }
        if (depth > 128)
            throw new PrismContractException("Binary schema nesting is too deep.");
        known.Add(type, known.Count);
        var shape = contracts.Get(type);
        output.Byte((byte)shape.Kind);
        if (Options.PreserveReferences)
            output.Byte(shape.Trackable ? (byte)1 : (byte)0);
        switch (shape.Kind)
        {
            case ShapeKind.Scalar:
                output.Byte((byte)shape.Primitive);
                break;
            case ShapeKind.Converter:
                output.String(shape.Converter!.WireId);
                break;
            case ShapeKind.Array:
                output.Var((uint)type.GetArrayRank());
                output.Byte(type.IsSZArray ? (byte)1 : (byte)0);
                break;
            case ShapeKind.Object:
                output.Byte(type.IsValueType ? (byte)1 : (byte)0);
                output.Var((uint)shape.Slots.Length);
                foreach (var slot in shape.Slots)
                {
                    output.String(slot.Name);
                    Describe(output, slot.Type, known, depth + 1);
                }
                break;
        }
        if (shape.Key is { } key)
            Describe(output, key, known, depth + 1);
        if (shape.Element is { } element)
            Describe(output, element, known, depth + 1);
        var variants = contracts.Derived(type);
        output.Var((uint)variants.Length);
        foreach (var variant in variants)
        {
            output.String(variant.Discriminator);
            Describe(output, variant.DerivedType, known, depth + 1);
        }
    }

    private void Write(BinaryOutput writer, Type type, Value? value, int depth)
    {
        budget.Visit(depth);
        var shape = contracts.Get(type);
        if (shape.Kind == ShapeKind.Nullable || !type.IsValueType)
        {
            if (value is null)
            {
                writer.Byte(0);
                return;
            }
            if (Options.PreserveReferences && !type.IsValueType && value is Reference reference)
            {
                writer.Byte(2);
                writer.Var((uint)reference.Id);
                return;
            }
            if (Options.PreserveReferences && !type.IsValueType && value is Define definition)
            {
                writer.Byte(3);
                writer.Var((uint)definition.Id);
                value = definition.Content;
            }
            else
            {
                writer.Byte(1);
            }
        }

        if (shape.Kind == ShapeKind.Nullable)
            shape = contracts.Get(shape.Element!);
        var variants = contracts.Derived(shape.Type);
        if (variants.Length != 0)
        {
            var variant = (Variant)value!;
            writer.Var((uint)variant.Index);
            if (variant.Index > 0)
                shape = contracts.Get(variants[variant.Index - 1].DerivedType);
            value = variant.Content;
        }

        switch (shape.Kind)
        {
            case ShapeKind.Scalar:
            case ShapeKind.Enum:
                WriteAtom(writer, PrimitiveOf(shape), ((Atom)value!).Data);
                break;
            case ShapeKind.Array when !shape.Type.IsSZArray:
                var rect = (Rect)value!;
                for (var i = 0; i < rect.Lengths.Length; i++)
                {
                    writer.Var((uint)rect.Lengths[i]);
                    writer.Signed(rect.LowerBounds[i]);
                }
                foreach (var item in rect.Content.Items)
                    Write(writer, shape.Element!, item, depth + 1);
                break;
            case ShapeKind.Array:
            case ShapeKind.Sequence:
                var seq = (Seq)value!;
                writer.Var((uint)seq.Items.Count);
                foreach (var item in seq.Items)
                    Write(writer, shape.Element!, item, depth + 1);
                break;
            case ShapeKind.Dictionary when shape.Key == typeof(string):
                var dict = (Map)value!;
                writer.Var((uint)dict.Items.Count);
                foreach (var (key, item) in dict.Items)
                {
                    budget.Visit(depth + 1);
                    writer.String(key);
                    Write(writer, shape.Element!, item, depth + 1);
                }
                break;
            case ShapeKind.Dictionary:
                var entries = (Seq)value!;
                writer.Var((uint)entries.Items.Count);
                foreach (var pair in entries.Items.Cast<Seq>())
                {
                    Write(writer, shape.Key!, pair.Items[0], depth + 1);
                    Write(writer, shape.Element!, pair.Items[1], depth + 1);
                }
                break;
            case ShapeKind.Object:
                var obj = (ObjectSlots)value!;
                for (var i = 0; i < obj.Items.Length; i++)
                    Write(writer, shape.Slots[i].Type, obj.Items[i], depth + 1);
                break;
            case ShapeKind.Converter:
                WriteDynamic(writer, value, depth + 1);
                break;
            default:
                throw new PrismContractException("A registered concrete type is required.");
        }
    }

    private Value? Read(ref BinaryInput reader, Type type, int depth)
    {
        budget.Visit(depth);
        var shape = contracts.Get(type);
        var id = -1;
        if (shape.Kind == ShapeKind.Nullable || !type.IsValueType)
        {
            switch (reader.Byte())
            {
                case 0:
                    return null;
                case 1:
                    break;
                case 2 when Options.PreserveReferences && !type.IsValueType:
                    return new Reference(checked((int)reader.Var()));
                case 3 when Options.PreserveReferences && !type.IsValueType:
                    id = checked((int)reader.Var());
                    break;
                default:
                    throw new PrismDataException("Invalid binary presence marker.");
            }
        }

        if (shape.Kind == ShapeKind.Nullable)
            shape = contracts.Get(shape.Element!);
        var variants = contracts.Derived(shape.Type);
        var index = 0;
        if (variants.Length != 0)
        {
            index = checked((int)reader.Var());
            if (index > variants.Length)
                throw new PrismDataException("Invalid binary subtype index.");
            if (index > 0)
                shape = contracts.Get(variants[index - 1].DerivedType);
        }

        var value = ReadValue(ref reader, shape, depth);
        if (variants.Length != 0)
            value = new Variant(index, value);
        return id >= 0 ? new Define(id, value) : value;
    }

    private Value? ReadValue(ref BinaryInput reader, Shape shape, int depth)
    {
        switch (shape.Kind)
        {
            case ShapeKind.Scalar:
            case ShapeKind.Enum:
                return new Atom(ReadAtom(ref reader, PrimitiveOf(shape)));
            case ShapeKind.Array when !shape.Type.IsSZArray:
                var lengths = new int[shape.Type.GetArrayRank()];
                var lower = new int[lengths.Length];
                for (var i = 0; i < lengths.Length; i++)
                {
                    lengths[i] = reader.Count(budget);
                    lower[i] = checked((int)reader.Signed());
                    budget.Dimension(lengths[i], lower[i]);
                }
                return new Rect(lengths, lower, ReadSequence(ref reader, shape.Element!, ObjectMapper.ArrayLength(lengths, budget), depth));
            case ShapeKind.Array:
            case ShapeKind.Sequence:
                return ReadSequence(ref reader, shape.Element!, reader.Count(budget), depth);
            case ShapeKind.Dictionary when shape.Key == typeof(string):
                var dict = JsonValues.Object();
                var count = reader.Count(budget);
                for (var i = 0; i < count; i++)
                {
                    budget.Visit(depth + 1);
                    var key = reader.String();
                    if (!dict.Items.TryAdd(key, Read(ref reader, shape.Element!, depth + 1)))
                        throw new PrismDataException("Duplicate dictionary key.");
                }
                return dict;
            case ShapeKind.Dictionary:
                var entries = new List<Value?>();
                var entryCount = reader.Count(budget);
                for (var i = 0; i < entryCount; i++)
                    entries.Add(new Seq([Read(ref reader, shape.Key!, depth + 1), Read(ref reader, shape.Element!, depth + 1)]));
                return new Seq(entries);
            case ShapeKind.Object:
                budget.Count(shape.Slots.Length);
                var fields = new Value?[shape.Slots.Length];
                for (var i = 0; i < fields.Length; i++)
                    fields[i] = Read(ref reader, shape.Slots[i].Type, depth + 1);
                return new ObjectSlots(fields);
            case ShapeKind.Converter:
                return ReadDynamic(ref reader, depth + 1);
            default:
                throw new PrismDataException("A registered concrete type is required.");
        }
    }

    private Seq ReadSequence(ref BinaryInput reader, Type type, int count, int depth)
    {
        var items = new List<Value?>();
        for (var i = 0; i < count; i++)
            items.Add(Read(ref reader, type, depth + 1));
        return new Seq(items);
    }

    private Primitive PrimitiveOf(Shape shape) =>
        shape.Kind == ShapeKind.Enum ? contracts.Get(shape.Element!).Primitive : shape.Primitive;

    private static void WriteAtom(BinaryOutput output, Primitive primitive, object value)
    {
        switch (primitive)
        {
            case Primitive.SByte: output.Signed((sbyte)value); break;
            case Primitive.Byte: output.Byte((byte)value); break;
            case Primitive.Int16: output.Signed((short)value); break;
            case Primitive.UInt16: output.Var((ushort)value); break;
            case Primitive.Int32: output.Signed((int)value); break;
            case Primitive.UInt32: output.Var((uint)value); break;
            case Primitive.Int64: output.Signed((long)value); break;
            case Primitive.UInt64: output.Var((ulong)value); break;
            case Primitive.Int128: output.Signed((Int128)value); break;
            case Primitive.UInt128: output.Var((UInt128)value); break;
            case Primitive.NInt: output.Signed((nint)value); break;
            case Primitive.NUInt: output.Var((nuint)value); break;
            case Primitive.Half: output.U16(BitConverter.HalfToUInt16Bits((Half)value)); break;
            case Primitive.Single: output.U32(BitConverter.SingleToUInt32Bits((float)value)); break;
            case Primitive.Double: output.U64(BitConverter.DoubleToUInt64Bits((double)value)); break;
            case Primitive.Decimal:
                Span<int> bits = stackalloc int[4];
                decimal.GetBits((decimal)value, bits);
                foreach (var part in bits)
                    output.U32((uint)part);
                break;
            case Primitive.Boolean: output.Byte((bool)value ? (byte)1 : (byte)0); break;
            case Primitive.Char: output.Var((char)value); break;
            case Primitive.String: output.String((string)value); break;
            case Primitive.Guid:
                Span<byte> guid = stackalloc byte[16];
                ((Guid)value).TryWriteBytes(guid, bigEndian: true, out _);
                output.Write(guid);
                break;
            case Primitive.DateTime:
                var time = (DateTime)value;
                output.Var(((UInt128)time.Ticks << 2) | (uint)time.Kind);
                break;
            case Primitive.DateTimeOffset:
                var offset = (DateTimeOffset)value;
                output.Var((ulong)offset.Ticks);
                output.Signed(offset.Offset.Ticks / TimeSpan.TicksPerMinute);
                break;
            case Primitive.DateOnly: output.Var((uint)((DateOnly)value).DayNumber); break;
            case Primitive.TimeOnly: output.Var((ulong)((TimeOnly)value).Ticks); break;
            case Primitive.TimeSpan: output.Signed(((TimeSpan)value).Ticks); break;
            case Primitive.BigInteger: output.Blob(((BigInteger)value).ToByteArray()); break;
            case Primitive.Uri: output.String(((Uri)value).OriginalString); break;
            case Primitive.Bytes: output.Blob((byte[])value); break;
            default: throw new PrismContractException("Unsupported binary scalar.");
        }
    }

    private static object ReadAtom(ref BinaryInput input, Primitive primitive)
    {
        return primitive switch
        {
            Primitive.SByte => checked((sbyte)input.Signed()),
            Primitive.Byte => input.Byte(),
            Primitive.Int16 => checked((short)input.Signed()),
            Primitive.UInt16 => checked((ushort)input.Var()),
            Primitive.Int32 => checked((int)input.Signed()),
            Primitive.UInt32 => checked((uint)input.Var()),
            Primitive.Int64 => checked((long)input.Signed()),
            Primitive.UInt64 => checked((ulong)input.Var()),
            Primitive.Int128 => input.Signed(),
            Primitive.UInt128 => input.Var(),
            Primitive.NInt => checked((nint)input.Signed()),
            Primitive.NUInt => checked((nuint)input.Var()),
            Primitive.Half => BitConverter.UInt16BitsToHalf(input.U16()),
            Primitive.Single => BitConverter.UInt32BitsToSingle(input.U32()),
            Primitive.Double => BitConverter.UInt64BitsToDouble(input.U64()),
            Primitive.Decimal => new decimal([(int)input.U32(), (int)input.U32(), (int)input.U32(), (int)input.U32()]),
            Primitive.Boolean => input.Byte() switch { 0 => false, 1 => true, _ => throw new PrismDataException("Invalid boolean.") },
            Primitive.Char => checked((char)(ushort)input.Var()),
            Primitive.String => input.String(),
            Primitive.Guid => new Guid(input.Take(16), bigEndian: true),
            Primitive.DateTime => ReadTime(input.Var()),
            Primitive.DateTimeOffset => new DateTimeOffset(checked((long)input.Var()), new TimeSpan(checked((long)input.Signed() * TimeSpan.TicksPerMinute))),
            Primitive.DateOnly => DateOnly.FromDayNumber(checked((int)input.Var())),
            Primitive.TimeOnly => new TimeOnly(checked((long)input.Var())),
            Primitive.TimeSpan => new TimeSpan(checked((long)input.Signed())),
            Primitive.BigInteger => new BigInteger(input.Blob()),
            Primitive.Uri => new Uri(input.String(), UriKind.RelativeOrAbsolute),
            Primitive.Bytes => input.Blob().ToArray(),
            _ => throw new PrismDataException("Unsupported binary scalar.")
        };
    }

    private static DateTime ReadTime(UInt128 value) => new(checked((long)(value >> 2)), (DateTimeKind)(byte)(value & 3));

    private void WriteDynamic(BinaryOutput output, Value? value, int depth)
    {
        budget.Visit(depth);
        switch (value)
        {
            case null:
                output.Byte(0);
                break;
            case Scalar scalar:
                output.Byte((byte)scalar.Token);
                if (scalar.Token == Token.Boolean)
                    output.Byte(scalar.Text == "true" ? (byte)1 : (byte)0);
                else
                    output.String(scalar.Text);
                break;
            case Seq sequence:
                output.Byte(5);
                output.Var((uint)sequence.Items.Count);
                foreach (var child in sequence.Items)
                    WriteDynamic(output, child, depth + 1);
                break;
            case Map map:
                output.Byte(6);
                output.Var((uint)map.Items.Count);
                foreach (var (name, child) in map.Items)
                {
                    output.String(name);
                    WriteDynamic(output, child, depth + 1);
                }
                break;
            default:
                throw new PrismContractException("Unsupported converter representation.");
        }
    }

    private Value? ReadDynamic(ref BinaryInput input, int depth)
    {
        budget.Visit(depth);
        switch (input.Byte())
        {
            case 0: return null;
            case 1: return new Scalar(Token.String, input.String());
            case 2: return new Scalar(Token.Number, input.String());
            case 3: return new Scalar(Token.Boolean, (bool)ReadAtom(ref input, Primitive.Boolean) ? "true" : "false");
            case 5:
                var items = new List<Value?>();
                var count = input.Count(budget);
                for (var i = 0; i < count; i++)
                    items.Add(ReadDynamic(ref input, depth + 1));
                return new Seq(items);
            case 6:
                var map = JsonValues.Object();
                var members = input.Count(budget);
                for (var i = 0; i < members; i++)
                {
                    if (!map.Items.TryAdd(input.String(), ReadDynamic(ref input, depth + 1)))
                        throw new PrismDataException("Duplicate converter object key.");
                }
                return map;
            default:
                throw new PrismDataException("Invalid converter representation.");
        }
    }

    private static void Fingerprint(ReadOnlySpan<byte> data, Span<byte> shortHash)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(data, hash);
        hash[..shortHash.Length].CopyTo(shortHash);
    }

    private static void Transform(ReadOnlySpan<byte> input, Span<byte> output)
    {
        for (var i = 0; i < input.Length; i++)
            output[i] = (byte)(input[i] ^ 0xa5);
    }
}
