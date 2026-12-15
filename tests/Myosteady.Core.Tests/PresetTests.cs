using Myosteady.Core.Filters;

namespace Myosteady.Core.Tests;

public class PresetTests
{
    [Theory]
    [InlineData(1, 2.20, 0.0030, 3.00, 40)]
    [InlineData(2, 1.70, 0.0040, 2.70, 58)]
    [InlineData(5, 1.00, 0.0070, 1.75, 111)]
    [InlineData(8, 0.60, 0.0120, 0.90, 164)]
    [InlineData(10, 0.42, 0.0150, 0.50, 200)]
    public void PresetTable_MatchesSpecValues(int strength, double cutoff, double beta, double lowPass, double windowMs)
    {
        Assert.Equal(cutoff, FilterPresetTable.MinCutoffHz(strength), 6);
        Assert.Equal(beta, FilterPresetTable.Beta(strength), 6);
        Assert.Equal(lowPass, FilterPresetTable.LowPassCutoffHz(strength), 6);
        Assert.Equal(windowMs, FilterPresetTable.MovingAverageWindowMs(strength), 6);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(11, 10)]
    [InlineData(999, 10)]
    public void PresetTable_ClampsStrength(int input, int expected)
    {
        Assert.Equal(FilterPresetTable.MinCutoffHz(expected), FilterPresetTable.MinCutoffHz(input), 6);
        Assert.Equal(FilterPresetTable.Beta(expected), FilterPresetTable.Beta(input), 6);
        Assert.Equal(FilterPresetTable.LowPassCutoffHz(expected), FilterPresetTable.LowPassCutoffHz(input), 6);
        Assert.Equal(FilterPresetTable.MovingAverageWindowMs(expected), FilterPresetTable.MovingAverageWindowMs(input), 6);
    }

    [Theory]
    [InlineData(TuningPreset.Feather, 2)]
    [InlineData(TuningPreset.Balanced, 5)]
    [InlineData(TuningPreset.Strong, 8)]
    public void PresetTable_StrengthForPreset(TuningPreset preset, int expected)
    {
        Assert.Equal(expected, FilterPresetTable.StrengthFor(preset));
    }

    [Fact]
    public void PresetTable_StrengthForCustomThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FilterPresetTable.StrengthFor(TuningPreset.Custom));
    }

    [Theory]
    [InlineData(FilterAlgorithm.OneEuro, 2, TuningPreset.Feather)]
    [InlineData(FilterAlgorithm.OneEuro, 5, TuningPreset.Balanced)]
    [InlineData(FilterAlgorithm.OneEuro, 8, TuningPreset.Strong)]
    [InlineData(FilterAlgorithm.OneEuro, 4, TuningPreset.Custom)]
    [InlineData(FilterAlgorithm.LowPass, 5, TuningPreset.Custom)]
    [InlineData(FilterAlgorithm.MovingAverage, 8, TuningPreset.Custom)]
    public void PresetTable_MatchesPresetForAlgorithmAndStrength(FilterAlgorithm algorithm, int strength, TuningPreset expected)
    {
        Assert.Equal(expected, FilterPresetTable.Match(algorithm, strength));
    }
}
