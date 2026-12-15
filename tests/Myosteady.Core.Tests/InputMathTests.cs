namespace Myosteady.Core.Tests;

public class InputMathTests
{
    [Fact]
    public void NormalizeAbsolute_MapsCornersAndCenter()
    {
        var screen = new VirtualScreen(0, 0, 1920, 1080);

        Assert.Equal((0, 0), InputMath.NormalizeAbsolute(0, 0, screen));
        Assert.Equal((65535, 65535), InputMath.NormalizeAbsolute(1919, 1079, screen));
        Assert.Equal((32785, 32798), InputMath.NormalizeAbsolute(960, 540, screen));
    }

    [Fact]
    public void NormalizeAbsolute_HandlesNegativeMultiMonitorOrigins()
    {
        var screen = new VirtualScreen(-1920, -200, 3840, 1080);

        Assert.Equal((0, 0), InputMath.NormalizeAbsolute(-1920, -200, screen));
        Assert.Equal((65535, 65535), InputMath.NormalizeAbsolute(1919, 879, screen));
    }

    [Fact]
    public void NormalizeAbsolute_ClampsOutsideTheDesktop()
    {
        var screen = new VirtualScreen(0, 0, 1920, 1080);

        Assert.Equal((0, 0), InputMath.NormalizeAbsolute(-5000, -5000, screen));
        Assert.Equal((65535, 65535), InputMath.NormalizeAbsolute(5000, 5000, screen));
    }

    [Fact]
    public void NormalizeAbsolute_DegenerateScreenIsSafe()
    {
        var screen = new VirtualScreen(0, 0, 0, 0);

        Assert.Equal((0, 0), InputMath.NormalizeAbsolute(10, 10, screen));
        Assert.Equal((0, 0), InputMath.NormalizeAbsolute(10, 10, new VirtualScreen(0, 3180, 1, 1) with { X = 5, Y = 5 }));
    }

    [Theory]
    [InlineData(250, 0, false)]
    [InlineData(251, 0, true)]
    [InlineData(-251, 0, true)]
    [InlineData(0, 250, false)]
    [InlineData(0, -251, true)]
    [InlineData(100, 100, false)]
    public void ShouldResync_UsesInclusiveThreshold(int dx, int dy, bool expected)
    {
        Assert.Equal(expected, InputMath.ShouldResync(dx, dy));
    }

    [Fact]
    public void ShouldResync_HandlesExtremeDeltasWithoutOverflow()
    {
        Assert.True(InputMath.ShouldResync(int.MinValue, 0));
        Assert.True(InputMath.ShouldResync(0, int.MaxValue));
    }
}
