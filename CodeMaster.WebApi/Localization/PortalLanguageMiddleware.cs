using System.Globalization;
using System.Text.RegularExpressions;

namespace CodeMaster.WebApi.Localization;

/// <summary>
/// 门户站点的语言判断中间件。地址保持不变（没有 /en 前缀），语言只作为请求状态存在。
///
/// 解析顺序：
/// 1. <c>?lang=en|zh</c> —— 页头语言切换用，写 Cookie 后 302 回同一个干净地址；
/// 2. Cookie <c>cm_portal_lang</c> —— 记住上一次的手动选择；
/// 3. <c>Accept-Language</c> —— 浏览器首选语言，首选英文才切英文，其余一律中文；
/// 4. 兜底中文。
///
/// 旧版本发出去的 <c>/en</c>、<c>/en/download</c> 等地址会 302 回不带前缀的地址并记住英文，不会 404。
///
/// 与 CodeMaster 应用自身的中英文完全隔离：应用用 <c>localStorage['lang']</c> + <c>sys_lang</c> 语言表，
/// 门户用独立的 <c>cm_portal_lang</c> Cookie 和独立的 <c>sys_portal_text</c> 翻译表，互不读写。
/// </summary>
public sealed class PortalLanguageMiddleware
{
    public const string CookieName = "cm_portal_lang";
    public const string QueryKey = "lang";

    private static readonly string[] PortalPathPrefixes =
    [
        "/home", "/download", "/register", "/login", "/app", "/contact", "/community"
    ];

    private static readonly Regex BotAgentRegex = new(
        "googlebot|bingbot|baiduspider|yandex|duckduckbot|slurp|sogou|360spider|bytespider|petalbot|applebot|" +
        "facebookexternalhit|twitterbot|linkedinbot|embedly|semrush|ahrefs|mj12bot|dotbot|gptbot|claude-web|ccbot",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly RequestDelegate _next;

    public PortalLanguageMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, PortalLocalizer localizer)
    {
        var path = context.Request.Path.Value ?? "/";

        // 兼容旧地址：/en、/en/download… 直接跳回不带前缀的同一地址
        if (PortalCulture.IsEnglishPath(path))
        {
            WritePreference(context, PortalCulture.English);
            var cleanPath = PortalCulture.StripEnglishPrefix(path);
            context.Response.Redirect(cleanPath + context.Request.QueryString);
            return;
        }

        if (!IsPortalPage(context.Request.Path))
        {
            await _next(context);
            return;
        }

        // 显式切换语言：写 Cookie 后跳回去掉 lang 参数的同一地址
        if (context.Request.Query.ContainsKey(QueryKey))
        {
            WritePreference(context, PortalCulture.Normalize(context.Request.Query[QueryKey].ToString()));
            context.Response.Redirect(BuildPathWithoutLang(context.Request));
            return;
        }

        var culture = ResolveCulture(context.Request);
        localizer.UseCulture(culture);

        // 同一个 URL 会因浏览器语言和 Cookie 返回不同内容，必须声明，避免中间层缓存串版本
        context.Response.Headers.Append("Content-Language", culture);
        context.Response.Headers.Append("Vary", "Accept-Language, Cookie");

        await _next(context);
    }

    private static bool IsPortalPage(PathString path)
    {
        var value = path.Value ?? "/";
        if (value.Length == 0 || value == "/")
        {
            return true;
        }

        foreach (var prefix in PortalPathPrefixes)
        {
            if (value.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                || value.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string ResolveCulture(HttpRequest request)
    {
        if (request.Cookies.TryGetValue(CookieName, out var saved) && !string.IsNullOrWhiteSpace(saved))
        {
            return PortalCulture.Normalize(saved);
        }

        return DetectFromAcceptLanguage(request.Headers.AcceptLanguage, request.Headers.UserAgent)
               ?? PortalCulture.Chinese;
    }

    private static string BuildPathWithoutLang(HttpRequest request)
    {
        var path = request.Path.Value ?? "/";
        var kept = new List<string>();

        foreach (var item in request.Query)
        {
            if (string.Equals(item.Key, QueryKey, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var value in item.Value)
            {
                kept.Add($"{Uri.EscapeDataString(item.Key)}={Uri.EscapeDataString(value ?? string.Empty)}");
            }
        }

        return kept.Count == 0 ? path : $"{path}?{string.Join("&", kept)}";
    }

    private static void WritePreference(HttpContext context, string culture)
    {
        context.Response.Cookies.Append(
            CookieName,
            PortalCulture.IsEnglish(culture) ? "en" : "zh",
            new CookieOptions
            {
                Path = "/",
                MaxAge = TimeSpan.FromDays(365),
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                IsEssential = true
            });
    }

    private static string? DetectFromAcceptLanguage(string? acceptLanguage, string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(acceptLanguage))
        {
            return null;
        }

        // 爬虫不参与自动判断：Googlebot 基本以英文偏好抓取，跟着跳会让中文首页收不到
        if (!string.IsNullOrWhiteSpace(userAgent) && BotAgentRegex.IsMatch(userAgent))
        {
            return null;
        }

        foreach (var tag in RankByQuality(acceptLanguage))
        {
            var primary = tag.Split('-', '_')[0].ToLowerInvariant();
            if (primary == "zh")
            {
                return PortalCulture.Chinese;
            }

            if (primary == "en")
            {
                return PortalCulture.English;
            }
        }

        return null;
    }

    /// <summary>按 q 值从高到低排列语言标签，q=0 的丢弃。</summary>
    private static IEnumerable<string> RankByQuality(string acceptLanguage)
    {
        var parsed = new List<(string Tag, double Quality)>();

        foreach (var part in acceptLanguage.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var segments = part.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (segments.Length == 0 || segments[0].Length == 0)
            {
                continue;
            }

            var quality = 1d;
            for (var i = 1; i < segments.Length; i++)
            {
                if (segments[i].StartsWith("q=", StringComparison.OrdinalIgnoreCase)
                    && double.TryParse(segments[i][2..], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    quality = value;
                }
            }

            if (quality > 0)
            {
                parsed.Add((segments[0], quality));
            }
        }

        return parsed.OrderByDescending(item => item.Quality).Select(item => item.Tag);
    }
}
