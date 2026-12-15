using System.Drawing;
using System.Windows.Forms;

namespace Myosteady.App.Services;

/// <summary>Tray icon and context menu. All state is also expressed as text, never color alone.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _toggleItem;
    private readonly ToolStripMenuItem _calibrateItem;
    private readonly Icon _activeIcon;
    private readonly Icon _offIcon;
    private bool _disposed;

    public TrayIconService()
    {
        _activeIcon = LoadIcon("pack://application:,,,/Resources/app.ico");
        _offIcon = LoadIcon("pack://application:,,,/Resources/app-off.ico");

        _menu = new ContextMenuStrip { ShowImageMargin = false };
        _toggleItem = new ToolStripMenuItem("Start filtering (Ctrl+Alt+P)");
        _calibrateItem = new ToolStripMenuItem("Measure my tremor…");
        var settingsItem = new ToolStripMenuItem("Open settings");
        var supportItem = new ToolStripMenuItem("Support Myosteady (optional)");
        var exitItem = new ToolStripMenuItem("Exit Myosteady");

        _toggleItem.Click += (_, _) => ToggleRequested?.Invoke();
        _calibrateItem.Click += (_, _) => CalibrateRequested?.Invoke();
        settingsItem.Click += (_, _) => SettingsRequested?.Invoke();
        supportItem.Click += (_, _) => SupportRequested?.Invoke();
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        _menu.Items.AddRange(
        [
            _toggleItem,
            _calibrateItem,
            settingsItem,
            new ToolStripSeparator(),
            supportItem,
            exitItem,
        ]);

        _notifyIcon = new NotifyIcon
        {
            Icon = _offIcon,
            Text = "Myosteady — off",
            ContextMenuStrip = _menu,
            Visible = false,
        };
        _notifyIcon.DoubleClick += (_, _) => SettingsRequested?.Invoke();
    }

    public event Action? ToggleRequested;

    public event Action? CalibrateRequested;

    public event Action? SettingsRequested;

    public event Action? SupportRequested;

    public event Action? ExitRequested;

    public void Show()
    {
        if (!_disposed)
        {
            _notifyIcon.Visible = true;
        }
    }

    public void UpdateState(bool filteringActive, string shortStatus)
    {
        if (_disposed)
        {
            return;
        }

        _notifyIcon.Icon = filteringActive ? _activeIcon : _offIcon;
        _toggleItem.Text = filteringActive ? "Pause filtering (Ctrl+Alt+P)" : "Start filtering (Ctrl+Alt+P)";
        var tooltip = $"Myosteady — {shortStatus}";
        _notifyIcon.Text = tooltip.Length <= 63 ? tooltip : tooltip[..63];
    }

    public void SetCalibrating(bool calibrating)
    {
        if (!_disposed)
        {
            _calibrateItem.Text = calibrating ? "Measuring tremor…" : "Measure my tremor…";
        }
    }

    public void ShowBalloon(string title, string text)
    {
        if (_disposed)
        {
            return;
        }

        _notifyIcon.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _activeIcon.Dispose();
        _offIcon.Dispose();
    }

    private static Icon LoadIcon(string uri)
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri(uri, UriKind.Absolute))
            ?? throw new InvalidOperationException($"Missing icon resource: {uri}");
        return new Icon(resource.Stream);
    }
}
