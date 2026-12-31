using DigItPatcher.Core.Fixes;
using DigItPatcher.Core.Install;
using DigItPatcher.Core.Mods;

namespace DigItPatcher.Core.Slab;

/// <summary>The two files a slab composition rewrites, ready to be written over an install.</summary>
public sealed record SlabComposition(byte[] Archive, byte[] MainExe);

/// <summary>Why a composition was not attempted, naming the piece the guard could not verify.</summary>
public sealed record SlabRefusal(string Reason);

/// <summary>The one thing a run calls: verifies the pieces, derives the blank, paints the notes, writes neither
/// file itself.</summary>
public static class SlabComposer
{
    private const int PatchNotesSlab = 3;
    private const int ModsSlab = 4;

    /// <summary>Composes the credits screen's third slab out of <paramref name="fixes"/>' own words, or refuses.</summary>
    public static bool TryCompose(GameInstall install, AppIdentity identity, IReadOnlyList<IFix> fixes,
        out SlabComposition? composition, out SlabRefusal? refusal)
        => TryCompose(install, identity, fixes, [], out composition, out refusal);

    /// <summary>Composes the patch-notes slab and an optional mods slab when <paramref name="mods"/> is non-empty.</summary>
    public static bool TryCompose(GameInstall install, AppIdentity identity, IReadOnlyList<IFix> fixes,
        IReadOnlyList<IMod> mods, out SlabComposition? composition, out SlabRefusal? refusal)
    {
        composition = null;

        if (!SlabSources.Verify(install, out var sources, out var reason))
        {
            refusal = new SlabRefusal(reason!);
            return false;
        }

        bool includeModsSlab = mods.Count > 0;
        var blank = SlabBlank.Derive(sources!.Art, sources.Donor, sources.Palette, includeModsSlab);
        var wording = SlabWordingText.Embedded().Resolve(identity, PatchVersionText.Embedded().Version);
        var fixLines = fixes.Select(fix => FixText.For(fix.Id).SlabLine).ToList();
        var modEntries = mods.Select(mod =>
        {
            var text = ModText.For(mod.Id);
            return (text.Name, text.SlabLine);
        }).ToList();

        try
        {
            SlabNotes.Paint(blank, sources.Font, PatchNotesSlab, wording, fixLines);
            if (includeModsSlab)
                SlabNotes.PaintMods(blank, sources.Font, ModsSlab, wording.ModsHeading, modEntries);
        }
        catch (InvalidOperationException ex)
        {
            // A line too wide for the stone is only measurable once it is laid out, one step past the guard.
            refusal = new SlabRefusal(ex.Message);
            return false;
        }

        var (archive, mainExe) = SlabWriter.Build(sources, blank, includeModsSlab ? ModsSlab : PatchNotesSlab);
        composition = new SlabComposition(archive, mainExe);
        refusal = null;
        return true;
    }
}
