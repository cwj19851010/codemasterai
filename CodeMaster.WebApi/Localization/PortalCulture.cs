namespace CodeMaster.WebApi.Localization;

/// <summary>
/// 门户站点的语言约定：中文走根路径（/、/download…），英文走 /en 前缀（/en、/en/download…）。
/// 用路径而不是 Cookie 区分语言，保证每种语言都有独立、可收录的 URL。
/// </summary>
public static class PortalCulture
{
    public const string Chinese = "zh-CN";
    public const string English = "en";

    /// <summary>英文页面统一前缀，不带结尾斜杠。</summary>
    public const string EnglishPrefix = "/en";

    public static bool IsEnglish(string? culture)
        => string.Equals(culture, English, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? culture) => IsEnglish(culture) ? English : Chinese;

    /// <summary>
    /// 把当前请求路径换算成目标语言下的等价路径，用于页头语言切换。
    /// 只处理门户自身的路径，外部链接与带协议的地址原样返回。
    /// </summary>
    public static string SwitchPath(string? path, string targetCulture)
    {
        var current = NormalizePortalPath(path);
        var stripped = StripEnglishPrefix(current);

        if (!IsEnglish(targetCulture))
        {
            return stripped;
        }

        return stripped == "/" ? EnglishPrefix : EnglishPrefix + stripped;
    }

    /// <summary>去掉 /en 前缀后的站点内路径，用于计算 hreflang 与语言切换。</summary>
    public static string StripEnglishPrefix(string? path)
    {
        var current = NormalizePortalPath(path);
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

    /// <summary>该路径是否属于英文站点。</summary>
    public static bool IsEnglishPath(string? path)
    {
        var current = NormalizePortalPath(path);
        return string.Equals(current, EnglishPrefix, StringComparison.OrdinalIgnoreCase)
               || current.StartsWith(EnglishPrefix + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>已经翻译成英文的页面（其余页面只有中文，输出 hreflang 会产生 404）。</summary>
    private static readonly HashSet<string> TranslatedPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/", "/download", "/contact", "/register"
    };

    /// <summary>当前页面是否存在英文版本，用于决定是否输出 hreflang。</summary>
    public static bool HasEnglishCounterpart(string? path)
    {
        var stripped = StripEnglishPrefix(path);
        if (stripped.Length > 1)
        {
            stripped = stripped.TrimEnd('/');
        }

        return TranslatedPaths.Contains(stripped);
    }

    private static string NormalizePortalPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/";
        }

        var trimmed = path.Trim();
        if (trimmed.Contains("://", StringComparison.Ordinal))
        {
            return trimmed;
        }

        return trimmed.StartsWith('/') ? trimmed : "/" + trimmed;
    }
}
