using Myosteady.Core.Calibration;
using Myosteady.Core.Filters;
using Myosteady.Core.Settings;

namespace Myosteady.Core.Tests;

public class InputPipelineTests
{
    private sealed class FakeInjector : IInputInjector
    {
        public List<(int X, int Y)> Moves { get; } = [];

        public List<(MouseButton Button, bool Down)> Buttons { get; } = [];

        public bool FailMoves { get; set; }

        public bool FailButtons { get; set; }

        public bool MoveAbsolute(int x, int y)
        {
            if (FailMoves)
            {
                return false;
            }

            Moves.Add((x, y));
            return true;
        }

        public bool ButtonDown(MouseButton button)
        {
            if (FailButtons)
            {
                return false;
            }

            Buttons.Add((button, true));
            return true;
        }
    }

    private static AppSettings ActiveSettings(Action<AppSettings>? configure = null)
    {
        var settings = new AppSettings
        {
            Enabled = true,
            Algorithm = FilterAlgorithm.LowPass,
            Strength = 1,
            PointerSpeedPercent = 100,
            DeadbandPx = 0.0,
            ClickGuardEnabled = true,
            GuardLeft = true,
            ClickHoldMs = 150,
        };
        configure?.Invoke(settings);
        return SettingsValidator.Normalize(settings);
    }

    private static (InputPipeline Pipeline, FakeInjector Injector) Create(AppSettings settings, bool enabled = true)
    {
        var injector = new FakeInjector();
        var pipeline = new InputPipeline(injector, () => new VirtualScreen(0, 0, 1920, 1080));
        pipeline.UpdateState(settings, enabled);
        return (pipeline, injector);
    }

    [Fact]
    public void InactiveFilter_PassesThroughAndTracksLastActual()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings, enabled: false);

        var first = pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);
        var second = pipeline.ProcessMove(105, 100, injected: false, eventTimeMs: 8, nowMs: 8);

        Assert.False(first.Suppress);
        Assert.False(second.Suppress);
        Assert.Empty(injector.Moves);
        Assert.False(pipeline.FilteringActive);
    }

    [Fact]
    public void ActiveFilter_FirstMoveSyncsThenSuppressesAndInjectsTarget()
    {
        var (pipeline, injector) = Create(ActiveSettings());

        var first = pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);
        var second = pipeline.ProcessMove(110, 100, injected: false, eventTimeMs: 8, nowMs: 8);

        Assert.False(first.Suppress);
        Assert.True(second.Suppress);
        Assert.NotNull(second.InjectedTarget);
        Assert.Single(injector.Moves);
        Assert.Equal(injector.Moves[0], (second.InjectedTarget!.Value.X, second.InjectedTarget!.Value.Y));
        Assert.InRange(second.InjectedTarget!.Value.X, 101, 104);
        Assert.Equal(100, second.InjectedTarget!.Value.Y);
    }

    [Fact]
    public void DeadbandHold_StillSuppressesPhysicalMoveThenLeaksMotion()
    {
        var settings = ActiveSettings(s =>
        {
            s.Algorithm = FilterAlgorithm.OneEuro;
            s.Strength = 1;
            s.DeadbandPx = 4.0;
        });
        var (pipeline, injector) = Create(settings);
        pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);

        var held = pipeline.ProcessMove(101, 100, injected: false, eventTimeMs: 8, nowMs: 8);

        Assert.True(held.Suppress);
        Assert.Null(held.InjectedTarget);
        Assert.Empty(injector.Moves);

        // Each suppressed physical move would land at actual(100) + one pixel = 101 again.
        MoveDecision? firstInjection = null;
        for (var i = 2; i <= 200 && firstInjection is null; i++)
        {
            var decision = pipeline.ProcessMove(101, 100, injected: false, eventTimeMs: i * 8L, nowMs: i * 8L);
            if (decision.InjectedTarget is not null)
            {
                firstInjection = decision;
            }
        }

        Assert.NotNull(firstInjection);
        Assert.NotNull(firstInjection!.Value.InjectedTarget);
        Assert.True(injector.Moves.Count > 0);
        Assert.True(injector.Moves[^1].X >= 104);
    }

    [Fact]
    public void BypassAfterFiltering_PassesPhysicalMoveAndRealignsOnReactivation()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings);
        pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);
        pipeline.ProcessMove(110, 100, injected: false, eventTimeMs: 8, nowMs: 8);
        var injectedBefore = injector.Moves.Count;

        pipeline.UpdateState(settings, enabled: true, bypassed: true);
        var bypassed = pipeline.ProcessMove(500, 500, injected: false, eventTimeMs: 16, nowMs: 16);
        pipeline.UpdateState(settings, enabled: true, bypassed: false);
        var resyncMove = pipeline.ProcessMove(505, 500, injected: false, eventTimeMs: 24, nowMs: 24);
        Assert.False(bypassed.Suppress);
        Assert.False(resyncMove.Suppress);
        Assert.Equal(injectedBefore, injector.Moves.Count);
        var nextMove = pipeline.ProcessMove(515, 500, injected: false, eventTimeMs: 32, nowMs: 32);

        Assert.True(nextMove.Suppress);
        Assert.NotNull(nextMove.InjectedTarget);
        Assert.InRange(nextMove.InjectedTarget!.Value.X, 506, 509);
    }

    [Fact]
    public void WarpMove_ResyncsAndPassesThrough()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings);
        pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);

        var warp = pipeline.ProcessMove(400, 100, injected: false, eventTimeMs: 8, nowMs: 8);
        var next = pipeline.ProcessMove(410, 100, injected: false, eventTimeMs: 16, nowMs: 16);

        Assert.False(warp.Suppress);
        Assert.Single(injector.Moves);
        Assert.True(next.Suppress);
        Assert.InRange(next.InjectedTarget!.Value.X, 401, 404);
    }

    [Fact]
    public void ExternalInjectedMove_TriggersResync()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings);
        pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);
        var injected = pipeline.ProcessMove(110, 100, injected: false, eventTimeMs: 8, nowMs: 8);
        var target = injected.InjectedTarget!.Value;

        var ownInjectedEcho = pipeline.ProcessMove(target.X, target.Y, injected: true, eventTimeMs: 9, nowMs: 9);
        var external = pipeline.ProcessMove(700, 400, injected: true, eventTimeMs: 10, nowMs: 10);
        var resync = pipeline.ProcessMove(705, 400, injected: false, eventTimeMs: 16, nowMs: 16);
        var filtered = pipeline.ProcessMove(715, 400, injected: false, eventTimeMs: 24, nowMs: 24);

        Assert.False(ownInjectedEcho.Suppress);
        Assert.False(external.Suppress);
        Assert.False(resync.Suppress);
        Assert.True(filtered.Suppress);
        Assert.InRange(filtered.InjectedTarget!.Value.X, 706, 709);
        Assert.Equal(2, injector.Moves.Count);
    }

    [Fact]
    public void InjectionFailure_FailsOpenAndResyncs()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings);
        pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);
        injector.FailMoves = true;

        var failed = pipeline.ProcessMove(110, 100, injected: false, eventTimeMs: 8, nowMs: 8);
        injector.FailMoves = false;
        var next = pipeline.ProcessMove(120, 100, injected: false, eventTimeMs: 16, nowMs: 16);

        Assert.False(failed.Suppress);
        Assert.True(failed.InjectionFailed);
        Assert.True(next.Suppress);
        Assert.InRange(next.InjectedTarget!.Value.X, 111, 114);
    }

    [Fact]
    public void Calibration_SuspendsFilterAndGuardAndCollectsSamples()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings);
        var samples = new List<MotionSample>();
        pipeline.UpdateState(settings, enabled: true, calibrating: true);
        pipeline.CalibrationSampleSink = samples.Add;

        var down = pipeline.ProcessButtonDown(MouseButton.Left, 1000);
        var tick = pipeline.ProcessButtonTick(MouseButton.Left, 1200);
        var up = pipeline.ProcessButtonUp(MouseButton.Left, 1250);
        pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);
        var move = pipeline.ProcessMove(104, 99, injected: false, eventTimeMs: 8, nowMs: 8);

        Assert.Equal(ClickGateAction.PassThrough, down.Action);
        Assert.False(tick.InjectionFailed);
        Assert.Equal(ClickGateAction.PassThrough, tick.Action);
        Assert.Equal(ClickGateAction.PassThrough, up);
        Assert.False(move.Suppress);
        Assert.Empty(injector.Moves);
        Assert.Empty(injector.Buttons);
        Assert.Contains(samples, sample => sample.Dx == 4 && sample.Dy == -1);
        Assert.False(pipeline.FilteringActive);
        Assert.False(pipeline.GateActive);
    }

    [Fact]
    public void Guard_RoutesButtonsToGateAndHandlesPhysicalUp()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings);

        var firstDown = pipeline.ProcessButtonDown(MouseButton.Left, 1000);
        Assert.Equal(ClickGateAction.Suppress, firstDown.Action);
        Assert.True(firstDown.StartedPending);
        var early = pipeline.ProcessButtonTick(MouseButton.Left, 1100);
        Assert.Equal(ClickGateAction.Suppress, early.Action);
        Assert.Empty(injector.Buttons);

        var committed = pipeline.ProcessButtonTick(MouseButton.Left, 1150);
        Assert.Equal(ClickGateAction.InjectDown, committed.Action);
        Assert.False(committed.InjectionFailed);
        Assert.Equal([(MouseButton.Left, true)], injector.Buttons);

        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonUp(MouseButton.Left, 1300));
        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonTick(MouseButton.Left, 1400).Action);
    }

    [Fact]
    public void RepeatDownWhilePending_DoesNotStartAnotherPending()
    {
        var settings = ActiveSettings();
        var (pipeline, _) = Create(settings);
        var first = pipeline.ProcessButtonDown(MouseButton.Left, 1000);
        Assert.True(first.StartedPending);

        var repeat = pipeline.ProcessButtonDown(MouseButton.Left, 1080);

        Assert.Equal(ClickGateAction.Suppress, repeat.Action);
        Assert.False(repeat.StartedPending);
        Assert.Equal(ClickGateAction.InjectDown, pipeline.ProcessButtonTick(MouseButton.Left, 1150).Action);
    }

    [Fact]
    public void Guard_InjectedDownFailureFaultsOpenAndSuppressesMatchingUp()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings);
        injector.FailButtons = true;
        Assert.True(pipeline.ProcessButtonDown(MouseButton.Left, 1000).StartedPending);

        var failed = pipeline.ProcessButtonTick(MouseButton.Left, 1200);

        Assert.True(failed.InjectionFailed);
        Assert.Equal(ClickGateAction.PassThrough, failed.Action);
        Assert.False(pipeline.GateActive);
        Assert.Equal(ClickGateAction.Suppress, pipeline.ProcessButtonUp(MouseButton.Left, 1250));
        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonDown(MouseButton.Left, 1300).Action);
        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonUp(MouseButton.Left, 1350));
    }

    [Fact]
    public void GuardDisabled_PassesButtons()
    {
        var settings = ActiveSettings(s => s.ClickGuardEnabled = false);
        var (pipeline, _) = Create(settings);

        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonDown(MouseButton.Left, 1000).Action);
        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonUp(MouseButton.Left, 1100));
        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonTick(MouseButton.Left, 1200).Action);
    }

    [Fact]
    public void GuardPendingCanceledByBypass_SuppressesMatchingPhysicalUp()
    {
        var settings = ActiveSettings();
        var (pipeline, _) = Create(settings);
        Assert.True(pipeline.ProcessButtonDown(MouseButton.Left, 1000).StartedPending);

        pipeline.UpdateState(settings, enabled: true, bypassed: true);
        Assert.Equal(ClickGateAction.Suppress, pipeline.ProcessButtonUp(MouseButton.Left, 1050));
        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonUp(MouseButton.Left, 1060));

        pipeline.UpdateState(settings, enabled: true, bypassed: false);
        Assert.True(pipeline.ProcessButtonDown(MouseButton.Left, 2000).StartedPending);
    }

    [Theory]
    [InlineData("bypass")]
    [InlineData("remote")]
    [InlineData("excluded")]
    [InlineData("calibrating")]
    [InlineData("guard-off")]
    [InlineData("guard-change")]
    public void PendingCancellation_SuppressesMatchingPhysicalUp(string reason)
    {
        var settings = ActiveSettings();
        var (pipeline, _) = Create(settings);
        Assert.True(pipeline.ProcessButtonDown(MouseButton.Left, 1000).StartedPending);

        var changed = settings.Clone();
        switch (reason)
        {
            case "bypass":
                pipeline.UpdateState(settings, enabled: true, bypassed: true);
                break;
            case "remote":
                pipeline.UpdateState(settings, enabled: true, remoteDesktop: true);
                break;
            case "excluded":
                pipeline.UpdateState(settings, enabled: true, excluded: true);
                break;
            case "calibrating":
                pipeline.UpdateState(settings, enabled: true, calibrating: true);
                break;
            case "guard-off":
                changed.ClickGuardEnabled = false;
                pipeline.UpdateState(changed, enabled: true);
                break;
            case "guard-change":
                changed.GuardRight = true;
                pipeline.UpdateState(changed, enabled: true);
                break;
        }

        Assert.Equal(ClickGateAction.Suppress, pipeline.ProcessButtonUp(MouseButton.Left, 1100));
        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonUp(MouseButton.Left, 1110));
    }

    [Fact]
    public void DisablingWhileHeld_LetsPhysicalUpPass()
    {
        var settings = ActiveSettings();
        var (pipeline, _) = Create(settings);
        Assert.True(pipeline.ProcessButtonDown(MouseButton.Left, 1000).StartedPending);
        pipeline.ProcessButtonTick(MouseButton.Left, 1200);

        pipeline.UpdateState(settings, enabled: false);

        Assert.Equal(ClickGateAction.PassThrough, pipeline.ProcessButtonUp(MouseButton.Left, 1300));
    }

    [Fact]
    public void RequestResync_NextPhysicalMovePassesThroughThenFiltersAgain()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings);
        pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);
        var injected = pipeline.ProcessMove(110, 100, injected: false, eventTimeMs: 8, nowMs: 8);
        var target = injected.InjectedTarget!.Value;
        pipeline.ProcessMove(target.X, target.Y, injected: true, eventTimeMs: 9, nowMs: 9);
        var movesBefore = injector.Moves.Count;
        var resyncX = target.X + 80;

        pipeline.RequestResync();
        var resync = pipeline.ProcessMove(resyncX, 100, injected: false, eventTimeMs: 16, nowMs: 16);
        var next = pipeline.ProcessMove(resyncX + 10, 100, injected: false, eventTimeMs: 24, nowMs: 24);

        Assert.False(resync.Suppress);
        Assert.Equal(movesBefore, injector.Moves.Count - 1);
        Assert.True(next.Suppress);
        Assert.NotNull(next.InjectedTarget);
        Assert.InRange(next.InjectedTarget!.Value.X, resyncX + 1, resyncX + 4);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void RemoteDesktopExcludedOrCalibrating_DisablesFilterAndGuard(bool remote, bool excluded, bool calibrating)
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings, enabled: false);
        pipeline.UpdateState(settings, enabled: true, remoteDesktop: remote, excluded: excluded, calibrating: calibrating);

        pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);
        var move = pipeline.ProcessMove(140, 100, injected: false, eventTimeMs: 8, nowMs: 8);
        var down = pipeline.ProcessButtonDown(MouseButton.Left, 1000);

        Assert.False(pipeline.FilteringActive);
        Assert.False(move.Suppress);
        Assert.Empty(injector.Moves);
        Assert.Equal(ClickGateAction.PassThrough, down.Action);
    }

    [Fact]
    public void FilterSettingsChange_RebuildsAndResyncs()
    {
        var settings = ActiveSettings();
        var (pipeline, injector) = Create(settings);
        pipeline.ProcessMove(100, 100, injected: false, eventTimeMs: 0, nowMs: 0);
        pipeline.ProcessMove(110, 100, injected: false, eventTimeMs: 8, nowMs: 8);
        var before = injector.Moves.Count;

        var changed = settings.Clone();
        changed.Strength = 8;
        pipeline.UpdateState(changed, enabled: true);
        var resync = pipeline.ProcessMove(120, 100, injected: false, eventTimeMs: 16, nowMs: 16);
        Assert.False(resync.Suppress);
        Assert.Equal(before, injector.Moves.Count);
        var next = pipeline.ProcessMove(130, 100, injected: false, eventTimeMs: 24, nowMs: 24);

        Assert.True(next.Suppress);
    }
}
