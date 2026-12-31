using DigItPatcher.Core.Fixes;
using DigItPatcher.Core.Mods;
using DigItPatcher.Core.Repairs;

namespace DigItPatcher.Core.Patching;

/// <summary>What a run would do: repairs, fixes, mods, and the files that must be backed up first.</summary>
public sealed record PatchPlan(
    IReadOnlyList<RepairFinding> Repairs,
    IReadOnlyList<IFix> Fixes,
    IReadOnlyList<string> FilesToBackup,
    IReadOnlyList<IMod>? Mods = null)
{
    /// <summary>Optional mods scheduled to be applied in this run.</summary>
    public IReadOnlyList<IMod> Mods { get; init; } = Mods ?? [];

    /// <summary>Whether this plan would write anything at all.</summary>
    public bool IsEmpty => Repairs.Count == 0 && Fixes.Count == 0 && Mods.Count == 0;

    /// <summary>Builds the plan the checkboxes describe over what the scan read.</summary>
    public static PatchPlan From(ScanResult scan, bool applyRepairs, bool applyFixes,
        IReadOnlyCollection<string>? selectedModIds = null)
    {
        var repairs = applyRepairs ? scan.Repairs : [];

        var fixes = applyFixes && scan.FixesOffered
            ? scan.Fixes.Where(fix => fix.Outcome == FixOutcome.NotApplied).Select(fix => fix.Fix).ToList()
            : [];

        bool bugFixesPresent = scan.AlreadyFixed || (scan.FixesOffered && applyFixes);

        var mods = selectedModIds is { Count: > 0 }
            ? scan.Mods
                .Where(mod => mod.Outcome == ModOutcome.NotApplied
                    && selectedModIds.Any(id => string.Equals(id, mod.Mod.Id, StringComparison.OrdinalIgnoreCase))
                    && (!mod.Mod.RequiresBugFixes || bugFixesPresent))
                .Select(mod => mod.Mod)
                .ToList()
            : [];

        // Any run applying fixes or mods may rewrite the Credits slab and main menu line, so both files are backed up up front.
        string[] noteFiles = fixes.Count > 0 || mods.Count > 0 ? ["DIGIT0.XRS", "MAIN.EXE"] : [];

        var files = repairs.Select(repair => repair.FileName)
            .Concat(fixes.Select(fix => fix.TargetFile))
            .Concat(mods.Select(mod => mod.TargetFile))
            .Concat(noteFiles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new PatchPlan(repairs, fixes, files, mods);
    }
}
