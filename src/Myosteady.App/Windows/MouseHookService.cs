using System.Runtime.InteropServices;
using Myosteady.Core;
using Myosteady.App.Services;
using Timer = System.Threading.Timer;

namespace Myosteady.App.Windows;

public enum HookEventKind
{
    Move,
    ButtonDown,
    ButtonUp,
}

public readonly record struct HookMouseEvent(
    HookEventKind Kind,
    MouseButton Button,
    int X,
    int Y,
    bool Injected,
    long EventTimeMs,
    long NowMs);

/// <summary>
/// Dedicated-thread WH_MOUSE_LL hook. The callback never performs file logging, process
/// lookups, or UI work; it calls the pipeline handler and returns a suppress decision.
/// A watchdog checks whether any callbacks arrived in the last 30 seconds; if none did, it
/// quietly reinstalls the hook on the hook thread. That recovers from Windows silently removing
/// a timed-out hook even while the user is idle, without injecting probe input.
/// </summary>
public sealed class MouseHookService : IDisposable
{
    private static readonly TimeSpan WatchdogInterval = TimeSpan.FromSeconds(30);

    private readonly Func<HookMouseEvent, bool> _handler;
    private readonly ManualResetEventSlim _started = new(false);
    private readonly object _watchdogGate = new();
    private Thread? _thread;
    private NativeMethods.LowLevelMouseProc? _hookProc;
    private IntPtr _hook = IntPtr.Zero;
    private uint _threadId;
    private long _callbacks;
    private long _lastWatchdogCallbacks;
    private volatile bool _installed;
    private volatile bool _disposed;
    private Timer? _watchdog;

    public MouseHookService(Func<HookMouseEvent, bool> handler)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    /// <summary>
    /// Raised on the hook thread after an install, reinstall, or failed attempt so the app can
    /// resync input state and refresh tray/status text. Handlers must return quickly and must not block.
    /// </summary>
    public event Action? HookChanged;

    public bool IsInstalled => _installed;

    public long CallbackCount => Interlocked.Read(ref _callbacks);

    public bool Start()
    {
        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = "Myosteady.MouseHook",
        };
        _thread.Start();
        _started.Wait(TimeSpan.FromSeconds(3));
        _watchdog = new Timer(WatchdogTick, null, WatchdogInterval, WatchdogInterval);
        return _installed;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _watchdog?.Dispose();
        var threadId = _threadId;
        if (threadId != 0)
        {
            NativeMethods.PostThreadMessageW(threadId, NativeMethods.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }

        if (_thread is not null && _thread.IsAlive)
        {
            _thread.Join(TimeSpan.FromSeconds(2));
        }

        _started.Dispose();
    }

    private void ThreadMain()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        _hookProc = HookCallback;
        InstallHook();
        _started.Set();
        RaiseHookChanged();

        try
        {
            while (!_disposed)
            {
                var result = NativeMethods.GetMessageW(out var message, IntPtr.Zero, 0, 0);
                if (result <= 0)
                {
                    break;
                }

                if (message.message == NativeMethods.WM_APP_REINSTALL)
                {
                    ReinstallHook();
                    continue;
                }

                NativeMethods.TranslateMessage(ref message);
                NativeMethods.DispatchMessageW(ref message);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Mouse hook thread failed", ex);
        }
        finally
        {
            UninstallHook();
        }
    }

    private void InstallHook(bool quiet = false)
    {
        _hook = NativeMethods.SetWindowsHookExW(NativeMethods.WH_MOUSE_LL, _hookProc!, NativeMethods.GetModuleHandleW(null), 0);
        _installed = _hook != IntPtr.Zero;
        if (_installed)
        {
            if (!quiet)
            {
                Log.Info("Mouse hook installed");
            }
        }
        else
        {
            Log.Error($"Mouse hook install failed (Win32 error {Marshal.GetLastWin32Error()})");
        }
    }

    private void ReinstallHook()
    {
        if (_disposed)
        {
            return;
        }

        var wasInstalled = _installed;
        UninstallHook();
        InstallHook(quiet: wasInstalled);
        if (_installed && !wasInstalled)
        {
            Log.Warn("Mouse hook recovered after being unavailable");
        }

        RaiseHookChanged();
    }

    private void RaiseHookChanged()
    {
        try
        {
            HookChanged?.Invoke();
        }
        catch (Exception ex)
        {
            ThreadPool.QueueUserWorkItem(_ => Log.Error("Hook change handler failed", ex));
        }
    }

    private void UninstallHook()
    {
        if (_hook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        _installed = false;
    }

    private void WatchdogTick(object? state)
    {
        if (_disposed)
        {
            return;
        }

        lock (_watchdogGate)
        {
            var callbacks = Interlocked.Read(ref _callbacks);
            var hadCallbacks = callbacks != _lastWatchdogCallbacks;
            _lastWatchdogCallbacks = callbacks;
            if (!hadCallbacks && _threadId != 0)
            {
                // No input arrived (so the hook may be idle or silently removed). Refresh it
                // quietly on the hook thread; if input was flowing, the hook is demonstrably alive.
                NativeMethods.PostThreadMessageW(_threadId, NativeMethods.WM_APP_REINSTALL, IntPtr.Zero, IntPtr.Zero);
            }
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            Interlocked.Increment(ref _callbacks);
            try
            {
                var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                var message = unchecked((int)wParam.ToInt64());
                var kind = message switch
                {
                    NativeMethods.WM_MOUSEMOVE => HookEventKind.Move,
                    NativeMethods.WM_LBUTTONDOWN or NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_MBUTTONDOWN => HookEventKind.ButtonDown,
                    NativeMethods.WM_LBUTTONUP or NativeMethods.WM_RBUTTONUP or NativeMethods.WM_MBUTTONUP => HookEventKind.ButtonUp,
                    _ => (HookEventKind?)null,
                };

                if (kind is not null)
                {
                    var button = message switch
                    {
                        NativeMethods.WM_LBUTTONDOWN or NativeMethods.WM_LBUTTONUP => MouseButton.Left,
                        NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_RBUTTONUP => MouseButton.Right,
                        NativeMethods.WM_MBUTTONDOWN or NativeMethods.WM_MBUTTONUP => MouseButton.Middle,
                        _ => MouseButton.Left,
                    };
                    var injected = (info.flags & (NativeMethods.LLMHF_INJECTED | NativeMethods.LLMHF_LOWER_IL_INJECTED)) != 0;
                    var hookEvent = new HookMouseEvent(
                        kind.Value,
                        button,
                        info.pt.X,
                        info.pt.Y,
                        injected,
                        info.time,
                        Environment.TickCount64);

                    if (_handler(hookEvent))
                    {
                        return new IntPtr(1);
                    }
                }
            }
            catch (Exception ex)
            {
                // Never log or throw from inside the hook callback; pass the event through.
                var messageText = ex.GetType().Name;
                ThreadPool.QueueUserWorkItem(_ => Log.Error("Hook handler error; event passed through", new Exception(messageText)));
            }
        }

        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }
}
