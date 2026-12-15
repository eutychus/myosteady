namespace Myosteady.Core.Tests;

public class ClickGateTests
{
    [Fact]
    public void GatedDown_IsSuppressedThenInjectsAtHold()
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: false, middle: false, holdMs: 150);

        Assert.Equal(ClickGateAction.Suppress, gate.OnDown(MouseButton.Left, 1000));
        Assert.Equal(ClickGateState.Pending, gate.GetState(MouseButton.Left));
        Assert.Equal(ClickGateAction.Suppress, gate.OnTick(MouseButton.Left, 1149));
        Assert.Equal(ClickGateState.Pending, gate.GetState(MouseButton.Left));
        Assert.Equal(ClickGateAction.InjectDown, gate.OnTick(MouseButton.Left, 1150));
        Assert.Equal(ClickGateState.Held, gate.GetState(MouseButton.Left));
        Assert.Equal(ClickGateAction.PassThrough, gate.OnTick(MouseButton.Left, 1200));
    }

    [Fact]
    public void ReleaseBeforeHold_IsSuppressedAndNeverInjects()
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: true, middle: true, holdMs: 150);

        Assert.Equal(ClickGateAction.Suppress, gate.OnDown(MouseButton.Right, 1000));
        Assert.Equal(ClickGateAction.Suppress, gate.OnUp(MouseButton.Right, 1100));
        Assert.Equal(ClickGateState.Idle, gate.GetState(MouseButton.Right));
        Assert.Equal(ClickGateAction.PassThrough, gate.OnTick(MouseButton.Right, 2000));
    }

    [Fact]
    public void ReleaseAfterHold_PassesPhysicalUpThrough()
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: false, middle: false, holdMs: 150);

        Assert.Equal(ClickGateAction.Suppress, gate.OnDown(MouseButton.Left, 1000));
        Assert.Equal(ClickGateAction.InjectDown, gate.OnTick(MouseButton.Left, 1150));
        Assert.Equal(ClickGateAction.PassThrough, gate.OnUp(MouseButton.Left, 1300));
        Assert.Equal(ClickGateState.Idle, gate.GetState(MouseButton.Left));
    }

    [Fact]
    public void UngatedButton_PassesThrough()
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: false, middle: false, holdMs: 150);

        Assert.Equal(ClickGateAction.PassThrough, gate.OnDown(MouseButton.Right, 1000));
        Assert.Equal(ClickGateAction.PassThrough, gate.OnUp(MouseButton.Right, 1050));
        Assert.Equal(ClickGateAction.PassThrough, gate.OnDown(MouseButton.Middle, 1100));
        Assert.Equal(ClickGateAction.PassThrough, gate.OnTick(MouseButton.Middle, 1300));
    }

    [Fact]
    public void RepeatedDownWhilePending_DoesNotRestartTimer()
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: false, middle: false, holdMs: 150);

        gate.OnDown(MouseButton.Left, 1000);
        Assert.Equal(ClickGateAction.Suppress, gate.OnDown(MouseButton.Left, 1100));
        Assert.Equal(ClickGateAction.InjectDown, gate.OnTick(MouseButton.Left, 1150));
        Assert.Equal(ClickGateAction.Suppress, gate.OnDown(MouseButton.Left, 1160));
        Assert.Equal(ClickGateState.Held, gate.GetState(MouseButton.Left));
    }

    [Fact]
    public void DoubleClickAtDefaultHold_StaysWithinSystemDoubleClickWindow()
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: false, middle: false, holdMs: 150);
        var injectedDowns = new List<long>();

        void Click(long downAt, long upAt)
        {
            Assert.Equal(ClickGateAction.Suppress, gate.OnDown(MouseButton.Left, downAt));
            var tickAt = downAt + 150;
            Assert.Equal(ClickGateAction.InjectDown, gate.OnTick(MouseButton.Left, tickAt));
            injectedDowns.Add(tickAt);
            Assert.Equal(ClickGateAction.PassThrough, gate.OnUp(MouseButton.Left, upAt));
        }

        Click(1000, 1200);
        Click(1300, 1500);

        Assert.Equal(2, injectedDowns.Count);
        Assert.True(injectedDowns[1] - injectedDowns[0] <= 500, "default hold should leave room for a normal double-click");
        Assert.Equal(ClickGateState.Idle, gate.GetState(MouseButton.Left));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(400)]
    public void TwoClicksAtHoldExtremes_EmitTwoCleanDownUpPairs(int holdMs)
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: false, middle: false, holdMs: holdMs);
        var injected = 0;
        var passedUps = 0;

        for (var i = 0; i < 2; i++)
        {
            var downAt = 1000 + (i * 1000);
            Assert.Equal(ClickGateAction.Suppress, gate.OnDown(MouseButton.Left, downAt));
            if (gate.OnTick(MouseButton.Left, downAt + holdMs) == ClickGateAction.InjectDown)
            {
                injected++;
            }

            if (gate.OnUp(MouseButton.Left, downAt + holdMs + 80) == ClickGateAction.PassThrough)
            {
                passedUps++;
            }
        }

        Assert.Equal(2, injected);
        Assert.Equal(2, passedUps);
    }

    [Fact]
    public void CancelPending_ThenPhysicalUpPasses()
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: false, middle: false, holdMs: 150);
        gate.OnDown(MouseButton.Left, 1000);

        gate.CancelPending();

        Assert.Equal(ClickGateState.Idle, gate.GetState(MouseButton.Left));
        Assert.Equal(ClickGateAction.PassThrough, gate.OnUp(MouseButton.Left, 1100));
        Assert.Equal(ClickGateAction.PassThrough, gate.OnTick(MouseButton.Left, 1300));
    }

    [Fact]
    public void Reset_ClearsHeldAndPending()
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: true, middle: true, holdMs: 100);
        gate.OnDown(MouseButton.Left, 1000);
        gate.OnTick(MouseButton.Left, 1100);
        gate.OnDown(MouseButton.Right, 1000);

        gate.Reset();

        Assert.Equal(ClickGateState.Idle, gate.GetState(MouseButton.Left));
        Assert.Equal(ClickGateState.Idle, gate.GetState(MouseButton.Right));
        Assert.Equal(ClickGateState.Idle, gate.GetState(MouseButton.Middle));
    }

    [Fact]
    public void Configure_ClampsHoldTime()
    {
        var gate = new ClickGate();
        gate.Configure(left: true, right: false, middle: false, holdMs: -50);
        gate.OnDown(MouseButton.Left, 1000);
        Assert.Equal(ClickGateAction.Suppress, gate.OnTick(MouseButton.Left, 1039));
        Assert.Equal(ClickGateAction.InjectDown, gate.OnTick(MouseButton.Left, 1040));
    }
}
