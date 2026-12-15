using System.IO;

namespace Myosteady.App.Services;

/// <summary>
/// Local data locations. Roaming AppData is deliberate: Velopack owns %LOCALAPPDATA%\Myosteady
/// for its install directory (pack ID Myosteady), so settings and logs must not live there.
/// </summary>
public static class AppPaths
{
    public static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        AppInfo.ProductName);

    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");

    public static string LogDirectory => Path.Combine(DataDirectory, "logs");

    public static string LogPath => Path.Combine(LogDirectory, "app.log");
}
