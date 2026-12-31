using DigItPatcher.Core.Install;
using DigItPatcher.Core.Mods;

namespace DigItPatcher.Tests;

/// <summary>Guard tests over the registered optional mods.</summary>
public class ModCatalogTests
{
    [Fact]
    public void EveryRegisteredModTargetsAShippedFile()
    {
        var shipped = ReleaseCatalog.Embedded.Files.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var mod in ModCatalog.All)
            Assert.Contains(mod.TargetFile, shipped);
    }

    [Fact]
    public void ModIdsAreUniqueAndLookupMatches()
    {
        var ids = ModCatalog.All.Select(m => m.Id).ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var mod in ModCatalog.All)
            Assert.Same(mod, ModCatalog.Find(mod.Id));
    }

    [Fact]
    public void FinalCompletionIsRegisteredAndRequiresBugFixes()
    {
        var mod = ModCatalog.Find("FinalCompletion");

        Assert.NotNull(mod);
        Assert.True(mod.RequiresBugFixes);
        Assert.Equal("MAIN.EXE", mod.TargetFile);
    }
}
