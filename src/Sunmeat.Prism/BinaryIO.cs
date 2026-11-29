using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace Sunmeat.Prism;

internal sealed class BinaryOutput(int limit)
{
    private readonly ArrayBufferWriter<byte> buffer = new();
    public ReadOnlySpan<byte> Span => buffer.WrittenSpan;

    public void Write(ReadOnlySpan<byte> data)
    {
        data.CopyTo(Reserve(data.Length));
    }

    public void Byte(byte value) => Reserve(1)[0] = value;
    public void U16(ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(Reserve(2), value);
    public void U32(uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Reserve(4), value);
    public void U64(ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Reserve(8), value);

    public void Var(UInt128 value)
    {
        while (value > 127)
        {
            Byte((byte)((value & 127) | 128));
            value >>= 7;
        }
        Byte((byte)value);
    }

    public void Signed(Int128 value) => Var(unchecked((UInt128)((value << 1) ^ (value >> 127))));

    public void Blob(ReadOnlySpan<byte> data)
    {
        Var((uint)data.Length);
        Write(data);
    }

    public void String(string value)
    {
        var length = BinaryInput.Utf8.GetByteCount(value);
        Var((uint)length);
        BinaryInput.Utf8.GetBytes(value.AsSpan(), Reserve(length));
    }

    private Span<byte> Reserve(int count)
    {
        if (count > limit - buffer.WrittenCount)
            throw new PrismLimitException("Maximum binary payload size exceeded.");
        var destination = buffer.GetSpan(count)[..count];
        buffer.Advance(count);
        return destination;
    }
}

internal ref struct BinaryInput(ReadOnlySpan<byte> data)
{
    internal static readonly UTF8Encoding Utf8 = new(false, true);
    private ReadOnlySpan<byte> remaining = data;
    public bool Done => remaining.IsEmpty;

    public ReadOnlySpan<byte> Take(int length)
    {
        if ((uint)length > (uint)remaining.Length)
            throw new PrismDataException("Truncated Prism Binary payload.");
        var result = remaining[..length];
        remaining = remaining[length..];
        return result;
    }

    public byte Byte() => Take(1)[0];
    public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
    public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    public ulong U64() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));

    public UInt128 Var()
    {
        UInt128 value = 0;
        for (var shift = 0; shift < 128; shift += 7)
        {
            var current = Byte();
            if (shift == 126 && current > 3)
                break;
            value |= (UInt128)(current & 127) << shift;
            if ((current & 128) == 0)
            {
                if (shift != 0 && current == 0)
                    throw new PrismDataException("Non-canonical variable integer.");
                return value;
            }
        }
        throw new PrismDataException("Variable integer overflow.");
    }

    public Int128 Signed()
    {
        var value = Var();
        return (Int128)(value >> 1) ^ -((Int128)value & 1);
    }

    public int Count(Budget budget)
    {
        var count = checked((int)Var());
        budget.Count(count);
        return count;
    }

    public ReadOnlySpan<byte> Blob() => Take(checked((int)Var()));
    public string String() => Utf8.GetString(Blob());
}
