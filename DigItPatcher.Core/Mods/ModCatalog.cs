namespace DigItPatcher.Core.Mods;

/// <summary>Every optional mod this tool knows how to apply, in the order the window lists them.</summary>
public static class ModCatalog
{
    /// <summary>All registered mods in display order.</summary>
    public static IReadOnlyList<IMod> All { get; } = [new FinalCompletionMod()];

    /// <summary>Returns the mod with the given identifier, or null if none is registered.</summary>
    public static IMod? Find(string id) =>
        All.FirstOrDefault(mod => string.Equals(mod.Id, id, StringComparison.OrdinalIgnoreCase));
}
