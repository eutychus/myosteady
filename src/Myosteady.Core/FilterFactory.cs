using Myosteady.Core.Filters;

namespace Myosteady.Core;

public static class FilterFactory
{
    public static ITremorFilter2D Create(FilterAlgorithm algorithm, int strength) => algorithm switch
    {
        FilterAlgorithm.OneEuro => new OneEuroFilter2D(
            FilterPresetTable.MinCutoffHz(strength),
            FilterPresetTable.Beta(strength),
            FilterPresetTable.DerivativeCutoffHz),
        FilterAlgorithm.LowPass => new ExponentialLowPassFilter2D(FilterPresetTable.LowPassCutoffHz(strength)),
        FilterAlgorithm.MovingAverage => new MovingAverageFilter2D(FilterPresetTable.MovingAverageWindowMs(strength) / 1000.0),
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unknown filter algorithm."),
    };
}
