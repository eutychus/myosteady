using Myosteady.Core.Calibration;
using Myosteady.Core.Settings;

namespace Myosteady.Core;

/// <summary>Platform boundary for injecting synthetic mouse input.</summary>
public interface IInputInjector
{
    bool MoveAbsolute(int x, int y);

    bool ButtonDown(MouseButton button);

    void MoveRelative(int dx, int dy);
}

public readonly record struct MoveDecision(bool Suppress, IntPoint? InjectedTarget, bool InjectionFailed = false);

public readonly record struct PipelineTickResult(ClickGateAction Action, bool InjectionFailed);

/// <summary>
/// Platform-independent input state machine. It receives hook-observed cursor positions,
/// keeps <c>lastActual</c> aligned through all pass-through paths, filters relative motion,
/// delegates clicks to the hold gate, and fails open whenever injection is unavailable.
/// The Windows adapter supplies the injector and virtual-screen bounds and serializes calls.
/// </summary>
public sealed class InputPipeline
{
    private readonly IInputInjector _injector;
    private readonly Func<VirtualScreen> _screenProvider;
    private readonly ClickGate _gate = new();
    private AppSettings _settings = SettingsValidator.Normalize(new AppSettings());
    private TremorEngine? _engine;
    private IntPoint _lastActual;
    private bool _hasActual;
    private bool _needsResync = true;
    private bool _guardFaulted;
    private IntPoint? _pendingSelfInjection;
    private bool _calibrating;

    public InputPipeline(IInputInjector injector, Func<VirtualScreen> screenProvider)
    {
        _injector = injector ?? throw new ArgumentNullException(nameof(injector));
        _screenProvider = screenProvider ?? throw new ArgumentNullException(nameof(screenProvider));
        _gate.Configure(_settings.GuardLeft, _settings.GuardRight, _settings.GuardMiddle, _settings.ClickHoldMs);
    }

    public Action<MotionSample>? CalibrationSampleSink { get; set; }

    public bool FilteringActive { get; private set; }

    public bool GateActive => FilteringActive && _settings.ClickGuardEnabled && !_guardFaulted;

    public bool Calibrating => _calibrating;

    public ClickGate Gate => _gate;

    public void UpdateState(
        AppSettings settings,
        bool enabled,
        bool bypassed = false,
        bool remoteDesktop = false,
        bool excluded = false,
        bool calibrating = false)
    {
        var previous = _settings;
        var normalized = SettingsValidator.Normalize(settings);
        var filterChanged = normalized.Algorithm != previous.Algorithm
            || normalized.Strength != previous.Strength
            || normalized.PointerSpeedPercent != previous.PointerSpeedPercent
            || normalized.DeadbandPx != previous.DeadbandPx;
        var guardChanged = normalized.ClickGuardEnabled != previous.ClickGuardEnabled
            || normalized.GuardLeft != previous.GuardLeft
            || normalized.GuardRight != previous.GuardRight
            || normalized.GuardMiddle != previous.GuardMiddle
            || normalized.ClickHoldMs != previous.ClickHoldMs;

        _settings = normalized;
        _calibrating = calibrating;
        _guardFaulted = false;
        FilteringActive = enabled && !bypassed && !remoteDesktop && !excluded && !calibrating;

        _gate.Configure(normalized.GuardLeft, normalized.GuardRight, normalized.GuardMiddle, normalized.ClickHoldMs);

        if (FilteringActive)
        {
            if (_engine is null || filterChanged)
            {
                _engine = new TremorEngine(
                    FilterFactory.Create(normalized.Algorithm, normalized.Strength),
                    normalized.PointerSpeedPercent / 100.0,
                    normalized.DeadbandPx);
                _needsResync = true;
            }
        }
        else
        {
            _engine = null;
            _needsResync = true;
        }

        var gateShouldBeActive = FilteringActive && normalized.ClickGuardEnabled;
        if (guardChanged || !gateShouldBeActive)
        {
            _gate.Reset();
        }
    }

    public MoveDecision ProcessMove(int x, int y, bool injected, long eventTimeMs, long nowMs)
    {
        _ = nowMs; // Timing for motion uses the hook event timestamp; wall time is kept for button logic.

        if (injected)
        {
            _lastActual = new IntPoint(x, y);
            _hasActual = true;
            if (_pendingSelfInjection is { } pending && pending.X == x && pending.Y == y)
            {
                _pendingSelfInjection = null;
            }
            else
            {
                // Another process moved the cursor (or an unexpected injected event arrived).
                _needsResync = true;
            }

            return PassThrough();
        }

        if (!_hasActual)
        {
            _lastActual = new IntPoint(x, y);
            _hasActual = true;
            if (FilteringActive && _engine is not null)
            {
                _engine.Resync(x, y);
                _needsResync = false;
            }

            return PassThrough();
        }

        var dx = x - _lastActual.X;
        var dy = y - _lastActual.Y;

        if (_calibrating)
        {
            if (!InputMath.ShouldResync(dx, dy))
            {
                CalibrationSampleSink?.Invoke(new MotionSample(eventTimeMs, dx, dy));
            }

            _lastActual = new IntPoint(x, y);
            return PassThrough();
        }

        if (!FilteringActive || _engine is null)
        {
            _lastActual = new IntPoint(x, y);
            return PassThrough();
        }

        if (_needsResync)
        {
            _engine.Resync(x, y);
            _lastActual = new IntPoint(x, y);
            _needsResync = false;
            return PassThrough();
        }

        if (InputMath.ShouldResync(dx, dy))
        {
            _engine.Resync(x, y);
            _lastActual = new IntPoint(x, y);
            return PassThrough();
        }

        var target = _engine.Update(dx, dy, eventTimeMs);
        if (target == _lastActual)
        {
            // Deadband hold or sub-pixel slow motion: keep the cursor still and swallow the physical move.
            return new MoveDecision(Suppress: true, InjectedTarget: null);
        }

        var screen = _screenProvider();
        if (!screen.IsValid)
        {
            // Invalid screen metrics: fail open rather than injecting nonsense.
            _engine.Resync(x, y);
            _lastActual = new IntPoint(x, y);
            return new MoveDecision(Suppress: false, InjectedTarget: null, InjectionFailed: true);
        }

        if (_injector.MoveAbsolute(target.X, target.Y))
        {
            _lastActual = target;
            _pendingSelfInjection = target;
            return new MoveDecision(Suppress: true, InjectedTarget: target);
        }

        // Injection failed: let the original event through and align the engine to where it lands.
        _engine.Resync(x, y);
        _lastActual = new IntPoint(x, y);
        _pendingSelfInjection = null;
        return new MoveDecision(Suppress: false, InjectedTarget: null, InjectionFailed: true);
    }

    public ClickGateAction ProcessButtonDown(MouseButton button, long nowMs) =>
        GateActive ? _gate.OnDown(button, nowMs) : ClickGateAction.PassThrough;

    public ClickGateAction ProcessButtonUp(MouseButton button, long nowMs) =>
        GateActive ? _gate.OnUp(button, nowMs) : ClickGateAction.PassThrough;

    public PipelineTickResult ProcessButtonTick(MouseButton button, long nowMs)
    {
        if (!GateActive)
        {
            return new PipelineTickResult(ClickGateAction.PassThrough, InjectionFailed: false);
        }

        var action = _gate.OnTick(button, nowMs);
        if (action != ClickGateAction.InjectDown)
        {
            return new PipelineTickResult(action, InjectionFailed: false);
        }

        if (_injector.ButtonDown(button))
        {
            return new PipelineTickResult(ClickGateAction.InjectDown, InjectionFailed: false);
        }

        _gate.Reset();
        _guardFaulted = true;
        return new PipelineTickResult(ClickGateAction.PassThrough, InjectionFailed: true);
    }

    private static MoveDecision PassThrough() => new(Suppress: false, InjectedTarget: null);
}
