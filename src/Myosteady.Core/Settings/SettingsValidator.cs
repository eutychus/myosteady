using Myosteady.Core.Filters;

namespace Myosteady.Core.Settings;

/// <summary>Clamps persisted or externally supplied settings into safe, predictable ranges.</summary>
public static class SettingsValidator
{
    public const int MinPointerSpeedPercent = 50;
    public const int MaxPointerSpeedPercent = 100;
    public const double MaxDeadbandPx = 4.0;
    public const int MinClickHoldMs = 80;
    public const int MaxClickHoldMs = 400;

    public static AppSettings Normalize(AppSettings? input)
    {
        var source = input ?? new AppSettings();
        var copy = source.Clone();

        copy.Strength = Math.Clamp(copy.Strength, FilterPresetTable.MinStrength, FilterPresetTable.MaxStrength);
        copy.PointerSpeedPercent = Math.Clamp(copy.PointerSpeedPercent, MinPointerSpeedPercent, MaxPointerSpeedPercent);
        copy.DeadbandPx = double.IsFinite(copy.DeadbandPx)
            ? Math.Clamp(copy.DeadbandPx, 0.0, MaxDeadbandPx)
            : 1.0;
        copy.ClickHoldMs = Math.Clamp(copy.ClickHoldMs, MinClickHoldMs, MaxClickHoldMs);
        copy.Algorithm = Enum.IsDefined(copy.Algorithm) ? copy.Algorithm : FilterAlgorithm.OneEuro;

        var cleaned = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (source.ExcludedApps is not null)
        {
            foreach (var raw in source.ExcludedApps)
            {
                var normalized = AppExclusionMatcher.NormalizeProcessName(raw);
                if (normalized.Length > 0 && seen.Add(normalized))
                {
                    cleaned.Add(normalized);
                }
            }
        }

        cleaned.Sort(StringComparer.OrdinalIgnoreCase);
        copy.ExcludedApps = cleaned;
        copy.Preset = FilterPresetTable.Match(copy.Algorithm, copy.Strength);
        return copy;
    }
}
