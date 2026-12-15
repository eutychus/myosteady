using Myosteady.Core.Calibration;
using Myosteady.Core.Simulation;

namespace Myosteady.Core.Tests;

public class SimulationTests
{
    [Fact]
    public void PointingPath_EndsAtTargetAndStartsAtOrigin()
    {
        var path = TremorSynthetic.CleanPointingPath(seconds: 6, rateHz: 125);

        Assert.Equal(6 * 125, path.Count);
        Assert.Equal(Vec2.Zero, path[0]);
        Assert.Equal(new Vec2(600, 300), path[^1]);

        var previousX = 0.0;
        foreach (var point in path)
        {
            Assert.True(point.IsFinite);
            Assert.True(point.X >= previousX);
            previousX = point.X;
        }
    }

    [Fact]
    public void HoldStillTremor_HasMeasurablePower()
    {
        var samples = TremorSynthetic.HoldStill(seconds: 6, freqHz: 6.0, amplitudePx: 5.0, rateHz: 125, seed: 3);

        Assert.Equal(6 * 125, samples.Count);
        var cumulative = 0.0;
        var sumSquares = 0.0;
        var count = 0;
        foreach (var sample in samples.Skip(125))
        {
            cumulative += sample.Dx;
            sumSquares += cumulative * cumulative;
            count++;
        }

        var rms = Math.Sqrt(sumSquares / count);
        Assert.InRange(rms, 2.0, 5.0);
    }

    [Fact]
    public void Benchmark_ContainsAllAlgorithmsAndStrengthsAndFiniteMetrics()
    {
        var rows = BenchmarkRunner.RunAll();

        Assert.Equal(10, rows.Count);
        Assert.Contains(rows, row => row.Algorithm == "none");
        foreach (var algorithm in new[] { "one-euro", "low-pass", "moving-average" })
        {
            foreach (var strength in new[] { 2, 5, 8 })
            {
                Assert.Contains(rows, row => row.Algorithm == algorithm && row.Strength == strength);
            }
        }

        foreach (var row in rows)
        {
            Assert.True(double.IsFinite(row.ResidualRmsPx));
            Assert.True(double.IsFinite(row.TremorAttenuationDb));
            Assert.True(double.IsFinite(row.TrackingRmsePx));
            Assert.True(double.IsFinite(row.Step50Ms));
            Assert.True(double.IsFinite(row.Step90Ms));
            Assert.True(double.IsFinite(row.OvershootPercent));
            Assert.True(row.ResidualRmsPx >= 0);
            Assert.True(row.TrackingRmsePx >= 0);
            Assert.True(row.Step50Ms >= 0);
            Assert.True(row.Step90Ms >= row.Step50Ms);
        }
    }

    [Fact]
    public void StrongerLowPass_ReducesHoldStillResidual()
    {
        var rows = BenchmarkRunner.RunAll();
        var light = rows.Single(row => row.Algorithm == "low-pass" && row.Strength == 2);
        var strong = rows.Single(row => row.Algorithm == "low-pass" && row.Strength == 8);

        Assert.True(strong.ResidualRmsPx < light.ResidualRmsPx,
            $"strong {strong.ResidualRmsPx} should be < light {light.ResidualRmsPx}");
    }

    [Fact]
    public void BypassBaseline_HasZeroAttenuationAndPositiveError()
    {
        var baseline = BenchmarkRunner.RunAll().Single(row => row.Algorithm == "none");

        Assert.Equal(0.0, baseline.TremorAttenuationDb, 6);
        Assert.True(baseline.TrackingRmsePx > 1.0);
        Assert.Equal(0.0, baseline.Step50Ms, 6);
    }

    [Fact]
    public void ToMarkdown_ProducesHeaderAndOneRowPerResult()
    {
        var markdown = BenchmarkRunner.ToMarkdown(BenchmarkRunner.RunAll());
        var lines = markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains("| Algorithm |", lines[0]);
        Assert.True(lines.Length >= 12);
    }
}
