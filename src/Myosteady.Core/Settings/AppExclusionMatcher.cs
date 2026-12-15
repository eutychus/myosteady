namespace Myosteady.Core.Settings;

/// <summary>Normalizes process names and matches the per-app exclusion list.</summary>
public static class AppExclusionMatcher
{
    public static string NormalizeProcessName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var value = name.Trim().Trim('"');
        var lastSlash = value.LastIndexOfAny(['\\', '/']);
        if (lastSlash >= 0)
        {
            value = value[(lastSlash + 1)..];
        }

        value = value.Trim();
        if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            value = value[..^4];
        }

        return value.Trim().ToLowerInvariant();
    }

    public static bool IsExcluded(string? processName, IEnumerable<string>? excluded)
    {
        if (excluded is null)
        {
            return false;
        }

        var candidate = NormalizeProcessName(processName);
        if (candidate.Length == 0)
        {
            return false;
        }

        foreach (var entry in excluded)
        {
            if (string.Equals(candidate, NormalizeProcessName(entry), StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
