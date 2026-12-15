namespace Myosteady.Core;

/// <summary>Double-precision 2D vector used by filters and trajectories.</summary>
public readonly record struct Vec2(double X, double Y)
{
    public static Vec2 Zero => new(0, 0);

    public double Length => Math.Sqrt((X * X) + (Y * Y));

    public double LengthSquared => (X * X) + (Y * Y);

    public static Vec2 operator +(Vec2 left, Vec2 right) => new(left.X + right.X, left.Y + right.Y);

    public static Vec2 operator -(Vec2 left, Vec2 right) => new(left.X - right.X, left.Y - right.Y);

    public static Vec2 operator *(Vec2 value, double scale) => new(value.X * scale, value.Y * scale);

    public static Vec2 operator *(double scale, Vec2 value) => value * scale;

    public static double Distance(Vec2 left, Vec2 right) => (left - right).Length;

    public static Vec2 Lerp(Vec2 from, Vec2 to, double amount) =>
        new(from.X + ((to.X - from.X) * amount), from.Y + ((to.Y - from.Y) * amount));

    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y);
}

/// <summary>Integer cursor position in virtual-desktop pixels.</summary>
public readonly record struct IntPoint(int X, int Y)
{
    public Vec2 ToVec2() => new(X, Y);
}

/// <summary>Shared time-step hygiene for all filters and the engine.</summary>
public static class TimeStep
{
    public const double MinSeconds = 0.001;
    public const double MaxSeconds = 0.050;
    public const double DefaultSeconds = 0.008;

    public static double Clamp(double dtSeconds, double fallbackSeconds = DefaultSeconds)
    {
        if (!double.IsFinite(dtSeconds) || dtSeconds <= 0)
        {
            return double.IsFinite(fallbackSeconds) && fallbackSeconds > 0
                ? Math.Clamp(fallbackSeconds, MinSeconds, MaxSeconds)
                : DefaultSeconds;
        }

        return Math.Clamp(dtSeconds, MinSeconds, MaxSeconds);
    }
}
