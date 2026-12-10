namespace CodeMaster.WebApi.Localization;

/// <summary>
/// 门户站点（官网 / 下载 / 联系 / 注册）的文案表，每个键同时保存简体中文与英文。
/// 新增文案时在这里加一行，视图用 <c>@L["key"]</c> 取用；缺键会直接返回键名，方便发现漏翻。
/// </summary>
public static class PortalText
{
    private static readonly Dictionary<string, (string Zh, string En)> Entries = new(StringComparer.Ordinal)
    {
        // ---------- 公共布局 ----------
        ["layout.brand.home"] = ("CodeMaster 首页", "CodeMaster home"),
        ["layout.nav.primary"] = ("主导航", "Primary navigation"),
        ["layout.nav.workflow"] = ("工作流", "Workflow"),
        ["layout.nav.agent"] = ("Agent", "Agent"),
        ["layout.nav.features"] = ("能力", "Capabilities"),
        ["layout.nav.architecture"] = ("架构", "Architecture"),
        ["layout.nav.download"] = ("下载", "Download"),
        ["layout.nav.community"] = ("社区", "Community"),
        ["layout.nav.api"] = ("API", "API"),
        ["layout.nav.app"] = ("前端入口", "Open app"),
        ["layout.nav.console"] = ("控制台", "Console"),
        ["layout.nav.login"] = ("登录", "Sign in"),
        ["layout.nav.register"] = ("注册", "Sign up"),
        ["layout.footer.tagline"] = ("面向 .NET 与 Vue 团队的 AI 原生快速开发平台。", "AI-native rapid development platform for .NET and Vue teams."),
        ["layout.footer.community"] = ("社区", "Community"),
        ["layout.footer.contact"] = ("联系我们", "Contact"),
        ["layout.footer.sitemap"] = ("站点地图", "Sitemap"),
        ["layout.footer.download"] = ("下载", "Download"),
        ["layout.lang.switch"] = ("EN", "中文"),
        ["layout.lang.switch.title"] = ("Switch to English", "切换到中文"),

        // ---------- 首页 ----------
        ["home.title"] = ("CodeMaster - 从低代码工具到 AI 原生 .NET 开发平台", "CodeMaster - From low-code tooling to an AI-native .NET platform"),
        ["home.description"] = (
            "CodeMaster 是支持私有化部署的 .NET 10 + Vue 3 开发平台，提供干净框架导出、动态 API、EF 迁移、完整 Element Plus 可视化设计、MCP 与内置 Agent。",
            "CodeMaster is a self-hostable .NET 10 + Vue 3 development platform with clean framework export, dynamic APIs, EF migrations, a complete Element Plus visual designer, MCP and a built-in Agent."),
        ["home.keywords"] = (
            "CodeMaster,.NET 10,Vue 3,低代码平台,AI Agent,智能体,动态API,代码生成,权限生成,EF迁移,Element Plus,MCP,Codex,Claude Code,Tauri,私有化部署",
            "CodeMaster,.NET 10,Vue 3,low-code platform,AI Agent,dynamic API,code generation,permission generation,EF migrations,Element Plus,MCP,Codex,Claude Code,Tauri,self-hosted"),
        ["home.eyebrow"] = ("Data-driven engineering platform", "Data-driven engineering platform"),
        ["home.slogan"] = ("数据定义一次，工程生成始终。", "Define the data once. Generate the engineering forever."),
        ["home.lead"] = (
            "CodeMaster 把项目、模块、实体、字段、关系与模板整理成一份工程蓝图，再驱动 API、权限、迁移、页面和前后端代码持续产出。生成的是真实代码，而不是演示页。",
            "CodeMaster turns projects, modules, entities, fields, relations and templates into a single engineering blueprint, then keeps producing APIs, permissions, migrations, pages and full-stack code from it. What you get is real source code, not a demo page."),
        ["home.cta.start"] = ("开始使用", "Get started"),
        ["home.cta.download"] = ("下载客户端", "Download client"),
        ["home.cta.api"] = ("API 文档", "API docs"),
        ["home.version.pending"] = ("等待上传最新版", "No build uploaded yet"),
        ["home.version.latest"] = ("最新版 v{0}", "Latest v{0}"),
        ["home.version.milestone"] = ("里程碑 v{0} · 全平台", "Milestone v{0} · all platforms"),
        ["home.stats.metadata.dt"] = ("元数据驱动", "Metadata-driven"),
        ["home.stats.metadata.dd"] = ("实体、字段、关系、模板", "Entities, fields, relations, templates"),
        ["home.stats.mode.dt"] = ("全量 + 增量", "Full + incremental"),
        ["home.stats.mode.dd"] = ("一次成型，持续演进", "Ship once, evolve continuously"),
        ["home.stats.code.dt"] = ("真实代码", "Real code"),
        ["home.stats.code.dd"] = ("可阅读、调试、独立部署", "Readable, debuggable, independently deployable"),
        ["home.stats.private.dt"] = ("私有化部署", "Self-hosted"),
        ["home.stats.private.dd"] = ("源码、模型与数据自持", "Your own source, models and data"),

        ["home.blueprint.eyebrow"] = ("One blueprint, every artifact", "One blueprint, every artifact"),
        ["home.blueprint.title"] = ("一份元数据，贯通 API、权限、数据库与前端", "One metadata model that drives APIs, permissions, database and UI"),
        ["home.blueprint.lead"] = (
            "实体结构一旦定义，CodeMaster 就按同一套约定持续产出工程产物。之后字段、排序、子表和模板的任何变化，都能再次进入可重复执行的生成链路。",
            "Once an entity is defined, CodeMaster keeps producing engineering artifacts from the same conventions. Any later change to fields, ordering, child tables or templates re-enters the same repeatable generation pipeline."),
        ["home.blueprint.source.title"] = ("定义蓝图", "Define the blueprint"),
        ["home.blueprint.source.desc"] = ("项目 · 模块 · 实体 · 字段 · 关联 · 控件属性", "Project · module · entity · field · relation · control properties"),
        ["home.token.project"] = ("项目", "Project"),
        ["home.token.module"] = ("模块", "Module"),
        ["home.token.entity"] = ("实体", "Entity"),
        ["home.token.field"] = ("字段", "Field"),
        ["home.token.relation"] = ("关系", "Relation"),
        ["home.token.template"] = ("模板", "Template"),
        ["home.blueprint.engine"] = ("CodeGen 引擎", "CodeGen engine"),
        ["home.blueprint.engine.desc"] = ("约定推导 · 全量/增量", "Convention-driven · full / incremental"),
        ["home.blueprint.out1.title"] = ("动态 API 与权限", "Dynamic APIs and permissions"),
        ["home.blueprint.out1.desc"] = (
            "服务自动注册为 REST 接口，菜单、权限、按钮与租户范围同步生成。",
            "Services register themselves as REST endpoints; menus, permissions, buttons and tenant scope are generated alongside."),
        ["home.blueprint.out2.title"] = ("数据库迁移与种子", "Database migrations and seed data"),
        ["home.blueprint.out2.desc"] = (
            "EF Core Migrator 建表建库，初始化菜单、字典、语言与基础数据。",
            "The EF Core Migrator creates the schema and seeds menus, dictionaries, languages and baseline data."),
        ["home.blueprint.out3.title"] = ("前后端代码", "Backend and frontend code"),
        ["home.blueprint.out3.desc"] = (
            "领域实体、DTO、服务、API 调用、查询列表、编辑与详情页一次输出。",
            "Domain entities, DTOs, services, API clients, query lists, edit and detail pages in a single pass."),
        ["home.blueprint.out4.title"] = ("独立部署工程", "Independently deployable project"),
        ["home.blueprint.out4.desc"] = (
            "生成项目自带源码与迁移，可单独开发、构建、测试与交付。",
            "Generated projects ship with their own source and migrations, ready to develop, build, test and deliver on their own."),

        ["home.features.export.title"] = ("干净框架导出", "Clean framework export"),
        ["home.features.export.desc"] = (
            "从 CodeMaster 当前源码导出纯净模板，剥离平台元数据与历史迁移，新项目可独立维护。",
            "Export a clean template from the current CodeMaster source, with platform metadata and historical migrations stripped out, so the new project can be maintained on its own."),
        ["home.features.designer.title"] = ("完整页面设计器", "Full page designer"),
        ["home.features.designer.desc"] = (
            "基于 Element Plus 的拖拽设计。稳定节点 ID 让布局、脚本与 Agent 修改可以持续重放。",
            "Drag-and-drop design built on Element Plus. Stable node IDs let layout, script and Agent edits replay consistently."),
        ["home.features.agent.title"] = ("MCP + 内置 Agent", "MCP + built-in Agent"),
        ["home.features.agent.desc"] = (
            "Codex、Claude Code 通过 MCP 协作；内置 Agent 读取蓝图、提交审批、执行生成并做真实构建验证。",
            "Codex and Claude Code collaborate through MCP; the built-in Agent reads the blueprint, submits changes for approval, runs generation and validates with a real build."),
        ["home.features.enterprise.title"] = ("企业基础能力", "Enterprise foundation"),
        ["home.features.enterprise.desc"] = (
            "用户、角色、部门、多租户、数据权限、字典、多语言、定时任务与 SignalR 通知开箱即用。",
            "Users, roles, departments, multi-tenancy, data permissions, dictionaries, localization, scheduled tasks and SignalR notifications out of the box."),

        // Agent 的定位：AI 维护字段结构，代码由生成器统一产出。这部分刻意与「AI 直接写代码」做对照。
        ["home.agent.card.title"] = ("Agent 设计结构，不直接写代码", "Agent designs structure, not code"),
        ["home.agent.card.desc"] = (
            "内置 Agent 与 MCP 客户端只改元数据：项目、实体、字段、关系、视图。代码统一由 CodeMaster 生成器产出。",
            "Built-in Agent and MCP clients only edit metadata: projects, entities, fields, relations and views. Code is produced by the CodeMaster generator."),
        ["home.agent.eyebrow"] = ("AGENT MODE", "AGENT MODE"),
        ["home.agent.title"] = ("让 AI 设计结构，让 CodeMaster 生成代码", "Let AI design the structure. Let CodeMaster write the code."),
        ["home.agent.lead"] = (
            "大多数 AI 编码工具把自然语言直接翻译成代码，产物是一次性的。CodeMaster 反过来：AI 只负责把需求变成字段结构，代码交给生成器。所以每次生成都一致、可回溯、可增量。",
            "Most AI coding tools translate natural language straight into code, and the output is disposable. CodeMaster flips it: AI turns requirements into field structure, and the generator owns the code. Every generation stays consistent, traceable and incremental."),
        ["home.agent.table.dimension"] = ("对比维度", "Dimension"),
        ["home.agent.table.legacy"] = ("传统 Agent 编码", "Traditional AI coding"),
        ["home.agent.table.cm"] = ("CodeMaster 的 Agent", "CodeMaster's Agent"),
        ["home.agent.row1.k"] = ("AI 的产出", "What the AI produces"),
        ["home.agent.row1.legacy"] = ("代码文件，一次性的", "Code files, one-off"),
        ["home.agent.row1.cm"] = ("项目、实体、字段等结构化定义", "Structured definitions: projects, entities, fields"),
        ["home.agent.row2.k"] = ("代码由谁写", "Who writes the code"),
        ["home.agent.row2.legacy"] = ("模型逐行生成", "The model writes it line by line"),
        ["home.agent.row2.cm"] = ("CodeMaster 生成器统一产出", "The CodeMaster generator, from one blueprint"),
        ["home.agent.row3.k"] = ("一致性", "Consistency"),
        ["home.agent.row3.legacy"] = ("同一需求两次生成可能不同", "Same request can yield different code twice"),
        ["home.agent.row3.cm"] = ("同一份定义永远生成同一份代码", "One definition always produces the same code"),
        ["home.agent.row4.k"] = ("改一个字段", "Adding a field"),
        ["home.agent.row4.legacy"] = ("重写相关业务逻辑，容易漏", "Rewrite business logic and hope nothing is missed"),
        ["home.agent.row4.cm"] = ("改一行定义，生成器知道要动哪些文件", "Change one definition; the generator knows which files to touch"),
        ["home.agent.row5.k"] = ("如何审阅", "How to review"),
        ["home.agent.row5.legacy"] = ("读 diff，猜模型为什么这么写", "Read the diff and guess the model's intent"),
        ["home.agent.row5.cm"] = ("先看结构化变更集，审批后再落地", "Review a structured change set, approve, then apply"),
        ["home.agent.flow.1"] = ("自然语言描述需求", "Describe the requirement"),
        ["home.agent.flow.2"] = ("Agent 维护字段结构", "Agent maintains the field structure"),
        ["home.agent.flow.3"] = ("人工审批变更集", "Human approves the change set"),
        ["home.agent.flow.4"] = ("CodeMaster 生成代码", "CodeMaster generates the code"),
        ["home.agent.flow.5"] = ("真实构建验证", "Real build validation"),
        ["home.agent.shot.alt"] = (
            "Agent 工作台：左侧项目列表、右上历史对话、下方对话区与四步交付流程",
            "Agent workspace: projects on the left, conversation history on the top right, chat below and the four-step delivery flow"),

        ["home.gallery.template.title"] = ("项目与模板", "Projects and templates"),
        ["home.gallery.template.caption"] = (
            "页面、控件与子表模板可在线维护，并通过迁移和更新脚本保持环境一致。",
            "Page, control and child-table templates are maintained online and kept consistent across environments through migrations and update scripts."),
        ["home.gallery.template.alt"] = ("CodeMaster 页面模板与控件模板配置界面", "CodeMaster page and control template configuration"),
        ["home.gallery.designer.title"] = ("实体页面设计器", "Entity page designer"),
        ["home.gallery.designer.caption"] = (
            "直接查看组件树、页面结构和脚本区段，完成细粒度页面调整。",
            "Inspect the component tree, page structure and script sections to make fine-grained adjustments."),
        ["home.gallery.designer.alt"] = ("CodeMaster 实体页面设计器", "CodeMaster entity page designer"),
        ["home.gallery.entity.title"] = ("从实体到代码", "From entity to code"),
        ["home.gallery.entity.caption"] = (
            "围绕实体执行设计、增量生成、全量生成、菜单和多语言同步。",
            "Design, incrementally generate, fully regenerate, and sync menus and translations around each entity."),
        ["home.gallery.entity.alt"] = ("CodeMaster 项目实体管理与代码生成操作界面", "CodeMaster entity management and code generation"),

        ["home.arch.eyebrow"] = ("Architecture", "Architecture"),
        ["home.arch.title"] = ("标准技术栈，生成物可以独立演进", "A standard stack, and output that can evolve on its own"),
        ["home.arch.lead"] = (
            "平台与生成项目共用同一套约定，不依赖私有运行时。哪天不再用 CodeMaster，工程照样能构建、部署和继续开发。",
            "The platform and generated projects share the same conventions with no proprietary runtime. Stop using CodeMaster and your project still builds, deploys and keeps evolving."),
        ["home.arch.backend.title"] = ("后端", "Backend"),
        ["home.arch.backend.desc"] = (
            ".NET 10 / ASP.NET Core。动态 API、JWT 与权限策略、SqlSugar 数据访问、SignalR 通知，按约定自动注册。",
            ".NET 10 / ASP.NET Core. Dynamic APIs, JWT and permission policies, SqlSugar data access and SignalR notifications register themselves by convention."),
        ["home.arch.frontend.title"] = ("前端", "Frontend"),
        ["home.arch.frontend.desc"] = (
            "Vue 3 + Element Plus + Vite。路由、菜单与按钮权限同步生成，页面模板可以在线维护。",
            "Vue 3 + Element Plus + Vite. Routes, menus and button permissions are generated together, and page templates stay editable online."),
        ["home.arch.data.title"] = ("数据", "Data"),
        ["home.arch.data.desc"] = (
            "EF Core Migrator 负责建表与种子数据，SQLite、MySQL、PostgreSQL、SQL Server 均可切换。",
            "The EF Core Migrator owns schema creation and seed data, with SQLite, MySQL, PostgreSQL and SQL Server all switchable."),
        ["home.arch.integration.title"] = ("集成", "Integration"),
        ["home.arch.integration.desc"] = (
            "MCP Server 对接 Codex、Claude Code；Tauri 桌面端承载本地 Agent 与项目初始化。",
            "The MCP Server connects to Codex and Claude Code; the Tauri desktop app hosts the local Agent and project initialization."),

        ["home.faq.eyebrow"] = ("FAQ", "FAQ"),
        ["home.faq.title"] = ("关于 CodeMaster", "About CodeMaster"),
        ["home.faq.q1"] = ("CodeMaster 和传统后台管理框架有什么不同？", "How is CodeMaster different from a traditional admin framework?"),
        ["home.faq.a1"] = (
            "传统后台框架提供一套现成模块；CodeMaster 关注持续生产能力。元数据、动态 API、迁移、模板、全量与增量生成、MCP 与本地客户端共同组成一条可反复运行的工程链路。",
            "Traditional admin frameworks hand you a set of ready-made modules; CodeMaster focuses on continuous production capacity. Metadata, dynamic APIs, migrations, templates, full and incremental generation, MCP and the local client together form one repeatable engineering pipeline."),
        ["home.faq.q2"] = ("生成出来的项目是否依赖 CodeMaster？", "Do generated projects depend on CodeMaster?"),
        ["home.faq.a2"] = (
            "不依赖。生成项目拥有独立源码、数据库迁移和运行配置，可以单独开发、部署和交付；CodeMaster 负责生产和更新工程，不是业务系统的运行时前置条件。",
            "No. Generated projects own their source, database migrations and runtime configuration, and can be developed, deployed and delivered on their own. CodeMaster produces and updates the project; it is not a runtime prerequisite."),
        ["home.faq.q3"] = ("CodeMaster 支持私有化部署吗？", "Does CodeMaster support self-hosting?"),
        ["home.faq.a3"] = (
            "支持。平台服务、前端、数据库、模板、Agent 供应商配置与生成项目都可以部署在自己的服务器或内网环境。",
            "Yes. Platform services, the frontend, databases, templates, Agent provider configuration and generated projects can all run on your own servers or inside your intranet."),
        ["home.faq.q4"] = ("CodeMaster Agent 和普通代码助手有什么不同？", "How is the CodeMaster Agent different from a coding assistant?"),
        ["home.faq.a4"] = (
            "普通代码助手主要根据当前文件猜测修改；CodeMaster Agent 先绑定项目，读取完整业务蓝图，再提交结构化变更等待审批，执行后触发真实生成与构建验证。",
            "A coding assistant mostly guesses from the file in front of it. The CodeMaster Agent binds to a project first, reads the full business blueprint, submits structured changes for approval, then triggers real generation and build validation."),

        ["home.cta.eyebrow"] = ("Start building", "Start building"),
        ["home.cta.title"] = ("从第一个实体开始，生成你的业务系统", "Start with your first entity and generate a real business system"),
        ["home.cta.lead"] = (
            "使用 Web 平台管理模型，通过 MCP 连接 Codex、Claude Code，或直接让内置 Agent 按项目规则完成建模、页面优化、生成与构建。",
            "Model in the web platform, connect Codex or Claude Code through MCP, or let the built-in Agent handle modeling, page refinement, generation and builds under your project rules."),
        ["home.cta.create"] = ("创建账号", "Create an account"),
        ["home.cta.download.client"] = ("下载 CodeMaster", "Download CodeMaster"),
        ["home.cta.github"] = ("GitHub 仓库", "GitHub repository"),
        ["home.cta.gitee"] = ("Gitee 仓库", "Gitee repository"),

        // ---------- 下载页 ----------
        ["download.title"] = ("下载 CodeMaster - 全平台客户端、源码和示例项目", "Download CodeMaster - client for every OS, source and sample projects"),
        ["download.description"] = (
            "下载 CodeMaster 客户端（Windows / macOS / Linux）、源码和示例项目，开始体验 .NET + Vue + MCP 代码生成工作流。",
            "Download the CodeMaster client for Windows, macOS and Linux, plus source code and sample projects to try the .NET + Vue + MCP code generation workflow."),
        ["download.eyebrow"] = ("Download", "Download"),
        ["download.h1"] = ("下载 CodeMaster", "Download CodeMaster"),
        ["download.lead"] = (
            "同一份 Tauri 客户端，覆盖 Windows、macOS 和 Linux。装好就能加载 CodeMaster 前端，并调用本地启动、路径与进程能力。",
            "One Tauri client for Windows, macOS and Linux. Install it to load the CodeMaster frontend and use local startup, path and process capabilities."),
        ["download.milestone.badge"] = ("里程碑版本", "Milestone release"),
        ["download.release.summary"] = ("{0} 个平台 · {1} 个安装包", "{0} platforms · {1} packages"),
        ["download.platforms.title"] = ("全平台客户端", "Clients for every platform"),
        ["download.platforms.lead"] = (
            "Windows 用安装包，macOS 用 DMG，Linux 提供 deb 与免安装的 AppImage；文件名里带架构，选对应自己机器的即可。",
            "Installer on Windows, DMG on macOS, deb and portable AppImage on Linux. The architecture is in the file name - pick the one that matches your machine."),
        ["download.platform.windows"] = ("Windows", "Windows"),
        ["download.platform.windows.hint"] = ("Windows 10 / 11 · x64 安装包", "Windows 10/11 · x64 installer"),
        ["download.platform.windows.note"] = ("首次运行若出现 SmartScreen 提示，点「更多信息 → 仍要运行」。安装包自带 Tauri 自动更新清单。", "If SmartScreen appears on first run, choose \"More info -> Run anyway\". The installer also feeds the Tauri updater manifest."),
        ["download.platform.macos"] = ("macOS", "macOS"),
        ["download.platform.macos.hint"] = ("macOS 11+ · Apple Silicon 与 Intel", "macOS 11+ · Apple Silicon and Intel"),
        ["download.platform.macos.note"] = ("打开 DMG 后把 CodeMaster 拖进「应用程序」。首次启动需在「系统设置 → 隐私与安全性」里允许。", "Open the DMG and drag CodeMaster into Applications. Allow it under System Settings -> Privacy & Security on first launch."),
        ["download.platform.linux"] = ("Linux", "Linux"),
        ["download.platform.linux.hint"] = ("deb 安装包与免安装 AppImage", "deb packages and portable AppImage"),
        ["download.platform.linux.note"] = ("deb：sudo apt install ./CodeMaster_v*.deb。AppImage：chmod +x 后直接运行，需要 libwebkit2gtk-4.1。", "deb: sudo apt install ./CodeMaster_v*.deb. AppImage: chmod +x and run - requires libwebkit2gtk-4.1."),
        ["download.source.title"] = ("Source Code", "Source Code"),
        ["download.source.desc"] = ("包含 WebApi、Vue、Migrator、MCP Server、Client 和测试项目。", "Includes WebApi, Vue, Migrator, MCP Server, Client and the test projects."),
        ["download.source.button"] = ("打开 GitHub 仓库", "Open the GitHub repository"),
        ["download.demo.title"] = ("Demo Project", "Demo Project"),
        ["download.demo.desc"] = ("示例订单系统，用于验证初始化、全量生成、增量生成和启动流程。", "A sample order system used to validate initialization, full generation, incremental generation and startup."),
        ["download.demo.button"] = ("等待示例包", "Sample package coming soon"),

        // ---------- 联系页 ----------
        ["contact.title"] = ("联系我们 - CodeMaster", "Contact - CodeMaster"),
        ["contact.description"] = (
            "加入 CodeMaster 交流群，或通过邮箱、Gitee / GitHub Issue 反馈问题、咨询私有化部署。",
            "Join the CodeMaster community, or reach out by email, Gitee or GitHub issues for questions and self-hosting enquiries."),
        ["contact.eyebrow"] = ("Contact", "Contact"),
        ["contact.h2"] = ("联系我们", "Contact us"),
        ["contact.lead"] = (
            "遇到问题优先提 Issue，附上版本号、完整报错和复现步骤，定位会快很多；日常交流可以进群。",
            "Open an issue first when you hit a problem, with the version, the full error output and reproduction steps; that gets it diagnosed much faster. For day-to-day chat, join a group."),
        ["contact.qq.title"] = ("QQ 群", "QQ group"),
        ["contact.qq.alt"] = ("CodeMaster QQ 群二维码", "CodeMaster QQ group QR code"),
        ["contact.qq.number"] = ("群号：", "Group number: "),
        ["contact.qq.note"] = ("QQ 群二维码长期有效，也可以直接搜索群号加入。", "The QQ group QR code stays valid; you can also search for the group number."),
        ["contact.wechat.title"] = ("微信群", "WeChat group"),
        ["contact.wechat.alt"] = ("CodeMaster 微信群二维码", "CodeMaster WeChat group QR code"),
        ["contact.wechat.note"] = (
            "微信群二维码 7 天过期，失效请在 Gitee / GitHub 提 Issue 获取新码。",
            "The WeChat group QR code expires every 7 days. If it stops working, open a Gitee / GitHub issue for a fresh one."),
        ["contact.pending.title"] = ("交流群筹备中", "Community groups coming soon"),
        ["contact.pending.desc"] = ("群二维码还没放上来。在那之前，Issue 是最快的反馈方式。", "The group QR codes are not up yet. Until then, issues are the fastest way to reach us."),
        ["contact.email.title"] = ("邮箱", "Email"),
        ["contact.email.note"] = ("适合商务合作、私有化部署咨询。", "Best for business partnerships and self-hosting enquiries."),
        ["contact.issue.title"] = ("Issue", "Issues"),
        ["contact.issue.note"] = (
            "生成项目编译失败时，请附完整的 dotnet build / npm run build 输出。",
            "If a generated project fails to build, include the full dotnet build / npm run build output."),

        // ---------- 注册页 ----------
        ["register.title"] = ("注册 CodeMaster 账号", "Create a CodeMaster account"),
        ["register.description"] = (
            "使用邮箱验证码注册 CodeMaster 账号，或通过 GitHub 登录并绑定到同一套 CodeMaster 用户体系。",
            "Sign up with an email verification code, or sign in with GitHub and bind it to the same CodeMaster user account."),
        ["register.eyebrow"] = ("Account", "Account"),
        ["register.h1"] = ("加入 CodeMaster", "Join CodeMaster"),
        ["register.lead"] = (
            "邮箱注册和 GitHub 登录都会绑定到同一个 CodeMaster 用户体系。后续论坛、下载、反馈和后台权限都复用这套账号。",
            "Email sign-up and GitHub login both bind to the same CodeMaster user account, which the forum, downloads, feedback and admin permissions all reuse."),
        ["register.li1"] = ("邮箱验证码注册", "Email verification code sign-up"),
        ["register.li2"] = ("GitHub OAuth 登录", "GitHub OAuth login"),
        ["register.li3"] = ("论坛账号天然复用", "Shared with the community forum"),
        ["register.email"] = ("邮箱", "Email"),
        ["register.send"] = ("发送验证码", "Send code"),
        ["register.code"] = ("验证码", "Verification code"),
        ["register.code.placeholder"] = ("6 位验证码", "6-digit code"),
        ["register.nickname"] = ("昵称", "Display name"),
        ["register.nickname.placeholder"] = ("你的昵称", "Your display name"),
        ["register.password"] = ("密码", "Password"),
        ["register.password.placeholder"] = ("至少 6 位", "At least 6 characters"),
        ["register.submit"] = ("注册并登录", "Sign up and sign in"),
        ["register.github"] = ("使用 GitHub 登录", "Sign in with GitHub"),
        ["register.hint"] = ("已经注册过？", "Already registered?"),
        ["register.hint.link"] = ("直接登录", "Sign in"),
        ["register.js.sending"] = ("正在发送验证码...", "Sending the verification code..."),
        ["register.js.sent"] = (
            "验证码已发送，请查看邮箱。开发环境可能会输出到后端日志。",
            "Code sent - check your inbox. In development it may also be written to the backend log."),
        ["register.js.creating"] = ("正在创建账号...", "Creating your account..."),
        ["register.js.failed"] = ("注册失败", "Sign-up failed"),

        // 注册成功后的 MCP 配置引导
        ["register.done.title"] = ("账号已创建", "Account created"),
        ["register.done.lead"] = (
            "你的 MCP token 已经自动生成。它只显示这一次，先复制保存好，再粘贴到 WorkBuddy、Qoder 或 DeepSeek Harness 里。",
            "Your MCP token has been generated. It is shown only once - copy it now, then paste it into WorkBuddy, Qoder or DeepSeek Harness."),
        ["register.done.token.label"] = ("MCP token", "MCP token"),
        ["register.done.token.copy"] = ("复制 token", "Copy token"),
        ["register.done.token.copied"] = ("已复制", "Copied"),
        ["register.done.token.warning"] = (
            "离开这个页面后无法再次查看明文；忘记时可去个人中心撤销并重建。",
            "The plain token cannot be viewed again. Revoke and create a new one in your profile if lost."),
        ["register.done.tab.workbuddy"] = ("WorkBuddy", "WorkBuddy"),
        ["register.done.tab.qoder"] = ("Qoder", "Qoder"),
        ["register.done.tab.dsh"] = ("DeepSeek Harness", "DeepSeek Harness"),
        ["register.done.hint.workbuddy"] = (
            "安装 CodeMaster 插件后，把下面这句发给助手即可完成登录。",
            "Install the CodeMaster plugin, then send this line to the assistant to sign in."),
        ["register.done.hint.qoder"] = (
            "把这段配置加到 Qoder 的 MCP 设置，再把下面这句发给助手完成登录。",
            "Add this configuration to Qoder's MCP settings, then send the line below to the assistant to sign in."),
        ["register.done.hint.dsh"] = (
            "先启用 DSH 的 MCP 客户端插件并导入这段配置，再把下面这句发给助手完成登录。",
            "Enable DSH's MCP client plugin and import this configuration, then send the line below to the assistant to sign in."),
        ["register.done.loginline"] = (
            "请帮我连接 CodeMaster，serverBaseUrl={server}，MCP token={token}。",
            "Connect me to CodeMaster: serverBaseUrl={server}, MCP token={token}."),
        ["register.done.copy.config"] = ("复制这段配置", "Copy this configuration"),
        ["register.done.enter"] = ("进入控制台", "Open console"),
        ["register.js.token.missing"] = (
            "账号已创建，但自动发放 token 失败。你可以去个人中心手动创建 MCP token。",
            "Account created, but automatic token issuance failed. Create an MCP token manually in your profile."),
        ["register.js.copy.failed"] = ("复制失败，请手动选中复制", "Copy failed - please select and copy manually")
    };

    /// <summary>内置默认文案：首次建表时写入翻译表，数据库不可用时也用它兜底。</summary>
    public static IEnumerable<KeyValuePair<string, (string Zh, string En)>> AllEntries => Entries;

    public static string Get(string culture, string key)
    {
        if (!Entries.TryGetValue(key, out var entry))
        {
            return key;
        }

        return PortalCulture.IsEnglish(culture) ? entry.En : entry.Zh;
    }
}
