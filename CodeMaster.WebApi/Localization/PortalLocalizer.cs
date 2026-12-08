namespace CodeMaster.WebApi.Localization;

/// <summary>
/// 门户站点（官网、下载、联系、注册）的按请求本地化入口。
/// 视图里统一用 <c>@L["key"]</c> 取文案，缺键时直接返回键名，便于一眼发现漏翻译。
/// </summary>
public sealed class PortalLocalizer
{
    private string _culture = PortalCulture.Chinese;

    /// <summary>当前请求使用的语言（zh-CN / en）。</summary>
    public string Culture => _culture;

    public bool IsEnglish => PortalCulture.IsEnglish(_culture);

    public string this[string key] => PortalText.Get(_culture, key);

    public string T(string key) => PortalText.Get(_culture, key);

    public string T(string key, params object?[] args)
    {
        var template = PortalText.Get(_culture, key);
        return args.Length == 0 ? template : string.Format(template, args);
    }

    /// <summary>由控制器在 /en 路由里调用。</summary>
    public void UseCulture(string? culture) => _culture = PortalCulture.Normalize(culture);

    public void UseEnglish() => _culture = PortalCulture.English;
}
