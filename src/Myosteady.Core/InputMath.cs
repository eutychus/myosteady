namespace Myosteady.Core;

/// <summary>Virtual desktop bounds in per-monitor-aware physical pixels.</summary>
public readonly record struct VirtualScreen(int X, int Y, int Width, int Height)
{
    public bool IsValid => Width > 0 && Height > 0;
}

/// <summary>Pure coordinate math shared by the Windows input pipeline and unit tests.</summary>
public static class InputMath
{
    public const int WarpThresholdPx = 250;

    /// <summary>
    /// Normalizes a virtual-desktop pixel coordinate into SendInput's 0..65535 absolute space.
    /// Uses (width - 1) so the far edges of the desktop are reachable exactly.
    /// </summary>
    public static (int Nx, int Ny) NormalizeAbsolute(int x, int y, VirtualScreen screen)
    {
        if (!screen.IsValid)
        {
            return (0, 0);
        }

        return (NormalizeAxis(x, screen.X, screen.Width), NormalizeAxis(y, screen.Y, screen.Height));
    }

    public static bool ShouldResync(int dx, int dy, int thresholdPx = WarpThresholdPx)
    {
        var limit = Math.Max(0, thresholdPx);
        return Math.Abs((long)dx) > limit || Math.Abs((long)dy) > limit;
    }

    private static int NormalizeAxis(int coordinate, int origin, int size)
    {
        if (size <= 1)
        {
            return 0;
        }

        var scaled = (coordinate - (long)origin) * 65535.0 / (size - 1);
        return (int)Math.Clamp(Math.Round(scaled, MidpointRounding.AwayFromZero), 0.0, 65535.0);
    }
}
