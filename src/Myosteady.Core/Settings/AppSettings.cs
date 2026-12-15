using Myosteady.Core.Filters;

namespace Myosteady.Core.Settings;

/// <summary>User-adjustable Myosteady settings. Defaults match the approved design.</summary>
public sealed class AppSettings
{
    public bool Enabled { get; set; }

    public TuningPreset Preset { get; set; } = TuningPreset.Balanced;

    public FilterAlgorithm Algorithm { get; set; } = FilterAlgorithm.OneEuro;

    public int Strength { get; set; } = 5;

    public int PointerSpeedPercent { get; set; } = 100;

    public double DeadbandPx { get; set; } = 1.0;

    public bool ClickGuardEnabled { get; set; } = true;

    public bool GuardLeft { get; set; } = true;

    public bool GuardRight { get; set; }

    public bool GuardMiddle { get; set; }

    public int ClickHoldMs { get; set; } = 150;

    public List<string> ExcludedApps { get; set; } = [];

    public bool StartWithWindows { get; set; }

    public bool CheckForUpdates { get; set; } = true;

    public AppSettings Clone() => new()
    {
        Enabled = Enabled,
        Preset = Preset,
        Algorithm = Algorithm,
        Strength = Strength,
        PointerSpeedPercent = PointerSpeedPercent,
        DeadbandPx = DeadbandPx,
        ClickGuardEnabled = ClickGuardEnabled,
        GuardLeft = GuardLeft,
        GuardRight = GuardRight,
        GuardMiddle = GuardMiddle,
        ClickHoldMs = ClickHoldMs,
        ExcludedApps = ExcludedApps is null ? [] : [.. ExcludedApps],
        StartWithWindows = StartWithWindows,
        CheckForUpdates = CheckForUpdates,
    };
}
