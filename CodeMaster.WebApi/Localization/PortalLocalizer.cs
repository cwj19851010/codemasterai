namespace CodeMaster.WebApi.Localization;

/// <summary>
/// 门户站点（官网、下载、联系、注册）的按请求本地化入口。
/// 视图里统一用 <c>@L["key"]</c> 取文案，实际内容来自 <see cref="PortalTextStore"/>（翻译表）。
/// </summary>
public sealed class PortalLocalizer
{
    private readonly PortalTextStore _store;

    private string _culture = PortalCulture.Chinese;

    public PortalLocalizer(PortalTextStore store)
    {
        _store = store;
    }

    /// <summary>当前请求使用的语言（zh-CN / en）。</summary>
    public string Culture => _culture;

    public bool IsEnglish => PortalCulture.IsEnglish(_culture);

    public string this[string key] => _store.Get(key, _culture);

    public string T(string key) => _store.Get(key, _culture);

    public string T(string key, params object?[] args)
    {
        var template = _store.Get(key, _culture);
        return args.Length == 0 ? template : string.Format(template, args);
    }

    /// <summary>由语言中间件在请求开始时调用。</summary>
    public void UseCulture(string? culture) => _culture = PortalCulture.Normalize(culture);
}
