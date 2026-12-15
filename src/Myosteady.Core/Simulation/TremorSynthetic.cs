using Myosteady.Core.Calibration;

namespace Myosteady.Core.Simulation;

/// <summary>
/// Deterministic synthetic cursor trajectories and tremor for tests and benchmarks.
/// These are generated signals, not recordings from people with tremor.
/// </summary>
public static class TremorSynthetic
{
    public const int DefaultRateHz = 125;
    public const double PointingTargetX = 600;
    public const double PointingTargetY = 300;

    public static IReadOnlyList<Vec2> CleanPointingPath(int seconds, int rateHz = DefaultRateHz)
    {
        var (count, rate) = Normalize(seconds, rateHz);
        var path = new Vec2[count];
        for (var i = 0; i < count; i++)
        {
            var t = i / (double)rate;
            var u = Math.Clamp(t / 2.0, 0.0, 1.0);
            var s = u * u * (3.0 - (2.0 * u));
            path[i] = new Vec2(PointingTargetX * s, PointingTargetY * s);
        }

        return path;
    }

    public static IReadOnlyList<MotionSample> HoldStill(
        int seconds,
        double freqHz,
        double amplitudePx,
        int rateHz = DefaultRateHz,
        int seed = 1,
        double noisePx = 0.12)
    {
        var (count, rate) = Normalize(seconds, rateHz);
        var random = new Random(seed);
        var positions = new Vec2[count];
        for (var i = 0; i < count; i++)
        {
            var t = i / (double)rate;
            positions[i] = TremorAt(t, freqHz, amplitudePx) + Noise(random, noisePx);
        }

        return ToDeltas(positions);
    }

    public static IReadOnlyList<MotionSample> Pointing(
        int seconds,
        double freqHz,
        double amplitudePx,
        int rateHz = DefaultRateHz,
        int seed = 1,
        double noisePx = 0.12)
    {
        var (count, rate) = Normalize(seconds, rateHz);
        var clean = CleanPointingPath(seconds, rateHz);
        var random = new Random(seed);
        var positions = new Vec2[count];
        for (var i = 0; i < count; i++)
        {
            var t = i / (double)rate;
            positions[i] = clean[i] + TremorAt(t, freqHz, amplitudePx) + Noise(random, noisePx);
        }

        return ToDeltas(positions);
    }

    private static (int Count, int Rate) Normalize(int seconds, int rateHz)
    {
        var safeSeconds = Math.Clamp(seconds, 1, 600);
        var safeRate = Math.Clamp(rateHz, 30, 1000);
        return (safeSeconds * safeRate, safeRate);
    }

    private static Vec2 TremorAt(double t, double freqHz, double amplitudePx)
    {
        var omega = 2.0 * Math.PI * freqHz * t;
        return new Vec2(
            amplitudePx * Math.Sin(omega),
            amplitudePx * 0.6 * Math.Sin(omega + 0.7));
    }

    private static Vec2 Noise(Random random, double stdDevPx)
    {
        if (stdDevPx <= 0)
        {
            return Vec2.Zero;
        }

        var u1 = 1.0 - random.NextDouble();
        var u2 = 1.0 - random.NextDouble();
        var magnitude = stdDevPx * Math.Sqrt(-2.0 * Math.Log(u1));
        return new Vec2(magnitude * Math.Cos(2.0 * Math.PI * u2), magnitude * Math.Sin(2.0 * Math.PI * u2));
    }

    private static IReadOnlyList<MotionSample> ToDeltas(Vec2[] positions)
    {
        var samples = new MotionSample[positions.Length];
        var previous = new IntPoint(0, 0);
        var timestamp = 0L;
        for (var i = 0; i < positions.Length; i++)
        {
            var current = new IntPoint(
                (int)Math.Round(positions[i].X, MidpointRounding.AwayFromZero),
                (int)Math.Round(positions[i].Y, MidpointRounding.AwayFromZero));
            samples[i] = new MotionSample(timestamp, current.X - previous.X, current.Y - previous.Y);
            previous = current;
            timestamp += 8;
        }

        return samples;
    }
}
