namespace Myosteady.Core;

public enum MouseButton
{
    Left,
    Right,
    Middle,
}

public enum ClickGateState
{
    Idle,
    Pending,
    Held,
}

public enum ClickGateAction
{
    PassThrough,
    Suppress,
    InjectDown,
}

/// <summary>
/// Pure per-button hold gate. A gated press is suppressed while Pending; once the hold time
/// elapses the adapter injects button-down and the physical button-up passes through unchanged.
/// </summary>
public sealed class ClickGate
{
    public const int MinHoldMs = 40;
    public const int MaxHoldMs = 1000;
    public const int DefaultHoldMs = 150;

    private readonly ButtonState[] _states =
    [
        new ButtonState(MouseButton.Left),
        new ButtonState(MouseButton.Right),
        new ButtonState(MouseButton.Middle),
    ];

    private bool _gateLeft = true;
    private bool _gateRight;
    private bool _gateMiddle;
    private int _holdMs = DefaultHoldMs;

    public int HoldMs => _holdMs;

    public void Configure(bool left, bool right, bool middle, int holdMs)
    {
        _gateLeft = left;
        _gateRight = right;
        _gateMiddle = middle;
        _holdMs = Math.Clamp(holdMs, MinHoldMs, MaxHoldMs);
    }

    public ClickGateAction OnDown(MouseButton button, long nowMs)
    {
        if (!IsGated(button))
        {
            return ClickGateAction.PassThrough;
        }

        var state = StateFor(button);
        if (state.Phase != ClickGateState.Idle)
        {
            // A repeat down while already Pending must not restart the timer; while Held it is ignored.
            return ClickGateAction.Suppress;
        }

        state.Phase = ClickGateState.Pending;
        state.DownAtMs = nowMs;
        return ClickGateAction.Suppress;
    }

    public ClickGateAction OnTick(MouseButton button, long nowMs)
    {
        var state = StateFor(button);
        if (state.Phase != ClickGateState.Pending)
        {
            return ClickGateAction.PassThrough;
        }

        if (nowMs - state.DownAtMs >= _holdMs)
        {
            state.Phase = ClickGateState.Held;
            return ClickGateAction.InjectDown;
        }

        return ClickGateAction.Suppress;
    }

    public ClickGateAction OnUp(MouseButton button, long nowMs)
    {
        var state = StateFor(button);
        switch (state.Phase)
        {
            case ClickGateState.Pending:
                state.Phase = ClickGateState.Idle;
                return ClickGateAction.Suppress;
            case ClickGateState.Held:
                state.Phase = ClickGateState.Idle;
                return ClickGateAction.PassThrough;
            default:
                return ClickGateAction.PassThrough;
        }
    }

    public ClickGateState GetState(MouseButton button) => StateFor(button).Phase;

    public void CancelPending()
    {
        foreach (var state in _states)
        {
            if (state.Phase == ClickGateState.Pending)
            {
                state.Phase = ClickGateState.Idle;
            }
        }
    }

    public void Reset()
    {
        foreach (var state in _states)
        {
            state.Phase = ClickGateState.Idle;
            state.DownAtMs = 0;
        }
    }

    private bool IsGated(MouseButton button) => button switch
    {
        MouseButton.Left => _gateLeft,
        MouseButton.Right => _gateRight,
        MouseButton.Middle => _gateMiddle,
        _ => false,
    };

    private ButtonState StateFor(MouseButton button) => button switch
    {
        MouseButton.Left => _states[0],
        MouseButton.Right => _states[1],
        MouseButton.Middle => _states[2],
        _ => throw new ArgumentOutOfRangeException(nameof(button), button, "Unknown mouse button."),
    };

    private sealed class ButtonState(MouseButton button)
    {
        public MouseButton Button { get; } = button;

        public ClickGateState Phase { get; set; } = ClickGateState.Idle;

        public long DownAtMs { get; set; }
    }
}
