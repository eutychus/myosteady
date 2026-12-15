using System.Globalization;
using System.Text;
using Myosteady.Core.Calibration;
using Myosteady.Core.Filters;

namespace Myosteady.Core.Simulation;

public sealed record BenchmarkRow(
    string Algorithm,
    int Strength,
    double ResidualRmsPx,
    double TremorAttenuationDb,
    double TrackingRmsePx,
    double Step50Ms,
    double Step90Ms,
    double OvershootPercent);

/// <summary>
/// Reproducible synthetic comparison of the filter algorithms. Attenuation and latency values
/// are measured against generated signals only and are not clinical outcomes.
/// </summary>
public static class BenchmarkRunner
{
    private const int RateHz = 125;
    private const double TremorFrequencyHz = 6.0;
    private const double TremorAmplitudePx = 5.0;
    private const int HoldSeconds = 10;
    private const int TrackSeconds = 8;
    private const int StepSeconds = 4;
    private const double StepAtSeconds = 0.5;
    private const double StepTargetX = 400.0;
    private static readonly int[] Strengths = [2, 5, 8];

    public static IReadOnlyList<BenchmarkRow> RunAll()
    {
        var hold = TremorSynthetic.HoldStill(HoldSeconds, TremorFrequencyHz, TremorAmplitudePx, RateHz, seed: 7);
        var track = TremorSynthetic.Pointing(TrackSeconds, TremorFrequencyHz, TremorAmplitudePx, RateHz, seed: 11);
        var cleanTrack = TremorSynthetic.CleanPointingPath(TrackSeconds, RateHz);
        var step = BuildStepDeltas();

        var rawHoldPositions = Cumulative(hold);
        var rawHoldRms = RmsAfterSkip(rawHoldPositions, RateHz);
        var rawTrackPositions = Cumulative(track);
        var rawTrackingRmse = TrackingRmse(rawTrackPositions, cleanTrack);

        var rows = new List<BenchmarkRow>
        {
            new("none", 0, rawHoldRms, 0.0, rawTrackingRmse, 0.0, 0.0, 0.0),
        };

        foreach (var algorithm in new[] { FilterAlgorithm.OneEuro, FilterAlgorithm.LowPass, FilterAlgorithm.MovingAverage })
        {
            foreach (var strength in Strengths)
            {
                rows.Add(Evaluate(algorithm, strength, hold, rawHoldRms, track, cleanTrack, step));
            }
        }

        return rows;
    }

    public static string ToMarkdown(IEnumerable<BenchmarkRow> rows)
    {
        var builder = new StringBuilder();
        builder.AppendLine("| Algorithm | Strength | Hold-still residual RMS (px) | Tremor attenuation (dB) | Tracking RMSE (px) | Step 50% (ms) | Step 90% (ms) | Overshoot (%) |");
        builder.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var row in rows)
        {
            var strength = row.Algorithm == "none" ? "-" : row.Strength.ToString(CultureInfo.InvariantCulture);
            builder.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"| {row.Algorithm} | {strength} | {row.ResidualRmsPx:0.00} | {row.TremorAttenuationDb:0.0} | {row.TrackingRmsePx:0.00} | {row.Step50Ms:0.0} | {row.Step90Ms:0.0} | {row.OvershootPercent:0.0} |"));
        }

        return builder.ToString();
    }

    private static BenchmarkRow Evaluate(
        FilterAlgorithm algorithm,
        int strength,
        IReadOnlyList<MotionSample> hold,
        double rawHoldRms,
        IReadOnlyList<MotionSample> track,
        IReadOnlyList<Vec2> cleanTrack,
        IReadOnlyList<MotionSample> step)
    {
        var engine = new TremorEngine(FilterFactory.Create(algorithm, strength), pointerSpeedScale: 1.0, deadbandPx: 0.0);

        var holdOutputs = new Vec2[hold.Count];
        for (var i = 0; i < hold.Count; i++)
        {
            var target = engine.Update((int)hold[i].Dx, (int)hold[i].Dy, i * 8L);
            holdOutputs[i] = target.ToVec2();
        }

        var filteredRms = RmsAfterSkip(holdOutputs, RateHz);
        // Cap display attenuation at 60 dB: an exact moving-average notch can drive the
        // quantized synthetic residual to zero, and "infinite dB" is not a useful table value.
        var attenuationDb = Math.Min(60.0, 20.0 * Math.Log10(rawHoldRms / Math.Max(filteredRms, 1e-6)));

        engine = new TremorEngine(FilterFactory.Create(algorithm, strength), pointerSpeedScale: 1.0, deadbandPx: 0.0);
        var trackOutputs = new Vec2[track.Count];
        for (var i = 0; i < track.Count; i++)
        {
            var target = engine.Update((int)track[i].Dx, (int)track[i].Dy, i * 8L);
            trackOutputs[i] = target.ToVec2();
        }

        var trackingRmse = TrackingRmse(trackOutputs, cleanTrack);

        engine = new TremorEngine(FilterFactory.Create(algorithm, strength), pointerSpeedScale: 1.0, deadbandPx: 0.0);
        var step50 = (double?)null;
        var step90 = (double?)null;
        var peak = 0.0;
        for (var i = 0; i < step.Count; i++)
        {
            var target = engine.Update((int)step[i].Dx, (int)step[i].Dy, i * 8L);
            var t = i / (double)RateHz;
            if (t < StepAtSeconds)
            {
                continue;
            }

            peak = Math.Max(peak, target.X);
            var elapsedMs = (t - StepAtSeconds) * 1000.0;
            step50 ??= target.X >= StepTargetX * 0.5 ? elapsedMs : null;
            step90 ??= target.X >= StepTargetX * 0.9 ? elapsedMs : null;
        }

        return new BenchmarkRow(
            AlgorithmLabel(algorithm),
            strength,
            filteredRms,
            attenuationDb,
            trackingRmse,
            step50 ?? (StepSeconds * 1000.0),
            step90 ?? (StepSeconds * 1000.0),
            Math.Max(0.0, (peak - StepTargetX) / StepTargetX * 100.0));
    }

    private static IReadOnlyList<MotionSample> BuildStepDeltas()
    {
        var count = StepSeconds * RateHz;
        var samples = new MotionSample[count];
        var previous = 0;
        var stepIndex = (int)Math.Round(StepAtSeconds * RateHz);
        for (var i = 0; i < count; i++)
        {
            var current = i >= stepIndex ? (int)StepTargetX : 0;
            samples[i] = new MotionSample(i * 8L, current - previous, 0);
            previous = current;
        }

        return samples;
    }

    private static Vec2[] Cumulative(IReadOnlyList<MotionSample> samples)
    {
        var positions = new Vec2[samples.Count];
        var x = 0.0;
        var y = 0.0;
        for (var i = 0; i < samples.Count; i++)
        {
            x += samples[i].Dx;
            y += samples[i].Dy;
            positions[i] = new Vec2(x, y);
        }

        return positions;
    }

    private static double RmsAfterSkip(Vec2[] positions, int skip)
    {
        var meanX = 0.0;
        var meanY = 0.0;
        var count = 0;
        for (var i = skip; i < positions.Length; i++)
        {
            meanX += positions[i].X;
            meanY += positions[i].Y;
            count++;
        }

        if (count == 0)
        {
            return 0;
        }

        meanX /= count;
        meanY /= count;
        var sum = 0.0;
        for (var i = skip; i < positions.Length; i++)
        {
            var dx = positions[i].X - meanX;
            var dy = positions[i].Y - meanY;
            sum += (dx * dx) + (dy * dy);
        }

        return Math.Sqrt(sum / count);
    }

    private static double TrackingRmse(Vec2[] actual, IReadOnlyList<Vec2> clean)
    {
        var sum = 0.0;
        var count = Math.Min(actual.Length, clean.Count);
        for (var i = 0; i < count; i++)
        {
            var error = actual[i] - clean[i];
            sum += error.LengthSquared;
        }

        return Math.Sqrt(sum / Math.Max(1, count));
    }

    private static string AlgorithmLabel(FilterAlgorithm algorithm) => algorithm switch
    {
        FilterAlgorithm.OneEuro => "one-euro",
        FilterAlgorithm.LowPass => "low-pass",
        FilterAlgorithm.MovingAverage => "moving-average",
        _ => algorithm.ToString(),
    };
}
