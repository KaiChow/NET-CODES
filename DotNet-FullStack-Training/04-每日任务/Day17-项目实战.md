# Day 17：把实体拆成表、生成并审查 Migration

## 1. 今天让项目多出什么

今天把 Day 16 的字段清单变成**数据库能认的东西**：一张 ER 图、四个实体对应的表结构（列类型、可空性、主外键、索引），以及一条生成好但**尚未应用到数据库**的 InitialCreate Migration。

**看到什么算对**：`dotnet ef migrations list` 能列出 `InitialCreate` 且标注 `(Pending)`；打开生成的 `Up` / `Down` 能逐条对上 PRD 第 4 节的字段；用 `dotnet ef migrations script` 生成的 SQL 脚本里能看到四张 `CREATE TABLE`、外键约束和索引，**数据库本身仍是 0 张表**。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 的最右端两格——`DbContext` 的模型配置和 `SQL Server` 的表结构。前三个环节今天不动。

**依赖前一天的哪个可运行结果**：Day 16 的 `dotnet build api/WorkTrackerPro.Api.csproj` 0 错误、`api/Models/` 下四个实体类与两组枚举、`curl /openapi/v1.json` 能拿到文档，以及你写进 `05-学习记录/` 的 5 个决策。字段清单是今天建表的依据，决策记录决定删除方式和时间口径怎么落表；还没写决策就先回去补，别在 Migration 里替自己拍板。

**全局地图（沿用 Day 16，只标今天变化）**：链路不变；数据模型今天从「类」变成「表 + 外键 + 索引」；API 契约表今天仍然一行都不实现。

## 2. 先跑起来（知其然）

**第一步：确认 Day 16 重建的 `api/` 骨架并补齐 EF Core 依赖**（`api/` 是 Day 16 按 `环境基线报告.md` A 节重建的，今天不再重复 `dotnet new webapi`）：

```text
dotnet --info
git status --short
dotnet build api/WorkTrackerPro.Api.csproj
```

看到什么算对：build 0 警告 0 错误，`api/Models/` 下四个实体类文件都在。基线报告 F1 记录 `EF Core 10.0.15` 全套已在 `~/.nuget/packages`，可离线还原，所以今天只加包引用、不升级框架。

编辑 `api/WorkTrackerPro.Api.csproj`，确认 Day 16 对齐的 `Microsoft.AspNetCore.OpenApi` 版本，并补上 EF Core 依赖（版本与训练基线一致，不擅自升级）：

```text
Microsoft.EntityFrameworkCore.SqlServer 10.0.15
Microsoft.EntityFrameworkCore.Design   10.0.15
```

```text
dotnet restore api/WorkTrackerPro.Api.csproj
dotnet build api/WorkTrackerPro.Api.csproj
```

看到什么算对：restore 与 build 都 0 错误（离线还原会有 `NU1900` 警告，基线报告 F2 已在 csproj 加 `<NuGetAudit>false</NuGetAudit>` 处理）。

**第二步：给实体补导航属性、写 DbContext**。Day 16 的四个实体类已在 `api/Models/`，今天只补与表结构直接相关的导航属性并新建 `api/Data/AppDbContext.cs`（下面按文件注释分别复制到对应文件，每个文件都带自己的 `namespace`）：

```csharp
// api/Models/WorkItem.cs
namespace WorkTrackerPro.Api.Models;

public enum WorkItemStatus { Open, InProgress, Done, Cancelled }
public enum WorkItemPriority { Low, Normal, High, Urgent }

public class WorkItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public WorkItemStatus Status { get; set; }
    public WorkItemPriority Priority { get; set; }
    public int? AssigneeId { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<Comment> Comments { get; set; } = new List<Comment>();
    public ICollection<WorkItemLog> Logs { get; set; } = new List<WorkItemLog>();
}

// api/Models/Comment.cs
namespace WorkTrackerPro.Api.Models;

public class Comment
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }
    public string Content { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public WorkItem? WorkItem { get; set; }
}

// api/Data/AppDbContext.cs
using Microsoft.EntityFrameworkCore;
using WorkTrackerPro.Api.Models;

namespace WorkTrackerPro.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<WorkItemLog> Logs => Set<WorkItemLog>();
    public DbSet<TrainingUser> Users => Set<TrainingUser>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<WorkItem>(e =>
        {
            e.ToTable("WorkItem");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).IsRequired().HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Status).HasConversion<int>();      // 落库为 int，口径由决策记录统一
            e.Property(x => x.Priority).HasConversion<int>();
            e.HasOne<TrainingUser>().WithMany()
                .HasForeignKey(x => x.AssigneeId)
                .OnDelete(DeleteBehavior.SetNull);               // 负责人删除后任务仍在
            e.HasIndex(x => new { x.Status, x.CreatedAt });      // 支撑按状态筛选 + 时间排序
            e.HasIndex(x => x.AssigneeId);                      // 支撑按负责人筛选
        });

        b.Entity<Comment>(e =>
        {
            e.ToTable("Comment");
            e.HasKey(x => x.Id);
            e.Property(x => x.Content).IsRequired().HasMaxLength(2000);
            e.HasOne(x => x.WorkItem).WithMany(x => x.Comments)
                .HasForeignKey(x => x.WorkItemId)
                .OnDelete(DeleteBehavior.Cascade);               // 删主表时带走评论，见下方决策分支
            e.HasIndex(x => x.WorkItemId);
        });

        b.Entity<WorkItemLog>(e =>
        {
            e.ToTable("WorkItemLog");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.WorkItemId);
        });

        b.Entity<TrainingUser>(e =>
        {
            e.ToTable("User");
            e.HasKey(x => x.Id);
            e.Property(x => x.DisplayName).IsRequired().HasMaxLength(100);
        });
    }
}
```

在 `api/Program.cs` 注册（连接串按 `环境基线报告.md` G 节放在 `appsettings.Development.json`，该文件被上级 `.gitignore` 忽略，不进版本库；此处不写任何密码或 Token）：

```csharp
using WorkTrackerPro.Api.Data;

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Tracker")));
```

**第三步：生成并审查 Migration，但不执行到数据库**

```text
dotnet ef migrations add InitialCreate --project api/WorkTrackerPro.Api.csproj --output-dir Data/Migrations
dotnet ef migrations list --project api/WorkTrackerPro.Api.csproj --no-build
dotnet ef migrations script --project api/WorkTrackerPro.Api.csproj --no-build -o api/Data/Migrations/InitialCreate.sql
```

看到什么算对：第一条生成 `api/Data/Migrations/<时间戳>_InitialCreate.cs`、`_InitialCreate.Designer.cs` 和 `AppDbContextModelSnapshot.cs`；第二条列出 `InitialCreate (Pending)`；第三条生成 `.sql` 脚本，打开能看到：

```sql
CREATE TABLE [WorkItem] (
    [Id] int NOT NULL IDENTITY,
    [Title] nvarchar(200) NOT NULL,
    [Description] nvarchar(2000) NULL,
    [Status] int NOT NULL,
    [Priority] int NOT NULL,
    [AssigneeId] int NULL,
    [DueDate] datetime2 NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id])
);
CREATE TABLE [Comment] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [Content] nvarchar(2000) NOT NULL,
    [CreatedBy] nvarchar(max) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Comment] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Comment_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_WorkItem_Status_CreatedAt] ON [WorkItem] ([Status], [CreatedAt]);
CREATE INDEX [IX_Comment_WorkItemId] ON [Comment] ([WorkItemId]);
```

`Up` / `Down` 必须逐段看完再往下走（`AGENTS.md` 第 3 节）；`Down` 里应该是 `DROP TABLE` 的逆序。**今天不执行 `dotnet ef database update`**：目标库是 `WorkTrackerPro_Training`，但删除方式与时间口径尚未由你拍板，且任何数据库变更都要按 `04-数据库变更安全提示词.md` 先说明目标与预期变更、等确认后再动。

## 3. 再看为什么（所以然）

**数据流**：拿刚才那段 `OnModelCreating` 看，`HasConversion<int>()`、`HasMaxLength`、`IsRequired` 这些配置不是运行时校验，而是**模型元数据**。EF Core 把当前模型与 `AppDbContextModelSnapshot.cs` 比对，差异才生成 Migration；Migration 再被翻译成 `CREATE TABLE` 脚本。所以链路是 `Fluent API → 模型快照 → Migration Up/Down → SQL 脚本 →（未执行）数据库`。这也解释了为什么 Day 16 说「改模型比改代码贵」：改一个 `HasMaxLength(200)` 会多出一条 `AlterColumn` 迁移，而快照是累积的，来回改会留下一串翻转脚本。

**为什么不写更简单的那种**：新手直觉是「先不管约束，能建表就行」：

```csharp
// 新手直觉版本：不配置外键、不建索引、状态直接存字符串
b.Entity<WorkItem>().Property(x => x.Status).HasConversion<string>();
// 不写 HasOne / HasIndex， Comment 的 WorkItemId 只是普通 int
```

具体崩在哪：

- 没有外键约束时，应用能插入 `WorkItemId = 999` 的孤儿评论；PRD 5.5 要求「删除任务时评论和日志的处理方式必须明确，遵循数据库关系约束」，没外键就没有约束可遵循，Day 24 评论列表会查出不属于任何任务的脏数据。
- 状态存 string 且不加检查约束，PRD 5.2 的「只能取约定枚举值」在数据库层失去防线；任何绕过 API 的脚本都能写入 `"OPEN"`，Day 26 统计按状态分组会多出幽灵分组。
- 不建 `IX_WorkItem_Status_CreatedAt`，Day 19 的「按状态筛选 + 按创建时间排序 + 分页」在数据量上来后变成全表扫描 + 排序；这不是「以后优化」的小事，是表结构定下来就要背的成本。

**失败路径**：Migration 生成失败（模型有循环依赖、导航属性没配对）、`dotnet ef` 找不到 `Design` 包、连接串缺失导致 `migrations list` 报「No database provider has been configured」、`Down` 里漏了 `DROP TABLE` 顺序导致回滚违反外键。前三类在第 5 段给修复，第四类要靠逐段审查 `Up`/`Down` 发现——这也是 `AGENTS.md` 强制审查的原因。

**按 Day 16 决策记录取用的分支写法**（不替你选，两种都给，照自己那条记录用）：

- 决策 1 若是**软删除**：`WorkItem` 加 `bool IsDeleted`，`OnModelCreating` 里加 `e.HasQueryFilter(x => !x.IsDeleted)` 统一过滤；`Comment` 外键用 `DeleteBehavior.Restrict`（删主表被限制，因为行还在）。若是**物理删除**：保持上面 `Cascade`，且 `WorkItemLog` 也要明确是 `Cascade` 还是 `Restrict`，别让两类从表行为不一致。
- 决策 5 若是 **UTC**：所有 `DateTime` 列仍用 `datetime2`，但赋值统一 `DateTime.UtcNow`；若沿用团队既有时间策略，需要在 API 层显式转换，Day 29 联调时前端按同一口径格式化。
- 决策 4 若负责人**必须**：把 `AssigneeId` 改成非可空并给 `IsRequired()`，同时 `.OnDelete(DeleteBehavior.Restrict)`；可空版本则是上面 `SetNull`。

## 4. 自己改一遍

不动 `OnModelCreating` 的骨架，只做同结构的一件事：给 `WorkItemLog` 补完整配置——`ToTable`、`HasKey`、`Action` / `Operator` 长度、`HasOne(...).WithMany(...).HasForeignKey(x => x.WorkItemId)` 和删除行为，再重新生成一次 Migration（用 `dotnet ef migrations remove` 撤掉上一条后重加，或新增一条），看快照与脚本里多出了什么。

**自我检查信号**：新脚本里 `WorkItemLog` 的 `WorkItemId` 是 `NOT NULL` 且带 `FK_` 约束；`IX_WorkItemLog_WorkItemId` 存在；`Down` 里的 `DROP TABLE` 顺序是先删从表再删主表。能说出「为什么索引建在从表外键列上」，就说明看懂了关系与查询方向。卡住时再要提示，这里不给完整答案。

## 5. 预期会踩的坑

**坑 1**
现象：`dotnet ef` 报「无法执行，因为找不到指定的命令或文件」或提示缺少 `Microsoft.EntityFrameworkCore.Design`。
根因：`dotnet-ef` 工具与 `Design` 包是两件事；基线报告 G 节建议用 `.config/dotnet-tools.json` 固定 `dotnet-ef 10.0.15`（与全局已装工具一致），离线环境下不能临时去下新版本。
修复：确认 csproj 里 `Design 10.0.15` 已引用并 `dotnet restore`；工具用本地清单 `dotnet tool restore`，不要 `dotnet tool install --global` 拉最新版。
下次如何识别：`dotnet ef` 命令层面的报错先查工具与 `Design` 包版本是否对齐 `10.0.15`，而不是改代码。

**坑 2**
现象：`dotnet ef migrations list` 报「No database provider has been configured for this DbContext」或 `migrations add` 生成的表结构和预期不符。
根因：`Program.cs` 还没执行到 `AddDbContext`，或 `appsettings.Development.json` 里 `ConnectionStrings:Tracker` 缺失；设计时 EF 会尝试构造 DbContext。
修复：确认 `AddDbContext` 已注册、连接串指向本地训练库 `WorkTrackerPro_Training`（Windows 集成认证，不写密码）；只在 `Development` 环境补该文件，不提交到版本库。
下次如何识别：设计时报错看「DbContext 怎么被构造出来」，运行时报错才看 SQL 与数据。

**坑 3**
现象：`dotnet ef migrations script` 生成的脚本里出现 `AlterColumn` / `DropColumn`，而不是干净的 `CREATE TABLE`。
根因：`AppDbContextModelSnapshot.cs` 是累积快照，之前生成过一次 Migration 又改了模型，差异就基于旧快照算。
修复：训练阶段还没应用到数据库，可以 `dotnet ef migrations remove` 撤掉未应用的迁移、确认快照回到干净状态，再 `migrations add`；已应用到数据库的迁移绝不能这样撤。
下次如何识别：先看 `migrations list` 里是否有 `(Pending)`，Pending 的才允许 remove。

**坑 4**
现象：手滑执行了 `dotnet ef database update`，训练库多了表，随后发现软删除决策还没定。
根因：把「生成脚本」和「应用到数据库」当成一步。
修复：不要删库重建（违反 `AGENTS.md` 破坏性操作禁令）；按 `04-数据库变更安全提示词.md` 说明现状，用一条新的 Migration 补列与查询过滤，保持历史可追溯。
下次如何识别：任何 `update` / `DROP` / 清库前先问「目标库、预期变更、是否已确认」三件事。

## 6. 这一遍留下了什么

现在能独立做的事：把一份实体清单翻译成表结构（列类型、可空性、主外键、索引）；用 Fluent API 表达约束；生成 Migration 并逐段审查 `Up`/`Down`；用 `migrations script` 在不碰数据库的前提下验证将要执行的 SQL。

现在能解释的事：模型快照与 Migration 差异的关系；为什么外键和索引要在建表时定；`HasConversion<int>()` 与状态合法性的关系；软删除决策为什么会改变查询过滤和级联行为；为什么 `Pending` 的迁移才允许 remove。

**还不理解的点**（自己填）：
-
-
