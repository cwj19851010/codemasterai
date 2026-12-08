namespace CodeMaster.WebApi.Localization;

/// <summary>
/// 门户站点的语言常量与地址工具。
/// 语言不再体现在地址里（没有 /en 前缀），只保留对旧 /en 地址的兼容处理。
/// </summary>
public static class PortalCulture
{
    public const string Chinese = "zh-CN";
    public const string English = "en";

    /// <summary>历史版本的英文前缀，仅用于把旧链接 302 回干净地址。</summary>
    public const string EnglishPrefix = "/en";

    public static bool IsEnglish(string? culture)
        => string.Equals(culture, English, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? culture) => IsEnglish(culture) ? English : Chinese;

    /// <summary>该路径是否属于旧版英文地址。</summary>
    public static bool IsEnglishPath(string? path)
    {
        var current = NormalizePath(path);
        return string.Equals(current, EnglishPrefix, StringComparison.OrdinalIgnoreCase)
               || current.StartsWith(EnglishPrefix + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>去掉旧版 /en 前缀后的站点内路径。</summary>
    public static string StripEnglishPrefix(string? path)
    {
        var current = NormalizePath(path);
        if (string.Equals(current, EnglishPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return "/";
        }

        if (current.StartsWith(EnglishPrefix + "/", StringComparison.OrdinalIgnoreCase))
        {
            return current[EnglishPrefix.Length..];
        }

        return current;
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/";
        }

        var trimmed = path.Trim();
        return trimmed.StartsWith('/') ? trimmed : "/" + trimmed;
    }
}
