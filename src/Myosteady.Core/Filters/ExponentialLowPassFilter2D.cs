namespace Myosteady.Core.Filters;

/// <summary>Fixed-cutoff first-order exponential low-pass filter, applied per axis.</summary>
public sealed class ExponentialLowPassFilter2D : ITremorFilter2D
{
    private readonly double _cutoffHz;
    private bool _initialized;
    private Vec2 _position;

    public ExponentialLowPassFilter2D(double cutoffHz)
    {
        _cutoffHz = double.IsFinite(cutoffHz) && cutoffHz > 0 ? Math.Max(0.01, cutoffHz) : 1.0;
    }

    public Vec2 Filter(Vec2 position, double dtSeconds)
    {
        if (!position.IsFinite)
        {
            return _initialized ? _position : Vec2.Zero;
        }

        var dt = TimeStep.Clamp(dtSeconds);
        if (!_initialized)
        {
            _initialized = true;
            _position = position;
            return position;
        }

        var alpha = 1.0 - Math.Exp(-2.0 * Math.PI * _cutoffHz * dt);
        _position += (position - _position) * alpha;
        return _position;
    }

    public void Reset()
    {
        _initialized = false;
        _position = Vec2.Zero;
    }
}
