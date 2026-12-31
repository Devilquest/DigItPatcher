using System.Buffers.Binary;
using System.Text;

namespace DigItPatcher.Core.Mods;

/// <summary>One NE segment relocation targeting a far call inside an executable segment.</summary>
internal readonly record struct NeRelocation(ushort Offset, ushort TargetSegment, ushort TargetOffset);

/// <summary>Minimal 16-bit x86 assembler with local label fixups and NE far-call relocation tracking.</summary>
internal sealed class Asm16
{
    private enum FixupKind { Rel8, Rel16, Abs16 }

    private readonly int _baseAddress;
    private readonly List<byte> _buffer = [];
    private readonly Dictionary<string, int> _labels = new(StringComparer.Ordinal);
    private readonly List<(int Position, FixupKind Kind, string Label)> _fixups = [];
    private readonly List<NeRelocation> _relocations = [];

    public Asm16(int baseAddress) => _baseAddress = baseAddress;

    public int Pc => _baseAddress + _buffer.Count;

    public IReadOnlyDictionary<string, int> Labels => _labels;

    public IReadOnlyList<NeRelocation> Relocations => _relocations;

    public void Label(string name)
    {
        if (!_labels.TryAdd(name, Pc))
            throw new InvalidOperationException($"Duplicate label '{name}'.");
    }

    public void Emit(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes) _buffer.Add(b);
    }

    public void U8(byte value) => _buffer.Add(value);

    public void U16(ushort value)
    {
        _buffer.Add((byte)(value & 0xFF));
        _buffer.Add((byte)(value >> 8));
    }

    public void I8(sbyte value) => _buffer.Add(unchecked((byte)value));

    public void I16(short value) => U16(unchecked((ushort)value));

    public void PascalString(string label, string text)
    {
        byte[] ascii = Encoding.ASCII.GetBytes(text);
        if (ascii.Length > 255) throw new ArgumentException($"Pascal string '{label}' exceeds 255 bytes.", nameof(text));
        Label(label);
        U8((byte)ascii.Length);
        Emit(ascii);
    }

    public void JmpAbs(ushort targetAddress)
    {
        int rel = targetAddress - (Pc + 3);
        U8(0xE9);
        I16((short)rel);
    }

    public void CallAbs(ushort targetAddress)
    {
        int rel = targetAddress - (Pc + 3);
        U8(0xE8);
        I16((short)rel);
    }

    /// <summary>Calls a far-callable routine within segment 2 via <c>push cs; call near</c> with no relocation.</summary>
    public void CallSeg2Far(ushort targetOffset)
    {
        U8(0x0E);
        CallAbs(targetOffset);
    }

    /// <summary>Emits a far call placeholder and registers its NE relocation record.</summary>
    public void CallFar(ushort targetSegment, ushort targetOffset)
    {
        U8(0x9A);
        ushort operandOffset = (ushort)Pc;
        Emit([0xFF, 0xFF, 0x00, 0x00]);
        _relocations.Add(new NeRelocation(operandOffset, targetSegment, targetOffset));
    }

    public void Call(string label)
    {
        U8(0xE8);
        AddFixup(FixupKind.Rel16, label);
    }

    public void Jmp(string label)
    {
        U8(0xE9);
        AddFixup(FixupKind.Rel16, label);
    }

    public void Jcc8(byte opcode, string label)
    {
        U8(opcode);
        AddFixup(FixupKind.Rel8, label);
    }

    public void Je(string label) => Jcc8(0x74, label);

    public void Jne(string label) => Jcc8(0x75, label);

    public void Jae(string label) => Jcc8(0x73, label);

    public void Jbe(string label) => Jcc8(0x76, label);

    public void Ja(string label) => Jcc8(0x77, label);

    public void Jl(string label) => Jcc8(0x7C, label);

    public void Loop(string label) => Jcc8(0xE2, label);

    public void MovRegLabel(byte opcode, string label)
    {
        U8(opcode);
        AddFixup(FixupKind.Abs16, label);
    }

    public byte[] Resolve()
    {
        byte[] output = [.. _buffer];
        foreach (var (position, kind, label) in _fixups)
        {
            if (!_labels.TryGetValue(label, out int target))
                throw new InvalidOperationException($"Undefined label '{label}'.");

            if (kind == FixupKind.Abs16)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(position, 2), (ushort)target);
            }
            else if (kind == FixupKind.Rel16)
            {
                int rel = target - (_baseAddress + position + 2);
                if (rel is < short.MinValue or > short.MaxValue)
                    throw new InvalidOperationException($"Rel16 out of range for '{label}': {rel}.");
                BinaryPrimitives.WriteInt16LittleEndian(output.AsSpan(position, 2), (short)rel);
            }
            else
            {
                int rel = target - (_baseAddress + position + 1);
                if (rel is < sbyte.MinValue or > sbyte.MaxValue)
                    throw new InvalidOperationException($"Rel8 out of range for '{label}': {rel}.");
                output[position] = unchecked((byte)(sbyte)rel);
            }
        }

        return output;
    }

    private void AddFixup(FixupKind kind, string label)
    {
        _fixups.Add((_buffer.Count, kind, label));
        if (kind == FixupKind.Rel8) U8(0);
        else U16(0);
    }
}
