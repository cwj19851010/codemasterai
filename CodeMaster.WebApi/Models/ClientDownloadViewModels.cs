namespace CodeMaster.WebApi.Models;

/// <summary>
/// 下载页上的一个安装包文件（对应 wwwroot/downloads/client/&lt;platform&gt;/ 下的实际文件）。
/// </summary>
/// <param name="FileName">磁盘上的文件名，例如 CodeMaster_v1.2.0_x64.dmg。</param>
/// <param name="Url">站内下载地址，走 /download/client/{platform}/{fileName}。</param>
/// <param name="ArchLabel">已归一化的架构标签：x64 / ARM64 / Universal。</param>
/// <param name="FormatLabel">格式标签：EXE / DMG / DEB / AppImage。</param>
/// <param name="SizeText">人类可读体积，例如 47.9 MB。</param>
/// <param name="SizeBytes">原始字节数，供排序或结构化数据使用。</param>
/// <param name="IsPrimary">该平台的主推安装包（按钮用主色）。</param>
public sealed record ClientDownloadFile(
    string FileName,
    string Url,
    string ArchLabel,
    string FormatLabel,
    string SizeText,
    long SizeBytes,
    bool IsPrimary);

/// <summary>
/// 下载页上的一个操作系统分组。文案由视图按 Key 从 PortalText 取，避免在控制器里写死多语言。
/// </summary>
public sealed record ClientDownloadPlatform(string Key, IReadOnlyList<ClientDownloadFile> Files);

/// <summary>
/// 下载页当前版本的全平台安装包清单。Version 为空表示还没有上传任何安装包。
/// </summary>
public sealed record ClientDownloadCatalog(
    string? Version,
    string? PublishedAt,
    string? WindowsInstallerUrl,
    string? WindowsInstallerSize,
    IReadOnlyList<ClientDownloadPlatform> Platforms)
{
    public bool HasAny => Platforms.Count > 0;

    public int FileCount => Platforms.Sum(platform => platform.Files.Count);

    public int PlatformCount => Platforms.Count;
}
