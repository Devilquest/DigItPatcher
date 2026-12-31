using System.Buffers.Binary;

namespace DigItPatcher.Core.Mods;

/// <summary>Parsed NE segment table entry for segment 2 inside <c>MAIN.EXE</c>.</summary>
internal readonly record struct Seg2Info(
    int EntryOffset,
    int AlignmentShift,
    ushort Sector,
    ushort Length,
    ushort Flags,
    ushort MinAlloc,
    int FileOffset,
    int RelocationCount,
    int RelocationBytesOffset);

/// <summary>Reads and relocates NE segment 2 to sector-aligned EOF while preserving its existing relocations.</summary>
internal static class Seg2Relocator
{
    private const int NeHeaderPointer = 0x3C;
    private const int SegmentCountField = 0x1C;
    private const int SegmentTableField = 0x22;
    private const int AlignmentShiftField = 0x32;
    private const int RecordSize = 8;
    private const int RelocationRecordSize = 8;
    private const ushort HasRelocationsFlag = 0x0100;
    private const int Seg2Index = 1; // 0-based index for segment 2
    private const int DefaultAlignmentShift = 9;
    private const int MaxAlignmentShift = 16;

    /// <summary>Reads segment 2's NE metadata and relocation table bounds from <paramref name="exe"/>.</summary>
    public static bool TryReadSeg2(ReadOnlySpan<byte> exe, out Seg2Info info)
    {
        info = default;
        if (exe.Length < NeHeaderPointer + 4) return false;

        uint headerAt = BinaryPrimitives.ReadUInt32LittleEndian(exe.Slice(NeHeaderPointer, 4));
        if (headerAt > int.MaxValue - 0x40 || (int)headerAt + 0x40 > exe.Length) return false;
        int ne = (int)headerAt;

        if (exe[ne] != (byte)'N' || exe[ne + 1] != (byte)'E') return false;

        int segCount = BinaryPrimitives.ReadUInt16LittleEndian(exe.Slice(ne + SegmentCountField, 2));
        int segTableRel = BinaryPrimitives.ReadUInt16LittleEndian(exe.Slice(ne + SegmentTableField, 2));
        int shift = BinaryPrimitives.ReadUInt16LittleEndian(exe.Slice(ne + AlignmentShiftField, 2));
        if (shift == 0) shift = DefaultAlignmentShift;
        if (shift > MaxAlignmentShift || segCount < 2) return false;

        int entryOffset = ne + segTableRel + (Seg2Index * RecordSize);
        if (entryOffset < 0 || entryOffset + RecordSize > exe.Length) return false;

        ushort sector = BinaryPrimitives.ReadUInt16LittleEndian(exe.Slice(entryOffset, 2));
        ushort length = BinaryPrimitives.ReadUInt16LittleEndian(exe.Slice(entryOffset + 2, 2));
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(exe.Slice(entryOffset + 4, 2));
        ushort minAlloc = BinaryPrimitives.ReadUInt16LittleEndian(exe.Slice(entryOffset + 6, 2));

        if ((flags & HasRelocationsFlag) == 0) return false;

        long fileOffsetLong = (long)sector << shift;
        if (fileOffsetLong < 0 || fileOffsetLong + length + 2 > exe.Length) return false;
        int fileOffset = (int)fileOffsetLong;

        int relocCount = BinaryPrimitives.ReadUInt16LittleEndian(exe.Slice(fileOffset + length, 2));
        int relocBytesOffset = fileOffset + length + 2;
        long relocEnd = relocBytesOffset + ((long)relocCount * RelocationRecordSize);
        if (relocEnd > exe.Length) return false;

        info = new Seg2Info(entryOffset, shift, sector, length, flags, minAlloc, fileOffset, relocCount, relocBytesOffset);
        return true;
    }

    /// <summary>Appends an extended segment 2 and its updated relocation table at sector-aligned EOF.</summary>
    public static byte[] Relocate(
        ReadOnlySpan<byte> exe,
        Seg2Info info,
        IReadOnlyList<(int Offset, byte[] Bytes)> hookPatches,
        ReadOnlySpan<byte> payload,
        IReadOnlyList<NeRelocation> addedRelocations)
    {
        int newLength = info.Length + payload.Length;
        if (newLength > ushort.MaxValue)
            throw new InvalidOperationException($"Relocated segment 2 length 0x{newLength:X} exceeds 64 KiB.");

        var newSeg2 = new byte[newLength];
        exe.Slice(info.FileOffset, info.Length).CopyTo(newSeg2);
        foreach (var (offset, bytes) in hookPatches)
            bytes.CopyTo(newSeg2.AsSpan(offset));
        payload.CopyTo(newSeg2.AsSpan(info.Length));

        var addedRelocBytes = new byte[addedRelocations.Count * RelocationRecordSize];
        for (int i = 0; i < addedRelocations.Count; i++)
        {
            var rel = addedRelocations[i];
            if (rel.Offset < 1 || rel.Offset + 4 > newSeg2.Length
                || newSeg2[rel.Offset - 1] != 0x9A
                || newSeg2[rel.Offset] != 0xFF
                || newSeg2[rel.Offset + 1] != 0xFF
                || newSeg2[rel.Offset + 2] != 0x00
                || newSeg2[rel.Offset + 3] != 0x00)
            {
                throw new InvalidOperationException($"Relocation offset 0x{rel.Offset:X} does not point at a far call placeholder.");
            }

            Span<byte> rec = addedRelocBytes.AsSpan(i * RelocationRecordSize, RelocationRecordSize);
            rec[0] = 3; // 32-bit far pointer
            rec[1] = 0; // internal reference
            BinaryPrimitives.WriteUInt16LittleEndian(rec.Slice(2, 2), rel.Offset);
            BinaryPrimitives.WriteUInt16LittleEndian(rec.Slice(4, 2), rel.TargetSegment);
            BinaryPrimitives.WriteUInt16LittleEndian(rec.Slice(6, 2), rel.TargetOffset);
        }

        int totalRelocs = info.RelocationCount + addedRelocations.Count;
        if (totalRelocs > ushort.MaxValue)
            throw new InvalidOperationException($"Relocation count {totalRelocs} exceeds 16-bit limit.");

        int sectorSize = 1 << info.AlignmentShift;
        int pad = (sectorSize - (exe.Length % sectorSize)) % sectorSize;
        int newFileOffset = exe.Length + pad;
        int newSector = newFileOffset >> info.AlignmentShift;
        if (newSector > ushort.MaxValue)
            throw new InvalidOperationException($"Relocated sector 0x{newSector:X} exceeds 16-bit limit.");

        int origRelocLen = info.RelocationCount * RelocationRecordSize;
        var output = new byte[newFileOffset + newSeg2.Length + 2 + origRelocLen + addedRelocBytes.Length];
        exe.CopyTo(output);

        int cursor = newFileOffset;
        newSeg2.CopyTo(output.AsSpan(cursor));
        cursor += newSeg2.Length;

        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(cursor, 2), (ushort)totalRelocs);
        cursor += 2;

        exe.Slice(info.RelocationBytesOffset, origRelocLen).CopyTo(output.AsSpan(cursor));
        cursor += origRelocLen;

        addedRelocBytes.CopyTo(output.AsSpan(cursor));

        Span<byte> entry = output.AsSpan(info.EntryOffset, RecordSize);
        BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(0, 2), (ushort)newSector);
        BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(2, 2), (ushort)newLength);
        BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(4, 2), info.Flags);
        BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(6, 2), (ushort)newLength);

        return output;
    }
}
