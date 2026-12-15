using Myosteady.Core.Filters;

namespace Myosteady.Core.Tests;

public class FilterTests
{
    private const double Rate = 125.0;
    private const double Dt = 1.0 / Rate;

    private static (double InputPeak, double OutputPeak) AmplitudeAt(double frequencyHz, double amplitude,
        ITremorFilter2D filter, double seconds = 12.0)
    {
        filter.Reset();
        var inputPeak = 0.0;
        var outputPeak = 0.0;
        var steadyStart = seconds * 0.5;
        var samples = (int)(seconds * Rate);
        for (var i = 0; i < samples; i++)
        {
            var t = i * Dt;
            var input = amplitude * Math.Sin(2 * Math.PI * frequencyHz * t);
            var output = filter.Filter(new Vec2(input, 0), Dt);
            if (t < steadyStart)
            {
                continue;
            }

            inputPeak = Math.Max(inputPeak, Math.Abs(input));
            outputPeak = Math.Max(outputPeak, Math.Abs(output.X));
        }

        return (inputPeak, outputPeak);
    }

    [Fact]
    public void OneEuro_FirstSamplePassesThrough()
    {
        var filter = new OneEuroFilter2D(1.0, 0.007);

        var output = filter.Filter(new Vec2(12, -4), Dt);

        Assert.Equal(new Vec2(12, -4), output);
    }

    [Fact]
    public void OneEuro_RestAttenuatesSixHzSinusoid()
    {
        var filter = new OneEuroFilter2D(1.0, 0.007, 1.0);

        var (inputPeak, outputPeak) = AmplitudeAt(6.0, 6.0, filter);

        Assert.True(outputPeak < inputPeak * 0.40, $"expected <40% of {inputPeak}, got {outputPeak}");
    }

    [Fact]
    public void OneEuro_FastRampTracksCloserThanFixedLowPass()
    {
        var adaptive = new OneEuroFilter2D(1.0, 0.007, 1.0);
        var fixedLowPass = new ExponentialLowPassFilter2D(1.0);
        Vec2? adaptiveOut = null;
        Vec2? fixedOut = null;
        var errorAdaptive = 0.0;
        var errorFixed = 0.0;

        for (var i = 0; i < 125; i++)
        {
            var t = i * Dt;
            var position = new Vec2(1000 * t, 0);
            adaptiveOut = adaptive.Filter(position, Dt);
            fixedOut = fixedLowPass.Filter(position, Dt);
            if (t >= 0.25)
            {
                errorAdaptive += Math.Abs(position.X - adaptiveOut.Value.X);
                errorFixed += Math.Abs(position.X - fixedOut.Value.X);
            }
        }

        Assert.NotNull(adaptiveOut);
        Assert.NotNull(fixedOut);
        Assert.True(errorAdaptive < errorFixed, $"adaptive error {errorAdaptive} should be < fixed {errorFixed}");
    }

    [Fact]
    public void OneEuro_ResetClearsState()
    {
        var filter = new OneEuroFilter2D(1.0, 0.007);
        for (var i = 0; i < 25; i++)
        {
            filter.Filter(new Vec2(100, 100), Dt);
        }

        filter.Reset();

        Assert.Equal(new Vec2(-3, 7), filter.Filter(new Vec2(-3, 7), Dt));
    }

    [Fact]
    public void OneEuro_InvalidDtOrNonFiniteInputIsSafe()
    {
        var filter = new OneEuroFilter2D(1.0, 0.007);
        filter.Filter(new Vec2(10, 10), Dt);

        var nan = filter.Filter(new Vec2(double.NaN, 0), Dt);
        var zeroDt = filter.Filter(new Vec2(11, 10), 0);
        var negativeDt = filter.Filter(new Vec2(12, 10), -1);
        var hugeDt = filter.Filter(new Vec2(15, 10), 3600);

        foreach (var value in new[] { nan, zeroDt, negativeDt, hugeDt })
        {
            Assert.True(double.IsFinite(value.X));
            Assert.True(double.IsFinite(value.Y));
        }
    }

    [Fact]
    public void LowPass_AttenuatesSixHzAndTracksDc()
    {
        var filter = new ExponentialLowPassFilter2D(1.0);

        var (inputPeak, outputPeak) = AmplitudeAt(6.0, 6.0, filter);

        Assert.True(outputPeak < inputPeak * 0.25, $"expected strong attenuation, got {outputPeak / inputPeak:P1}");

        filter.Reset();
        Vec2 output = default;
        for (var i = 0; i < 500; i++)
        {
            output = filter.Filter(new Vec2(40, -20), Dt);
        }

        Assert.Equal(40, output.X, 3);
        Assert.Equal(-20, output.Y, 3);
    }

    [Fact]
    public void LowPass_CutoffHalfAmplitudeAtCutoff()
    {
        var cutoff = 2.0;
        var filter = new ExponentialLowPassFilter2D(cutoff);

        var (inputPeak, outputPeak) = AmplitudeAt(cutoff, 10.0, filter);

        var ratio = outputPeak / inputPeak;
        Assert.InRange(ratio, 0.65, 0.75);
    }

    [Fact]
    public void MovingAverage_AveragesWindowAndPrunesOldSamples()
    {
        var filter = new MovingAverageFilter2D(0.064);
        filter.Filter(new Vec2(0, 0), Dt);
        filter.Filter(new Vec2(0, 0), Dt);
        filter.Filter(new Vec2(0, 0), Dt);
        filter.Filter(new Vec2(0, 0), Dt);

        Vec2 output = default;
        for (var i = 0; i < 4; i++)
        {
            output = filter.Filter(new Vec2(8, 8), Dt);
        }

        Assert.Equal(4.0, output.X, 6);
        Assert.Equal(4.0, output.Y, 6);

        for (var i = 0; i < 8; i++)
        {
            output = filter.Filter(new Vec2(8, 8), Dt);
        }

        Assert.Equal(8.0, output.X, 6);
    }

    [Fact]
    public void MovingAverage_IrregularIntervalsUsesTimeWindow()
    {
        var filter = new MovingAverageFilter2D(0.10);
        filter.Filter(new Vec2(0, 0), 0.05);
        filter.Filter(new Vec2(0, 0), 0.05);
        filter.Filter(new Vec2(0, 0), 0.05);
        filter.Filter(new Vec2(0, 0), 0.05);

        var output = filter.Filter(new Vec2(40, 0), 0.05);

        // With a 100 ms window ending at t=0.25 s, samples at t=0.15 and t=0.20 remain: (0 + 40) / 2.
        Assert.Equal(20.0, output.X, 6);
    }
}
