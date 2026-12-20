# Day 14 知识点：EF Core、Entity、DbContext、DbSet、Migration

## 1. EF Core 在链路中的位置与 ORM 原理

EF Core 是 **ORM（对象关系映射）**：把 C# 实体对象与 SQL Server 表行互相映射，让业务层用对象与 LINQ 工作，由它生成 SQL。请求链路至此补齐为 `Browser → Middleware → Routing → Controller → Service → DbContext → SQL Server`（教材 C03/C04 的目标链路）。对标前端用 ORM/请求库拿 JSON 再映射成 TS 类型，EF Core 多做两件事：**把 LINQ 表达式树翻译成 SQL**（Day 6 已讲委托 vs 表达式树的差异），以及**跟踪实体状态并生成写操作**。

用 ORM 的实际收益不只是少写 SQL：所有值都走参数化（天然防止拼接注入，符合仓库规范）、写操作自动包在事务里、模型与数据库结构由 Migration 版本化。代价是要理解它生成的 SQL 与跟踪行为，否则很容易写出「一次请求发几十条 SQL」的代码。EF Core 不替代 SQL 知识——Day 8–10 的索引、SARGable、事务边界在这里全部继续生效。

```csharp
// 同一条 LINQ，作用在 DbSet 上会被翻译成参数化 SQL（示意，完整写法见第 8 节）
// var items = await db.WorkItems
//     .Where(x => x.EstimateHours > 8m)
//     .OrderByDescending(x => x.CreatedAt)
//     .ToListAsync();
// SELECT ... FROM [WorkItems] WHERE [EstimateHours] > @__p_0 ORDER BY [CreatedAt] DESC
```

## 2. 版本与离线约束

环境基线报告记录：目标框架 `net10.0`、`Microsoft.AspNetCore.OpenApi 10.0.15`，本机代理 502 无法访问 nuget.org，EF Core **10.0.15 全套包已在 `~/.nuget/packages` 缓存**，可离线还原。按「以仓库真实版本为准、不追新、不擅自升级依赖」的规则，今天引入的 EF Core 相关包必须对齐 **10.0.15**（`Microsoft.EntityFrameworkCore.SqlServer`、`Microsoft.EntityFrameworkCore.Design` / `Tools`），不能因为模板或文档示例写别的版本就跟着改。项目 csproj 已有 `<NuGetAudit>false</NuGetAudit>` 用于屏蔽离线审计警告，也不要顺手移除。

Migration 命令依赖 `dotnet-ef` 工具（环境报告建议用 `.config/dotnet-tools.json` 固定 10.0.15，与全局已装工具一致）。今天只讲结构与命令，**不在本讲实际对训练库执行 Migration**（仓库规范要求执行前确认目标库、检查 Up/Down、未经授权不做破坏性变更）。

## 3. Entity：映射约定、数据注解与 Fluent API

实体是普通 C# 类（POCO），不继承特定基类。EF Core 按**约定**推断映射：名为 `Id` 或 `<类名>Id` 的属性是主键、`<导航属性名>Id` 是外键、 `string` 默认映射为 `nvarchar(max)` 且可空性由 `Nullable` 上下文决定、`decimal` 默认 `decimal(18,2)`。约定不够用时两种配置方式：

- **数据注解**：`[Key]`、`[Required]`、`[MaxLength(200)]`、`[Column("...")]`、`[Precision(18, 2)]`，写在实体类上，直观但把数据库细节混进实体；
- **Fluent API**：在 `OnModelCreating` 里用 `modelBuilder.Entity<T>(...)` 配置，能力最全（复合键、索引、关系、精度、默认值），公司里通常**以 Fluent API 为主**，实体保持干净。

`Nullable=enable` 下必填字符串要 `= string.Empty;` 初始化（否则编译警告），可空列写 `string?` / `DateTime?` / `int?`；金额一律 `decimal`（字面量带 `m`），并用 `HasPrecision(18, 2)` 与数据库列对齐（Day 7 的 `decimal(18,2)`）。主键 `int` 配 `ValueGeneratedOnAdd()` 对应 `IDENTITY`。

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

public class WorkItem
{
    public int Id { get; set; }                          // 约定主键，ValueGeneratedOnAdd
    public string Title { get; set; } = string.Empty;    // 必填，初始化避警告
    public string? Description { get; set; }             // 可空
    public string Status { get; set; } = string.Empty;   // 取值规则由需求另行确定
    public decimal EstimateHours { get; set; }           // 金额/工时用 decimal
    public int? AssigneeId { get; set; }                 // 可空外键
    public DateTime? DueDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
```

## 4. `DbContext` 原理：工作单元 + 变更跟踪

`DbContext` 是一次**工作单元（Unit of Work）**：它持有数据库连接、变更跟踪器与一级缓存，代表「这一轮业务操作」。`DbSet<T>` 既是查询入口（实现 `IQueryable<T>`，链式 LINQ 只是在构建表达式树），也是「把实体加入跟踪」的入口。每个被查询出来或 `Add` 进来的实体，跟踪器都会存一份**原始值快照**；`SaveChanges` 时 `DetectChanges` 对比当前值与快照，把差异翻译成 `INSERT` / `UPDATE` / `DELETE`。

由此得到关键约束：`DbContext` 必须是 **Scoped**（`AddDbContext` 默认注册为 Scoped，与请求生命周期一致），绝不能 Singleton——一个长生命周期上下文会跨请求累积跟踪的实体，内存持续上涨、快照与并发状态串味（Day 13 的 captive dependency 同理）。也不要在类里手动 `new` 一个上下文长期持有；Service 通过构造函数拿到容器注入的 Scoped 实例，请求结束由容器 Dispose。

```csharp
using Microsoft.EntityFrameworkCore;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<WorkItem> WorkItems => Set<WorkItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkItem>(entity =>
        {
            entity.ToTable("WorkItem");                       // 对齐 Day 7 建的表名
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd(); // IDENTITY
            entity.Property(x => x.Title).IsRequired().HasMaxLength(200);
            entity.Property(x => x.Description).HasColumnType("nvarchar(max)");
            entity.Property(x => x.Status).IsRequired().HasMaxLength(20);
            entity.Property(x => x.EstimateHours).HasPrecision(9, 2);
            entity.Property(x => x.CreatedAt).HasDefaultValueSql("SYSDATETIME()");
            entity.HasIndex(x => x.CreatedAt);                // 对应列表查询的排序列
        });
    }
}
```

## 5. `SaveChangesAsync` 与事务边界

实体在跟踪器里有五种状态：`Added` / `Unchanged` / `Modified` / `Deleted` / `Detached`。`Add` 置为 Added，`Remove` 置为 Deleted，修改跟踪实体的属性后由 `DetectChanges` 标记为 Modified（只更新变化的列，不是整行覆盖）。`SaveChangesAsync()` **把一次调用内所有变更包在同一个数据库事务里**：要么全部提交、要么全部回滚（对应 Day 10 的事务原理），返回值是影响行数，可用来判断「是否真的写到了」。

公司里的写法：先查 → 判断业务条件 → 改属性 → 一次 `SaveChangesAsync`，失败分支给明确结果而不是抛异常当流程控制。不要在循环里反复 `SaveChangesAsync`（每轮都开一个事务、一次往返），先把所有变更攒够再一次提交。需要跨多个 `SaveChanges` 或跨库/外部资源的一致性时，才显式 `BeginTransactionAsync`（Day 40/51 展开）。

```csharp
public static class SaveDemo
{
    // 传入由容器注入的 Scoped 上下文；Service 层方法用 async
    public static async Task<bool> AddAsync(AppDbContext db, string title, decimal hours)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;         // 边界给明确结果

        db.WorkItems.Add(new WorkItem
        {
            Title = title.Trim(),
            EstimateHours = hours,
            Status = "Open",                 // 取值规则由需求另行确定
            CreatedAt = DateTime.UtcNow,
        });

        int affected = await db.SaveChangesAsync();                 // 一次事务、一次往返
        return affected == 1;
    }

    public static async Task<bool> RenameAsync(AppDbContext db, int id, string title)
    {
        var item = await db.WorkItems.FindAsync(id);                // 跟踪查询
        if (item is null) return false;                             // 找不到，明确失败结果

        item.Title = title.Trim();
        item.UpdatedAt = DateTime.UtcNow;
        return await db.SaveChangesAsync() == 1;                    // 只 UPDATE 变化列
    }
}
```

## 6. 连接串与注册

`AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString))` 把上下文与 SQL Server 提供程序注册进容器；连接串从 `builder.Configuration.GetConnectionString("Tracker")` 读（Day 13 配置优先级：环境变量 / `appsettings.Development.json` 覆盖基础配置）。本机是 SQL Server 2025 具名实例、**Windows 集成认证**，连接串不含密码/Token；按仓库规范不输出、不提交密钥，把连接串写在被 `.gitignore` 忽略的 `appsettings.Development.json`，并确认目标是本地训练库 `WorkTrackerPro_Training`（环境基线报告 H4 已确认 Day 14 前不执行任何 Migration / 建表）。

`EnableRetryOnFailure` 可让提供程序对瞬时故障自动重试，但**重试会重放整个事务**，写操作要配合幂等设计，不是随手加的开关。

```csharp
// Program.cs
var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Tracker");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString));       // 默认 Scoped 生命周期

builder.Services.AddControllers();
builder.Services.AddScoped<IWorkItemService, WorkItemService>();
// ...
```

## 7. Migration 原理与操作顺序

Migration 是**模型变化的版本化记录**：EF Core 把当前实体模型与「模型快照」（`AppDbContextModelSnapshot.cs`）对比，生成含 `Up()` / `Down()` 的迁移文件，`Up` 是前进变更、`Down` 是回滚变更；数据库里用 `__EFMigrationsHistory` 表记录已应用过的迁移 ID，`database update` 按未应用的迁移逐个执行。

常用命令是 `dotnet ef migrations add InitialCreate` 与 `dotnet ef database update`；`dotnet ef migrations list` 看已应用状态，`dotnet ef migrations script` 生成 SQL 脚本供审查。按教材 C04 与仓库 `04-数据库变更安全提示词.md`：**生成后必须检查 Up/Down 内容**，执行前确认当前分支与未提交改动、确认连接串指向本地训练库、重要数据先备份；未经明确授权禁止 Drop、清库、删数据或执行不可逆脚本。公司里通常由 CI 或 DBA 用 `migrations script` 生成的 SQL 走审批，而不是让应用启动时自动 `Database.Migrate()`。

```text
dotnet ef migrations add InitialCreate --project api/WorkTrackerPro.Api.csproj
dotnet ef migrations list --project api/WorkTrackerPro.Api.csproj
dotnet ef migrations script --project api/WorkTrackerPro.Api.csproj -o migrate.sql
dotnet ef database update --project api/WorkTrackerPro.Api.csproj
```

## 8. 查询入口：`DbSet` + LINQ → SQL

`DbSet<T>` 实现 `IQueryable<T>`，链式 `Where` / `OrderBy` / `Select` 只是往**表达式树**上加节点，直到 `ToListAsync` / `FirstOrDefaultAsync` / `CountAsync` 才翻译成 SQL 并执行（Day 6 的延迟执行原理在数据库侧同样成立）。翻译不了本地方法（表达式树里没有对应 SQL），所以查询里别调用自己写的 C# 方法；值与参数都会被参数化，天然避免拼接注入。

排查性能时用 `ToQueryString()` 看生成的 SQL（不执行查询），或在日志里开 SQL 日志；这样能直接对照 Day 8–10 的知识检查：有没有 `SELECT *`、条件是否 SARGable、排序列有没有索引、有没有意外多出一条 SQL。`FindAsync` 是特例：它先查**跟踪缓存**，命中就不发 SQL，未命中才按主键查；只适合按主键取单条，不能带条件。

```csharp
public static class QueryDemo
{
    public static async Task Run(AppDbContext db)
    {
        var query = db.WorkItems
            .Where(x => x.EstimateHours > 8m)
            .OrderByDescending(x => x.CreatedAt);

        Console.WriteLine(query.ToQueryString());      // 只看生成的 SQL，不查库

        List<WorkItem> items = await query.ToListAsync();   // 此处才发 SQL
        var one = await db.WorkItems.FindAsync(1);     // 先查跟踪缓存，再按主键查
        Console.WriteLine(items.Count);
        Console.WriteLine(one?.Title ?? "查无此任务");
    }
}
```

## 9. 综合：实体、上下文、注册与一次完整写入

把 Entity、Fluent API、`AddDbContext`、Service 注入、`SaveChangesAsync` 串成从 HTTP 到数据库的完整链路片段。此时 Service 仍是 Day 13 的分层形状，只是把内存仓储换成 `AppDbContext`；所有数据库 I/O 用异步 API（仓库规范要求），金额 `decimal`，可空 `T?`，失败给明确结果。关系映射、`Include`、`AsNoTracking`、分页在 Day 15 展开。

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public interface IWorkItemService
{
    Task<WorkItemResponse?> GetByIdAsync(int id);
    Task<WorkItemResponse> CreateAsync(CreateWorkItemRequest request);
}

public class WorkItemService : IWorkItemService
{
    private readonly AppDbContext _db;
    public WorkItemService(AppDbContext db) => _db = db;      // 注入 Scoped 上下文

    public async Task<WorkItemResponse?> GetByIdAsync(int id)
    {
        var item = await _db.WorkItems.FindAsync(id);
        return item is null ? null : ToResponse(item);         // 找不到返回 null，明确失败结果
    }

    public async Task<WorkItemResponse> CreateAsync(CreateWorkItemRequest request)
    {
        var entity = new WorkItem
        {
            Title = request.Title.Trim(),
            Description = request.Description,
            EstimateHours = request.EstimateHours,
            Status = "Open",
            CreatedAt = DateTime.UtcNow,
        };
        _db.WorkItems.Add(entity);
        await _db.SaveChangesAsync();                          // 数据库生成 Id 后回填实体
        return ToResponse(entity);
    }

    private static WorkItemResponse ToResponse(WorkItem x) => new()
    {
        Id = x.Id, Title = x.Title, Description = x.Description,
        EstimateHours = x.EstimateHours, CreatedAt = x.CreatedAt,
    };
}

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    private readonly IWorkItemService _service;
    public WorkItemsController(IWorkItemService service) => _service = service;

    [HttpGet("{id:int}")]
    public async Task<ActionResult<WorkItemResponse>> GetById(int id)
    {
        var dto = await _service.GetByIdAsync(id);
        return dto is null ? NotFound() : dto;
    }

    [HttpPost]
    public async Task<ActionResult<WorkItemResponse>> Create([FromBody] CreateWorkItemRequest request)
    {
        var dto = await _service.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, dto);
    }
}
```
