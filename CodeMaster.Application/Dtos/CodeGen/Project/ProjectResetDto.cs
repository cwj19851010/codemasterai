namespace CodeMaster.Application.Dtos.CodeGen;

/// <summary>
/// Result of resetting a project's design-time data back to its just-initialized state.
/// </summary>
public class ProjectResetResultDto
{
    public long ProjectId { get; set; }

    public string ProjectName { get; set; } = string.Empty;

    /// <summary>Total rows removed across every table.</summary>
    public int DeletedRows { get; set; }

    /// <summary>Per-table detail, ordered by deletion order. Empty tables are omitted.</summary>
    public List<ProjectResetTableDto> Tables { get; set; } = new();

    /// <summary>磁盘上删掉的生成文件数（用户手写过的实体切片会保留）。</summary>
    public int DeletedCodeFiles { get; set; }

    /// <summary>磁盘上删掉的空目录。</summary>
    public List<string> DeletedCodeDirectories { get; set; } = new();

    /// <summary>因为有手写代码而原样保留的切片。</summary>
    public List<ProjectResetKeptSliceDto> KeptCodeSlices { get; set; } = new();

    /// <summary>生成项目自己数据库里删掉的业务菜单数。</summary>
    public int DeletedGeneratedMenus { get; set; }

    /// <summary>生成项目自己数据库里删掉的角色-菜单关联数。</summary>
    public int DeletedRoleMenuLinks { get; set; }

    /// <summary>非致命问题：例如生成库连不上、某个切片删不掉。</summary>
    public List<string> Warnings { get; set; } = new();
}

public class ProjectResetKeptSliceDto
{
    public string Module { get; set; } = string.Empty;
    public string Entity { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

public class ProjectResetTableDto
{
    public string Table { get; set; } = string.Empty;

    public int DeletedRows { get; set; }
}
