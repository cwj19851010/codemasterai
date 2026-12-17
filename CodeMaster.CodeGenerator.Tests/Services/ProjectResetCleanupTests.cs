using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeMaster.Application.Services.CodeGen;
using CodeMaster.Core.Enums;
using CodeMaster.Domain.Entities.CodeGen;
using SqlSugar;
using Xunit;

namespace CodeMaster.CodeGenerator.Tests.Services;

/// <summary>
/// 「重置数据」除了清元数据，还要把磁盘上的孤儿代码和生成库里的业务菜单一起清掉，
/// 否则下一次点「迁移数据库」会被上一轮留下的死代码和死菜单绊住。
/// </summary>
public class ProjectResetCleanupTests
{
    private const string Boilerplate = """
        namespace Demo.Domain.Entities.Sales;

        /// <summary>订单（用户自定义部分）</summary>
        public partial class Order
        {
            // 在此添加自定义属性、方法和业务逻辑
        }
        """;

    [Fact]
    public void SweepAll_deletes_every_generated_slice_but_keeps_hand_written_ones()
    {
        var root = NewProjectRoot();
        try
        {
            GeneratedSlice(root, "Sales", "Order");
            GeneratedSlice(root, "Sales", "Invoice");
            Write(root, "Demo.Domain/Entities/Sales/Invoice.cs",
                Boilerplate.Replace("public partial class Order", "public partial class Invoice")
                    .Replace("// 在此添加自定义属性、方法和业务逻辑", "public string Memo { get; set; } = string.Empty;"));
            // 框架目录没有 .auto.cs，必须原样留下。
            Write(root, "Demo.Domain/Entities/System/User.cs", "public partial class User { }");

            var result = GeneratedCodeOrphanSweeper.SweepAll(root, "Demo");

            Assert.False(File.Exists(Path.Combine(root, "Demo.Domain/Entities/Sales/Order.auto.cs")));
            Assert.False(File.Exists(Path.Combine(root, "Demo.Application/Dtos/Sales/OrderDto.cs")));
            Assert.False(File.Exists(Path.Combine(root, "Demo.Application/Services/Sales/OrderService.cs")));
            Assert.False(File.Exists(Path.Combine(root, "Demo.Vue/src/api/sales/order.js")));
            Assert.False(Directory.Exists(Path.Combine(root, "Demo.Vue/src/views/sales/order")));
            Assert.True(File.Exists(Path.Combine(root, "Demo.Domain/Entities/System/User.cs")));

            // 手写过的 Invoice 整条保留，不允许半清理。
            Assert.True(File.Exists(Path.Combine(root, "Demo.Domain/Entities/Sales/Invoice.auto.cs")));
            Assert.True(File.Exists(Path.Combine(root, "Demo.Application/Dtos/Sales/InvoiceDto.cs")));
            var kept = Assert.Single(result.KeptSlices);
            Assert.Equal("Invoice", kept.EntityName);
            Assert.Equal("Sales", kept.ModuleName);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SweepAll_is_safe_when_project_directory_is_missing()
    {
        var result = GeneratedCodeOrphanSweeper.SweepAll(
            Path.Combine(Path.GetTempPath(), "cm-missing-" + Guid.NewGuid().ToString("N")), "Demo");

        Assert.False(result.AnythingDeleted);
    }

    [Fact]
    public void CollectBusinessMenuIds_takes_the_whole_subtree_but_not_framework_menus()
    {
        var rows = new List<GeneratedProjectMenuResetter.MenuRow>
        {
            Row(1, null, "cm-module:2129139680741036032"), // 工程管理的目录
            Row(2, 1, null),                               // 页面
            Row(3, 2, null),                               // 按钮
            Row(4, null, null),                            // 系统管理（框架）
            Row(5, 4, null),
            Row(6, null, null)
        };

        var ids = GeneratedProjectMenuResetter.CollectBusinessMenuIds(rows);

        Assert.Equal(new long[] { 1, 2, 3 }, ids.OrderBy(id => id));
    }

    [Fact]
    public void Reset_removes_business_menus_and_role_links_from_generated_sqlite_database()
    {
        var root = NewProjectRoot();
        var databaseName = "reset-" + Guid.NewGuid().ToString("N") + ".db";
        var database = Path.Combine(root, "Database", databaseName);
        Directory.CreateDirectory(Path.GetDirectoryName(database)!);
        try
        {
            using (var setup = new SqlSugarClient(new ConnectionConfig
                   {
                       ConnectionString = $"Data Source={database}",
                       DbType = DbType.Sqlite,
                       IsAutoCloseConnection = true
                   }))
            {
                setup.Ado.ExecuteCommand("CREATE TABLE sys_menus (id INTEGER PRIMARY KEY, parent_id INTEGER, remark TEXT)");
                setup.Ado.ExecuteCommand("CREATE TABLE sys_role_menus (role_id INTEGER, menu_id INTEGER)");
                setup.Ado.ExecuteCommand("INSERT INTO sys_menus VALUES (1, NULL, 'cm-module:123')");
                setup.Ado.ExecuteCommand("INSERT INTO sys_menus VALUES (2, 1, '')");
                setup.Ado.ExecuteCommand("INSERT INTO sys_menus VALUES (3, NULL, NULL)");
                setup.Ado.ExecuteCommand("INSERT INTO sys_role_menus VALUES (1, 1)");
                setup.Ado.ExecuteCommand("INSERT INTO sys_role_menus VALUES (1, 2)");
                setup.Ado.ExecuteCommand("INSERT INTO sys_role_menus VALUES (1, 3)");
            }

            var project = new Project
            {
                ProjectName = "Demo",
                ProjectPath = root,
                DatabaseType = DatabaseType.SQLite,
                ConnectionString = $"Data Source=..\\Database\\{databaseName}"
            };

            var result = GeneratedProjectMenuResetter.Reset(project);

            Assert.Null(result.Message);
            Assert.Equal(2, result.DeletedMenus);
            Assert.Equal(2, result.DeletedRoleMenuLinks);

            using (var verify = new SqlSugarClient(new ConnectionConfig
                   {
                       ConnectionString = $"Data Source={database}",
                       DbType = DbType.Sqlite,
                       IsAutoCloseConnection = true
                   }))
            {
                Assert.Equal(3, verify.Ado.SqlQuery<long>("SELECT id FROM sys_menus").Single());
                Assert.Equal(3, verify.Ado.SqlQuery<long>("SELECT menu_id FROM sys_role_menus").Single());
            }
        }
        finally
        {
            // SqlSugar 的连接池会短暂持有 SQLite 句柄，库文件用唯一名字；句柄释放前先跳过，
            // 交给系统清理临时目录，避免测试因偶发的文件占用而失败。
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // 连接池尚未释放句柄，忽略。
            }
        }
    }

    [Fact]
    public void Reset_reports_missing_database_instead_of_throwing()
    {
        var root = NewProjectRoot();
        try
        {
            var project = new Project
            {
                ProjectName = "Demo",
                ProjectPath = root,
                DatabaseType = DatabaseType.SQLite,
                ConnectionString = $"Data Source=..\\Database\\not-created.db"
            };

            var result = GeneratedProjectMenuResetter.Reset(project);

            Assert.Equal(0, result.DeletedMenus);
            Assert.Contains("数据库文件不存在", result.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static GeneratedProjectMenuResetter.MenuRow Row(long id, long? parentId, string? remark) =>
        new() { Id = id, ParentId = parentId, Remark = remark };

    private static string NewProjectRoot()
    {
        // 目录名以项目名结尾，和 sys_project.project_path 的真实形态一致（解析器据此定位 Database 目录）。
        var root = Path.Combine(Path.GetTempPath(), "cm-reset-" + Guid.NewGuid().ToString("N"), "Demo");
        Directory.CreateDirectory(root);
        return root;
    }

    private static void GeneratedSlice(string root, string module, string entity)
    {
        var moduleSegment = module.ToLowerInvariant();
        var entitySegment = entity.ToLowerInvariant();
        Write(root, $"Demo.Domain/Entities/{module}/{entity}.auto.cs",
            $"public partial class {entity} : IEntity<long> {{ }}");
        Write(root, $"Demo.Domain/Entities/{module}/{entity}.cs",
            Boilerplate.Replace("Order", entity));
        Write(root, $"Demo.Application/Dtos/{module}/{entity}Dto.cs", $"class {entity}Dto {{ }}");
        Write(root, $"Demo.Application/Services/{module}/I{entity}Service.cs", $"interface I{entity}Service {{ }}");
        Write(root, $"Demo.Application/Services/{module}/{entity}Service.cs", $"class {entity}Service {{ }}");
        Write(root, $"Demo.Vue/src/api/{moduleSegment}/{entitySegment}.js", "export default {}");
        Write(root, $"Demo.Vue/src/views/{moduleSegment}/{entitySegment}/index.vue", "<template/>");
    }

    private static void Write(string root, string relativePath, string content)
    {
        var full = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }
}
