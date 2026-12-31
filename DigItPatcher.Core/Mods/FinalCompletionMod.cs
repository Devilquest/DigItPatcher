using System.Buffers.Binary;
using DigItPatcher.Core.Install;

namespace DigItPatcher.Core.Mods;

/// <summary>Adds the ending completion summary, final boss 100% auto-save, and boss-door completed signpost in <c>MAIN.EXE</c>.</summary>
internal sealed class FinalCompletionMod : IMod
{
    private const string ExeName = "MAIN.EXE";

    /// <inheritdoc/>
    public string Id => "FinalCompletion";

    /// <inheritdoc/>
    public string TargetFile => ExeName;

    /// <inheritdoc/>
    public bool RequiresBugFixes => true;

    /// <inheritdoc/>
    public IReadOnlyList<string> DerivedFor { get; } = ["full", "manaccom"];

    /// <inheritdoc/>
    public ModState GetState(GameInstall install)
    {
        if (!install.Has(ExeName)) return ModState.FileMissing;

        byte[] exe;
        try { exe = install.ReadAll(ExeName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ModState.FileMissing; }

        return GetState(exe);
    }

    /// <summary>Reads the mod state from an in-memory <c>MAIN.EXE</c> image.</summary>
    internal ModState GetState(ReadOnlySpan<byte> exe)
    {
        if (exe.Length < 0x40) return ModState.FileTooSmall;
        if (!Seg2Relocator.TryReadSeg2(exe, out var info)) return ModState.Modified;

        var build = FinalCompletionPayload.Default;
        int slide1At = info.FileOffset + FinalCompletionPayload.Slide1HookOffset;
        int mapSignAt = info.FileOffset + FinalCompletionPayload.MapSignHookOffset;

        if (info.Length == FinalCompletionPayload.Seg2OriginalLength
            && info.MinAlloc == FinalCompletionPayload.Seg2OriginalLength
            && info.RelocationCount == FinalCompletionPayload.Seg2OriginalRelocationCount
            && exe.Slice(slide1At, 5).SequenceEqual(FinalCompletionPayload.Slide1HookOriginal)
            && exe.Slice(mapSignAt, 5).SequenceEqual(FinalCompletionPayload.MapSignHookOriginal))
        {
            return ModState.Original;
        }

        int expectedLen = FinalCompletionPayload.Seg2OriginalLength + build.Payload.Length;
        int expectedRelocs = FinalCompletionPayload.Seg2OriginalRelocationCount + build.Relocations.Count;
        if (info.Length == expectedLen
            && info.MinAlloc == expectedLen
            && info.RelocationCount == expectedRelocs
            && exe.Slice(slide1At, 5).SequenceEqual(BuildJump5(FinalCompletionPayload.Slide1HookOffset, FinalCompletionPayload.Seg2OriginalLength))
            && exe.Slice(mapSignAt, 5).SequenceEqual(BuildJump5(FinalCompletionPayload.MapSignHookOffset, build.MapSignHookAddress))
            && exe.Slice(info.FileOffset + FinalCompletionPayload.Seg2OriginalLength, build.Payload.Length).SequenceEqual(build.Payload))
        {
            return ModState.Applied;
        }

        return ModState.Modified;
    }

    /// <inheritdoc/>
    public void Apply(GameInstall install)
    {
        byte[] exe = install.ReadAll(ExeName);
        byte[] patched = ApplyToBytes(exe);
        install.WriteAll(ExeName, patched);
    }

    /// <summary>Produces a relocated <c>MAIN.EXE</c> carrying the mod from an unmodified <paramref name="exe"/>.</summary>
    internal byte[] ApplyToBytes(ReadOnlySpan<byte> exe)
    {
        var state = GetState(exe);
        if (state != ModState.Original)
            throw new InvalidOperationException($"Cannot apply '{Id}' when state is {state}.");

        if (!Seg2Relocator.TryReadSeg2(exe, out var info))
            throw new InvalidOperationException("MAIN.EXE does not contain a valid NE segment 2.");

        var build = FinalCompletionPayload.Default;
        (int Offset, byte[] Bytes)[] hooks =
        [
            (FinalCompletionPayload.Slide1HookOffset, BuildJump5(FinalCompletionPayload.Slide1HookOffset, FinalCompletionPayload.Seg2OriginalLength)),
            (FinalCompletionPayload.MapSignHookOffset, BuildJump5(FinalCompletionPayload.MapSignHookOffset, build.MapSignHookAddress)),
        ];

        return Seg2Relocator.Relocate(exe, info, hooks, build.Payload, build.Relocations);
    }

    private static byte[] BuildJump5(ushort fromOffset, ushort targetOffset)
    {
        var bytes = new byte[5];
        bytes[0] = 0xE9;
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(1, 2), (short)(targetOffset - (fromOffset + 3)));
        bytes[3] = 0x90;
        bytes[4] = 0x90;
        return bytes;
    }
}
