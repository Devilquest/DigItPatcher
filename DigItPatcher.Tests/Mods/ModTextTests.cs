using DigItPatcher.Core.Mods;

namespace DigItPatcher.Tests;

/// <summary>Tests covering the embedded wording files paired with registered mods.</summary>
public class ModTextTests
{
    [Fact]
    public void EveryRegisteredModHasAnEmbeddedWordingFileAndViceVersa()
    {
        var registered = ModCatalog.All.Select(m => m.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
        var embedded = ModText.EmbeddedModIds().OrderBy(id => id, StringComparer.Ordinal).ToList();

        Assert.Equal(registered, embedded);
    }

    [Fact]
    public void EveryEmbeddedModWordingFileHasNonEmptySectionsAndSingleLineAsciiSlabLine()
    {
        foreach (var mod in ModCatalog.All)
        {
            var text = ModText.For(mod.Id);

            Assert.False(string.IsNullOrWhiteSpace(text.Name));
            Assert.False(string.IsNullOrWhiteSpace(text.Overview));
            Assert.False(string.IsNullOrWhiteSpace(text.WhatItAdds));
            Assert.False(string.IsNullOrWhiteSpace(text.Compatibility));
            Assert.False(string.IsNullOrWhiteSpace(text.SlabLine));
            Assert.DoesNotContain('\n', text.SlabLine);
            Assert.All(text.SlabLine, c => Assert.True(c <= 0x7F));
        }
    }

    [Fact]
    public void MissingSectionIsRejected()
        => Assert.Throws<InvalidOperationException>(() => ModText.Parse("Broken.txt", "# Name\nTest"));
}
