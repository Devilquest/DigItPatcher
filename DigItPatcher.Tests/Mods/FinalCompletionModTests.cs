using System.Buffers.Binary;
using System.Security.Cryptography;
using DigItPatcher.Core;
using DigItPatcher.Core.Fixes;
using DigItPatcher.Core.Formats;
using DigItPatcher.Core.Install;
using DigItPatcher.Core.Mods;
using DigItPatcher.Core.Patching;
using DigItPatcher.Core.Repairs;

namespace DigItPatcher.Tests;

/// <summary>Unit and install-backed integration tests for <see cref="FinalCompletionMod"/>.</summary>
public class FinalCompletionModTests
{
    private static readonly AppIdentity TestIdentity = new("Dig It! Patcher", "1.0.0", "Devilquest");

    [Fact]
    public void PayloadAssemblesDeterministicallyWithTheFiveExternalRelocations()
    {
        var first = FinalCompletionPayload.Build(FinalCompletionPayload.Phase1Ticks, FinalCompletionPayload.Phase2Ticks);
        var second = FinalCompletionPayload.Build(FinalCompletionPayload.Phase1Ticks, FinalCompletionPayload.Phase2Ticks);

        Assert.Equal(first.Payload, second.Payload);
        Assert.Equal(1373, first.Payload.Length);
        Assert.Equal(
            "28b09f90898de83061362cfcf271d377b1093c2d58419846e9d48649c1237b0f",
            Convert.ToHexStringLower(SHA256.HashData(first.Payload)));
        Assert.Equal(5, first.Relocations.Count);
        Assert.Equal(
            [(3, 0x0047), (3, 0x047E), (4, 0x01C3), (4, 0x039A), (4, 0x03C2)],
            first.Relocations.Select(r => ((int)r.TargetSegment, (int)r.TargetOffset)).OrderBy(t => t).ToList());
    }

    [Fact]
    public void RelocatorAndModRoundTripOverASyntheticNeExecutable()
    {
        byte[] exe = BuildSyntheticNeExe();
        var mod = new FinalCompletionMod();

        Assert.Equal(ModState.Original, mod.GetState(exe));

        byte[] patched = mod.ApplyToBytes(exe);
        Assert.Equal(ModState.Applied, mod.GetState(patched));

        Assert.True(exe.AsSpan(0x5900, FinalCompletionPayload.Seg2OriginalLength)
            .SequenceEqual(patched.AsSpan(0x5900, FinalCompletionPayload.Seg2OriginalLength)));

        Assert.True(Seg2Relocator.TryReadSeg2(patched, out var info));
        Assert.Equal(FinalCompletionPayload.Seg2OriginalRelocationCount + 5, info.RelocationCount);
        Assert.Equal(FinalCompletionPayload.Seg2OriginalLength + FinalCompletionPayload.Default.Payload.Length, info.Length);
        Assert.Equal(info.Length, info.MinAlloc);

        Assert.Throws<InvalidOperationException>(() => mod.ApplyToBytes(patched));

        byte[] tampered = (byte[])exe.Clone();
        tampered[0x5900 + FinalCompletionPayload.Slide1HookOffset] ^= 0xFF;
        Assert.Equal(ModState.Modified, mod.GetState(tampered));
        Assert.Throws<InvalidOperationException>(() => mod.ApplyToBytes(tampered));

        Assert.Equal(ModState.FileTooSmall, mod.GetState(new byte[16]));
    }

    [RequiresGameFact(GameNeeds.SupportedBuild)]
    public void FullRunAppliesBugFixesAndFinalCompletionThenRestoresCleanly()
    {
        Assert.True(TestPaths.TryGetGameDir(out var sourceDir));
        using var copy = TempGameCopy.CreateFrom(sourceDir);
        Assert.True(GameInstall.TryOpen(copy.Path, out var install));

        var scanner = new Scanner();
        var before = scanner.Scan(install);
        Assert.True(before.FixesOffered);
        Assert.Contains(before.Mods, m => m.Mod.Id == "FinalCompletion" && m.Outcome == ModOutcome.NotApplied);

        byte[] origMain = install.ReadAll("MAIN.EXE");
        Assert.True(Seg2Relocator.TryReadSeg2(origMain, out var origSeg2));
        byte[] origSlide1Header = origMain.AsSpan(origSeg2.FileOffset + 0x1C4F, 7).ToArray();
        byte[] origSlide1Draw = origMain.AsSpan(origSeg2.FileOffset + 0x1C5E, 19).ToArray();

        var plan = PatchPlan.From(before, applyRepairs: false, applyFixes: true, selectedModIds: ["FinalCompletion"]);
        Assert.Single(plan.Mods);

        var runner = new PatchRunner();
        var result = runner.Run(install, plan, before.Build, TestIdentity);

        Assert.True(result.Success);
        Assert.True(result.SlabWritten);
        Assert.True(result.MenuLineWritten);
        Assert.Equal(["FinalCompletion"], result.ModsApplied);

        var after = scanner.Scan(install);
        Assert.Empty(RunVerification.AfterRun(plan, result, before, after));
        Assert.True(after.AlreadyFixed);
        Assert.Contains(after.Mods, m => m.Mod.Id == "FinalCompletion" && m.Outcome == ModOutcome.AlreadyApplied);

        byte[] moddedMain = install.ReadAll("MAIN.EXE");
        Assert.True(Seg2Relocator.TryReadSeg2(moddedMain, out var newSeg2));
        Assert.Equal(origSeg2.RelocationCount + 5, newSeg2.RelocationCount);
        Assert.True(origMain.AsSpan(origSeg2.FileOffset, origSeg2.Length)
            .SequenceEqual(moddedMain.AsSpan(origSeg2.FileOffset, origSeg2.Length)));
        Assert.Equal(origSlide1Header, moddedMain.AsSpan(newSeg2.FileOffset + 0x1C4F, 7).ToArray());
        Assert.Equal(origSlide1Draw, moddedMain.AsSpan(newSeg2.FileOffset + 0x1C5E, 19).ToArray());

        Assert.True(MainExeLayout.TryRead(moddedMain, out var layout));
        Assert.Equal(3, moddedMain[layout.DGroup(0x12)]); // 4 slabs (stored as slabs - 1)

        Assert.True(BackupSet.TryRestore(install, out _));
        var restored = scanner.Scan(install);
        Assert.Empty(RunVerification.AfterRestore(install, restored));
        Assert.Equal(origMain, install.ReadAll("MAIN.EXE"));
    }

    [RequiresGameFact(GameNeeds.SupportedBuild)]
    public void ApplyingFinalCompletionInASecondSittingAfterBugFixesWorksCleanly()
    {
        Assert.True(TestPaths.TryGetGameDir(out var sourceDir));
        using var copy = TempGameCopy.CreateFrom(sourceDir);
        Assert.True(GameInstall.TryOpen(copy.Path, out var install));

        var scanner = new Scanner();
        var runner = new PatchRunner();

        // Sitting 1: Bug Fixes.
        var scan1 = scanner.Scan(install);
        var plan1 = PatchPlan.From(scan1, applyRepairs: false, applyFixes: true);
        var res1 = runner.Run(install, plan1, scan1.Build, TestIdentity);
        Assert.True(res1.Success);

        // Sitting 2: Final Completion.
        var scan2 = scanner.Scan(install);
        Assert.True(scan2.AlreadyFixed);
        var plan2 = PatchPlan.From(scan2, applyRepairs: false, applyFixes: false, selectedModIds: ["FinalCompletion"]);
        Assert.Empty(plan2.Fixes);
        Assert.Single(plan2.Mods);

        var res2 = runner.Run(install, plan2, scan2.Build, TestIdentity);
        Assert.True(res2.Success);
        Assert.True(res2.SlabWritten);
        Assert.True(res2.MenuLineWritten);

        var scan3 = scanner.Scan(install);
        Assert.Empty(RunVerification.AfterRun(plan2, res2, scan2, scan3));
        Assert.Contains(scan3.Mods, m => m.Mod.Id == "FinalCompletion" && m.Outcome == ModOutcome.AlreadyApplied);
    }

    private static byte[] BuildSyntheticNeExe()
    {
        const int neOffset = 0x0E3E;
        const int segTableRel = 0x40;
        const int seg2Sector = 0x59; // 0x5900
        const int seg2FileOff = seg2Sector << 8;
        const int seg2Len = FinalCompletionPayload.Seg2OriginalLength;
        const int relocCount = FinalCompletionPayload.Seg2OriginalRelocationCount;
        int totalLen = seg2FileOff + seg2Len + 2 + (relocCount * 8) + 0x100;

        var exe = new byte[totalLen];
        BinaryPrimitives.WriteUInt32LittleEndian(exe.AsSpan(0x3C, 4), neOffset);
        exe[neOffset] = (byte)'N';
        exe[neOffset + 1] = (byte)'E';
        BinaryPrimitives.WriteUInt16LittleEndian(exe.AsSpan(neOffset + 0x0E, 2), 6); // DGROUP
        BinaryPrimitives.WriteUInt16LittleEndian(exe.AsSpan(neOffset + 0x1C, 2), 7); // 7 segments
        BinaryPrimitives.WriteUInt16LittleEndian(exe.AsSpan(neOffset + 0x22, 2), segTableRel);
        BinaryPrimitives.WriteUInt16LittleEndian(exe.AsSpan(neOffset + 0x32, 2), 8); // 256-byte sectors

        int s2Entry = neOffset + segTableRel + 8;
        BinaryPrimitives.WriteUInt16LittleEndian(exe.AsSpan(s2Entry, 2), seg2Sector);
        BinaryPrimitives.WriteUInt16LittleEndian(exe.AsSpan(s2Entry + 2, 2), seg2Len);
        BinaryPrimitives.WriteUInt16LittleEndian(exe.AsSpan(s2Entry + 4, 2), 0x1D10);
        BinaryPrimitives.WriteUInt16LittleEndian(exe.AsSpan(s2Entry + 6, 2), seg2Len);

        FinalCompletionPayload.Slide1HookOriginal.CopyTo(exe.AsSpan(seg2FileOff + FinalCompletionPayload.Slide1HookOffset));
        FinalCompletionPayload.MapSignHookOriginal.CopyTo(exe.AsSpan(seg2FileOff + FinalCompletionPayload.MapSignHookOffset));

        BinaryPrimitives.WriteUInt16LittleEndian(exe.AsSpan(seg2FileOff + seg2Len, 2), relocCount);
        return exe;
    }

    private sealed class TempGameCopy : IDisposable
    {
        public string Path { get; }

        private TempGameCopy(string path) => Path = path;

        public static TempGameCopy CreateFrom(string sourceDir)
        {
            string dir = Directory.CreateTempSubdirectory("DigItPatcherModTest_").FullName;
            foreach (string file in Directory.EnumerateFiles(sourceDir))
            {
                string name = System.IO.Path.GetFileName(file);
                File.Copy(file, System.IO.Path.Combine(dir, name));
            }

            return new TempGameCopy(dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); } catch { }
        }
    }
}
