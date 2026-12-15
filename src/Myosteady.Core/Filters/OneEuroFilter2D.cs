namespace Myosteady.Core.Filters;

/// <summary>
/// Speed-adaptive first-order low-pass based on Casiez, Roussel and Vogel (CHI 2012).
/// The cutoff is shared between axes and driven by the magnitude of the filtered derivative.
/// </summary>
public sealed class OneEuroFilter2D : ITremorFilter2D
{
    private readonly double _minCutoffHz;
    private readonly double _beta;
    private readonly double _derivativeCutoffHz;
    private bool _initialized;
    private Vec2 _position;
    private Vec2 _derivative;

    public OneEuroFilter2D(double minCutoffHz, double beta, double derivativeCutoffHz = 1.0)
    {
        _minCutoffHz = double.IsFinite(minCutoffHz) && minCutoffHz > 0 ? Math.Max(0.01, minCutoffHz) : 1.0;
        _beta = double.IsFinite(beta) ? Math.Max(0, beta) : 0;
        _derivativeCutoffHz = double.IsFinite(derivativeCutoffHz) && derivativeCutoffHz > 0
            ? Math.Max(0.01, derivativeCutoffHz)
            : 1.0;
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
            _derivative = Vec2.Zero;
            return position;
        }

        var rawDerivative = (position - _position) * (1.0 / dt);
        var alphaDerivative = Alpha(_derivativeCutoffHz, dt);
        _derivative += (rawDerivative - _derivative) * alphaDerivative;

        var cutoff = _minCutoffHz + (_beta * _derivative.Length);
        var alpha = Alpha(cutoff, dt);
        _position += (position - _position) * alpha;
        return _position;
    }

    public void Reset()
    {
        _initialized = false;
        _position = Vec2.Zero;
        _derivative = Vec2.Zero;
    }

    private static double Alpha(double cutoffHz, double dt) =>
        1.0 / (1.0 + (1.0 / (2.0 * Math.PI * cutoffHz * dt)));
}
