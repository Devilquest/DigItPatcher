using DigItPatcher.Core.Install;

namespace DigItPatcher.Core.Mods;

/// <summary>The state a mod reads in a game folder before anything is written.</summary>
public enum ModState
{
    /// <summary>The target holds the unmodified game bytes.</summary>
    Original,

    /// <summary>The target already carries this mod.</summary>
    Applied,

    /// <summary>The target matches neither the unmodified game nor this mod.</summary>
    Modified,

    /// <summary>The target file is too small to hold the expected executable layout.</summary>
    FileTooSmall,

    /// <summary>The target file is absent or cannot be read.</summary>
    FileMissing,
}

/// <summary>An optional gameplay or presentation modification applied on top of a game folder.</summary>
public interface IMod
{
    /// <summary>Stable identifier used to pair the mod with its embedded wording file.</summary>
    string Id { get; }

    /// <summary>Game-relative name of the file this mod modifies.</summary>
    string TargetFile { get; }

    /// <summary>Whether this mod requires the bug-fix set to be present before it can be applied.</summary>
    bool RequiresBugFixes { get; }

    /// <summary>Release identifiers this mod has been derived and verified for.</summary>
    IReadOnlyList<string> DerivedFor { get; }

    /// <summary>Reads the target in <paramref name="install"/> without modifying anything.</summary>
    ModState GetState(GameInstall install);

    /// <summary>Applies the mod to <paramref name="install"/> when its state is <see cref="ModState.Original"/>.</summary>
    void Apply(GameInstall install);
}
