using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using CodeMaster.Core.Configuration;

namespace CodeMaster.Migrator.Persistence.EfCore;

/// <summary>
/// EF Core 设计时工厂（用于迁移命令）
/// </summary>
public class CodeMasterDbContextFactory : IDesignTimeDbContextFactory<CodeMasterDbContext>
{
    public CodeMasterDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .Build();

        var optionsBuilder = new DbContextOptionsBuilder<CodeMasterDbContext>();
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Data Source=CodeMaster_Test.db";

#if DB_MYSQL
        optionsBuilder.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString));
#elif DB_PGSQL
        optionsBuilder.UseNpgsql(connectionString);
#elif DB_SQLITE
        // 与 Program.cs 保持同一套解析规则：相对路径按项目根目录（含 .sln 的那层）解析，
        // 否则 `dotnet ef` 的工作目录与 dotnet run 不同，会指向另一个库文件。
        optionsBuilder.UseSqlite(SqliteConnectionStringResolver.Resolve(connectionString));
#elif DB_ORACLE
        optionsBuilder.UseOracle(connectionString);
#else
        optionsBuilder.UseSqlServer(connectionString);
#endif

        return new CodeMasterDbContext(optionsBuilder.Options);
    }
}
