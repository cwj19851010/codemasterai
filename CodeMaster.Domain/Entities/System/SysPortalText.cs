using SqlSugar;

namespace CodeMaster.Domain.Entities.System;

/// <summary>
/// 门户站点（官网 / 下载 / 联系 / 注册）的文案翻译表。
///
/// 与 CodeMaster 应用自身的 <c>sys_lang_text</c> 完全独立：门户换语言不影响登录后的界面语言。
/// 一个 <see cref="TextKey"/> 对应多种 <see cref="LangCode"/>，运行时按当前语言取值。
///
/// 注意：这里刻意不继承 <c>EntityBase</c>。基类审计字段带了 <c>Length</c> 特性，
/// 与 SqlSugar 的 varchar(255) 类型映射叠加会生成 <c>varchar(255)(64)</c> 这种非法 DDL，
/// 在 PostgreSQL 上建表直接语法报错。翻译表只需要最少的几列，单独定义更稳。
/// </summary>
[SugarTable("sys_portal_text")]
public class SysPortalText
{
    /// <summary>主键（雪花ID）</summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)]
    public long Id { get; set; }

    /// <summary>文案键，例如 home.slogan、layout.nav.download</summary>
    [SugarColumn(ColumnName = "text_key")]
    public string TextKey { get; set; } = string.Empty;

    /// <summary>语言代码：zh-CN / en</summary>
    [SugarColumn(ColumnName = "lang_code")]
    public string LangCode { get; set; } = string.Empty;

    /// <summary>该语言下的文案内容</summary>
    [SugarColumn(ColumnName = "text_value", ColumnDataType = "text")]
    public string TextValue { get; set; } = string.Empty;

    /// <summary>所属页面：layout / home / download / contact / register，便于按页筛选</summary>
    [SugarColumn(ColumnName = "page_code", IsNullable = true)]
    public string? PageCode { get; set; }

    /// <summary>创建时间</summary>
    [SugarColumn(ColumnName = "create_time")]
    public DateTime CreateTime { get; set; } = DateTime.UtcNow;

    /// <summary>更新时间</summary>
    [SugarColumn(ColumnName = "update_time", IsNullable = true)]
    public DateTime? UpdateTime { get; set; }
}
