namespace Myosteady.Core.Filters;

/// <summary>Stateful 2D stabilization filter operating on a virtual cursor position.</summary>
public interface ITremorFilter2D
{
    Vec2 Filter(Vec2 position, double dtSeconds);

    void Reset();
}
