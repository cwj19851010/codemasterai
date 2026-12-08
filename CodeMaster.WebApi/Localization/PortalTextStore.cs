using CodeMaster.Domain.Entities.System;
using SqlSugar;
using Yitter.IdGenerator;

namespace CodeMaster.WebApi.Localization;

/// <summary>
/// 门户文案翻译表的运行时读取入口。
///
/// 数据来自 <c>sys_portal_text</c>（一个文案键对应多行语言），表不存在时自动建表并写入
/// <see cref="PortalText"/> 里的内置默认文案；数据库不可用时直接退回内置文案，保证官网不会因为
/// 数据库问题变成空白页。
///
/// 生命周期是 Scoped：每个请求第一次取文案时读一次表，同一请求内复用。改完表里的文案，
/// 下一次刷新页面就能看到，不需要重启服务，也不会有进程级缓存导致的「改了不生效」。
/// </summary>
public sealed class PortalTextStore
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PortalTextStore> _logger;

    private Dictionary<string, string>? _texts;

    public PortalTextStore(IServiceScopeFactory scopeFactory, ILogger<PortalTextStore> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>取某个文案键在指定语言下的内容，表里没有就用内置默认值。</summary>
    public string Get(string key, string culture)
    {
        var texts = _texts ??= Load();
        if (texts.TryGetValue(BuildLookupKey(PortalCulture.Normalize(culture), key), out var value)
            && !string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return PortalText.Get(culture, key);
    }

    /// <summary>本次请求已加载的条目数，便于诊断。</summary>
    public int CachedCount => (_texts ??= Load()).Count;

    private Dictionary<string, string> Load()
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();

            var rows = ReadRows(db);
            SeedMissing(db, rows);

            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                if (string.IsNullOrWhiteSpace(row.TextKey) || string.IsNullOrWhiteSpace(row.LangCode))
                {
                    continue;
                }

                map[BuildLookupKey(PortalCulture.Normalize(row.LangCode), row.TextKey)] = row.TextValue;
            }

            return map;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[PortalText] 翻译表不可用，改用内置文案");
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    private List<SysPortalText> ReadRows(ISqlSugarClient db)
    {
        try
        {
            return db.Queryable<SysPortalText>().ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[PortalText] 读取 sys_portal_text 失败，尝试自动建表");
            db.CodeFirst.InitTables<SysPortalText>();
            return [];
        }
    }

    /// <summary>
    /// 只补齐表里缺失的文案键，绝不覆盖已有行 —— 表里的内容可能已经被人工改过。
    /// 这样新增文案只要改 PortalText 内置表就会自动落到生产库，不用手写迁移脚本。
    /// </summary>
    private void SeedMissing(ISqlSugarClient db, List<SysPortalText> rows)
    {
        var existing = new HashSet<string>(
            rows.Where(row => !string.IsNullOrWhiteSpace(row.TextKey) && !string.IsNullOrWhiteSpace(row.LangCode))
                .Select(row => BuildLookupKey(PortalCulture.Normalize(row.LangCode), row.TextKey)),
            StringComparer.Ordinal);

        var missing = new List<SysPortalText>();
        foreach (var entry in PortalText.AllEntries)
        {
            var pageCode = entry.Key.Split('.', 2)[0];
            foreach (var (langCode, text) in new[]
                     {
                         (PortalCulture.Chinese, entry.Value.Zh),
                         (PortalCulture.English, entry.Value.En)
                     })
            {
                if (!existing.Add(BuildLookupKey(langCode, entry.Key)))
                {
                    continue;
                }

                missing.Add(new SysPortalText
                {
                    Id = YitIdHelper.NextId(),
                    TextKey = entry.Key,
                    LangCode = langCode,
                    TextValue = text,
                    PageCode = pageCode
                });
            }
        }

        if (missing.Count == 0)
        {
            return;
        }

        try
        {
            db.Insertable(missing).ExecuteCommand();
            rows.AddRange(missing);
            _logger.LogInformation("[PortalText] 已补齐翻译表缺失文案 {Count} 条", missing.Count);
        }
        catch (Exception ex)
        {
            // 插入失败不影响访问：Get 会退回 PortalText 内置文案。
            _logger.LogWarning(ex, "[PortalText] 补齐默认文案失败，缺失键将使用内置文案");
        }
    }

    private static string BuildLookupKey(string langCode, string key) => $"{langCode}\u001F{key}";
}
