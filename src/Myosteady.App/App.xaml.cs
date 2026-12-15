using System.Windows;
using System.Windows.Threading;
using Myosteady.App.Services;

namespace Myosteady.App;

public partial class App : System.Windows.Application
{
    private const string MutexName = @"Local\Myosteady.SingleInstance";
    private const string ShowEventName = @"Local\Myosteady.ShowSettings";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private AppController? _controller;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("Unhandled application exception", args.ExceptionObject as Exception);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var startHidden = e.Args.Any(arg => string.Equals(arg, "--tray", StringComparison.OrdinalIgnoreCase));
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            try
            {
                using var existing = EventWaitHandle.OpenExisting(ShowEventName);
                existing.Set();
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                // The first instance is still starting; its window will appear on its own.
            }

            Shutdown();
            return;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var listener = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    if (!_showEvent.WaitOne())
                    {
                        break;
                    }

                    Dispatcher.BeginInvoke(() => _controller?.ShowSettings());
                }
                catch (Exception ex) when (ex is ObjectDisposedException or TaskCanceledException or InvalidOperationException)
                {
                    break;
                }
            }
        })
        {
            IsBackground = true,
            Name = "Myosteady.SingleInstance",
        };
        listener.Start();

        try
        {
            _controller = new AppController(Dispatcher, startHidden);
            _controller.Initialize();
        }
        catch (Exception ex)
        {
            Log.Error("Startup failed", ex);
            System.Windows.MessageBox.Show(
                $"Myosteady couldn't start.{Environment.NewLine}{Environment.NewLine}Details were written to:{Environment.NewLine}{AppPaths.LogPath}",
                AppInfo.ProductName,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _controller?.Dispose();
            _controller = null;
        }
        finally
        {
            if (_ownsMutex)
            {
                try
                {
                    _mutex?.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                    // Mutex was already released.
                }
            }

            _mutex?.Dispose();
            _showEvent?.Dispose();
        }

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled UI exception", e.Exception);
        e.Handled = true;
        System.Windows.MessageBox.Show(
            $"Myosteady hit an unexpected error and kept running.{Environment.NewLine}{Environment.NewLine}Details were written to:{Environment.NewLine}{AppPaths.LogPath}",
            AppInfo.ProductName,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }
}
