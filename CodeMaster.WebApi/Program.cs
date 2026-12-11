using CodeMaster.Infrastructure.Persistence.SqlSugar;
using Microsoft.OpenApi.Models;
using SqlSugar;
using Yitter.IdGenerator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using CodeMaster.Core.MultiTenancy;
using CodeMaster.Core.Data;
using CodeMaster.Infrastructure.MultiTenancy;
using CodeMaster.Infrastructure.DynamicApi;
using System.Reflection;
using Mapster;
using CodeMaster.Infrastructure.ModelBinding;
using CodeMaster.Infrastructure.Middleware;
using CodeMaster.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using CodeMaster.Application.Services;
using CodeMaster.WebApi.Extensions;
using CodeMaster.Application.Services.Monitor;
using CodeMaster.Domain.Entities.CodeGen;
using CodeMaster.Domain.Entities.Monitor;
using Microsoft.AspNetCore.SignalR;
using CodeMaster.Infrastructure.Caching.Extensions;
using CodeMaster.Infrastructure.SignalR;
using CodeMaster.Core.Repositories;
using CodeMaster.Core.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.DataProtection;
using CodeMaster.Agent.Extensions;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole();

// Kestrel tuning: keep Agent SSE streams alive during long LLM thinking
// pauses. The Codex desktop SSE client and any reverse proxy in front of
// the WebApi must see fresh socket bytes within their idle timeouts, or
// they reconnect mid-stream and surface "stream disconnected before
// completion" / "reconnecting 5/5" errors to the user. KeepAliveTimeout
// sends a TCP keep-alive; MinRequestBodyDataRate=null prevents Kestrel from
// closing the request because the client body rate is "too low" while we
// are reading an SSE reply.
builder.WebHost.ConfigureKestrel((context, options) =>
{
    options.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(5);
    options.Limits.MinRequestBodyDataRate = null;
    options.Limits.MinResponseDataRate = null;
});

Console.WriteLine($"[Config] Environment: {builder.Environment.EnvironmentName}");
Console.WriteLine($"[Config] ContentRoot: {builder.Environment.ContentRootPath}");
Console.WriteLine($"[Config] appsettings.json exists: {File.Exists(Path.Combine(builder.Environment.ContentRootPath, "appsettings.json"))}");
Console.WriteLine($"[Config] appsettings.{builder.Environment.EnvironmentName}.json exists: {File.Exists(Path.Combine(builder.Environment.ContentRootPath, $"appsettings.{builder.Environment.EnvironmentName}.json"))}");

// 配置雪花ID
var workerId = builder.Configuration.GetValue<ushort>("SnowflakeId:WorkerId", (ushort)1);
YitIdHelper.SetIdGenerator(new IdGeneratorOptions { WorkerId = workerId });

// 注册数据过滤器（Singleton，全局单例）
builder.Services.AddSingleton<IDataFilter, DataFilter>();

// 注册 HttpContextAccessor
builder.Services.AddHttpContextAccessor();

// 数据保护密钥环必须固定在应用数据目录且长期有效。
// AI 供应商的 API Key 是用它加密后落库的；默认密钥环在服务账户的 HOME 下
// （Linux 为 $HOME/.aspnet/DataProtection-Keys），一旦服务账户变更、目录被重建，
// 或旧密钥到期被自动清理，历史密文就永久解不开，表现是所有 Agent 调用报
// "The key {xxx} was not found in the key ring"。多实例（5000/6000）必须共用同一目录，
// 否则一个实例加密的 Key 另一个实例读不出来。
var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    dataProtectionKeysPath = Path.Combine(
        builder.Environment.ContentRootPath, "App_Data", "data-protection-keys");
}

Directory.CreateDirectory(dataProtectionKeysPath);
builder.Services.AddDataProtection()
    .SetApplicationName("CodeMaster")
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath))
    .SetDefaultKeyLifetime(TimeSpan.FromDays(3650));

// Register the built-in CodeMaster Agent runtime and provider adapters.
builder.Services.AddCodeMasterAgent(builder.Configuration);

// 注册数据权限上下文（Scoped）
builder.Services.AddScoped<IDataPermissionContext, DataPermissionContext>();

// 注册租户上下文（Scoped，每个请求一个实例）
builder.Services.AddScoped<ITenantContext, TenantContext>();

// 自动注册仓储
builder.Services.AddRepositories();

// 获取 Application 程序集
var applicationAssembly = Assembly.Load("CodeMaster.Application");
// UiComposition 及其 Agent 扩展已合并进普通项目引用，不再走 modules 动态加载，
// 因此需要显式加入扫描列表，否则扩展不会被注册。
var hostExtensionAssemblies = new[]
{
    Assembly.Load("CodeMaster.Agent"),
    Assembly.Load("CodeMaster.UiComposition")
};
var optionalModuleAssemblies = CodeMasterModuleAssemblyLoader.LoadOptionalModules(
    AppContext.BaseDirectory,
    Environment.GetEnvironmentVariable("CODEMASTER_MODULE_PATHS"));
var applicationAssemblies = new[] { applicationAssembly }
    .Concat(hostExtensionAssemblies)
    .Concat(optionalModuleAssemblies)
    .ToArray();
if (optionalModuleAssemblies.Count > 0)
    Console.WriteLine($"[Modules] Loaded {optionalModuleAssemblies.Count} optional assemblies");

// 自动注册所有 Application Service
builder.Services.AddApplicationServices(applicationAssemblies);

// 手动注册认证相关服务
builder.Services.AddScoped<CodeMaster.Application.Services.Auth.IJwtService, CodeMaster.Application.Services.Auth.JwtService>();
builder.Services.AddScoped<CodeMaster.Application.Services.Auth.IAuthService, CodeMaster.Application.Services.Auth.AuthService>();
builder.Services.AddScoped<CodeMaster.Application.Services.Auth.IEmailSender, CodeMaster.Application.Services.Auth.EmailSender>();
builder.Services.AddScoped<CodeMaster.Application.Services.Auth.IPublicAccountService, CodeMaster.Application.Services.Auth.PublicAccountService>();
builder.Services.AddScoped<CodeMaster.Application.Services.Auth.IMcpTokenService, CodeMaster.Application.Services.Auth.McpTokenService>();
builder.Services.AddScoped<CodeMaster.Application.Services.Community.ICommunityService, CodeMaster.Application.Services.Community.CommunityService>();
builder.Services.AddScoped<CodeMaster.Application.Services.Monitor.IOnlineUserService, CodeMaster.Application.Services.Monitor.OnlineUserService>();

// 注册 Excel 导入导出服务
builder.Services.AddScoped<CodeMaster.Core.Services.IExcelService, CodeMaster.Infrastructure.Services.ExcelService>();

// 门户站点（官网 / 下载 / 联系 / 注册）的按请求本地化：语言由 Cookie / Accept-Language 决定，地址不变，
// 文案存在独立的 sys_portal_text 翻译表里（与应用自身的 sys_lang_text 互不影响）
builder.Services.AddScoped<CodeMaster.WebApi.Localization.PortalTextStore>();
builder.Services.AddScoped<CodeMaster.WebApi.Localization.PortalLocalizer>();

// 注册缓存服务
builder.Services.AddCaching(builder.Configuration);

// 注册动态 API 描述提供器
builder.Services.AddSingleton<Microsoft.AspNetCore.Mvc.ApiExplorer.IApiDescriptionProvider, CodeMaster.WebApi.Swagger.DynamicApiDescriptionProvider>();

// 添加控制器和动态 API
builder.Services.AddControllersWithViews(options =>
    {
        // 添加查询字符串模型绑定器，支持从Query String绑定复杂对象
        options.ModelBinderProviders.Insert(0, new QueryStringModelBinderProvider());

        // 添加全局操作日志过滤器
        options.Filters.Add<CodeMaster.WebApi.Filters.GlobalOperationLogFilter>();
    })
    .AddJsonOptions(options =>
    {
        // 配置JSON序列化选项
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true; // 反序列化时不区分大小写
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase; // 序列化时使用小驼峰命名

        // 添加Long转字符串转换器，解决JavaScript精度丢失问题
        options.JsonSerializerOptions.Converters.Add(new CodeMaster.WebApi.Converters.LongToStringConverter());
        options.JsonSerializerOptions.Converters.Add(new CodeMaster.WebApi.Converters.NullableLongToStringConverter());
        options.JsonSerializerOptions.Converters.Add(new CodeMaster.WebApi.Converters.UtcDateTimeConverter());
        options.JsonSerializerOptions.Converters.Add(new CodeMaster.WebApi.Converters.NullableUtcDateTimeConverter());
    })
    .AddDynamicApi(applicationAssemblies, options =>
    {
        options.RoutePrefix = "api";
        options.RemoveServiceSuffix = true;
        options.UseLowercaseRoutes = true;
    });

// 默认 HtmlEncoder 只放行 Basic Latin，中文会被逐字转成 &#x4E2D; 实体，
// 门户静态页的 HTML 体积会膨胀数倍。这里放行常用中文与标点区段。
builder.Services.AddSingleton<System.Text.Encodings.Web.HtmlEncoder>(
    System.Text.Encodings.Web.HtmlEncoder.Create(
        System.Text.Unicode.UnicodeRanges.BasicLatin,
        System.Text.Unicode.UnicodeRanges.Latin1Supplement,
        System.Text.Unicode.UnicodeRanges.GeneralPunctuation,
        System.Text.Unicode.UnicodeRanges.CjkSymbolsandPunctuation,
        System.Text.Unicode.UnicodeRanges.HalfwidthandFullwidthForms,
        System.Text.Unicode.UnicodeRanges.CjkUnifiedIdeographs));

// 站点部署在 nginx 后面，nginx 会带上 X-Forwarded-Proto。
// 不认这个头的话 Request.Scheme 永远是 http，canonical / hreflang / sitemap 会输出 http 地址。
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                               | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});


// 配置Swagger
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "CodeMaster API",
        Version = "v1",
        Description = "CodeMaster 代码大师 - 企业级快速开发平台API文档",
        Contact = new OpenApiContact
        {
            Name = "CodeMaster Team",
            Email = "support@codemaster.com"
        }
    });

    // JWT认证配置
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Example: \"Bearer {token}\"",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });

    // 自定义 Schema ID 生成器，避免类型名称冲突
    options.CustomSchemaIds(type => type.FullName);

    // 解决动态 API 可能导致的操作 ID 冲突
    options.CustomOperationIds(apiDesc =>
    {
        var controllerName = apiDesc.ActionDescriptor.RouteValues["controller"];
        var actionName = apiDesc.ActionDescriptor.RouteValues["action"];
        return $"{controllerName}_{actionName}";
    });

    // 解决动态 API 的 HTTP Method 歧义问题
    options.ResolveConflictingActions(apiDescriptions => apiDescriptions.First());

    // XML注释
    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
    }
});

// 配置SqlSugar（使用Scoped，支持租户上下文、数据过滤器和数据权限）
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var dbProvider = builder.Configuration.GetValue<string>("DbProvider");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException($"Missing configuration: ConnectionStrings:DefaultConnection. ContentRoot={builder.Environment.ContentRootPath}, Environment={builder.Environment.EnvironmentName}, appsettings.json exists={File.Exists(Path.Combine(builder.Environment.ContentRootPath, "appsettings.json"))}");
}

// SQLite 的相对路径不按进程工作目录解析，而是按项目根目录解析：
// 生成项目约定 Data Source=..\..\Database\{库文件名}.db，WebApi 与 Migrator
// 必须落到同一个文件上。绝对路径原样保留，裸文件名兼容老项目。
if (!string.IsNullOrWhiteSpace(dbProvider) && dbProvider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
{
    var rawDataSource = SqliteConnectionStringResolver.TryGetDataSource(connectionString);
    var resolvedConnectionString = SqliteConnectionStringResolver.Resolve(connectionString);
    if (!string.Equals(resolvedConnectionString, connectionString, StringComparison.Ordinal))
    {
        Console.WriteLine($"[Sqlite] 数据库文件: {rawDataSource} -> {SqliteConnectionStringResolver.TryGetDataSource(resolvedConnectionString)}");
        connectionString = resolvedConnectionString;
    }
}

if (string.IsNullOrWhiteSpace(dbProvider))
{
    throw new InvalidOperationException($"Missing configuration: DbProvider. ContentRoot={builder.Environment.ContentRootPath}, Environment={builder.Environment.EnvironmentName}, appsettings.json exists={File.Exists(Path.Combine(builder.Environment.ContentRootPath, "appsettings.json"))}");
}

dbProvider = dbProvider.Trim();
Console.WriteLine($"[SqlSugar] 数据库提供程序: {dbProvider}");
var dbType = dbProvider.ToLowerInvariant() switch
{
    "sqlite" => DbType.Sqlite,
    "mysql" => DbType.MySql,
    "oracle" => DbType.Oracle,
    "postgresql" or "postgres" or "pgsql" => DbType.PostgreSQL,
    "sqlserver" => DbType.SqlServer,
    _ => throw new InvalidOperationException($"Unsupported DbProvider: {dbProvider}")
};
Console.WriteLine($"[SqlSugar] DbType: {dbType}");
Console.WriteLine($"[SqlSugar] ConnectionString: {MaskConnectionString(connectionString)}");
builder.Services.AddScoped<ISqlSugarClient>(sp =>
{
    var tenantContext = sp.GetService<ITenantContext>();
    var dataFilter = sp.GetRequiredService<IDataFilter>();
    var dataPermissionContext = sp.GetService<IDataPermissionContext>();
    var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
    var logger = loggerFactory.CreateLogger("SqlSugar");
    return SqlSugarSetup.CreateSqlSugarClient(connectionString!, tenantContext, dataFilter, dataPermissionContext, dbType, logger);
});

// 注册Repository
builder.Services.AddScoped(typeof(CodeMaster.Core.Repositories.IRepository<>), typeof(CodeMaster.Infrastructure.Persistence.Repositories.Repository<>));
builder.Services.AddScoped(typeof(CodeMaster.Core.Repositories.IReadOnlyRepository<>), typeof(CodeMaster.Infrastructure.Persistence.Repositories.ReadOnlyRepository<>));
builder.Services.AddScoped<IRepository<OneToManyRelation>, CodeMaster.Infrastructure.Persistence.Repositories.Repository<OneToManyRelation>>();

// 配置JWT认证
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
if (!jwtSettings.Exists())
{
    jwtSettings = builder.Configuration.GetSection("Jwt");
}
var secretKey = jwtSettings.GetValue<string>("SecretKey");
var issuer = jwtSettings.GetValue<string>("Issuer");
var audience = jwtSettings.GetValue<string>("Audience");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = issuer,
        ValidAudience = audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey!)),
        ClockSkew = TimeSpan.Zero
    };

    // SignalR 需要从查询字符串中读取 Token
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;

            // 如果是 SignalR Hub 请求，从查询字符串获取 Token
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
            {
                context.Token = accessToken;
            }

            // 服务端渲染页面无法附带 Authorization 头，回退到登录时写入的 Cookie
            if (string.IsNullOrEmpty(context.Token)
                && string.IsNullOrEmpty(context.Request.Headers.Authorization))
            {
                var cookieToken = context.Request.Cookies["cm_token"];
                if (!string.IsNullOrEmpty(cookieToken))
                {
                    context.Token = cookieToken;
                }
            }

            return Task.CompletedTask;
        }
    };
});

// 配置授权与权限策略
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
// 权限不再随 JWT 下发，按用户查内存缓存（角色/菜单权限变更时可整体失效）
builder.Services.AddMemoryCache();
builder.Services.AddScoped<CodeMaster.Core.Authorization.IUserPermissionProvider,
    CodeMaster.Application.Services.System.UserPermissionCache>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

// 配置CORS（SignalR 需要支持 Credentials）
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        var allowCredentials = builder.Configuration.GetValue<bool>("Cors:AllowCredentials");

        if (origins.Length > 0)
        {
            policy.WithOrigins(origins)
                  .AllowAnyMethod()
                  .AllowAnyHeader();

            if (allowCredentials)
            {
                policy.AllowCredentials();
            }
        }
        else
        {
            // 无配置时，允许任意源但不允许携带凭据
            policy.AllowAnyOrigin()
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }
    });
});

// 配置 SignalR + 在线用户管理器
builder.Services.AddSignalRNotification();

// 注册通知服务
builder.Services.AddScoped<CodeMaster.Core.Services.Monitor.INotificationService, CodeMaster.Infrastructure.SignalR.NotificationService>();

// 注册任务调度服务
builder.Services.AddHttpClient(); // HttpJob 需要
builder.Services.AddSingleton<Quartz.Spi.IJobFactory, CodeMaster.Infrastructure.TaskScheduling.JobFactory>();
builder.Services.AddSingleton<CodeMaster.Infrastructure.TaskScheduling.ITaskSchedulerServer, CodeMaster.Infrastructure.TaskScheduling.TaskSchedulerServer>();
builder.Services.AddScoped<CodeMaster.Infrastructure.TaskScheduling.Jobs.HttpJob>();
builder.Services.AddScoped<CodeMaster.Infrastructure.TaskScheduling.Jobs.SqlJob>();
builder.Services.AddScoped<CodeMaster.Infrastructure.TaskScheduling.Jobs.AssemblyJob>();

var app = builder.Build();

// 必须在管道最前面，后续中间件与视图才能拿到真实的 https 协议与客户端 IP
app.UseForwardedHeaders();

// 门户语言自动判断：按 Accept-Language / Cookie 决定是否跳到 /en
app.UseMiddleware<CodeMaster.WebApi.Localization.PortalLanguageMiddleware>();

// 启动任务调度器
var schedulerServer = app.Services.GetRequiredService<CodeMaster.Infrastructure.TaskScheduling.ITaskSchedulerServer>();
await schedulerServer.StartTaskScheduleAsync();

// 加载所有启用的任务
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
    var tasks = await db.Queryable<SysTask>()
        .Where(t => t.Status == 0)
        .ToListAsync();

    foreach (var task in tasks)
    {
        await schedulerServer.AddTaskScheduleAsync(task);
    }

    Console.WriteLine($"已加载 {tasks.Count} 个启用的任务");
}

// 配置HTTP请求管道
var swaggerEnabled = app.Environment.IsDevelopment() || app.Configuration.GetValue("Swagger:Enabled", false);
if (swaggerEnabled)
{
    // 为没有 HttpMethod 特性的 Action 自动设置 HTTP Method（必须在 UseSwagger 之前调用）
    app.AutoHttpMethodIfActionNoBind();

    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "CodeMaster API V1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "CodeMaster API文档";
    });
}

// 开发环境不使用 HTTPS 重定向
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseCors("AllowAll");

// 启用静态文件服务（用于文件上传下载）
var webRootPath = app.Environment.WebRootPath;
if (string.IsNullOrWhiteSpace(webRootPath))
    webRootPath = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
Directory.CreateDirectory(webRootPath);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(webRootPath)
});

app.UseBusinessExceptionHandling();

// HTTP请求日志中间件
app.UseRequestLogging();

// MCP tokens are validated before JWT authentication so API tools can reuse the normal user/tenant pipeline.
app.UseMiddleware<CodeMaster.WebApi.Middleware.McpTokenAuthenticationMiddleware>();

// Authentication must run before tenant resolution so JWT TenantId is available.
app.UseAuthentication();
app.UseMiddleware<TenantMiddleware>();
app.UseDataPermission();
app.UseAuthorization();
app.MapControllers();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// 映射 SignalR Hub
app.MapHub<CodeMaster.Infrastructure.SignalR.NotificationHub>("/hubs/notification");


// 启动信息
Console.WriteLine("===========================================");
Console.WriteLine("  CodeMaster API 启动成功！");
Console.WriteLine($"  环境: {app.Environment.EnvironmentName}");
if (swaggerEnabled)
{
    Console.WriteLine($"  Swagger: https://localhost:5001/swagger");
}
else
{
    Console.WriteLine("  Swagger: disabled");
}
Console.WriteLine("===========================================");

app.Run();

static string MaskConnectionString(string connectionString)
{
    var parts = connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    for (var i = 0; i < parts.Length; i++)
    {
        var separatorIndex = parts[i].IndexOf('=');
        if (separatorIndex <= 0)
        {
            continue;
        }

        var key = parts[i][..separatorIndex];
        if (key.Equals("Password", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("Pwd", StringComparison.OrdinalIgnoreCase))
        {
            parts[i] = $"{key}=***";
        }
    }

    return string.Join(';', parts);
}
