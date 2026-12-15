namespace Myosteady.Core.Filters;

/// <summary>
/// Maps the single 1–10 strength control to parameters for each filter algorithm.
/// Values are engineering starting points from the design doc, not clinical prescriptions.
/// </summary>
public static class FilterPresetTable
{
    public const int MinStrength = 1;
    public const int MaxStrength = 10;

    private static readonly double[] MinCutoffTable = [2.20, 1.70, 1.35, 1.15, 1.00, 0.85, 0.72, 0.60, 0.50, 0.42];
    private static readonly double[] BetaTable = [0.0030, 0.0040, 0.0050, 0.0060, 0.0070, 0.0090, 0.0105, 0.0120, 0.0135, 0.0150];
    private static readonly double[] LowPassCutoffTable = [3.00, 2.70, 2.35, 2.05, 1.75, 1.40, 1.12, 0.90, 0.67, 0.50];

    public const double DerivativeCutoffHz = 1.0;

    private static int Index(int strength) => Math.Clamp(strength, MinStrength, MaxStrength) - 1;

    public static double MinCutoffHz(int strength) => MinCutoffTable[Index(strength)];

    public static double Beta(int strength) => BetaTable[Index(strength)];

    public static double LowPassCutoffHz(int strength) => LowPassCutoffTable[Index(strength)];

    public static double MovingAverageWindowMs(int strength) =>
        Math.Round(40.0 + (Index(strength) * (160.0 / 9.0)), MidpointRounding.AwayFromZero);

    public static int StrengthFor(TuningPreset preset) => preset switch
    {
        TuningPreset.Feather => 2,
        TuningPreset.Balanced => 5,
        TuningPreset.Strong => 8,
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Custom has no fixed strength."),
    };

    public static TuningPreset Match(FilterAlgorithm algorithm, int strength)
    {
        if (algorithm != FilterAlgorithm.OneEuro)
        {
            return TuningPreset.Custom;
        }

        return Math.Clamp(strength, MinStrength, MaxStrength) switch
        {
            2 => TuningPreset.Feather,
            5 => TuningPreset.Balanced,
            8 => TuningPreset.Strong,
            _ => TuningPreset.Custom,
        };
    }
}
