using System.Windows;
using System.Windows.Controls;
using Myosteady.App.Services;
using Myosteady.Core.Calibration;
using Myosteady.Core.Filters;

namespace Myosteady.App.Views;

public partial class SettingsWindow : Window
{
    private const string DefaultCalibrationText =
        "Rest your hand on the mouse, then start the 5-second measurement. Myosteady estimates how much and how fast the pointer shakes and suggests a starting preset. Filtering and the click guard pause only while measuring.";

    private readonly AppController _controller;
    private bool _loaded;
    private bool _syncing;
    private int _calibrationPercent;
    private string? _calibrationMessage;
    private bool _calibrationHasSuggestion;
    private bool _showCalibrationResult;

    public SettingsWindow(AppController controller)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        InitializeComponent();
        _controller.Changed += OnControllerChanged;
        _controller.CalibrationProgress += OnCalibrationProgress;
        _controller.CalibrationCompleted += OnCalibrationCompleted;
        _controller.CalibrationCancelled += OnCalibrationCancelled;
        _controller.UpdateStatusChanged += OnUpdateStatusChanged;
        if (AppInfo.IsStoreBuild)
        {
            WindowsCard.Visibility = Visibility.Collapsed;
        }

        _loaded = true;
        Loaded += (_, _) =>
        {
            FitToWorkArea();
            if (ToggleButton.IsEnabled)
            {
                ToggleButton.Focus();
            }
        };
        RefreshFromController();
    }

    private void FitToWorkArea()
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var dpi = Myosteady.App.Windows.NativeMethods.GetDpiForWindow(handle);
        if (dpi < 48)
        {
            dpi = 96;
        }

        var scale = dpi / 96.0;
        var (left, top, areaWidth, areaHeight) = Myosteady.App.Windows.NativeMethods.GetWorkAreaDip(handle, scale);
        var maxWidth = Math.Max(MinWidth, areaWidth - 24);
        var maxHeight = Math.Max(MinHeight, areaHeight - 24);
        MaxWidth = maxWidth;
        MaxHeight = maxHeight;
        Width = Math.Min(Width, maxWidth);
        Height = Math.Min(Height, maxHeight);
        Left = left + Math.Max(0, (areaWidth - Width) / 2);
        Top = top + Math.Max(0, (areaHeight - Height) / 2);
    }

    protected override void OnClosed(EventArgs e)
    {
        _controller.Changed -= OnControllerChanged;
        _controller.CalibrationProgress -= OnCalibrationProgress;
        _controller.CalibrationCompleted -= OnCalibrationCompleted;
        _controller.CalibrationCancelled -= OnCalibrationCancelled;
        _controller.UpdateStatusChanged -= OnUpdateStatusChanged;
        base.OnClosed(e);
    }

    private void OnControllerChanged() => RefreshFromController();

    private void OnUpdateStatusChanged(string message)
    {
        RefreshFromController();
    }

    private void OnCalibrationProgress(int percent)
    {
        _calibrationPercent = percent;
        if (CalibrationProgress.Visibility == Visibility.Visible)
        {
            CalibrationProgress.Value = percent;
        }
    }

    private void OnCalibrationCompleted(CalibrationResult result)
    {
        _calibrationPercent = 100;
        _showCalibrationResult = true;
        _calibrationMessage = result.Message;
        _calibrationHasSuggestion = result.Status == CalibrationStatus.Ok && result.SuggestedStrength.HasValue;
        UpdateCalibrationUi();
    }

    private void OnCalibrationCancelled()
    {
        _calibrationPercent = 0;
        _showCalibrationResult = false;
        _calibrationMessage = null;
        _calibrationHasSuggestion = false;
        UpdateCalibrationUi();
    }

    private void RefreshFromController()
    {
        if (!_loaded)
        {
            return;
        }

        _syncing = true;
        try
        {
            var settings = _controller.Settings;
            var active = _controller.IsFilteringActive;
            var calibrating = _controller.IsCalibrating;

            StatusHeadline.Text = active
                ? "Filtering is on"
                : calibrating
                    ? "Measuring tremor — filtering is paused"
                    : "Filtering is paused";
            PauseReasonText.Text = _controller.PauseReason;
            ToggleButton.Content = settings.Enabled ? "Pause filtering" : "Start filtering";
            ToggleButton.IsEnabled = !calibrating;

            PresetCombo.SelectedIndex = (int)settings.Preset;
            AlgorithmCombo.SelectedIndex = settings.Algorithm switch
            {
                FilterAlgorithm.LowPass => 1,
                FilterAlgorithm.MovingAverage => 2,
                _ => 0,
            };
            AlgorithmHintText.Text = AlgorithmHint(settings.Algorithm);

            StrengthSlider.Value = settings.Strength;
            StrengthValueText.Text = settings.Strength.ToString();
            SpeedSlider.Value = settings.PointerSpeedPercent;
            SpeedValueText.Text = $"{settings.PointerSpeedPercent}%";
            DeadbandSlider.Value = settings.DeadbandPx;
            DeadbandValueText.Text = $"{settings.DeadbandPx:0.0} px";

            ClickGuardCheck.IsChecked = settings.ClickGuardEnabled;
            GuardLeftCheck.IsChecked = settings.GuardLeft;
            GuardRightCheck.IsChecked = settings.GuardRight;
            GuardMiddleCheck.IsChecked = settings.GuardMiddle;
            GuardLeftCheck.IsEnabled = settings.ClickGuardEnabled && !calibrating;
            GuardRightCheck.IsEnabled = settings.ClickGuardEnabled && !calibrating;
            GuardMiddleCheck.IsEnabled = settings.ClickGuardEnabled && !calibrating;
            HoldSlider.IsEnabled = settings.ClickGuardEnabled && !calibrating;
            HoldSlider.Value = settings.ClickHoldMs;
            HoldValueText.Text = $"{settings.ClickHoldMs} ms";

            TuningPanel.IsEnabled = !calibrating;
            GuardPanel.IsEnabled = !calibrating;
            ExclusionsTextBox.IsEnabled = !calibrating;

            var exclusions = string.Join(Environment.NewLine, settings.ExcludedApps);
            if (!ExclusionsTextBox.IsKeyboardFocused && ExclusionsTextBox.Text != exclusions)
            {
                ExclusionsTextBox.Text = exclusions;
            }

            var exclusionStatus = settings.ExcludedApps.Count == 0
                ? "No apps are skipped."
                : $"Skipping: {string.Join(", ", settings.ExcludedApps)}.";
            if (_controller.IsRemoteSession)
            {
                exclusionStatus += " Remote Desktop detected — filtering is paused while you are in a remote session.";
            }
            else if (_controller.IsExcludedApp && !string.IsNullOrEmpty(_controller.ForegroundProcess))
            {
                exclusionStatus += $" Currently paused for {_controller.ForegroundProcess}.";
            }

            ExclusionStatusText.Text = exclusionStatus;

            if (!AppInfo.IsStoreBuild)
            {
                StartWithWindowsCheck.IsChecked = settings.StartWithWindows;
                AutoUpdateCheck.IsChecked = settings.CheckForUpdates;
                UpdateStatusText.Text = _controller.UpdateStatus;
                UpdateButton.Content = _controller.UpdateReady
                    ? $"Restart to install v{_controller.UpdateVersion}"
                    : "Check for updates now";
            }

            AboutVersionText.Text = $"Myosteady v{AppInfo.VersionText} · Windows x64";
            HotkeyNoteText.Text = _controller.HotkeyRegistered
                ? $"Shortcuts: {AppInfo.ToggleHotkeyText} turns filtering on or off. {AppInfo.EmergencyHotkeyText} turns it off immediately. You can also use the tray icon."
                : $"Global shortcuts are unavailable because another app owns them. Use the tray icon to pause; {AppInfo.EmergencyHotkeyText} may still work if available.";
            UpdateCalibrationUi();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void UpdateCalibrationUi()
    {
        if (_controller.IsCalibrating)
        {
            CalibrationProgress.Visibility = Visibility.Visible;
            CalibrationProgress.Value = _calibrationPercent;
            CalibrationButton.Content = "Cancel measurement";
            CalibrationResultText.Text =
                "Hold your hand on the mouse and keep it still for 5 seconds. Filtering and the click guard are paused while measuring.";
            ApplyCalibrationButton.Visibility = Visibility.Collapsed;
            DismissCalibrationButton.Visibility = Visibility.Collapsed;
            return;
        }

        CalibrationProgress.Visibility = Visibility.Collapsed;
        CalibrationButton.Content = "Measure my tremor (5 s)";
        if (_showCalibrationResult && _calibrationMessage is not null)
        {
            CalibrationResultText.Text = _calibrationMessage;
            ApplyCalibrationButton.Visibility = _calibrationHasSuggestion ? Visibility.Visible : Visibility.Collapsed;
            DismissCalibrationButton.Visibility = Visibility.Visible;
        }
        else
        {
            CalibrationResultText.Text = DefaultCalibrationText;
            ApplyCalibrationButton.Visibility = Visibility.Collapsed;
            DismissCalibrationButton.Visibility = Visibility.Collapsed;
        }
    }

    private static string AlgorithmHint(FilterAlgorithm algorithm) => algorithm switch
    {
        FilterAlgorithm.LowPass =>
            "Gentle low-pass: fixed smoothing below the shake band. Very predictable, but heavier settings add noticeable drag.",
        FilterAlgorithm.MovingAverage =>
            "Classic moving average: a fixed time-window average. Its response varies by frequency and can feel laggy on fast moves.",
        _ =>
            "Speed-adaptive (One Euro): smooth when you are still, more responsive as you move. Recommended for most people.",
    };

    private static T? EnumTag<T>(object? selectedItem) where T : struct, Enum
    {
        if (selectedItem is ComboBoxItem { Tag: string tag } && Enum.TryParse<T>(tag, ignoreCase: false, out var value))
        {
            return value;
        }

        return null;
    }

    private void ToggleButton_Click(object sender, RoutedEventArgs e) => _controller.ToggleFiltering();

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var preset = EnumTag<TuningPreset>(PresetCombo.SelectedItem);
        if (preset is null || preset == TuningPreset.Custom)
        {
            // Custom is derived from algorithm + strength, not selected directly.
            RefreshFromController();
            return;
        }

        _controller.UpdateSettings(settings =>
        {
            settings.Algorithm = FilterAlgorithm.OneEuro;
            settings.Preset = preset.Value;
            settings.Strength = FilterPresetTable.StrengthFor(preset.Value);
        });
    }

    private void AlgorithmCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var algorithm = EnumTag<FilterAlgorithm>(AlgorithmCombo.SelectedItem);
        if (algorithm is not null)
        {
            _controller.UpdateSettings(settings => settings.Algorithm = algorithm.Value);
        }
    }

    private void StrengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var value = (int)Math.Round(e.NewValue);
        _controller.UpdateSettings(settings => settings.Strength = value);
    }

    private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var value = (int)Math.Round(e.NewValue);
        _controller.UpdateSettings(settings => settings.PointerSpeedPercent = value);
    }

    private void DeadbandSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var value = Math.Round(e.NewValue * 2.0) / 2.0;
        _controller.UpdateSettings(settings => settings.DeadbandPx = value);
    }

    private void HoldSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var value = (int)Math.Round(e.NewValue);
        _controller.UpdateSettings(settings => settings.ClickHoldMs = value);
    }

    private void StrengthMinus_Click(object sender, RoutedEventArgs e) => Step(StrengthSlider, -1);

    private void StrengthPlus_Click(object sender, RoutedEventArgs e) => Step(StrengthSlider, 1);

    private void SpeedMinus_Click(object sender, RoutedEventArgs e) => Step(SpeedSlider, -5);

    private void SpeedPlus_Click(object sender, RoutedEventArgs e) => Step(SpeedSlider, 5);

    private void DeadbandMinus_Click(object sender, RoutedEventArgs e) => Step(DeadbandSlider, -0.5);

    private void DeadbandPlus_Click(object sender, RoutedEventArgs e) => Step(DeadbandSlider, 0.5);

    private static void Step(Slider slider, double delta)
    {
        slider.Value = Math.Clamp(slider.Value + delta, slider.Minimum, slider.Maximum);
    }

    private void ClickGuard_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var enabled = ClickGuardCheck.IsChecked == true;
        _controller.UpdateSettings(settings => settings.ClickGuardEnabled = enabled);
    }

    private void GuardButtons_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var left = GuardLeftCheck.IsChecked == true;
        var right = GuardRightCheck.IsChecked == true;
        var middle = GuardMiddleCheck.IsChecked == true;
        _controller.UpdateSettings(settings =>
        {
            settings.GuardLeft = left;
            settings.GuardRight = right;
            settings.GuardMiddle = middle;
        });
    }

    private void ExclusionsTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var lines = ExclusionsTextBox.Text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToArray();
        _controller.UpdateSettings(settings => settings.ExcludedApps = [.. lines]);
    }

    private void ExclusionsTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        RefreshFromController();
    }

    private void StartWithWindows_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        _controller.SetStartWithWindows(StartWithWindowsCheck.IsChecked == true);
    }

    private void AutoUpdate_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loaded || _syncing)
        {
            return;
        }

        var enabled = AutoUpdateCheck.IsChecked == true;
        _controller.UpdateSettings(settings => settings.CheckForUpdates = enabled);
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_controller.UpdateReady)
        {
            _controller.ApplyUpdateAndRestart();
            return;
        }

        UpdateButton.IsEnabled = false;
        try
        {
            await _controller.CheckForUpdatesAsync(userInitiated: true);
        }
        finally
        {
            UpdateButton.IsEnabled = true;
            RefreshFromController();
        }
    }

    private void CalibrationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_controller.IsCalibrating)
        {
            _controller.CancelCalibration();
            return;
        }

        _showCalibrationResult = false;
        _calibrationMessage = null;
        _calibrationHasSuggestion = false;
        _calibrationPercent = 0;
        UpdateCalibrationUi();
        _controller.BeginCalibration();
    }

    private void ApplyCalibration_Click(object sender, RoutedEventArgs e)
    {
        var calibration = _controller.LastCalibration;
        if (calibration is not { Status: CalibrationStatus.Ok, SuggestedStrength: int suggestion })
        {
            return;
        }

        _controller.ApplyCalibrationSuggestion();
        _calibrationMessage = $"Applied strength {suggestion} with speed-adaptive One Euro smoothing. Fine-tune it above whenever you like.";
        _calibrationHasSuggestion = false;
        _showCalibrationResult = true;
        UpdateCalibrationUi();
    }

    private void DismissCalibration_Click(object sender, RoutedEventArgs e)
    {
        _showCalibrationResult = false;
        _calibrationMessage = null;
        _calibrationHasSuggestion = false;
        UpdateCalibrationUi();
    }

    private void Support_Click(object sender, RoutedEventArgs e) => _controller.OpenSupport();

    private void Repository_Click(object sender, RoutedEventArgs e) => _controller.OpenRepository();

    private void Privacy_Click(object sender, RoutedEventArgs e) => _controller.OpenPrivacy();

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _controller.ResetToDefaults();
        _showCalibrationResult = false;
        _calibrationMessage = null;
        _calibrationHasSuggestion = false;
        UpdateCalibrationUi();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Hide();
}
