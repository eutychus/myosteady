using Myosteady.Core.Filters;

namespace Myosteady.Core;

/// <summary>
/// Converts raw relative mouse deltas into an absolute, stabilized cursor target.
/// The engine integrates deltas into a double-precision virtual position, filters that
/// position, then applies a leaky deadband so slow intentional motion is never swallowed.
/// </summary>
public sealed class TremorEngine
{
    private readonly ITremorFilter2D _filter;
    private readonly double _pointerSpeedScale;
    private readonly double _deadbandPx;
    private bool _hasTimestamp;
    private double _lastDt = TimeStep.DefaultSeconds;

    public TremorEngine(ITremorFilter2D filter, double pointerSpeedScale = 1.0, double deadbandPx = 1.0)
    {
        _filter = filter ?? throw new ArgumentNullException(nameof(filter));
        _pointerSpeedScale = double.IsFinite(pointerSpeedScale)
            ? Math.Clamp(pointerSpeedScale, 0.5, 1.0)
            : 1.0;
        _deadbandPx = double.IsFinite(deadbandPx) ? Math.Clamp(deadbandPx, 0.0, 20.0) : 1.0;
        Resync(0, 0);
    }

    public Vec2 RawPosition { get; private set; }

    public Vec2 FilteredPosition { get; private set; }

    public IntPoint Target { get; private set; }

    public long LastTimestampMs { get; private set; }

    public void Resync(int x, int y)
    {
        RawPosition = new Vec2(x, y);
        FilteredPosition = RawPosition;
        Target = new IntPoint(x, y);
        _filter.Reset();
        // Seed the filter at the new position so the first post-resync movement is smoothed
        // immediately instead of passing through as a filter's first sample.
        _ = _filter.Filter(RawPosition, TimeStep.DefaultSeconds);
        _hasTimestamp = false;
        _lastDt = TimeStep.DefaultSeconds;
        LastTimestampMs = 0;
    }

    public IntPoint Update(int dx, int dy, long timestampMs)
    {
        var dt = ResolveTimeStep(timestampMs);

        RawPosition += new Vec2(dx, dy) * _pointerSpeedScale;
        var filtered = _filter.Filter(RawPosition, dt);
        if (filtered.IsFinite)
        {
            FilteredPosition = filtered;
        }
        else
        {
            // A misbehaving custom filter must never poison the engine or move the cursor.
            FilteredPosition = Target.ToVec2();
        }

        if (_deadbandPx <= 0 || Vec2.Distance(FilteredPosition, Target.ToVec2()) >= _deadbandPx)
        {
            var quantized = Quantize(FilteredPosition);
            if (quantized != Target || _deadbandPx <= 0)
            {
                Target = quantized;
            }
        }

        return Target;
    }

    private double ResolveTimeStep(long timestampMs)
    {
        double dt;
        if (!_hasTimestamp)
        {
            dt = TimeStep.DefaultSeconds;
            _hasTimestamp = true;
            LastTimestampMs = timestampMs;
        }
        else if (timestampMs > LastTimestampMs)
        {
            var rawDt = (timestampMs - LastTimestampMs) / 1000.0;
            dt = TimeStep.Clamp(rawDt, _lastDt);
            LastTimestampMs = timestampMs;
        }
        else
        {
            // Duplicate or backward timestamps reuse the last valid interval.
            dt = _lastDt;
        }

        _lastDt = dt;
        return dt;
    }

    private static IntPoint Quantize(Vec2 value)
    {
        static int Round(double axis)
        {
            var rounded = Math.Round(axis, MidpointRounding.AwayFromZero);
            if (!double.IsFinite(rounded))
            {
                return 0;
            }

            return (int)Math.Clamp(rounded, int.MinValue, int.MaxValue);
        }

        return new IntPoint(Round(value.X), Round(value.Y));
    }
}
