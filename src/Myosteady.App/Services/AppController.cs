using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Myosteady.App.Views;
using Myosteady.App.Windows;
using Myosteady.Core;
using Myosteady.Core.Calibration;
using Myosteady.Core.Filters;
using Myosteady.Core.Settings;
using ThreadingTimer = System.Threading.Timer;

namespace Myosteady.App.Services;

/// <summary>
/// Owns application state and coordinates the hook thread, foreground sampler, hotkeys,
/// tray icon, settings window, calibration, and updater. UI-facing events are raised on
/// the WPF dispatcher thread.
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly SettingsStore _store = new();
    private readonly SendInputInjector _injector = new();
    private readonly InputPipeline _pipeline;
    private readonly object _pipelineLock = new();
    private readonly object _timerGate = new();
    private readonly Dictionary<MouseButton, ThreadingTimer> _gateTimers = new();
    private readonly MouseHookService _hook;
    private readonly HotkeyService _hotkeys = new();
    private readonly ForegroundAppSampler _foreground = new();
    private readonly TrayIconService _tray = new();
    private readonly UpdateService _updates;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _calibrationTimer;
    private readonly Stopwatch _calibrationClock = new();
    private readonly bool _startHidden;
    private AppSettings _settings;
    private SettingsWindow? _window;
    private ClickIndicatorWindow? _indicator;
    private TremorCalibrator? _calibrator;
    private string? _foregroundProcess;
    private bool _bypassed = false;
    private bool _remote;
    private bool _excluded;
    private volatile bool _calibrating;
    private bool _firstRun;
    private bool _exiting;
    private bool _disposed;
    private int _faultQueued;
    private string _updateStatus;

    public AppController(Dispatcher dispatcher, bool startHidden)
    {
        _dispatcher = dispatcher;
        _startHidden = startHidden;
        _firstRun = !_store.Exists;
        _settings = _store.Load();
        _updateStatus = AppInfo.IsStoreBuild
            ? "Updates are managed by the Microsoft Store."
            : "Updates are checked shortly after launch; you can also check now.";

        if (StartupService.IsSupported && _settings.StartWithWindows)
        {
            try
            {
                StartupService.SetEnabled(true);
            }
            catch (Exception ex)
            {
                Log.Error("Could not refresh startup registration", ex);
            }
        }

        _pipeline = new InputPipeline(_injector, NativeMethods.GetVirtualScreen)
        {
            CalibrationSampleSink = OnCalibrationSample,
        };
        _hook = new MouseHookService(HandleHookEvent);
        _hook.HookChanged += OnHookChanged;
        _updates = new UpdateService(OnUpdateStatusFromAnyThread);

        _saveTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(400),
        };
        _saveTimer.Tick += (_, _) => SaveNow();

        _calibrationTimer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(100),
        };
        _calibrationTimer.Tick += (_, _) => OnCalibrationTick();

        _tray.ToggleRequested += () => PostToUi(ToggleFiltering);
        _tray.CalibrateRequested += () => PostToUi(() =>
        {
            ShowSettings();
            if (!_calibrating)
            {
                BeginCalibration();
            }
        });
        _tray.SettingsRequested += () => PostToUi(ShowSettings);
        _tray.SupportRequested += () => PostToUi(OpenSupport);
        _tray.ExitRequested += () => PostToUi(RequestExit);

        _hotkeys.ToggleRequested += ToggleFiltering;
        _hotkeys.EmergencyOffRequested += EmergencyOff;
    }

    public event Action? Changed;

    public event Action<int>? CalibrationProgress;

    public event Action<CalibrationResult>? CalibrationCompleted;

    public event Action? CalibrationCancelled;

    public event Action<string>? UpdateStatusChanged;

    public AppSettings Settings => _settings.Clone();

    public bool FirstRun => _firstRun;

    public bool IsStoreBuild => AppInfo.IsStoreBuild;

    public bool IsCalibrating => _calibrating;

    public bool IsFilteringActive
    {
        get
        {
            lock (_pipelineLock)
            {
                return _pipeline.FilteringActive && _hook.IsInstalled;
            }
        }
    }

    public bool GateActive
    {
        get
        {
            lock (_pipelineLock)
            {
                return _pipeline.GateActive;
            }
        }
    }

    public bool HookInstalled => _hook.IsInstalled;

    public bool IsRemoteSession => _remote;

    public bool IsExcludedApp => _excluded;

    public string? ForegroundProcess => _foregroundProcess;

    public string PauseReason
    {
        get
        {
            lock (_pipelineLock)
            {
                if (!_hook.IsInstalled)
                {
                    return "The mouse hook is not running, so filtering is paused. Restart Myosteady or check the local log.";
                }

                if (_remote)
                {
                    return "Paused in a Remote Desktop session. Run Myosteady on the local PC instead.";
                }

                if (_excluded)
                {
                    return string.IsNullOrEmpty(_foregroundProcess)
                        ? "Paused because the foreground app is excluded."
                        : $"Paused for {_foregroundProcess} because it is in your skip list.";
                }

                if (_calibrating)
                {
                    return "Measuring your tremor. Filtering and the click guard are paused for a few seconds.";
                }

                if (_bypassed)
                {
                    return "Filtering is bypassed.";
                }

                if (!_pipeline.FilteringActive)
                {
                    return "Off. Turn it on when you want a steadier pointer and fewer accidental clicks.";
                }

                return "Pointer stabilization is active in normal desktop apps.";
            }
        }
    }

    public string UpdateStatus => _updateStatus;

    public bool UpdateReady => _updates.UpdateReady;

    public string? UpdateVersion => _updates.ReadyVersion;

    public bool HotkeyRegistered => _hotkeys.ToggleRegistered && _hotkeys.EmergencyRegistered;

    public CalibrationResult? LastCalibration { get; private set; }

    public void Initialize()
    {
        _indicator = new ClickIndicatorWindow();
        _window = new SettingsWindow(this);
        _window.Closing += OnSettingsClosing;
        _hotkeys.Register(_window);
        _foreground.Changed += OnForegroundChanged;
        _foreground.Start();
        try
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        }
        catch (Exception ex)
        {
            Log.Warn($"Display change notifications unavailable ({ex.GetType().Name})");
        }

        var hookStarted = _hook.Start();
        _pipeline.UpdateState(_settings, _settings.Enabled);
        _tray.Show();
        _tray.SetCalibrating(false);
        UpdateTrayCore();
        RaiseChangedOnUiThread();

        if (_firstRun || !_startHidden)
        {
            ShowSettings();
        }
        else if (_settings.Enabled)
        {
            _tray.ShowBalloon("Myosteady is running", "Myosteady is steadying your pointer. Use the tray icon to pause or open settings.");
        }

        if (!hookStarted)
        {
            _tray.ShowBalloon("Couldn't start filtering", "The Windows mouse hook did not install. Restart Myosteady; details are in the local log.");
        }

        Log.Info($"Started v{AppInfo.VersionText} (hook installed: {hookStarted}, store build: {AppInfo.IsStoreBuild}, first run: {_firstRun})");
        ScheduleAutoUpdateCheck();
    }

    public void ShowSettings()
    {
        PostToUi(() =>
        {
            if (_window is null || _disposed)
            {
                return;
            }

            _window.Show();
            if (_window.WindowState == WindowState.Minimized)
            {
                _window.WindowState = WindowState.Normal;
            }

            _window.Activate();
            RaiseChangedOnUiThread();
        });
    }

    public void ToggleFiltering()
    {
        if (_disposed || !_dispatcher.CheckAccess())
        {
            PostToUi(ToggleFiltering);
            return;
        }

        if (_calibrating)
        {
            return;
        }

        _settings.Enabled = !_settings.Enabled;
        ApplyState(saveImmediately: true);
    }

    public void EmergencyOff()
    {
        if (_disposed || !_dispatcher.CheckAccess())
        {
            PostToUi(EmergencyOff);
            return;
        }

        if (_calibrating)
        {
            CancelCalibrationInternal(notify: true);
        }

        if (_settings.Enabled)
        {
            _settings.Enabled = false;
            ApplyState(saveImmediately: true);
            _tray.ShowBalloon("Myosteady paused", "Filtering and the click guard are off. Press Ctrl+Alt+P to turn them back on.");
        }
        else
        {
            _tray.ShowBalloon("Myosteady is already off", "Filtering is off.");
        }
    }

    public void UpdateSettings(Action<AppSettings> mutate, bool persistImmediately = false)
    {
        if (_disposed)
        {
            return;
        }

        if (!_dispatcher.CheckAccess())
        {
            PostToUi(() => UpdateSettings(mutate, persistImmediately));
            return;
        }

        var candidate = _settings.Clone();
        mutate(candidate);
        _settings = SettingsValidator.Normalize(candidate);
        _excluded = AppExclusionMatcher.IsExcluded(_foregroundProcess, _settings.ExcludedApps);
        ApplyState(persistImmediately);
    }

    public void SetStartWithWindows(bool enabled)
    {
        if (!_dispatcher.CheckAccess())
        {
            PostToUi(() => SetStartWithWindows(enabled));
            return;
        }

        if (AppInfo.IsStoreBuild)
        {
            return;
        }

        try
        {
            StartupService.SetEnabled(enabled);
            UpdateSettings(settings => settings.StartWithWindows = enabled, persistImmediately: true);
        }
        catch (Exception ex)
        {
            Log.Error("Could not change Start with Windows", ex);
            _tray.ShowBalloon("Start with Windows not changed", "Windows did not allow the startup setting to be updated.");
            RaiseChanged();
        }
    }

    public void ResetToDefaults()
    {
        if (!_dispatcher.CheckAccess())
        {
            PostToUi(ResetToDefaults);
            return;
        }

        if (_calibrating)
        {
            CancelCalibrationInternal(notify: true);
        }

        if (StartupService.IsSupported && _settings.StartWithWindows)
        {
            try
            {
                StartupService.SetEnabled(false);
            }
            catch (Exception ex)
            {
                Log.Error("Could not clear startup registration during reset", ex);
            }
        }

        _settings = SettingsValidator.Normalize(new AppSettings());
        _excluded = AppExclusionMatcher.IsExcluded(_foregroundProcess, _settings.ExcludedApps);
        LastCalibration = null;
        ApplyState(saveImmediately: true);
    }

    public void BeginCalibration()
    {
        if (_disposed || _calibrating || !_dispatcher.CheckAccess())
        {
            if (!_dispatcher.CheckAccess())
            {
                PostToUi(BeginCalibration);
            }

            return;
        }

        LastCalibration = null;
        _calibrator = new TremorCalibrator();
        _calibrating = true;
        _calibrationClock.Restart();
        lock (_pipelineLock)
        {
            _pipeline.UpdateState(_settings, _settings.Enabled, _bypassed, _remote, _excluded, calibrating: true);
        }

        CancelGateTimers();
        _indicator?.HideNow();
        _tray.SetCalibrating(true);
        _calibrationTimer.Start();
        CalibrationProgress?.Invoke(0);
        UpdateTrayCore();
        RaiseChanged();
    }

    public void CancelCalibration()
    {
        if (!_dispatcher.CheckAccess())
        {
            PostToUi(CancelCalibration);
            return;
        }

        CancelCalibrationInternal(notify: true);
    }

    public void ApplyCalibrationSuggestion()
    {
        if (LastCalibration is not { Status: CalibrationStatus.Ok, SuggestedStrength: int strength })
        {
            return;
        }

        UpdateSettings(settings =>
        {
            settings.Algorithm = FilterAlgorithm.OneEuro;
            settings.Strength = strength;
            settings.Preset = FilterPresetTable.Match(FilterAlgorithm.OneEuro, strength);
        }, persistImmediately: true);
    }

    public async Task CheckForUpdatesAsync(bool userInitiated)
    {
        if (AppInfo.IsStoreBuild)
        {
            return;
        }

        await _updates.CheckAndDownloadAsync(userInitiated).ConfigureAwait(true);
        RaiseChanged();
    }

    public void ApplyUpdateAndRestart()
    {
        if (!_dispatcher.CheckAccess())
        {
            PostToUi(ApplyUpdateAndRestart);
            return;
        }

        if (_calibrating)
        {
            CancelCalibrationInternal(notify: true);
        }

        if (_settings.Enabled)
        {
            // Keep the pipeline, saved settings, and UI consistent even if the update fails to start.
            _settings.Enabled = false;
            ApplyState(saveImmediately: true);
        }

        _updates.ApplyAndRestart();
    }

    public void OpenSupport() => OpenUrl(AppInfo.SupportUrl);

    public void OpenRepository() => OpenUrl(AppInfo.RepoUrl);

    public void OpenPrivacy() => OpenUrl(AppInfo.PrivacyUrl);

    public void OpenIssues() => OpenUrl(AppInfo.IssuesUrl);

    public void RequestExit()
    {
        if (!_dispatcher.CheckAccess())
        {
            PostToUi(RequestExit);
            return;
        }

        if (_exiting)
        {
            return;
        }

        _exiting = true;
        Log.Info("Exit requested");
        Dispose();
        System.Windows.Application.Current?.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _saveTimer.Stop();
        _calibrationTimer.Stop();
        try
        {
            _store.Save(_settings);
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings during shutdown", ex);
        }

        _disposed = true;
        try
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not unsubscribe display change notifications ({ex.GetType().Name})");
        }

        _hook.HookChanged -= OnHookChanged;
        _foreground.Changed -= OnForegroundChanged;
        _hotkeys.Dispose();
        _foreground.Dispose();
        _hook.Dispose();
        CancelGateTimers();
        try
        {
            _indicator?.Close();
            _window?.Hide();
        }
        catch (Exception ex)
        {
            Log.Error("Could not close windows during shutdown", ex);
        }

        _tray.Dispose();
        Log.Info("Stopped");
    }

    private void ApplyState(bool saveImmediately)
    {
        lock (_pipelineLock)
        {
            _pipeline.UpdateState(_settings, _settings.Enabled, _bypassed, _remote, _excluded, _calibrating);
        }

        AfterPipelineStateChanged();
        if (saveImmediately)
        {
            SaveNow();
        }
        else
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }
    }

    private void AfterPipelineStateChanged()
    {
        bool gateActive;
        lock (_pipelineLock)
        {
            gateActive = _pipeline.GateActive;
        }

        if (!gateActive)
        {
            CancelGateTimers();
            _indicator?.HideNow();
        }

        PostToUi(() =>
        {
            UpdateTrayCore();
            RaiseChangedOnUiThread();
        });
    }

    private void SaveNow()
    {
        _saveTimer.Stop();
        try
        {
            _store.Save(_settings);
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings", ex);
        }
    }

    private void UpdateTrayCore()
    {
        if (_disposed)
        {
            return;
        }

        var active = IsFilteringActive;
        string shortStatus;
        if (active)
        {
            shortStatus = "Filtering on";
        }
        else if (!_hook.IsInstalled)
        {
            shortStatus = "hook unavailable";
        }
        else if (_remote)
        {
            shortStatus = "Remote Desktop";
        }
        else if (_excluded)
        {
            shortStatus = "excluded app";
        }
        else if (_calibrating)
        {
            shortStatus = "measuring";
        }
        else if (!_settings.Enabled)
        {
            shortStatus = "off";
        }
        else
        {
            shortStatus = "paused";
        }

        _tray.UpdateState(active, shortStatus);
    }

    private void RaiseChanged()
    {
        PostToUi(RaiseChangedOnUiThread);
    }

    private void RaiseChangedOnUiThread()
    {
        if (!_disposed)
        {
            Changed?.Invoke();
        }
    }

    private void PostToUi(Action action)
    {
        if (_disposed && !_exiting)
        {
            return;
        }

        try
        {
            if (_dispatcher.CheckAccess())
            {
                action();
            }
            else if (!_dispatcher.HasShutdownStarted && !_dispatcher.HasShutdownFinished)
            {
                _dispatcher.BeginInvoke(action);
            }
        }
        catch (TaskCanceledException)
        {
            // Dispatcher is shutting down.
        }
        catch (InvalidOperationException)
        {
            // Dispatcher is shutting down.
        }
    }

    private void OnSettingsClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_exiting)
        {
            e.Cancel = true;
            _window?.Hide();
        }
    }

    private void OnForegroundChanged(string? processName, bool remote) =>
        PostToUi(() => ApplyForegroundChange(processName, remote));

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        PostToUi(HandleDisplaySettingsChanged);

    private void HandleDisplaySettingsChanged()
    {
        if (_disposed)
        {
            return;
        }

        lock (_pipelineLock)
        {
            _pipeline.RequestResync();
        }

        Log.Info("Display settings changed; cursor filtering will resync on the next movement");
        RaiseChangedOnUiThread();
    }

    private void OnHookChanged()
    {
        if (_disposed)
        {
            return;
        }

        // Runs on the hook thread; never block on UI work.
        lock (_pipelineLock)
        {
            _pipeline.RequestResync();
        }

        AfterPipelineStateChanged();
    }

    private void ApplyForegroundChange(string? processName, bool remote)
    {
        if (_disposed)
        {
            return;
        }

        var excluded = AppExclusionMatcher.IsExcluded(processName, _settings.ExcludedApps);
        var changed = !string.Equals(processName, _foregroundProcess, StringComparison.OrdinalIgnoreCase)
            || remote != _remote
            || excluded != _excluded;
        _foregroundProcess = processName;
        _remote = remote;
        _excluded = excluded;
        if (!changed)
        {
            return;
        }

        lock (_pipelineLock)
        {
            _pipeline.UpdateState(_settings, _settings.Enabled, _bypassed, _remote, _excluded, _calibrating);
        }

        AfterPipelineStateChanged();
    }

    private void OnCalibrationSample(MotionSample sample)
    {
        // Called from the hook thread while it holds the pipeline lock.
        _calibrator?.Add(sample);
    }

    private void OnCalibrationTick()
    {
        if (!_calibrating)
        {
            _calibrationTimer.Stop();
            return;
        }

        var progress = Math.Clamp((int)Math.Round(_calibrationClock.Elapsed.TotalSeconds / TremorCalibrator.DurationSeconds * 100.0), 0, 100);
        CalibrationProgress?.Invoke(progress);
        if (_calibrationClock.Elapsed.TotalSeconds >= TremorCalibrator.DurationSeconds)
        {
            FinishCalibration();
        }
    }

    private void FinishCalibration()
    {
        if (!_calibrating)
        {
            return;
        }

        _calibrationTimer.Stop();
        _calibrationClock.Stop();
        CalibrationResult result;
        lock (_pipelineLock)
        {
            _calibrating = false;
            _pipeline.UpdateState(_settings, _settings.Enabled, _bypassed, _remote, _excluded, calibrating: false);
            result = _calibrator?.Analyze() ?? new CalibrationResult(
                CalibrationStatus.InsufficientData, null, null, null, null, "Not enough motion was recorded. Rest and try again.");
            _calibrator = null;
        }

        LastCalibration = result;
        _tray.SetCalibrating(false);
        CalibrationProgress?.Invoke(100);
        AfterPipelineStateChanged();
        CalibrationCompleted?.Invoke(result);
    }

    private void CancelCalibrationInternal(bool notify)
    {
        if (!_calibrating)
        {
            return;
        }

        _calibrationTimer.Stop();
        _calibrationClock.Stop();
        lock (_pipelineLock)
        {
            _calibrating = false;
            _pipeline.UpdateState(_settings, _settings.Enabled, _bypassed, _remote, _excluded, calibrating: false);
            _calibrator = null;
        }

        _tray.SetCalibrating(false);
        AfterPipelineStateChanged();
        if (notify)
        {
            CalibrationCancelled?.Invoke();
        }
    }

    private bool HandleHookEvent(HookMouseEvent hookEvent)
    {
        switch (hookEvent.Kind)
        {
            case HookEventKind.Move:
            {
                MoveDecision decision;
                lock (_pipelineLock)
                {
                    decision = _pipeline.ProcessMove(hookEvent.X, hookEvent.Y, hookEvent.Injected, hookEvent.EventTimeMs, hookEvent.NowMs);
                }

                if (decision.InjectionFailed)
                {
                    QueueFault("A cursor movement couldn't be sent, so filtering was paused to keep your mouse responsive.");
                }

                return decision.Suppress;
            }

            case HookEventKind.ButtonDown:
            {
                if (hookEvent.Injected)
                {
                    return false;
                }

                ButtonDecision decision;
                lock (_pipelineLock)
                {
                    decision = _pipeline.ProcessButtonDown(hookEvent.Button, hookEvent.NowMs);
                }

                if (decision.Action != ClickGateAction.Suppress)
                {
                    return false;
                }

                // Only a fresh Idle→Pending transition schedules a timer. A repeated down while
                // Pending/Held is suppressed without restarting or duplicating the hold timer.
                if (decision.StartedPending)
                {
                    ScheduleGateTick(hookEvent.Button);
                    _indicator?.ShowPending();
                }

                return true;
            }

            case HookEventKind.ButtonUp:
            {
                if (hookEvent.Injected)
                {
                    return false;
                }

                ClickGateAction action;
                var wasHeld = false;
                lock (_pipelineLock)
                {
                    wasHeld = _pipeline.Gate.GetState(hookEvent.Button) == ClickGateState.Held;
                    action = _pipeline.ProcessButtonUp(hookEvent.Button, hookEvent.NowMs);
                }

                CancelGateTimer(hookEvent.Button);
                if (wasHeld)
                {
                    _indicator?.ShowCommitted();
                }
                else
                {
                    _indicator?.HideNow();
                }

                return action == ClickGateAction.Suppress;
            }

            default:
                return false;
        }
    }

    private void ScheduleGateTick(MouseButton button, int? delayMs = null)
    {
        var due = Math.Max(1, delayMs ?? (_settings.ClickHoldMs + 2));
        var timer = new ThreadingTimer(OnGateTick, button, Timeout.Infinite, Timeout.Infinite);
        if (_disposed)
        {
            timer.Dispose();
            return;
        }

        lock (_timerGate)
        {
            if (_gateTimers.Remove(button, out var old))
            {
                old.Dispose();
            }

            _gateTimers[button] = timer;
            try
            {
                timer.Change(due, Timeout.Infinite);
            }
            catch (ObjectDisposedException)
            {
                _gateTimers.Remove(button);
                timer.Dispose();
            }
        }
    }

    private void CancelGateTimer(MouseButton button)
    {
        lock (_timerGate)
        {
            if (_gateTimers.Remove(button, out var timer))
            {
                timer.Dispose();
            }
        }
    }

    private void CancelGateTimers()
    {
        lock (_timerGate)
        {
            foreach (var timer in _gateTimers.Values)
            {
                timer.Dispose();
            }

            _gateTimers.Clear();
        }
    }

    private void OnGateTick(object? state)
    {
        if (_disposed || state is not MouseButton button)
        {
            return;
        }

        CancelGateTimer(button);
        PipelineTickResult result;
        bool stillPending;
        lock (_pipelineLock)
        {
            if (!_pipeline.GateActive || _pipeline.Gate.GetState(button) != ClickGateState.Pending)
            {
                return;
            }

            result = _pipeline.ProcessButtonTick(button, Environment.TickCount64);
            stillPending = _pipeline.Gate.GetState(button) == ClickGateState.Pending;
        }

        if (result.InjectionFailed)
        {
            QueueFault("A click couldn't be sent, so filtering was paused to keep your mouse responsive.");
            _indicator?.HideNow();
        }
        else if (result.Action == ClickGateAction.InjectDown)
        {
            _indicator?.ShowCommitted();
        }
        else if (stillPending)
        {
            // Timer woke a little early; finish the hold shortly.
            ScheduleGateTick(button, delayMs: 5);
        }
        else
        {
            _indicator?.HideNow();
        }
    }

    private void QueueFault(string message)
    {
        if (Interlocked.Exchange(ref _faultQueued, 1) != 0)
        {
            return;
        }

        ThreadPool.QueueUserWorkItem(_ =>
        {
            Log.Error(message);
            PostToUi(() =>
            {
                Interlocked.Exchange(ref _faultQueued, 0);
                if (_disposed)
                {
                    return;
                }

                CancelCalibrationInternal(notify: true);
                CancelGateTimers();
                _indicator?.HideNow();
                if (_settings.Enabled)
                {
                    _settings.Enabled = false;
                    ApplyState(saveImmediately: true);
                    _tray.ShowBalloon("Myosteady paused", message);
                }
            });
        });
    }

    private void OnUpdateStatusFromAnyThread(string message)
    {
        PostToUi(() =>
        {
            _updateStatus = message;
            UpdateStatusChanged?.Invoke(message);
            RaiseChangedOnUiThread();
        });
    }

    private void ScheduleAutoUpdateCheck()
    {
        if (AppInfo.IsStoreBuild || !_settings.CheckForUpdates)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
                if (!_disposed && _settings.CheckForUpdates)
                {
                    await CheckForUpdatesAsync(userInitiated: false).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Automatic update check failed", ex);
            }
        });
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("Could not open link", ex);
            _tray.ShowBalloon("Couldn't open the link", "Open github.com/eutychus/myosteady in your browser.");
        }
    }
}
