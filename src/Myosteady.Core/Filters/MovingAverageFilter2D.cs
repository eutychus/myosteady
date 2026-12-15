namespace Myosteady.Core.Filters;

/// <summary>
/// Time-windowed moving average over position samples. Using timestamps instead of a fixed
/// sample count keeps behavior consistent when mouse event intervals are irregular.
/// </summary>
public sealed class MovingAverageFilter2D : ITremorFilter2D
{
    private readonly double _windowSeconds;
    private readonly Queue<(double Time, Vec2 Position)> _samples = new();
    private double _currentTime;
    private Vec2 _sum;
    private bool _initialized;

    public MovingAverageFilter2D(double windowSeconds)
    {
        _windowSeconds = double.IsFinite(windowSeconds) && windowSeconds > 0 ? Math.Max(0.001, windowSeconds) : 0.1;
        _currentTime = 0;
    }

    public Vec2 Filter(Vec2 position, double dtSeconds)
    {
        if (!position.IsFinite)
        {
            return _samples.Count > 0 ? _sum * (1.0 / _samples.Count) : Vec2.Zero;
        }

        if (!_initialized)
        {
            _initialized = true;
            _currentTime = 0;
        }
        else
        {
            _currentTime += TimeStep.Clamp(dtSeconds);
        }

        _samples.Enqueue((_currentTime, position));
        _sum += position;

        var cutoff = _currentTime - _windowSeconds;
        while (_samples.Count > 1 && _samples.Peek().Time <= cutoff)
        {
            _sum -= _samples.Dequeue().Position;
        }

        return _sum * (1.0 / _samples.Count);
    }

    public void Reset()
    {
        _samples.Clear();
        _sum = Vec2.Zero;
        _currentTime = 0;
        _initialized = false;
    }
}
