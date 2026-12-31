using System.Reflection;
using DigItPatcher.Core.Text;

namespace DigItPatcher.Core.Mods;

/// <summary>The authored wording for one optional mod, loaded from its embedded text file.</summary>
public sealed record ModText(
    string Name,
    string Overview,
    string WhatItAdds,
    string Compatibility,
    string SlabLine)
{
    private const string NameSection = "Name";
    private const string OverviewSection = "Overview";
    private const string WhatItAddsSection = "What It Adds";
    private const string CompatibilitySection = "Compatibility";
    private const string SlabLineSection = "Slab Line";

    private static readonly string[] Sections =
        [NameSection, OverviewSection, WhatItAddsSection, CompatibilitySection, SlabLineSection];

    private const string ResourcePrefix = "DigItPatcher.Core.Mods.Content.";
    private const string ResourceSuffix = ".txt";

    /// <summary>Loads the embedded wording file for <paramref name="modId"/>.</summary>
    public static ModText For(string modId)
    {
        string resourceName = ResourcePrefix + modId + ResourceSuffix;
        using var stream = typeof(ModText).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"No wording file '{resourceName}' is embedded for mod '{modId}'.");

        using var reader = new StreamReader(stream);
        return Parse(modId + ResourceSuffix, reader.ReadToEnd());
    }

    internal static ModText Parse(string sourceName, string contents)
    {
        var sections = SectionedText.Read(sourceName, Sections, contents);
        return new ModText(
            sections[NameSection],
            sections[OverviewSection],
            sections[WhatItAddsSection],
            sections[CompatibilitySection],
            sections[SlabLineSection]);
    }

    internal static IReadOnlyList<string> EmbeddedModIds() =>
        typeof(ModText).Assembly
            .GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)
                        && name.EndsWith(ResourceSuffix, StringComparison.Ordinal))
            .Select(name => name[ResourcePrefix.Length..^ResourceSuffix.Length])
            .ToList();
}
