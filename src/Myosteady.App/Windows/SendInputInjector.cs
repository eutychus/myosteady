using System.Runtime.InteropServices;
using Myosteady.Core;

namespace Myosteady.App.Windows;

/// <summary>Win32 SendInput implementation of the platform injection boundary.</summary>
public sealed class SendInputInjector : IInputInjector
{
    private static readonly int InputSize = Marshal.SizeOf<NativeMethods.INPUT>();

    public bool MoveAbsolute(int x, int y)
    {
        var screen = NativeMethods.GetVirtualScreen();
        if (!screen.IsValid)
        {
            return false;
        }

        var (nx, ny) = InputMath.NormalizeAbsolute(x, y, screen);
        return Send(nx, ny, NativeMethods.MOUSEEVENTF_MOVE | NativeMethods.MOUSEEVENTF_ABSOLUTE | NativeMethods.MOUSEEVENTF_VIRTUALDESK);
    }

    public bool ButtonDown(MouseButton button)
    {
        var flag = button switch
        {
            MouseButton.Left => NativeMethods.MOUSEEVENTF_LEFTDOWN,
            MouseButton.Right => NativeMethods.MOUSEEVENTF_RIGHTDOWN,
            MouseButton.Middle => NativeMethods.MOUSEEVENTF_MIDDLEDOWN,
            _ => 0u,
        };
        return flag != 0 && Send(0, 0, flag);
    }

    private static bool Send(int dx, int dy, uint flags)
    {
        var input = new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_MOUSE,
            mi = new NativeMethods.MOUSEINPUT
            {
                dx = dx,
                dy = dy,
                mouseData = 0,
                dwFlags = flags,
                time = 0,
                dwExtraInfo = IntPtr.Zero,
            },
        };
        return NativeMethods.SendInput(1, [input], InputSize) == 1;
    }
}
