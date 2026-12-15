using Myosteady.Core.Filters;

namespace Myosteady.Core.Tests;

public class TremorEngineTests
{
    private sealed class IdentityFilter : ITremorFilter2D
    {
        public Vec2 Filter(Vec2 position, double dtSeconds) => position;

        public void Reset()
        {
        }
    }

    [Fact]
    public void Update_AccumulatesRawDeltasWithSpeedScale()
    {
        var engine = new TremorEngine(new IdentityFilter(), pointerSpeedScale: 0.5, deadbandPx: 0);
        engine.Resync(100, 100);

        var target = engine.Update(10, -4, 1000);

        Assert.Equal(new Vec2(105, 98), engine.RawPosition);
        Assert.Equal(new Vec2(105, 98), engine.FilteredPosition);
        Assert.Equal(new IntPoint(105, 98), target);
    }

    [Fact]
    public void Update_QuantizesAbsoluteTargetWithoutDrift()
    {
        var engine = new TremorEngine(new IdentityFilter(), pointerSpeedScale: 0.5, deadbandPx: 0);
        engine.Resync(100, 100);

        var target = new IntPoint(100, 100);
        for (var i = 0; i < 5000; i++)
        {
            target = engine.Update(1, 0, 1000 + (i * 8));
        }

        Assert.Equal(new IntPoint(2600, 100), target);
        Assert.Equal(2600, engine.RawPosition.X);
    }

    [Fact]
    public void Deadband_HoldsStillButLeaksSlowIntentionalMotion()
    {
        var engine = new TremorEngine(new IdentityFilter(), pointerSpeedScale: 1.0, deadbandPx: 2.0);
        engine.Resync(100, 100);

        Assert.Equal(new IntPoint(100, 100), engine.Update(1, 0, 1000));
        Assert.Equal(new IntPoint(102, 100), engine.Update(1, 0, 1008));
        Assert.Equal(new IntPoint(102, 100), engine.Update(1, 0, 1016));
        Assert.Equal(new IntPoint(104, 100), engine.Update(1, 0, 1024));
        Assert.Equal(104, engine.RawPosition.X);
    }

    [Fact]
    public void DeadbandZero_PassesEveryChange()
    {
        var engine = new TremorEngine(new IdentityFilter(), pointerSpeedScale: 1.0, deadbandPx: 0);
        engine.Resync(100, 100);

        Assert.Equal(new IntPoint(101, 100), engine.Update(1, 0, 1000));
    }

    [Fact]
    public void Resync_AlignsToActualCursorAndClearsLag()
    {
        var engine = new TremorEngine(new OneEuroFilter2D(1.0, 0.007), pointerSpeedScale: 1.0, deadbandPx: 1.0);
        engine.Resync(100, 100);
        for (var i = 0; i < 50; i++)
        {
            engine.Update(10, 0, 1000 + (i * 8));
        }

        engine.Resync(500, 600);
        Assert.Equal(new Vec2(500, 600), engine.RawPosition);
        var target = engine.Update(1, 0, 5000);

        Assert.Equal(new Vec2(501, 600), engine.RawPosition);
        Assert.InRange(engine.FilteredPosition.X, 500.0, 501.0);
        Assert.Equal(600.0, engine.FilteredPosition.Y, 6);
        Assert.Equal(new IntPoint(500, 600), target);
    }

    [Fact]
    public void InvalidTimestamps_AreClampedAndFinite()
    {
        var engine = new TremorEngine(new IdentityFilter(), pointerSpeedScale: 1.0, deadbandPx: 0);
        engine.Resync(0, 0);

        engine.Update(10, 0, 1000);
        engine.Update(10, 0, 1000);
        engine.Update(10, 0, -5);
        engine.Update(10, 0, 60600);

        Assert.Equal(40, engine.RawPosition.X);
        Assert.Equal(60600, engine.LastTimestampMs);
        Assert.True(engine.FilteredPosition.IsFinite);
    }

    [Fact]
    public void LargeStep_NoOvershootBeyondFilteredInput()
    {
        var engine = new TremorEngine(new OneEuroFilter2D(1.0, 0.007), deadbandPx: 0);
        engine.Resync(100, 100);
        engine.Update(0, 0, 1000);

        var target = engine.Update(1000, 0, 1008);

        Assert.InRange(target.X, 100, 1100);
        Assert.True(engine.FilteredPosition.X <= engine.RawPosition.X);
    }

    [Theory]
    [InlineData(FilterAlgorithm.OneEuro, typeof(OneEuroFilter2D))]
    [InlineData(FilterAlgorithm.LowPass, typeof(ExponentialLowPassFilter2D))]
    [InlineData(FilterAlgorithm.MovingAverage, typeof(MovingAverageFilter2D))]
    public void FilterFactory_CreatesExpectedAlgorithmTypes(FilterAlgorithm algorithm, Type expectedType)
    {
        var filter = FilterFactory.Create(algorithm, 5);

        Assert.IsType(expectedType, filter);
    }
}
