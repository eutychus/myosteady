using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Myosteady.App.Services;
using Myosteady.App.Windows;

namespace Myosteady.App.Views;

/// <summary>
/// Non-activating, click-through ring shown near the cursor while a gated click is pending
/// (amber ring with an ellipsis) and briefly when the button-down is committed (green ring with
/// a check mark). It is purely a visual aid; failure to show it never affects clicking.
/// </summary>
public partial class ClickIndicatorWindow : Window
{
    private static readonly SolidColorBrush PendingBrush = new(System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush CommittedBrush = new(System.Windows.Media.Color.FromRgb(0x34, 0xD3, 0x99));
    private readonly DispatcherTimer _hideTimer;
    private bool _canShow;

    public ClickIndicatorWindow()
    {
        InitializeComponent();
        PendingBrush.Freeze();
        CommittedBrush.Freeze();
        _hideTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(350),
        };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            Hide();
        };
        SourceInitialized += OnSourceInitialized;

        // SourceInitialized only fires once the Win32 handle exists. Create it now (on the UI
        // thread) so the extended styles are applied before the first click needs the overlay.
        try
        {
            _ = new WindowInteropHelper(this).EnsureHandle();
        }
        catch (Exception ex)
        {
            Log.Error("Could not create the click indicator window", ex);
            _canShow = false;
        }
    }

    public void ShowPending() => SafePost(() => ShowState(pending: true, autoHide: false));

    public void ShowCommitted() => SafePost(() => ShowState(pending: false, autoHide: true));

    public void HideNow() => SafePost(() =>
    {
        _hideTimer.Stop();
        if (IsVisible)
        {
            Hide();
        }
    });

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            var existing = NativeMethods.GetWindowLongPtrW(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
            var updated = existing | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            NativeMethods.SetWindowLongPtrW(handle, NativeMethods.GWL_EXSTYLE, new IntPtr(updated));
            _canShow = true;
            Log.Info("Click indicator ready");
        }
        catch (Exception ex)
        {
            Log.Error("Could not configure the click indicator window", ex);
            _canShow = false;
        }
    }

    private void SafePost(Action action)
    {
        try
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                return;
            }

            Dispatcher.BeginInvoke(action);
        }
        catch (Exception ex) when (ex is TaskCanceledException or InvalidOperationException)
        {
            // Dispatcher is shutting down; the indicator is optional.
        }
    }

    private void ShowState(bool pending, bool autoHide)
    {
        if (!_canShow)
        {
            return;
        }

        try
        {
            _hideTimer.Stop();
            Ring.Stroke = pending ? PendingBrush : CommittedBrush;
            Glyph.Text = pending ? "…" : "✓";
            if (!IsVisible)
            {
                Show();
            }

            var handle = new WindowInteropHelper(this).Handle;
            if (!NativeMethods.GetCursorPos(out var cursor))
            {
                return;
            }

            var scale = NativeMethods.GetDpiForWindow(handle) / 96.0;
            var pixels = Math.Max(24, (int)Math.Round(48 * scale));
            NativeMethods.SetWindowPos(
                handle,
                NativeMethods.HWND_TOPMOST,
                cursor.X + (int)Math.Round(18 * scale),
                cursor.Y + (int)Math.Round(18 * scale),
                pixels,
                pixels,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

            if (autoHide)
            {
                _hideTimer.Start();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Click indicator could not be shown (clicking is unaffected)", ex);
        }
    }
}
