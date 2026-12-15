using System.Diagnostics;
using Myosteady.App.Services;
using Timer = System.Threading.Timer;

namespace Myosteady.App.Windows;

/// <summary>
/// Polls the foreground process name and Remote Desktop state off the hook thread.
/// The event fires only when the value changes (or on the first poll).
/// </summary>
public sealed class ForegroundAppSampler : IDisposable
{
    private readonly Timer _timer;
    private bool _first = true;
    private string? _lastProcess;
    private bool _lastRemote;
    private bool _disposed;
    private int _polling;

    public ForegroundAppSampler()
    {
        _timer = new Timer(Poll, null, Timeout.InfiniteTimeSpan, TimeSpan.FromMilliseconds(250));
    }

    public event Action<string?, bool>? Changed;

    public void Start() => _timer.Change(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(250));

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }

    private void Poll(object? state)
    {
        if (_disposed || Interlocked.Exchange(ref _polling, 1) != 0)
        {
            return;
        }

        try
        {
            var remote = NativeMethods.IsRemoteSession();
            string? processName = null;
            var window = NativeMethods.GetForegroundWindow();
            if (window != IntPtr.Zero)
            {
                _ = NativeMethods.GetWindowThreadProcessId(window, out var pid);
                if (pid != 0)
                {
                    try
                    {
                        using var process = Process.GetProcessById((int)pid);
                        processName = process.ProcessName;
                    }
                    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        // Elevated or exiting processes may not be queryable; treat as not excluded.
                    }
                }
            }

            if (_first || !string.Equals(processName, _lastProcess, StringComparison.OrdinalIgnoreCase) || remote != _lastRemote)
            {
                _first = false;
                _lastProcess = processName;
                _lastRemote = remote;
                Changed?.Invoke(processName, remote);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Foreground app sampling failed", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }
}
