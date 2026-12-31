using CommunityToolkit.Mvvm.ComponentModel;
using DigItPatcher.Core.Mods;
using DigItPatcher.Core.Patching;

namespace DigItPatcher.App.ViewModels;

/// <summary>One row of the mods list: its opt-in checkbox, status remark, and tooltip wording.</summary>
internal sealed partial class ModRowViewModel : ObservableObject
{
    private readonly ModText _text;

    [ObservableProperty]
    private bool _isChecked;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSelect))]
    [NotifyPropertyChangedFor(nameof(IsRequiresBugFixes))]
    [NotifyPropertyChangedFor(nameof(StateText))]
    private bool _bugFixesAvailable;

    public ModRowViewModel(ModScan scan, bool bugFixesAvailable)
    {
        _text = ModText.For(scan.Mod.Id);
        Id = scan.Mod.Id;
        RequiresBugFixes = scan.Mod.RequiresBugFixes;
        Outcome = scan.Outcome;
        _bugFixesAvailable = bugFixesAvailable;
    }

    public string Id { get; }

    public string Name => _text.Name;

    public bool RequiresBugFixes { get; }

    public ModOutcome Outcome { get; }

    public bool IsRequiresBugFixes => Outcome == ModOutcome.NotApplied && RequiresBugFixes && !BugFixesAvailable;

    public bool CanSelect => Outcome == ModOutcome.NotApplied && (!RequiresBugFixes || BugFixesAvailable);

    public string StateText => Outcome switch
    {
        ModOutcome.AlreadyApplied => "Already applied",
        ModOutcome.NotAvailable => "Not available for this release",
        ModOutcome.UnexpectedBytes => "Unexpected bytes",
        ModOutcome.NotApplied when IsRequiresBugFixes => "Requires Bug Fixes",
        _ => string.Empty,
    };

    public string Overview => _text.Overview;

    public string WhatItAdds => _text.WhatItAdds;

    public string Compatibility => _text.Compatibility;

    partial void OnBugFixesAvailableChanged(bool value)
    {
        if (!value && RequiresBugFixes) IsChecked = false;
    }
}
