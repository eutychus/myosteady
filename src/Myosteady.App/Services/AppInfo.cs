using System.Reflection;

namespace Myosteady.App.Services;

public static class AppInfo
{
    public const string ProductName = "Myosteady";
    public const string RepoUrl = "https://github.com/eutychus/myosteady";
    public const string SupportUrl = "https://github.com/eutychus/myosteady#support";
    public const string PrivacyUrl = "https://github.com/eutychus/myosteady/blob/main/PRIVACY.md";
    public const string IssuesUrl = "https://github.com/eutychus/myosteady/issues";
    public const string UpdateChannel = "stable";
    public const string ToggleHotkeyText = "Ctrl+Alt+P";
    public const string EmergencyHotkeyText = "Ctrl+Alt+Esc";

    public static bool IsStoreBuild
    {
        get
        {
#if STORE_BUILD
            return true;
#else
            return false;
#endif
        }
    }

    public static string VersionText
    {
        get
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            return version is null ? "0.1.0" : $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }
}
