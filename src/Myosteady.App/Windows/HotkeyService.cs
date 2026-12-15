using System.Windows;
using System.Windows.Interop;
using Myosteady.App.Services;

namespace Myosteady.App.Windows;

/// <summary>Global Ctrl+Alt+P (toggle) and Ctrl+Alt+Esc (emergency off) hotkeys.</summary>
public sealed class HotkeyService : IDisposable
{
    private const int ToggleId = 1;
    private const int EmergencyId = 2;

    private HwndSource? _source;
    private IntPtr _hwnd;
    private bool _toggleRegistered;
    private bool _emergencyRegistered;

    public event Action? ToggleRequested;

    public event Action? EmergencyOffRequested;

    public bool ToggleRegistered => _toggleRegistered;

    public bool EmergencyRegistered => _emergencyRegistered;

    public void Register(Window window)
    {
        var helper = new WindowInteropHelper(window);
        _hwnd = helper.EnsureHandle();
        _source = HwndSource.FromHwnd(_hwnd);
        _source?.AddHook(WndProc);

        _toggleRegistered = NativeMethods.RegisterHotKey(
            _hwnd, ToggleId, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_P);
        _emergencyRegistered = NativeMethods.RegisterHotKey(
            _hwnd, EmergencyId, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_ESCAPE);

        if (!_toggleRegistered)
        {
            Log.Warn("Ctrl+Alt+P hotkey could not be registered; another app may own it");
        }

        if (!_emergencyRegistered)
        {
            Log.Warn("Ctrl+Alt+Esc hotkey could not be registered; another app may own it");
        }

        if (_toggleRegistered && _emergencyRegistered)
        {
            Log.Info("Global hotkeys registered");
        }
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            if (_toggleRegistered)
            {
                NativeMethods.UnregisterHotKey(_hwnd, ToggleId);
            }

            if (_emergencyRegistered)
            {
                NativeMethods.UnregisterHotKey(_hwnd, EmergencyId);
            }
        }

        _source?.RemoveHook(WndProc);
        _source = null;
        _hwnd = IntPtr.Zero;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            switch (wParam.ToInt32())
            {
                case ToggleId:
                    handled = true;
                    ToggleRequested?.Invoke();
                    break;
                case EmergencyId:
                    handled = true;
                    EmergencyOffRequested?.Invoke();
                    break;
            }
        }

        return IntPtr.Zero;
    }
}
