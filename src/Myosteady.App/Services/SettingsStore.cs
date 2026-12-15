using System.IO;
using System.Text;
using Myosteady.Core.Settings;

namespace Myosteady.App.Services;

public sealed class SettingsStore
{
    private readonly string _path;

    public SettingsStore(string? path = null)
    {
        _path = path ?? AppPaths.SettingsPath;
    }

    public bool Exists => File.Exists(_path);

    public AppSettings Load()
    {
        if (!File.Exists(_path))
        {
            return SettingsValidator.Normalize(new AppSettings());
        }

        try
        {
            var json = File.ReadAllText(_path, Encoding.UTF8);
            var parsed = AppSettingsJson.Deserialize(json);
            if (parsed is null)
            {
                BackupCorrupt();
                return SettingsValidator.Normalize(new AppSettings());
            }

            return SettingsValidator.Normalize(parsed);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Log.Error("Could not read settings; using defaults", ex);
            BackupCorrupt();
            return SettingsValidator.Normalize(new AppSettings());
        }
    }

    public void Save(AppSettings settings)
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = AppSettingsJson.Serialize(SettingsValidator.Normalize(settings));
        var temp = _path + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temp, _path, overwrite: true);
    }

    private void BackupCorrupt()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var backup = _path + $".corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}";
            File.Move(_path, backup, overwrite: true);
            Log.Warn("Invalid settings file was backed up and defaults restored");
        }
        catch (Exception ex)
        {
            Log.Error("Could not back up invalid settings file", ex);
        }
    }
}
