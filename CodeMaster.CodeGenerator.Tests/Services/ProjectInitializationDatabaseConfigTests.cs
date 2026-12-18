using CodeMaster.Application.Services.CodeGen;
using Microsoft.Extensions.Configuration;

namespace CodeMaster.CodeGenerator.Tests.Services;

public class ProjectInitializationDatabaseConfigTests
{
    [Fact]
    public async Task Step4_RewritesEnvironmentBasedViteProxyFallback()
    {
        var root = Path.Combine(CodeMasterTestPaths.Root, $"CodeMasterPorts-{Guid.NewGuid():N}");
        var projectName = "SampleProject";
        var vuePath = Path.Combine(root, $"{projectName}.Vue");
        try
        {
            Directory.CreateDirectory(vuePath);
            await File.WriteAllTextAsync(
                Path.Combine(root, ".codemaster-init-state.json"),
                "{\"PortConfigured\":false}");
            await File.WriteAllTextAsync(
                Path.Combine(vuePath, "vite.config.js"),
                "const apiProxyTarget = process.env.CODEMASTER_API_PROXY_TARGET || 'http://127.0.0.1:5000'\n" +
                "export default { server: { port: 5173, proxy: { '/api': { target: apiProxyTarget } } } }");

            var service = new ProjectInitializationService(new ConfigurationBuilder().Build());
            await service.Step4_UpdatePortConfigAsync(projectName, root, frontendPort: 5911, backendPort: 5910);

            var content = await File.ReadAllTextAsync(Path.Combine(vuePath, "vite.config.js"));
            Assert.Contains("http://127.0.0.1:5910", content);
            Assert.Contains("port: 5911", content);
            Assert.DoesNotContain("http://127.0.0.1:5000", content);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Step3_Sqlite_WritesRelativeDatabasePathAndCreatesFolder()
    {
        var root = Path.Combine(CodeMasterTestPaths.Root, $"CodeMasterSqlitePath-{Guid.NewGuid():N}");
        var projectName = $"SampleProject{Guid.NewGuid():N}";
        var webApiPath = Path.Combine(root, $"{projectName}.WebApi");
        var migratorPath = Path.Combine(root, $"{projectName}.Migrator");
        Directory.CreateDirectory(webApiPath);
        Directory.CreateDirectory(migratorPath);

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(root, ".codemaster-init-state.json"),
                "{\"DatabaseConfigured\":false}");
            foreach (var path in new[]
                     {
                         Path.Combine(webApiPath, "appsettings.json"),
                         Path.Combine(webApiPath, "appsettings.Development.json"),
                         Path.Combine(migratorPath, "appsettings.json")
                     })
            {
                await File.WriteAllTextAsync(
                    path,
                    "{\"ConnectionStrings\":{\"DefaultConnection\":\"Data Source=old.db\"},\"DbProvider\":\"Sqlite\"}");
            }

            var service = new ProjectInitializationService(new ConfigurationBuilder().Build());
            await service.Step3_UpdateDatabaseConfigAsync(
                projectName,
                root,
                "SQLite",
                $@"Data Source=..\Database\Erp.db");

            var expectedRelative = $@"..\\Database\\Erp.db";
            foreach (var path in new[]
                     {
                         Path.Combine(webApiPath, "appsettings.json"),
                         Path.Combine(webApiPath, "appsettings.Development.json"),
                         Path.Combine(migratorPath, "appsettings.json")
                     })
            {
                var content = await File.ReadAllTextAsync(path);
                Assert.Contains(expectedRelative, content);
                Assert.DoesNotContain("old.db", content);
            }

            // 库文件目录建在项目内部，否则 SQLite 报 unable to open database file
            Assert.True(Directory.Exists(Path.Combine(root, "Database")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);

            var databaseDirectory = Path.Combine(root, "Database");
            if (Directory.Exists(databaseDirectory))
                Directory.Delete(databaseDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task Step3_Sqlite_NormalizesBareFileName_ToSharedDatabaseFolder()
    {
        // 裸文件名会被两个子目录按各自工作目录解析成两个库：
        // 迁移建在 {项目}.Migrator\ 下、服务连到 {项目}.WebApi\ 空库，
        // 启动时报 no such table: sys_tasks。必须统一规范化到项目内 Database。
        var root = Path.Combine(CodeMasterTestPaths.Root, $"CodeMasterSqliteBare-{Guid.NewGuid():N}");
        var projectName = $"SampleProject{Guid.NewGuid():N}";
        var webApiPath = Path.Combine(root, $"{projectName}.WebApi");
        var migratorPath = Path.Combine(root, $"{projectName}.Migrator");
        Directory.CreateDirectory(webApiPath);
        Directory.CreateDirectory(migratorPath);

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(root, ".codemaster-init-state.json"),
                "{\"DatabaseConfigured\":false}");
            foreach (var path in new[]
                     {
                         Path.Combine(webApiPath, "appsettings.json"),
                         Path.Combine(webApiPath, "appsettings.Development.json"),
                         Path.Combine(migratorPath, "appsettings.json")
                     })
            {
                await File.WriteAllTextAsync(
                    path,
                    "{\"ConnectionStrings\":{\"DefaultConnection\":\"Data Source=old.db\"},\"DbProvider\":\"Sqlite\"}");
            }

            var service = new ProjectInitializationService(new ConfigurationBuilder().Build());
            await service.Step3_UpdateDatabaseConfigAsync(
                projectName,
                root,
                "SQLite",
                "Data Source=EngineeringManagement7.db");

            var expectedRelative = $@"..\\Database\\EngineeringManagement7.db";
            foreach (var path in new[]
                     {
                         Path.Combine(webApiPath, "appsettings.json"),
                         Path.Combine(webApiPath, "appsettings.Development.json"),
                         Path.Combine(migratorPath, "appsettings.json")
                     })
            {
                var content = await File.ReadAllTextAsync(path);
                Assert.Contains(expectedRelative, content);
                Assert.DoesNotContain("Data Source=EngineeringManagement7.db\"", content);
            }

            Assert.True(Directory.Exists(Path.Combine(root, "Database")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Step3_Sqlite_KeepsAbsolutePathUntouched()
    {
        // 用户显式指定的绝对路径是外部数据源，不能被压平到项目内 Database。
        var root = Path.Combine(CodeMasterTestPaths.Root, $"CodeMasterSqliteAbs-{Guid.NewGuid():N}");
        var projectName = $"SampleProject{Guid.NewGuid():N}";
        var webApiPath = Path.Combine(root, $"{projectName}.WebApi");
        var migratorPath = Path.Combine(root, $"{projectName}.Migrator");
        Directory.CreateDirectory(webApiPath);
        Directory.CreateDirectory(migratorPath);

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(root, ".codemaster-init-state.json"),
                "{\"DatabaseConfigured\":false}");
            var appsettings = Path.Combine(webApiPath, "appsettings.json");
            await File.WriteAllTextAsync(
                appsettings,
                "{\"ConnectionStrings\":{\"DefaultConnection\":\"old\"},\"DbProvider\":\"Sqlite\"}");

            var service = new ProjectInitializationService(new ConfigurationBuilder().Build());
            var absolute = $@"Data Source=D:\\Shared\\External.db";
            await service.Step3_UpdateDatabaseConfigAsync(projectName, root, "SQLite", absolute);

            var content = await File.ReadAllTextAsync(appsettings);
            Assert.Contains("External.db", content);
            Assert.DoesNotContain("Database", content);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("<DbProvider>PostgreSQL</DbProvider>")]
    [InlineData("<DbProvider Condition=\"'$(DbProvider)'==''\">PostgreSQL</DbProvider>")]
    public async Task Step3_UpdatesFixedAndConditionalDbProvider(string dbProviderElement)
    {
        var root = Path.Combine(CodeMasterTestPaths.Root, $"CodeMasterDbProvider-{Guid.NewGuid():N}");
        var projectName = "SampleProject";
        var webApiPath = Path.Combine(root, $"{projectName}.WebApi");
        var migratorPath = Path.Combine(root, $"{projectName}.Migrator");
        Directory.CreateDirectory(webApiPath);
        Directory.CreateDirectory(migratorPath);

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(root, ".codemaster-init-state.json"),
                "{\"DatabaseConfigured\":false}");
            await File.WriteAllTextAsync(
                Path.Combine(webApiPath, "appsettings.json"),
                "{\"ConnectionStrings\":{\"DefaultConnection\":\"old\"},\"DbProvider\":\"PostgreSQL\"}");
            await File.WriteAllTextAsync(
                Path.Combine(webApiPath, "appsettings.Development.json"),
                "{\"ConnectionStrings\":{\"DefaultConnection\":\"old\"},\"DbProvider\":\"PostgreSQL\"}");
            await File.WriteAllTextAsync(
                Path.Combine(migratorPath, "appsettings.json"),
                "{\"ConnectionStrings\":{\"DefaultConnection\":\"old\"},\"DbProvider\":\"PostgreSQL\"}");
            await File.WriteAllTextAsync(
                Path.Combine(migratorPath, $"{projectName}.Migrator.csproj"),
                $"<Project><PropertyGroup>{dbProviderElement}</PropertyGroup></Project>");

            var service = new ProjectInitializationService(new ConfigurationBuilder().Build());
            await service.Step3_UpdateDatabaseConfigAsync(
                projectName,
                root,
                "MySQL",
                "Server=127.0.0.1;Database=SampleDb;User Id=test;Password=test");

            var csproj = await File.ReadAllTextAsync(
                Path.Combine(migratorPath, $"{projectName}.Migrator.csproj"));
            Assert.Contains("<DbProvider>MySql</DbProvider>", csproj);
            Assert.DoesNotContain("PostgreSQL", csproj);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
