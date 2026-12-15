using Myosteady.Core.Filters;
using Myosteady.Core.Settings;

namespace Myosteady.Core.Tests;

public class SettingsTests
{
    [Fact]
    public void Defaults_MatchSpec()
    {
        var settings = new AppSettings();

        Assert.False(settings.Enabled);
        Assert.Equal(TuningPreset.Balanced, settings.Preset);
        Assert.Equal(FilterAlgorithm.OneEuro, settings.Algorithm);
        Assert.Equal(5, settings.Strength);
        Assert.Equal(100, settings.PointerSpeedPercent);
        Assert.Equal(1.0, settings.DeadbandPx);
        Assert.True(settings.ClickGuardEnabled);
        Assert.True(settings.GuardLeft);
        Assert.False(settings.GuardRight);
        Assert.False(settings.GuardMiddle);
        Assert.Equal(150, settings.ClickHoldMs);
        Assert.Empty(settings.ExcludedApps);
        Assert.False(settings.StartWithWindows);
        Assert.True(settings.CheckForUpdates);
    }

    [Fact]
    public void RoundTrip_PreservesAllProperties()
    {
        var settings = new AppSettings
        {
            Enabled = true,
            Preset = TuningPreset.Custom,
            Algorithm = FilterAlgorithm.MovingAverage,
            Strength = 8,
            PointerSpeedPercent = 75,
            DeadbandPx = 2.5,
            ClickGuardEnabled = true,
            GuardLeft = false,
            GuardRight = true,
            GuardMiddle = true,
            ClickHoldMs = 220,
            ExcludedApps = ["game", "drawing-app"],
            StartWithWindows = true,
            CheckForUpdates = false,
        };

        var json = AppSettingsJson.Serialize(settings);
        var loaded = AppSettingsJson.Deserialize(json);

        Assert.NotNull(loaded);
        Assert.True(loaded!.Enabled);
        Assert.Equal(TuningPreset.Custom, loaded.Preset);
        Assert.Equal(FilterAlgorithm.MovingAverage, loaded.Algorithm);
        Assert.Equal(8, loaded.Strength);
        Assert.Equal(75, loaded.PointerSpeedPercent);
        Assert.Equal(2.5, loaded.DeadbandPx);
        Assert.False(loaded.GuardLeft);
        Assert.True(loaded.GuardRight);
        Assert.True(loaded.GuardMiddle);
        Assert.Equal(220, loaded.ClickHoldMs);
        Assert.Equal(["game", "drawing-app"], loaded.ExcludedApps);
        Assert.True(loaded.StartWithWindows);
        Assert.False(loaded.CheckForUpdates);
    }

    [Fact]
    public void KebabCaseEnums_AreReadAndWritten()
    {
        var json = AppSettingsJson.Serialize(new AppSettings
        {
            Algorithm = FilterAlgorithm.MovingAverage,
            Preset = TuningPreset.Feather,
        });

        Assert.Contains("\"algorithm\": \"moving-average\"", json);
        Assert.Contains("\"preset\": \"feather\"", json);

        var parsed = AppSettingsJson.Deserialize(json);
        Assert.NotNull(parsed);
        Assert.Equal(FilterAlgorithm.MovingAverage, parsed!.Algorithm);

        const string lowPassJson = """{"algorithm":"low-pass","preset":"strong"}""";
        var lowPass = AppSettingsJson.Deserialize(lowPassJson);
        Assert.NotNull(lowPass);
        Assert.Equal(FilterAlgorithm.LowPass, lowPass!.Algorithm);
        Assert.Equal(TuningPreset.Strong, lowPass.Preset);

        var oneEuro = AppSettingsJson.Deserialize("""{"algorithm":"one-euro","preset":"balanced"}""");
        Assert.Equal(FilterAlgorithm.OneEuro, oneEuro!.Algorithm);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{")]
    [InlineData("""{"strength": "not-a-number"}""")]
    [InlineData("""{"algorithm": "bogus"}""")]
    [InlineData("""{"preset": 99}""")]
    [InlineData("null")]
    public void InvalidJson_ReturnsNull(string json)
    {
        Assert.Null(AppSettingsJson.Deserialize(json));
    }

    [Fact]
    public void Normalize_ClampsOutOfRangeValues()
    {
        var input = new AppSettings
        {
            Strength = 99,
            PointerSpeedPercent = 10,
            DeadbandPx = 50,
            ClickHoldMs = 5000,
            Preset = (TuningPreset)999,
            Algorithm = (FilterAlgorithm)999,
        };

        var normalized = SettingsValidator.Normalize(input);

        Assert.Equal(10, normalized.Strength);
        Assert.Equal(50, normalized.PointerSpeedPercent);
        Assert.Equal(4.0, normalized.DeadbandPx);
        Assert.Equal(400, normalized.ClickHoldMs);
        Assert.Equal(FilterAlgorithm.OneEuro, normalized.Algorithm);
        Assert.Equal(TuningPreset.Custom, normalized.Preset);

        var low = SettingsValidator.Normalize(new AppSettings
        {
            Strength = -4,
            PointerSpeedPercent = 0,
            DeadbandPx = -2,
            ClickHoldMs = 1,
            Algorithm = FilterAlgorithm.LowPass,
            Preset = TuningPreset.Custom,
        });
        Assert.Equal(1, low.Strength);
        Assert.Equal(50, low.PointerSpeedPercent);
        Assert.Equal(0.0, low.DeadbandPx);
        Assert.Equal(80, low.ClickHoldMs);
        Assert.Equal(TuningPreset.Custom, low.Preset);
    }

    [Fact]
    public void Normalize_NonFiniteDeadbandUsesDefault()
    {
        var normalized = SettingsValidator.Normalize(new AppSettings { DeadbandPx = double.NaN });
        Assert.Equal(1.0, normalized.DeadbandPx);
    }

    [Fact]
    public void Normalize_DedupesAndCleansExclusions()
    {
        var input = new AppSettings
        {
            ExcludedApps = ["  Game.EXE ", @"C:\Program Files\Tools\Editor.exe", "game", "", "   ", "editor", null!],
        };

        var normalized = SettingsValidator.Normalize(input);

        Assert.Equal(["editor", "game"], normalized.ExcludedApps);
    }

    [Fact]
    public void ExclusionMatch_IsCaseInsensitiveAndIgnoresExeSuffixAndPath()
    {
        var excluded = new[] { "game", @"C:\Apps\Editor.EXE" };

        Assert.True(AppExclusionMatcher.IsExcluded("GAME", excluded));
        Assert.True(AppExclusionMatcher.IsExcluded("game.exe", excluded));
        Assert.True(AppExclusionMatcher.IsExcluded("Editor", excluded));
        Assert.True(AppExclusionMatcher.IsExcluded("editor.EXE", excluded));
        Assert.False(AppExclusionMatcher.IsExcluded("notepad", excluded));
        Assert.False(AppExclusionMatcher.IsExcluded("", excluded));
        Assert.False(AppExclusionMatcher.IsExcluded(null, excluded));
    }

    [Fact]
    public void NullExclusionList_BecomesEmpty()
    {
        var normalized = SettingsValidator.Normalize(new AppSettings { ExcludedApps = null! });

        Assert.NotNull(normalized.ExcludedApps);
        Assert.Empty(normalized.ExcludedApps);
    }

    [Fact]
    public void Normalize_PresetMatchesAlgorithmAndStrength()
    {
        var normalized = SettingsValidator.Normalize(new AppSettings
        {
            Algorithm = FilterAlgorithm.OneEuro,
            Strength = 8,
            Preset = TuningPreset.Feather,
        });

        Assert.Equal(TuningPreset.Strong, normalized.Preset);
    }
}
