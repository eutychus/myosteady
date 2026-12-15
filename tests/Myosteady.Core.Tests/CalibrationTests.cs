using Myosteady.Core.Calibration;

namespace Myosteady.Core.Tests;

public class CalibrationTests
{
    private static List<MotionSample> SineSamples(double frequencyHz, double amplitudePx, double seconds = 5.0,
        double xAmplitudeScale = 1.0, double yAmplitudeScale = 0.0, int dropEvery = 0)
    {
        const double rate = 125.0;
        var dt = 1.0 / rate;
        var samples = new List<MotionSample>();
        var count = (int)(seconds * rate);
        var previousX = 0.0;
        var previousY = 0.0;
        for (var i = 0; i < count; i++)
        {
            var t = i * dt;
            var x = amplitudePx * xAmplitudeScale * Math.Sin(2 * Math.PI * frequencyHz * t);
            var y = amplitudePx * yAmplitudeScale * Math.Sin(2 * Math.PI * frequencyHz * t);
            if (dropEvery == 0 || i % dropEvery != 1)
            {
                samples.Add(new MotionSample((long)Math.Round(t * 1000), x - previousX, y - previousY));
            }

            previousX = x;
            previousY = y;
        }

        return samples;
    }

    private static CalibrationResult Analyze(IEnumerable<MotionSample> samples)
    {
        var calibrator = new TremorCalibrator();
        foreach (var sample in samples)
        {
            calibrator.Add(sample);
        }

        return calibrator.Analyze();
    }

    [Fact]
    public void SixHzFivePxSine_FindsFrequencyAndBalancedOrStrong()
    {
        var result = Analyze(SineSamples(6.0, 5.0));

        Assert.Equal(CalibrationStatus.Ok, result.Status);
        Assert.NotNull(result.FrequencyHz);
        Assert.InRange(result.FrequencyHz!.Value, 5.65, 6.35);
        Assert.NotNull(result.JitterRmsPx);
        Assert.InRange(result.JitterRmsPx!.Value, 2.5, 4.5);
        Assert.Equal(5, result.SuggestedStrength);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.InRange(result.Confidence!.Value, 0.0, 1.0);
    }

    [Fact]
    public void SmallSine_RecommendsFeather()
    {
        var result = Analyze(SineSamples(5.0, 0.8));

        Assert.Equal(CalibrationStatus.Ok, result.Status);
        Assert.Equal(2, result.SuggestedStrength);
        Assert.InRange(result.FrequencyHz!.Value, 4.65, 5.35);
    }

    [Fact]
    public void LargeSine_RecommendsNine()
    {
        var result = Analyze(SineSamples(8.0, 12.0));

        Assert.Equal(CalibrationStatus.Ok, result.Status);
        Assert.Equal(9, result.SuggestedStrength);
        Assert.InRange(result.FrequencyHz!.Value, 7.65, 8.35);
    }

    [Fact]
    public void StationaryInput_IsNoTremorDetected()
    {
        var samples = Enumerable.Range(0, 600).Select(i => new MotionSample(i * 8L, 0, 0));

        var result = Analyze(samples);

        Assert.Equal(CalibrationStatus.NoTremorDetected, result.Status);
        Assert.Null(result.FrequencyHz);
        Assert.Null(result.SuggestedStrength);
    }

    [Fact]
    public void EmptyAndShortInput_AreInsufficientData()
    {
        Assert.Equal(CalibrationStatus.InsufficientData, Analyze([]).Status);
        Assert.Equal(CalibrationStatus.InsufficientData, Analyze([new MotionSample(0, 1, 0)]).Status);

        var shortInput = Enumerable.Range(0, 10).Select(i => new MotionSample(i * 8L, 1, 0));
        var result = Analyze(shortInput);
        Assert.Equal(CalibrationStatus.InsufficientData, result.Status);
        Assert.Null(result.SuggestedStrength);
    }

    [Fact]
    public void SingleAxisSine_StillFindsFrequency()
    {
        var samples = SineSamples(7.0, 4.0, xAmplitudeScale: 0.0, yAmplitudeScale: 1.0);

        var result = Analyze(samples);

        Assert.Equal(CalibrationStatus.Ok, result.Status);
        Assert.InRange(result.FrequencyHz!.Value, 6.65, 7.35);
        Assert.Equal(5, result.SuggestedStrength);
    }

    [Fact]
    public void IrregularSampleTimes_FindsFrequency()
    {
        var samples = SineSamples(6.0, 5.0, dropEvery: 5);

        var result = Analyze(samples);

        Assert.Equal(CalibrationStatus.Ok, result.Status);
        Assert.InRange(result.FrequencyHz!.Value, 5.65, 6.35);
    }

    [Fact]
    public void NonFiniteDelta_IsIgnoredOrHandledWithoutNaN()
    {
        var samples = SineSamples(6.0, 5.0);
        samples.Insert(10, new MotionSample(80, double.NaN, 0));
        samples.Insert(20, new MotionSample(160, 0, double.PositiveInfinity));

        var result = Analyze(samples);

        Assert.Equal(CalibrationStatus.Ok, result.Status);
        Assert.True(double.IsFinite(result.FrequencyHz!.Value));
        Assert.True(double.IsFinite(result.JitterRmsPx!.Value));
        Assert.True(double.IsFinite(result.Confidence!.Value));
    }

    [Fact]
    public void WhiteNoiseDelta_IsNotReportedAsTremor()
    {
        var random = new Random(42);
        var samples = Enumerable.Range(0, 625)
            .Select(i => new MotionSample(i * 8L, (random.NextDouble() - 0.5) * 8, (random.NextDouble() - 0.5) * 8));

        var result = Analyze(samples);

        Assert.Equal(CalibrationStatus.NoTremorDetected, result.Status);
        Assert.Null(result.FrequencyHz);
        Assert.Null(result.Confidence);
        Assert.Null(result.SuggestedStrength);
    }

    [Fact]
    public void RandomWalk_IsNotReportedAsTremor()
    {
        var random = new Random(7);
        var samples = Enumerable.Range(0, 625)
            .Select(i => new MotionSample(i * 8L, (random.NextDouble() * 4) - 2, 0));

        var result = Analyze(samples);

        Assert.Equal(CalibrationStatus.NoTremorDetected, result.Status);
        Assert.Null(result.FrequencyHz);
        Assert.Null(result.SuggestedStrength);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.5)]
    [InlineData(20.0)]
    public void OutOfBandSine_IsNotReportedAsTremor(double frequencyHz)
    {
        var result = Analyze(SineSamples(frequencyHz, 5.0));

        Assert.Equal(CalibrationStatus.NoTremorDetected, result.Status);
        Assert.Null(result.FrequencyHz);
        Assert.Null(result.Confidence);
        Assert.Null(result.SuggestedStrength);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(64)]
    [InlineData(99)]
    public void SparseSamples_AreInsufficientData(int count)
    {
        var samples = Enumerable.Range(0, count)
            .Select(i =>
            {
                var t = i * 5000.0 / Math.Max(1, count - 1) / 1000.0;
                return new MotionSample((long)Math.Round(t * 1000), 5 * Math.Sin(2 * Math.PI * 6 * t), 0);
            })
            .ToList();

        var result = Analyze(samples);

        Assert.Equal(CalibrationStatus.InsufficientData, result.Status);
        Assert.Null(result.FrequencyHz);
        Assert.Null(result.SuggestedStrength);
    }

    [Fact]
    public void BroadbandInBandSignal_HasNoDominantSuggestion()
    {
        double[] frequencies = [3.5, 4.75, 6.0, 7.25, 8.5, 10.0, 11.25];
        const double rate = 125.0;
        var dt = 1.0 / rate;
        var samples = new List<MotionSample>();
        var previous = 0.0;
        for (var i = 0; i < 625; i++)
        {
            var t = i * dt;
            var value = frequencies.Sum(f => 2.0 * Math.Sin((2 * Math.PI * f * t) + f));
            samples.Add(new MotionSample((long)Math.Round(t * 1000), value - previous, 0));
            previous = value;
        }

        var result = Analyze(samples);

        Assert.NotEqual(CalibrationStatus.Ok, result.Status);
        Assert.Null(result.SuggestedStrength);
    }

    [Fact]
    public void Reset_ClearsSamples()
    {
        var calibrator = new TremorCalibrator();
        foreach (var sample in SineSamples(6.0, 5.0))
        {
            calibrator.Add(sample);
        }

        calibrator.Reset();
        Assert.Equal(CalibrationStatus.InsufficientData, calibrator.Analyze().Status);

        foreach (var sample in SineSamples(8.0, 5.0))
        {
            calibrator.Add(sample);
        }

        Assert.InRange(calibrator.Analyze().FrequencyHz!.Value, 7.65, 8.35);
    }
}
