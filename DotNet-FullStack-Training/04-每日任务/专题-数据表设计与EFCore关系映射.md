# 专题：数据表设计、表关系与 EF Core 代码建表约束

本专题把两件容易混在一起的事拆开又对上：**数据库里"表是什么、关系是什么、约束是什么"**，以及 **EF Core 里"哪一行代码生成哪一行 DDL"**。所有 C# 与 SQL 都对齐 `WorkTrackerPro.Api` 的真实模型（`WorkItem` / `Comment` / `WorkItemLog` / `TrainingUser`）与 `dotnet ef migrations script` 生成的 SQL Server 脚本；版本沿用 `环境基线报告.md` 的 EF Core 10.0.15、`net10.0`。

```sql
-- 全篇的对照基准：一眼看清"表设计"最终长什么样
CREATE TABLE [WorkItem] (
    [Id] int NOT NULL IDENTITY,
    [Title] nvarchar(200) NOT NULL,
    [Status] int NOT NULL,
    [AssigneeId] int NULL,
    CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_WorkItem_User_AssigneeId] FOREIGN KEY ([AssigneeId]) REFERENCES [User] ([Id]) ON DELETE SET NULL
);
CREATE TABLE [Comment] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [Content] nvarchar(2000) NOT NULL,
    CONSTRAINT [PK_Comment] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Comment_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId]) REFERENCES [WorkItem] ([Id]) ON DELETE CASCADE
);
```

```csharp
// 同一张表在 EF Core 侧的"源代码"：后面每一节都在解释这种一一对应
using Microsoft.EntityFrameworkCore;

protected override void OnModelCreating(ModelBuilder b)
{
    b.Entity<WorkItem>(e =>
    {
        e.HasKey(x => x.Id);                              // → PRIMARY KEY ([Id])
        e.Property(x => x.Title).IsRequired().HasMaxLength(200); // → nvarchar(200) NOT NULL
        e.Property(x => x.Status).HasConversion<int>();   // → int NOT NULL
        e.HasOne<TrainingUser>().WithMany()
            .HasForeignKey(x => x.AssigneeId)             // → FOREIGN KEY ([AssigneeId])
            .OnDelete(DeleteBehavior.SetNull);            // → ON DELETE SET NULL
    });
}
```

## 1. 从业务名词到表：实体、属性、一条记录的分工

拿到 PRD 第 4 节，第一件事不是写 `CREATE TABLE`，而是给每个名词归类：**能独立存在、会被别处引用、需要被单独查询的一组东西**才配做成表；只是描述某个东西的一个侧面、且没有自己的生命周期的，做成列。PRD 里的 `Status` 写的是「Open / InProgress / Done / Cancelled（状态值应集中定义）」，它没有 Id、没有创建时间、不会被另一张表引用，所以它是 `WorkItem` 的一列而不是第五张表；`User` 有 `DisplayName`、`IsActive`，还被 `WorkItem.AssigneeId` 引用，所以它必须是表。判断依据不是"这个词出现了几次"，而是**它是否需要被别的行指向**——关系型数据库里，一切关系的物理载体都是"一个值指向另一行的键"，没有独立键的东西无法被指向。

列的设计同理：`Title`、`CreatedAt` 描述的是同一个任务的不同侧面，各自一列；`Description` 允许没有，就是 `NULL` 列。一行 = 一个具体任务这个"实例"，一个表 = 所有这类实例的集合。这里的粒度错误最贵：把「任务的多个评论」塞进 `WorkItem` 的 `CommentsText` 一列，就再也无法按评论查、按评论时间排序、给评论加作者，只能回头拆表并写数据迁移。对照 TS / Vue 的经验：前端 store 里习惯把一个任务写成 `{ id, title, comments: [...] }` 的嵌套对象，内存里成立是因为对象靠引用直接挂在一起；数据库表里没有"引用"这个东西，只有"值"，嵌套集合必须落到另一张表的多行里，靠一个外键值指回来。这个差异是后面所有"理不清关系"的根源。

```sql
-- 按 PRD 第 4 节归类：实体→表，属性→列，实例→行
CREATE TABLE [WorkItem] (
    [Id]          int NOT NULL IDENTITY,      -- 一个任务的唯一标识（实例身份）
    [Title]       nvarchar(200) NOT NULL,     -- 属性：必填
    [Description] nvarchar(2000) NULL,        -- 属性：可空
    [Status]      int NOT NULL,               -- 属性：不是表（无独立身份/生命周期）
    [CreatedAt]   datetime2 NOT NULL
);
INSERT INTO [WorkItem] ([Title], [Status], [CreatedAt])
VALUES (N'修复登录页报错', 1, '2026-12-21T10:00:00');  -- 一行 = 一个具体任务
-- 反例：把评论塞成一列 → 违反 1NF，无法按评论查询/排序/加作者
-- ALTER TABLE [WorkItem] ADD [CommentsText] nvarchar(max) NULL;
```

```csharp
// C# 侧的归类：类 = 表，属性 = 列，对象 = 行
namespace WorkTrackerPro.Api.Models;

public class WorkItem
{
    public int Id { get; set; }                     // 对应 [Id]
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }        // T? 对应 NULL 列
    public int Status { get; set; }
    public DateTime CreatedAt { get; set; }
    // 评论不是 string 字段，而是 ICollection<Comment> 导航 + 从表的外键列
    public ICollection<Comment> Comments { get; set; } = new List<Comment>();
}
```

## 2. 主键设计：代理键、自然键与复合主键的选型

主键的作用是给每一行一个**稳定、唯一、窄**的身份，让别的表能长期指向它。公司里绝大多数表用 `int IDENTITY`（EF Core 里叫 `ValueGeneratedOnAdd`）做代理键：它与业务无关，不会像 `Title` 那样被改、重复或包含中文；4 字节，作为外键列和聚集索引键都很窄；自增保证顺序写入，减少聚集索引页分裂。自然键（用 `Title`、身份证号当主键）的问题不是"理论上不行"，而是**每个外键都要复制整段业务值**，改一次业务值就要级联更新所有引用行，且宽键会让该表上所有非聚集索引都变大（非聚集索引叶节点要带聚集键）。`uniqueidentifier`/GUID 适合分布式生成 Id，但随机值作聚集索引键会不断在 B 树中间插页，写放大明显，除非用 `NEWSEQUENTIALID()` 或改聚集索引。

复合主键（`PRIMARY KEY (A, B)`）只在该身份天然由两列组成时才用，典型是纯关联表。代价很具体：任何引用它的外键都必须带上**全部**键列，任何非聚集索引也要带上全部键列；一旦以后要被别的表引用，表结构会被迫扩散。所以带业务语义、可能被扩展的关联表，通常宁可加一个自增 `Id` 代理键，再给 `(A, B)` 加唯一约束。SQL Server 默认把 `PRIMARY KEY` 建成聚集索引，一张表只能有一个聚集索引——这也是"IPK 选谁"必须早定的原因。

```sql
-- 代理键：窄、稳、自增，外键只需复制 4 字节
CREATE TABLE [WorkItem] (
    [Id] int NOT NULL IDENTITY(1,1),
    [Title] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_WorkItem] PRIMARY KEY CLUSTERED ([Id])
);
-- 复合主键：只在纯关联表用，外键必须带全两列
CREATE TABLE [WorkItemTag] (
    [WorkItemId] int NOT NULL,
    [TagId] int NOT NULL,
    CONSTRAINT [PK_WorkItemTag] PRIMARY KEY ([WorkItemId], [TagId])
);
-- 反例：自然键当主键，改 Title 就要改所有引用行，且 nvarchar(200) 会进每个索引
-- CREATE TABLE [WorkItem] ([Title] nvarchar(200) NOT NULL PRIMARY KEY, ...);
```

```csharp
b.Entity<WorkItem>(e =>
{
    e.HasKey(x => x.Id).HasName("PK_WorkItem");      // 约定：名为 Id 的属性自动成为主键
    e.Property(x => x.Id).ValueGeneratedOnAdd();     // → IDENTITY(1,1)，插入时不由应用赋值
});
b.Entity<WorkItemTag>(e =>
{
    e.HasKey(x => new { x.WorkItemId, x.TagId });    // 复合主键：只能用 Fluent API 表达
});
// 手动分配 Id（导入历史数据）时关掉自增，否则数据库会另给一个值
// e.Property(x => x.Id).ValueGeneratedNever();
```

## 3. 关系的物理本质：外键列与参照完整性

"表之间的关系"在 ER 图上是一条线，在数据库里**只是一个列的值等于另一张表某行的主键值**，加上一条 `FOREIGN KEY` 约束让数据库替你守住这个约定。以 `Comment.WorkItemId` 为例：它存的是 `WorkItem.Id` 的某个值，数据库在插入/更新评论时会去主表查这个值是否存在，不存在就报 547 并拒绝；删除主表行时会反过来检查从表是否还有引用。没有这条约束，`WorkItemId` 只是普通 `int`，应用层的任何 bug、任何绕过 API 的脚本都能写入 `999`，产生永远查不出归属的孤儿行——PRD 5.5 要求「删除任务时评论和日志的处理方式必须明确，遵循数据库关系约束」，前提就是这条约束真实存在。

`FOREIGN KEY`  referenced 的列必须是主表的主键或唯一键（UNIQUE 约束/唯一索引），否则"指向"没有唯一性，数据库无法判断指向哪一行。外键列与主表键列的**类型、长度、排序规则必须一致**，EF Core 会按同一类型映射生成，手写 SQL 时这里最容易出错。另一个常被忽略的点：外键约束是**逐行检查**的，批量插入从表时每条都要查一次主表键，且会对主表键加共享锁防止并发删除——这既是正确性的来源，也是后面讲索引与锁的成本来源。对照 TS / Vue：前端对象里 `comment.workItem` 直接持有整个任务对象（内存引用），改任务标题所有引用立刻可见；数据库存的是**值的副本**，任务标题改了不会自动同步到任何地方，想拿完整对象必须 `JOIN`，这就是 `Include` 存在的原因。

```sql
CREATE TABLE [Comment] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [Content] nvarchar(2000) NOT NULL,
    CONSTRAINT [PK_Comment] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Comment_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem] ([Id]) ON DELETE CASCADE   -- 约束名点明"从表_主表_列"
);
-- 违反参照完整性的明确结果：错误 547，语句被拒绝，不会留下半行数据
INSERT INTO [Comment] ([WorkItemId], [Content]) VALUES (999, N'孤儿评论');
-- Msg 547: The INSERT statement conflicted with the FOREIGN KEY constraint ...
```

```csharp
public class Comment
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }        // 外键属性：存主表键的"值"
    public string Content { get; set; } = string.Empty;
    public WorkItem? WorkItem { get; set; }    // 引用导航：内存里的"对象"，不落库
}

b.Entity<Comment>(e =>
{
    e.HasOne(x => x.WorkItem)                  // 从表端：一个评论属于一个任务
     .WithMany(x => x.Comments)                // 主表端：一个任务有多个评论
     .HasForeignKey(x => x.WorkItemId);        // 指定存值的列 → FOREIGN KEY ([WorkItemId])
});
```

## 4. 基数与可选性：四种关系由 FK 的可空性和唯一性决定

关系类型不是靠"起名字"决定的，只由两件事决定：**外键列在哪张表**、**它是否可空、是否唯一**。ER 图上的 `0..1`、`1`、`0..*` 全部能翻译成列上的 `NULL` / `NOT NULL` / `UNIQUE`：从表 FK `NOT NULL` 意味着每条从表行必须有一个主表行（`1..*`）；FK `NULL` 意味着可以没有（`0..1` 端）；FK 上加 `UNIQUE` 把"多"压成"一"，于是一对一；两边都存不下多个值，就只能再开一张关联表，于是多对多。这是把"理不清关系"变成可推导规则的关键：**看到关系先问外键在哪、可不可空、唯不唯一**，不要去背图形。

映射成 EF Core 的配置只有三个旋钮：`IsRequired()` / CLR 可空性决定 `NULL`，`HasIndex(...).IsUnique()` 或 `HasAlternateKey` 决定唯一，`HasForeignKey` 决定列归属。PRD 里 `AssigneeId` 标了「可空」，所以 `WorkItem → User` 是 `0..1 : 1..*`（一个用户可负责多个任务，一个任务可以没有负责人）；`Comment.WorkItemId` 必填且无唯一约束，是 `1 : 0..*`（一个任务可有零或多条评论）。把 `AssigneeId` 从 `int?` 改成 `int`，关系的业务含义立刻从"可选"变成"必须"，PRD 第 9 节把这个列为待确认项正是因为它会同时改变列可空性、写入校验和级联行为。

| 关系 | FK 所在 | FK 列形状 | EF Core 表达 |
|---|---|---|---|
| 一对多 / 多对一 | 多的一端 | `int NOT NULL` 或 `int NULL` | `HasOne().WithMany().HasForeignKey()` |
| 一对一 | 选定的从表 | `int NOT NULL UNIQUE`（或共享主键） | `HasOne().WithOne().HasForeignKey<T>()` |
| 多对多 | 第三张关联表 | 两个 FK 组成复合键或唯一约束 | `HasMany().WithMany().UsingEntity()` |
| 自引用 | 同一张表 | `ParentId int NULL` 指向本表 PK | `HasOne().WithMany()` 两端同类型 |

```sql
-- 四种形状全部落在列定义上
CREATE TABLE [A1] ([Id] int NOT NULL IDENTITY PRIMARY KEY,
    [BId] int NOT NULL,                       -- 一对多：必填 FK
    CONSTRAINT [FK_A1_B] FOREIGN KEY ([BId]) REFERENCES [B]([Id]));
CREATE TABLE [A2] ([Id] int NOT NULL IDENTITY PRIMARY KEY,
    [BId] int NULL,                           -- 可选一对多：可空 FK
    CONSTRAINT [FK_A2_B] FOREIGN KEY ([BId]) REFERENCES [B]([Id]) ON DELETE SET NULL);
CREATE TABLE [A3] ([Id] int NOT NULL IDENTITY PRIMARY KEY,
    [BId] int NOT NULL UNIQUE,                -- 一对一：UNIQUE 把"多"压成"一"
    CONSTRAINT [FK_A3_B] FOREIGN KEY ([BId]) REFERENCES [B]([Id]));
CREATE TABLE [A4] ([Id] int NOT NULL IDENTITY PRIMARY KEY,
    [ParentId] int NULL,                      -- 自引用：可空 FK 指回本表
    CONSTRAINT [FK_A4_A4] FOREIGN KEY ([ParentId]) REFERENCES [A4]([Id]));
```

```csharp
// 可空性由 CLR 类型与 IsRequired 共同决定，EF Core 会据此生成 NULL / NOT NULL
public class WorkItem
{
    public int? AssigneeId { get; set; }      // int? → [AssigneeId] int NULL（0..1 端）
}
b.Entity<WorkItem>(e =>
{
    e.HasOne<TrainingUser>().WithMany()
     .HasForeignKey(x => x.AssigneeId)
     .IsRequired(false)                        // 可选关系：OnDelete 默认 ClientSetNull
     .OnDelete(DeleteBehavior.SetNull);
});
// 若决策改为"负责人必须"，只需把属性改 int 并改 IsRequired(true) + Restrict
// e.Property(x => x.AssigneeId).IsRequired();
```

## 5. 一对多 / 多对一：外键为什么必须在"多"的一边

一个任务有多条评论，把 `WorkItemId` 放在 `Comment` 上是唯一正确的形状：`Comment` 的每行只存一个值，就满足 1NF（列不可再分）。反过来想，若把"评论 Id 列表"放在 `WorkItem` 上，一列要存多个 Id，只能退化成逗号分隔字符串或 JSON，于是无法用外键约束、无法 `JOIN`、无法按评论建索引。所以规则不是习惯，是被"列只能存一个标量值"逼出来的：**关系由"多"的一端持有"一"的一端的主键值**。换个方向读同一条外键，就叫多对一——`Comment` 端看是 `ManyToOne`，`WorkItem` 端看是 `OneToMany`，是同一条约束的两种叙述，不是两种关系。

查询方向也由此确定：`WHERE Comment.WorkItemId = @id` 能走外键列上的索引，按任务取评论很快；反过来"按评论内容查任务"要 `JOIN` 或 `EXISTS`，成本不同。这也决定了 EF Core 里 `Include(x => x.Comments)` 生成的是 `LEFT JOIN`（或拆分查询），而 `Include(x => x.WorkItem)` 从 `Comment` 出发是多对一，生成的 SQL 形状不同。公司里写筛选、分页、统计时，永远先确认"过滤条件落在哪张表的哪列、这条列上有没有索引"，本质就是顺着外键方向判断。

```sql
CREATE TABLE [Comment] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,                 -- "多"的一端持有"一"的键值
    [Content] nvarchar(2000) NOT NULL,
    CONSTRAINT [PK_Comment] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Comment_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_Comment_WorkItemId] ON [Comment] ([WorkItemId]); -- 按任务取评论走这个
SELECT c.[Id], c.[Content] FROM [Comment] c WHERE c.[WorkItemId] = 42;  -- 索引查找
SELECT w.[Title] FROM [WorkItem] w JOIN [Comment] c ON c.[WorkItemId] = w.[Id]
WHERE c.[Id] = 7;                             -- 反向：JOIN，成本不同
```

```csharp
// 同一条关系，两端各自的导航属性
public class WorkItem
{
    public ICollection<Comment> Comments { get; set; } = new List<Comment>();  // 集合导航（"一"端）
}
public class Comment
{
    public int WorkItemId { get; set; }        // 外键标量（"多"端）
    public WorkItem? WorkItem { get; set; }    // 引用导航（多对一）
}
b.Entity<Comment>(e =>
{
    e.HasOne(x => x.WorkItem).WithMany(x => x.Comments)
     .HasForeignKey(x => x.WorkItemId)         // 表达式形参 x 是"多"的一端
     .OnDelete(DeleteBehavior.Cascade);
    e.HasIndex(x => x.WorkItemId);             // → CREATE INDEX [IX_Comment_WorkItemId]
});
```

## 6. 一对一：UNIQUE 外键与共享主键的分工

一对一在物理上仍是"某个表持有外键"，只是给外键列加了 `UNIQUE`（或唯一索引），使同一个主表键最多出现一次。所以它不是独立的关系种类，而是**一对多 + 唯一约束**。拆一对一的常见理由：某个扩展信息只有部分行需要（可选的一对一，避免主表出现大量 NULL 列）、某些大列不希望被主表查询拖累、敏感字段要单独授权。另一种做法是"共享主键"：从表的主键同时就是外键（`PRIMARY KEY ([Id])` + `FOREIGN KEY ([Id]) REFERENCES 主表([Id])`），这样天然一一对应、没有额外列，代价是从表不能独立生成 Id。

EF Core 里最容易懵的是**谁是从表**：`HasOne(...).WithOne(...)` 之后必须写 `HasForeignKey<从表类型>(x => x.外键)`，泛型参数就是持有外键列的那一方；不写这一步，EF 只能靠约定猜，遇到两个候选就会抛「Unable to determine the principal end」，这是"代码建表一头雾水"的高频报错。可选性由 `IsRequired()` 与 CLR 可空性决定：`HasForeignKey<WorkItemDetail>(x => x.WorkItemId)` 配 `int` 是必需一对一（每个主表行未必有从表行，但从表行必有主表行），`int?` + UNIQUE 是可选一对一。

```sql
CREATE TABLE [WorkItemDetail] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [AcceptanceCriteria] nvarchar(2000) NULL,
    CONSTRAINT [PK_WorkItemDetail] PRIMARY KEY ([Id]),
    CONSTRAINT [AK_WorkItemDetail_WorkItemId] UNIQUE ([WorkItemId]),  -- 唯一约束 → 一对一
    CONSTRAINT [FK_WorkItemDetail_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem] ([Id]) ON DELETE CASCADE
);
-- 共享主键变体：从表主键即外键，无额外列
CREATE TABLE [WorkItemSetting] (
    [Id] int NOT NULL,
    [NotifyOnComment] bit NOT NULL,
    CONSTRAINT [PK_WorkItemSetting] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_WorkItemSetting_WorkItem_Id] FOREIGN KEY ([Id]) REFERENCES [WorkItem]([Id])
);
```

```csharp
public class WorkItem
{
    public WorkItemDetail? Detail { get; set; }   // 引用导航（一对一，可空 = 主表行可无从表行）
}
public class WorkItemDetail
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }           // 外键列在从表
    public WorkItem WorkItem { get; set; } = null!;
}
b.Entity<WorkItemDetail>(e =>
{
    e.HasOne(x => x.WorkItem).WithOne(x => x.Detail)
     .HasForeignKey<WorkItemDetail>(x => x.WorkItemId)  // 泛型参数 = 从表，决定 FK 归属
     .IsRequired()                                    // 从表行必须有主表行
     .OnDelete(DeleteBehavior.Cascade);
    e.HasIndex(x => x.WorkItemId).IsUnique();          // → UNIQUE，把一对多压成一对一
});
// 共享主键写法：e.HasKey(x => x.Id); 且 HasForeignKey<WorkItemSetting>(x => x.Id);
```

## 7. 多对多：关联表的设计与"带载荷"的升级

两个"多"端无法直接互存键值，只能引入第三张表，每行存 `(左键, 右键)` 这一对值，于是"一个任务多个标签、一个标签多个任务"被拆成若干行可索引、可约束的事实。关联表的主键有两种选法：`(左键, 右键)` 复合主键天然防重复、省一列；自增 `Id` 代理键则便于被别的表引用（前面第 2 节讲过复合键会扩散到外键）。无论哪种，**两个外键列各自要建索引**（复合主键已覆盖最左列，另一列通常仍需单独索引），且两个外键的删除行为要一致地指向主表。

一旦关联本身有了属性（谁在什么时候加的标签、备注、排序号），它就不再是纯关联表，而是**一个实体**：加 `Id`、`CreatedAt`、`CreatedBy`，EF Core 里就不能用 `UsingEntity` 的简写，而要显式建 `WorkItemTag` 类并配两条一对多。这一步是公司里非常常见的模型演进：先把多对多写成跳过导航，等需求要"记录谁加的"再升级成关联实体，Migration 会生成 `DROP`/`CREATE` 或改主键的操作，成本远高于一开始就判断"关联有没有载荷"。PRD 第 4 节目前没有多对多实体，这里用它说明规则，不提前给 WorkTracker Pro 加表。

```sql
CREATE TABLE [Tag] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(50) NOT NULL,
    CONSTRAINT [PK_Tag] PRIMARY KEY ([Id])
);
CREATE TABLE [TagWorkItem] (                    -- EF Core 约定生成的关联表名：两端类型名拼接
    [TagsId] int NOT NULL,                     -- 跳过导航默认列名：<导航属性名><主键名>
    [WorkItemsId] int NOT NULL,
    CONSTRAINT [PK_TagWorkItem] PRIMARY KEY ([TagsId], [WorkItemsId]),
    CONSTRAINT [FK_TagWorkItem_Tag_TagsId] FOREIGN KEY ([TagsId]) REFERENCES [Tag]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_TagWorkItem_WorkItem_WorkItemsId] FOREIGN KEY ([WorkItemsId]) REFERENCES [WorkItem]([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_TagWorkItem_WorkItemsId] ON [TagWorkItem] ([WorkItemsId]);
-- 带载荷版本：升级为实体，复合唯一约束防重复
CREATE TABLE [WorkItemTag] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [TagId] int NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_WorkItemTag] PRIMARY KEY ([Id]),
    CONSTRAINT [AK_WorkItemTag_WorkItemId_TagId] UNIQUE ([WorkItemId], [TagId])
);
```

```csharp
// 简写：跳过导航（skip navigation），EF Core 自动建关联表
public class WorkItem
{
    public ICollection<Tag> Tags { get; set; } = new List<Tag>();
}
b.Entity<WorkItem>(e =>
{
    e.HasMany(x => x.Tags).WithMany(x => x.WorkItems)
     .UsingEntity(j => j.ToTable("TagWorkItem"));   // 可指定表名/列名，详见第 26 节
});
// 带载荷：显式关联实体，配两条一对多
public class WorkItemTag
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }
    public int TagId { get; set; }
    public DateTime CreatedAt { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public Tag Tag { get; set; } = null!;
}
```

## 8. 自引用与层级数据：ParentId 指向同表

层级关系（父任务/子任务、部门树）在表结构上仍是"外键"，只不过 `REFERENCES` 指向**自己这张表**：`ParentId int NULL` 允许顶层行没有父级，非空行必须指向已存在的同一表的 `Id`。DDL 顺序上没有循环依赖问题（约束在建表语句内引用自己的表名是允许的），但**删除行为有硬限制**：SQL Server 不允许在自引用外键上写 `ON DELETE CASCADE`（会引入循环/多级联路径，报 1785），所以自引用几乎总要用 `NO ACTION` / `Restrict`，由应用按层级顺序显式处理。

EF Core 配置与普通一对多完全同构，只是 `HasOne(x => x.Parent).WithMany(x => x.Children)` 两端都是同一类型；这里必须把 `OnDelete(DeleteBehavior.Restrict)` 写清楚，否则约定会给可选关系一个 `ClientSetNull`，在"删除父节点时子节点怎么办"上留下不一致的语义。查询层级通常用递归 CTE，而不是 `Include` 无限层——`Include` 只展开你写出来的层数，这是"表设计"和"查询能力"交界处常见的误解。

```sql
CREATE TABLE [WorkItem] (
    [Id] int NOT NULL IDENTITY,
    [ParentId] int NULL,                       -- 可空：顶层行没有父级
    [Title] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_WorkItem_WorkItem_ParentId] FOREIGN KEY ([ParentId])
        REFERENCES [WorkItem] ([Id])                 -- 指向自己，且不能写 ON DELETE CASCADE
);
-- 反例：自引用 CASCADE → Msg 1785 循环或多级联路径
-- ... FOREIGN KEY ([ParentId]) REFERENCES [WorkItem]([Id]) ON DELETE CASCADE;

-- 递归 CTE 查整棵子树（Include 做不到无限层）
WITH Tree AS (
    SELECT [Id], [ParentId], [Title] FROM [WorkItem] WHERE [Id] = 1
    UNION ALL
    SELECT w.[Id], w.[ParentId], w.[Title] FROM [WorkItem] w JOIN Tree t ON w.[ParentId] = t.[Id]
)
SELECT * FROM Tree;
```

```csharp
public class WorkItem
{
    public int? ParentId { get; set; }
    public WorkItem? Parent { get; set; }
    public ICollection<WorkItem> Children { get; set; } = new List<WorkItem>();
}
b.Entity<WorkItem>(e =>
{
    e.HasOne(x => x.Parent).WithMany(x => x.Children)
     .HasForeignKey(x => x.ParentId)
     .OnDelete(DeleteBehavior.Restrict);        // 自引用禁止 Cascade，见 SQL 侧 1785
    e.HasIndex(x => x.ParentId);
});
```

## 9. 约束全景与分工：六类约束各自挡住什么

把约束按"挡住什么、什么时候执行、谁能绕过"分开，就不会再觉得它们是一堆记不住的关键字。`NOT NULL` 挡缺失值；`DEFAULT` 在**未提供该列值时**填值（不是"为空时填"）；`UNIQUE` 挡重复（SQL Server 唯一索引里 `NULL` 也算一个值，最多允许一行 NULL）；`CHECK` 挡不满足布尔表达式的值；`PRIMARY KEY` = `NOT NULL` + `UNIQUE` + 聚簇键；`FOREIGN KEY` 挡孤儿引用与破坏引用的删除。执行时机覆盖 `INSERT` / `UPDATE` / `DELETE` 三类语句，且**由数据库引擎在语句执行时强制**，任何应用 bug、任何绕过 API 的脚本都绕不过去——这是 PRD 5.2「状态只能取约定枚举值」和 5.5「遵循数据库关系约束」能落到实处的唯一原因。

映射到 EF Core：`string?` / `int?` 通过可空引用类型与 `IsRequired()` 决定 `NULL`；`HasMaxLength` 决定 `nvarchar(n)`；`HasPrecision` 决定 `decimal(p,s)`；`HasDefaultValue(Sql)` 决定 `DEFAULT`；`HasCheckConstraint` 决定 `CHECK`；`HasIndex(...).IsUnique()` 决定唯一索引；`HasOne...HasForeignKey` 决定 `FOREIGN KEY`。注意 EF Core 端也有"验证"（如 `MaxLength` 注解会影响模型，但 EF Core **不做实体验证**），真正兜底的仍是数据库约束：`SaveChanges` 失败抛 `DbUpdateException`，业务层应把它翻译成明确结果，而不是让它冒泡成 500。

| 约束 | 数据库中的写法 | EF Core 中的写法 | 违反时的明确结果 |
|---|---|---|---|
| 非空 | `[Title] nvarchar(200) NOT NULL` | `IsRequired()` / `string`（非 `string?`） | 错误 515，INSERT 被拒 |
| 默认值 | `[CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE())` | `HasDefaultValueSql("GETUTCDATE()")` | 省略该列时由引擎填 |
| 唯一 | `CONSTRAINT [AK_...] UNIQUE (...)` | `HasIndex(...).IsUnique()` / `HasAlternateKey` | 错误 2601 / 2627 |
| 检查 | `CONSTRAINT [CK_...] CHECK ([Status] >= 0 AND [Status] <= 3)` | `HasCheckConstraint(...)` | 错误 547 |
| 主键 | `CONSTRAINT [PK_...] PRIMARY KEY ([Id])` | `HasKey(...)` | 错误 2627 |
| 外键 | `CONSTRAINT [FK_...] FOREIGN KEY (...) REFERENCES ...` | `HasOne().WithMany().HasForeignKey()` | 错误 547 |

```sql
CREATE TABLE [WorkItem] (
    [Id] int NOT NULL IDENTITY,
    [Title] nvarchar(200) NOT NULL,                    -- NOT NULL
    [Status] int NOT NULL,
    [Priority] int NOT NULL,
    [EstimateHours] decimal(9,2) NULL,                 -- decimal 精度
    [CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE()),  -- DEFAULT
    [AssigneeId] int NULL,
    CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id]),
    CONSTRAINT [AK_WorkItem_Title] UNIQUE ([Title]),   -- UNIQUE（示例：标题唯一）
    CONSTRAINT [CK_WorkItem_Status] CHECK ([Status] >= 0 AND [Status] <= 3),
    CONSTRAINT [CK_WorkItem_EstimateHours] CHECK ([EstimateHours] IS NULL OR [EstimateHours] >= 0),
    CONSTRAINT [FK_WorkItem_User_AssigneeId] FOREIGN KEY ([AssigneeId])
        REFERENCES [User]([Id]) ON DELETE SET NULL
);
```

```csharp
b.Entity<WorkItem>(e =>
{
    e.Property(x => x.Title).IsRequired().HasMaxLength(200);
    e.Property(x => x.EstimateHours).HasPrecision(9, 2);      // → decimal(9,2)
    e.Property(x => x.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
    e.HasIndex(x => x.Title).IsUnique();                      // → UNIQUE
    e.ToTable("WorkItem", t =>
    {
        t.HasCheckConstraint("CK_WorkItem_Status", "[Status] >= 0 AND [Status] <= 3");
        t.HasCheckConstraint("CK_WorkItem_EstimateHours",
            "[EstimateHours] IS NULL OR [EstimateHours] >= 0"); // NULL 要显式放行
    });
    e.HasOne<TrainingUser>().WithMany().HasForeignKey(x => x.AssigneeId)
     .OnDelete(DeleteBehavior.SetNull);
});
```

## 10. 级联行为与删除策略：CASCADE / SET NULL / NO ACTION 的分工

删除主表行时，从表那些"指向它"的行怎么办，由 `ON DELETE` 决定，这是表设计里最需要按业务拍板的一处。`CASCADE` 自动删从表行，适合"从表行离开主表就没有意义"的强归属（`Comment`、`WorkItemLog` 属于 `WorkItem`）；`SET NULL` 把从表 FK 置空，要求该列**可空**，适合"引用是可选的、被引用物消失后主体仍要保留"（`WorkItem.AssigneeId` 指向 `User`）；`NO ACTION`（EF Core 的 `Restrict` 在 SQL Server 上翻译出的就是它）拒绝删除，适合"历史不能被静默抹掉"。PRD 5.4「完成任务后仍保留历史记录」与 5.5 正是要求把这两类从表行为明确区分，而不是所有外键一律 `CASCADE`。

SQL Server 有两条硬限制要记在表设计阶段：一是**同一个表不能出现在两条级联路径上**，从 A 经两条不同路径级联到 C 会报 1785「may cause cycles or multiple cascade paths」；二是 `CASCADE` 与 `SET NULL` 不能用在自引用上（第 8 节）。软删除决策会直接改变这里：若 `WorkItem.IsDeleted` 为软删除，主表行根本不删，`CASCADE` 永远不触发，评论/日志应改用 `Restrict` 或由查询过滤器统一隐藏——Day 16 把这列为待确认项，就是因为一个布尔列会连带改变外键的删除行为。EF Core 的 `DeleteBehavior` 还分"数据库端"和"内存端"：带 `Client` 前缀的只对**已被跟踪**的实体生效，未加载的从表行仍由数据库约束决定，详见第 28 节。

```sql
CREATE TABLE [Comment] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    CONSTRAINT [PK_Comment] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Comment_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem]([Id]) ON DELETE CASCADE      -- 强归属：主表删，评论跟着删
);
CREATE TABLE [WorkItemLog] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    CONSTRAINT [FK_WorkItemLog_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem]([Id]) ON DELETE NO ACTION   -- 历史：有日志时禁止删主表
);
-- 结果明确：DELETE FROM [WorkItem] WHERE [Id] = 1;
-- 若有日志 → Msg 547，DELETE 被拒；评论已被 CASCADE 删除的部分随语句一起回滚
```

```csharp
b.Entity<Comment>(e =>
{
    e.HasOne(x => x.WorkItem).WithMany(x => x.Comments)
     .HasForeignKey(x => x.WorkItemId)
     .OnDelete(DeleteBehavior.Cascade);        // → ON DELETE CASCADE
});
b.Entity<WorkItemLog>(e =>
{
    e.HasOne<WorkItem>().WithMany(x => x.Logs)
     .HasForeignKey(x => x.WorkItemId)
     .OnDelete(DeleteBehavior.Restrict);       // → ON DELETE NO ACTION（SQL Server 无 RESTRICT 关键字）
});
b.Entity<WorkItem>(e =>
{
    e.HasOne<TrainingUser>().WithMany().HasForeignKey(x => x.AssigneeId)
     .OnDelete(DeleteBehavior.SetNull);        // → ON DELETE SET NULL，要求 AssigneeId 可空
});
```

## 11. 索引：为什么外键列几乎总要单独建索引

索引不是约束，但表设计时必须和约束一起定。`CREATE INDEX` 在列上建一棵 B 树，让 `WHERE` / `JOIN` / `ORDER BY` 从"逐行扫描"变成"定位到区间"。**外键列尤其要建**：删除或更新主表主键时，SQL Server 必须检查"有没有从表行引用它"，如果从表外键列没有索引，这个检查就是一次全表扫描；`ON DELETE CASCADE` 也会扫全表找要删的行。EF Core 的约定**只给外键自动建索引**（生成 `IX_<表>_<外键列>`），但它不知道你的查询模式，像 `WHERE Status = ... ORDER BY CreatedAt` 这种业务条件必须自己用 `HasIndex` 声明。

复合索引遵守**最左前缀**：`(Status, CreatedAt)` 能服务 `WHERE Status = 1 ORDER BY CreatedAt`，也能服务 `WHERE Status = 1`，但服务不了单独的 `WHERE CreatedAt > ...`；列顺序要按"等值条件列在前、范围/排序列在后"排。唯一索引 `IsUnique()` 除了防重复还常常是 `HasPrincipalKey` 的前置条件（第 27 节）。代价是写放大：每个 `INSERT` / `UPDATE` / `DELETE` 都要维护所有相关 B 树，所以索引不是越多越好，要按真实查询清单来建，且 `nvarchar(max)` 列不能作为索引键（`HasMaxLength` 不写时 EF 会生成 `nvarchar(max)`，此时加索引会失败）。

```sql
CREATE INDEX [IX_Comment_WorkItemId] ON [Comment] ([WorkItemId]);              -- 外键列：约定自动生成
CREATE INDEX [IX_WorkItem_Status_CreatedAt] ON [WorkItem] ([Status], [CreatedAt]); -- 业务查询
CREATE UNIQUE INDEX [IX_User_DisplayName] ON [User] ([DisplayName]);          -- 唯一
CREATE INDEX [IX_WorkItem_AssigneeId] ON [WorkItem] ([AssigneeId])
    WHERE [AssigneeId] IS NOT NULL;                                          -- 筛选索引，跳过大量 NULL
-- 最左前缀：能用上索引 / 用不上
SELECT * FROM [WorkItem] WHERE [Status] = 1 ORDER BY [CreatedAt];   -- 命中 (Status, CreatedAt)
SELECT * FROM [WorkItem] WHERE [CreatedAt] > '2026-01-01';          -- 用不上，需单独索引
```

```csharp
b.Entity<WorkItem>(e =>
{
    e.HasIndex(x => new { x.Status, x.CreatedAt })
     .HasDatabaseName("IX_WorkItem_Status_CreatedAt");   // → CREATE INDEX ...
    e.HasIndex(x => x.AssigneeId)
     .HasFilter("[AssigneeId] IS NOT NULL");             // → 筛选索引（SQL Server）
    e.HasIndex(x => x.Title).IsUnique();                 // → CREATE UNIQUE INDEX
});
b.Entity<Comment>(e =>
{
    // 外键列索引由约定自动建；显式写出来只是为了固定名字或加包含列
    e.HasIndex(x => x.WorkItemId).HasDatabaseName("IX_Comment_WorkItemId");
});
```

## 12. 范式直觉与刻意冗余：什么时候允许重复存一份

范式的三条直觉用业务话讲：1NF 要求一列只存一个值（所以评论必须拆表，第 5 节）；2NF 要求非键列依赖**整个**键（复合主键表里别放只依赖其中一列的字段）；3NF 要求非键列不依赖另一个非键列（别在 `WorkItem` 里同时存 `AssigneeId` 和 `AssigneeName`，名字应由 `User` 表提供）。违反的后果都是**更新异常**：同一事实存了多份，改一处漏一处，数据自己打架。

但公司里确实有刻意冗余，判断标准是"这份重复是不是**历史快照**，不允许被后续修改改变"。PRD 第 4 节的 `WorkItemLog` 有 `OldValue` / `NewValue`、第 6 节要求「更新任务时记录关键字段变化」，这些字符串就是当时的值快照——如果只存"改了哪个字段"再去 `JOIN` 当前值，日志就无法还原历史。同理订单上的 `UnitPrice` 快照不受后续商品价格调整影响。这类冗余不是范式错误，是**时间维度上的不同事实**，通常用"日志表 / 明细表 + 不参与 `JOIN` 更新"来明确它的语义。区分方法：问自己"主数据改了，这个副本要不要跟着改"，要跟着改 → 违反 3NF，拆掉；不跟 → 快照，保留并在字段命名/注释里写清。

```sql
-- 违反 3NF：AssigneeName 依赖 AssigneeId，用户改名后这里会脏
-- CREATE TABLE [WorkItem] (... [AssigneeId] int NULL, [AssigneeName] nvarchar(100) NULL);
-- 正确：名字只存在 [User]，查询时 JOIN
SELECT w.[Title], u.[DisplayName]
FROM [WorkItem] w LEFT JOIN [User] u ON u.[Id] = w.[AssigneeId];

-- 刻意冗余：日志存"当时"的值快照，不是当前值的副本
CREATE TABLE [WorkItemLog] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [Action] nvarchar(50) NOT NULL,
    [OldValue] nvarchar(500) NULL,      -- 快照：不随 WorkItem 当前值变化
    [NewValue] nvarchar(500) NULL,
    [Operator] nvarchar(100) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_WorkItemLog] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_WorkItemLog_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem]([Id]) ON DELETE CASCADE
);
```

```csharp
// 实体侧：不映射冗余列，只保留外键属性
public class WorkItem
{
    public int? AssigneeId { get; set; }     // 不写 AssigneeName，避免 3NF 违反
    public TrainingUser? Assignee { get; set; }
}
// 投影时显式 JOIN 取名（AsNoTracking 只读场景）
var rows = await db.WorkItems.AsNoTracking()
    .Select(x => new { x.Title, AssigneeName = x.Assignee != null ? x.Assignee.DisplayName : null })
    .ToListAsync();
// 日志快照则是真实字段，按 PRD 6 在 Service 层写入，不参与后续同步
public class WorkItemLog
{
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
}
```

## 13. 综合：把 PRD 第 4 节推成完整的四表 ER 与 DDL

把前十二节的规则串成一条链：**先列实体 → 定主键 → 找关系（谁持有 FK、可空否、唯一否）→ 定每列的约束 → 定删除行为 → 按查询模式补索引**。PRD 第 4 节给出四个实体：`WorkItem`、`Comment`、`WorkItemLog`、`User`（训练数据，代码里叫 `TrainingUser`）。关系只有三条：`User 1 — * WorkItem`（`AssigneeId` 可空）、`WorkItem 1 — * Comment`、`WorkItem 1 — * WorkItemLog`；没有一对一、没有多对多、没有自引用。约束来自 PRD 5.1（标题非空）、5.2（状态/优先级只取约定值）、5.5（删除遵循关系约束）、5.7（分页排序白名单 → 索引）。

得到的表：四张 `int IDENTITY` 主键；`Comment.WorkItemId` / `WorkItemLog.WorkItemId` 为 `NOT NULL` 外键并 `CASCADE`；`WorkItem.AssigneeId` 为 `NULL` 外键并 `SET NULL`；`Status` / `Priority` 用 `int` 存枚举并加 `CHECK`；字符串列给 `HasMaxLength` 以避免 `nvarchar(max)`；索引按 Day 19 的"状态筛选 + 时间排序 + 分页"和 Day 21 的"按负责人筛选"来建。下面这份 DDL 就是 `dotnet ef migrations script` 会产出的形状（表名按 Day 17 的 `ToTable` 用单数），后面第 35 节会把它与 `OnModelCreating` 逐行对上。

```sql
CREATE TABLE [User] (
    [Id] int NOT NULL IDENTITY,
    [DisplayName] nvarchar(100) NOT NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_User] PRIMARY KEY ([Id])
);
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
    CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_WorkItem_Status] CHECK ([Status] >= 0 AND [Status] <= 3),
    CONSTRAINT [CK_WorkItem_Priority] CHECK ([Priority] >= 0 AND [Priority] <= 3),
    CONSTRAINT [FK_WorkItem_User_AssigneeId] FOREIGN KEY ([AssigneeId])
        REFERENCES [User] ([Id]) ON DELETE SET NULL
);
CREATE TABLE [Comment] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [Content] nvarchar(2000) NOT NULL,
    [CreatedBy] nvarchar(100) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Comment] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Comment_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem] ([Id]) ON DELETE CASCADE
);
CREATE TABLE [WorkItemLog] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [Action] nvarchar(50) NOT NULL,
    [OldValue] nvarchar(500) NULL,
    [NewValue] nvarchar(500) NULL,
    [Operator] nvarchar(100) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_WorkItemLog] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_WorkItemLog_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_WorkItem_Status_CreatedAt] ON [WorkItem] ([Status], [CreatedAt]);
CREATE INDEX [IX_WorkItem_AssigneeId] ON [WorkItem] ([AssigneeId]);
CREATE INDEX [IX_Comment_WorkItemId] ON [Comment] ([WorkItemId]);
CREATE INDEX [IX_WorkItemLog_WorkItemId] ON [WorkItemLog] ([WorkItemId]);
```

## 14. EF Core 三种配置方式的分工、优先级与选型

EF Core 把"类变成表"的配置来源有三个，按生效顺序叠加：**约定（Conventions）→ 数据注解（Data Annotations）→ Fluent API**，后写覆盖先写。约定是零配置的那套规则（`Id` 或 `<类型名>Id` 自动成主键、`string` 映射 `nvarchar(max)`、名为 `<导航名>Id` 的属性自动成外键）；数据注解是贴在实体类上的 `[Key]` / `[Required]` / `[MaxLength]` / `[ForeignKey]` / `[Table]`；Fluent API 是 `OnModelCreating` 里的 `ModelBuilder` 调用链。三者只是**同一个 `IModel` 元数据的三种写入方式**，不是三套机制——最终 Migration 只看合并后的模型。

公司项目基本统一用 Fluent API，理由是能力边界与可维护性：注解表达不了复合主键、替代键、索引与筛选条件、表名/schema、级联行为、影子属性、值转换器、一对一从表指定、多对多关联表配置；注解还会让 `Models/` 里的纯业务类依赖 `System.ComponentModel.DataAnnotations` 甚至 EF 特性，污染分层。把配置集中在 `OnModelCreating`（或按实体拆成 `IEntityTypeConfiguration<T>` + `ApplyConfigurationsFromAssembly`）后，看一个文件就能还原整份 DDL，Code Review 也能只审配置。注解不是"错"，在小型/演示项目里更短；但只要出现"这个约束注解写不出来"，就必须切到 Fluent API，混用会让模型来源分散。优先级上要明确一点：`[Required]` 与 `IsRequired(false)` 同时存在时，**Fluent API 最后执行、赢**。

```csharp
// 三种写法生成同一个模型，优先级：约定 < 注解 < Fluent API
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

// ① 纯约定：什么都不写
public class Tag { public int Id { get; set; } public string Name { get; set; } = string.Empty; }

// ② 注解：贴在实体上，实体类开始依赖特性
[Table("Tag")]
public class TagAnnotated
{
    [Key] public int Id { get; set; }
    [Required, MaxLength(50)] public string Name { get; set; } = string.Empty;
    [ForeignKey(nameof(WorkItem))] public int WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
}

// ③ Fluent API：集中、能表达注解做不到的东西（项目采用）
protected override void OnModelCreating(ModelBuilder b)
{
    b.Entity<Tag>(e =>
    {
        e.ToTable("Tag", t => t.HasCheckConstraint("CK_Tag_Name", "LEN([Name]) > 0"));
        e.HasKey(x => x.Id);
        e.Property(x => x.Name).IsRequired().HasMaxLength(50);
        e.HasIndex(x => x.Name).IsUnique();       // 注解无法直接表达唯一索引
        // e.Ignore(x => x.ComputedOnly);         // 不映射某个属性也只能在这里写
    });
}
```

## 15. `DbSet` 与 `OnModelCreating`：模型到底从哪里被发现

`DbSet<T>` 常被误解成"表"，其实它是**查询入口 + 模型发现的根**：EF Core 首次为该 `DbContext` 类型构建模型时，从所有 `DbSet<T>` 出发，沿导航属性递归把可达的 CLR 类型收进 `IModel`，再逐类型应用约定、注解、Fluent API。所以一个类型即使没有 `DbSet`，只要被某个导航属性指到，也会生成表；反过来，写了 `b.Entity<T>()` 也会把它加入模型。项目里用 `public DbSet<WorkItem> WorkItems => Set<WorkItem>();` 这种表达式体写法，与自动属性等价，`Set<T>()` 只是从上下文拿同一个 `DbSet` 实例。

`OnModelCreating` 的关键原理是**只在模型首次构建时执行一次**，结果 `IModel` 按 `(DbContext 类型, 数据库提供程序)` 缓存并复用。所以配置必须是静态的：不能按当前请求、当前租户、当前用户在这里改 `HasQueryFilter` 或 `ToTable`（要动态过滤得用编译查询或在查询处加条件，或用带参数的全局过滤器配合上下文字段并由 `IModelCacheKeyFactory` 参与缓存键）。这也解释了为什么改 `OnModelCreating` 必须重新生成 Migration：模型是元数据，和已生成的快照是两回事，运行时缓存的模型不会自动改数据库。对照 TS/Vue：`IModel` 更像编译期确定的"schema 描述对象"，而不是运行时可变的状态对象。

```csharp
using Microsoft.EntityFrameworkCore;
using WorkTrackerPro.Api.Models;

namespace WorkTrackerPro.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    // 四个根：从这里出发递归发现导航可达类型
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<WorkItemLog> Logs => Set<WorkItemLog>();
    public DbSet<TrainingUser> Users => Set<TrainingUser>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // 幂等的一次性模型构建；不要在里面读 HttpContext / 当前时间 / 配置值
        b.Entity<WorkItem>(e => e.ToTable("WorkItem"));

        // 运行时查看合并后的元数据（调试用，不是配置手段）
        // var et = b.Model.FindEntityType(typeof(WorkItem));
        // var fk = et?.FindProperty(nameof(WorkItem.AssigneeId));
    }
}
// 无 DbSet 但被导航指到 → 照样进模型；想排除只能 b.Ignore<T>()
```

## 16. `ToTable` / `HasColumnName` / `HasColumnType`：名字与类型是怎么定下来的

表名默认取 `DbSet` 属性名（所以 `WorkItems` 会生成 `WorkItems` 表），项目里用 `e.ToTable("WorkItem")` 显式改成单数；`ToTable("WorkItem", "dbo")` 可指定 schema；`HasColumnName("work_item_id")` 改列名；`HasColumnType("datetime2(3)")` 强行覆盖提供程序推断的类型。类型映射本身是提供程序的职责：`string` → `nvarchar(max)`（可空性另算）、`int` → `int`、`long` → `bigint`、`bool` → `bit`、`DateTime` → `datetime2`、`decimal` → `decimal(18,2)`、`int?` → 同样的 SQL 类型但 `NULL`。`HasMaxLength(200)` 会把 `nvarchar(max)` 变成 `nvarchar(200)`——**长度不是额外的校验，而是改变了列类型本身**，这也是"不写长度就没法建索引"的原因（SQL Server 不允许 `nvarchar(max)` 作索引键）。

`HasColumnType` 与 `HasMaxLength` / `HasPrecision` 的分工要分清：前者是"我直接指定 SQL 类型文本"，后者是"我描述 CLR 侧语义，由提供程序翻译"。指定 `HasColumnType` 会绕过映射推断，容易导致 Migration 与 CLR 类型不匹配（比如写成 `varchar(200)` 而属性是 `string`，读回时的 Unicode 行为变化），所以公司里优先用语义化 API，只在提供程序无法推断的极少数场景才覆盖。金额一律 `decimal`（字面量带 `m`），用 `HasPrecision(18,2)` 固定精度，避免默认 `decimal(18,2)` 与业务口径不一致时还要靠记忆。

```csharp
b.Entity<WorkItem>(e =>
{
    e.ToTable("WorkItem", "dbo");                         // → CREATE TABLE [dbo].[WorkItem]
    e.Property(x => x.Title).HasMaxLength(200);           // → nvarchar(200)，不是 nvarchar(max)
    e.Property(x => x.CreatedAt).HasColumnName("created_at"); // → [created_at] datetime2
    e.Property(x => x.EstimateHours).HasPrecision(18, 2); // → decimal(18,2)
    e.Property(x => x.DueDate).HasColumnType("datetime2(3)"); // 覆盖推断，慎用
});
// 反例：只写类型不管长度，生成的 nvarchar(max) 列上建索引会失败
// b.Entity<WorkItem>().HasIndex(x => x.Title);  // 若 Title 无 HasMaxLength → 索引键非法
```

```sql
-- 上述配置生成的形状（节选）
CREATE TABLE [dbo].[WorkItem] (
    [Id] int NOT NULL IDENTITY,
    [Title] nvarchar(200) NULL,
    [EstimateHours] decimal(18,2) NULL,
    [created_at] datetime2 NOT NULL,
    [DueDate] datetime2(3) NULL,
    CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id])
);
```

## 17. `HasKey`、`HasAlternateKey`、复合主键与值生成原理

`HasKey` 声明主键，EF 顺带给 `int`/`long` 主键加 `ValueGeneratedOnAdd()`，翻译成 `IDENTITY`；复合主键只能 `HasKey(x => new { ... })` 且**不会**自增。主键在模型里还承担一个隐含职责：它是关系的默认被引用列，`HasForeignKey` 不配 `HasPrincipalKey` 时引用的就是它。`HasAlternateKey` 声明"替代键"：它不是主键，但会生成 `UNIQUE` 约束，并且可以被 `HasPrincipalKey` 指向——适合"外键引用业务唯一编码而不是 Id"的场景（例如 `WorkItem` 有个唯一的 `Code`，日志表存 `Code`）。注意替代键默认也是只读/值生成策略不同，别拿它当第二个主键用。

值生成的原理：`ValueGeneratedOnAdd` 让 EF 在 `SaveChanges` 后从数据库取回生成的值（`INSERT ... OUTPUT INSERTED.[Id]`），所以插入后的实体 `Id` 才有值；`ValueGeneratedNever()` 则完全由应用赋值，用于导入历史数据或复合键；`ValueGeneratedOnAddOrUpdate` 对应计算列/时间戳。一个常见困惑是"我给 `Id` 赋了 5，为什么插进去还是 1"——因为 `ValueGeneratedOnAdd` 下 EF 会忽略非默认值并让数据库生成。想让赋值生效必须显式 `ValueGeneratedNever()`，并且这会改变 Migration 里的 `IDENTITY` 形态。

```csharp
b.Entity<WorkItem>(e =>
{
    e.HasKey(x => x.Id);                          // → CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id])
    e.Property(x => x.Id).ValueGeneratedOnAdd();  // → IDENTITY，插入后回读 OUTPUT INSERTED.[Id]
    e.HasAlternateKey(x => x.Code);               // → CONSTRAINT [AK_WorkItem_Code] UNIQUE ([Code])
});
b.Entity<WorkItemTag>(e =>
{
    e.HasKey(x => new { x.WorkItemId, x.TagId }); // 复合主键，无 IDENTITY
});
// 导入历史数据：临时关掉自增（不要在正常业务里长期这么配）
// b.Entity<WorkItem>().Property(x => x.Id).ValueGeneratedNever();
```

```sql
CREATE TABLE [WorkItem] (
    [Id] int NOT NULL IDENTITY,
    [Code] nvarchar(50) NOT NULL,
    CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id]),
    CONSTRAINT [AK_WorkItem_Code] UNIQUE ([Code])
);
-- 复合主键的关联表
CREATE TABLE [WorkItemTag] (
    [WorkItemId] int NOT NULL,
    [TagId] int NOT NULL,
    CONSTRAINT [PK_WorkItemTag] PRIMARY KEY ([WorkItemId], [TagId])
);
```

## 18. 列约束：`IsRequired`、`HasMaxLength`、`HasPrecision` 与可空性的联动

`IsRequired()` 生成 `NOT NULL`；`IsRequired(false)` 生成 `NULL`。但项目启用了 `Nullable=enable`，所以**CLR 可空性本身就参与约定**：`string Title`（非空引用类型）与 `int`（值类型）默认按必需处理，生成 `NOT NULL`；`string? Description`、`int? AssigneeId`、`DateTime? DueDate` 生成 `NULL`。于是 `IsRequired` 多数时候只是把约定结果写死、防止后来有人把属性改成 `string?` 而悄悄放开约束；真正必须显式写的是"可空引用类型的属性要强制非空"或"要覆盖约定"的情况。`int?` 与 `string?` 在 CLR 里机制不同（`Nullable<T>` 结构体 vs 可空引用标注），但落到 SQL 都是 `NULL` 列，这一点在第 4 节已用于判断关系可选性。

`HasMaxLength(n)` 改列类型（`nvarchar(n)`），`IsUnicode(false)` 改 `varchar(n)`，`HasPrecision(p,s)` 改 `decimal(p,s)`，`IsFixedLength()` 改 `nchar/char`。这些都是**模型元数据**，不是运行时校验：EF Core 不会在 `SaveChanges` 前拿 `MaxLength` 去验证字符串长度（那是 ASP.NET Core MVC 的模型绑定验证干的活），超长字符串会一路走到数据库，由引擎报 8152/2628 并抛 `DbUpdateException`。这正是"约束在数据库、业务层负责翻译成明确结果"的分工：前端校验、DTO 注解、EF 模型、数据库列类型各管一段，谁都不能替代谁。金额字段一律 `decimal`，字面量带 `m`，避免 `double` 的二进制浮点误差进账。

```csharp
public class WorkItem
{
    public string Title { get; set; } = string.Empty;  // 非空引用 → NOT NULL
    public string? Description { get; set; }           // string? → NULL
    public int? AssigneeId { get; set; }               // int? → NULL（可选关系）
    public DateTime? DueDate { get; set; }
    public decimal? EstimateHours { get; set; }        // 金额/工时用 decimal，字面量带 m
}
b.Entity<WorkItem>(e =>
{
    e.Property(x => x.Title).IsRequired().HasMaxLength(200);   // nvarchar(200) NOT NULL
    e.Property(x => x.Description).HasMaxLength(2000);         // nvarchar(2000) NULL
    e.Property(x => x.EstimateHours).HasPrecision(9, 2);       // decimal(9,2) NULL
    e.Property(x => x.CreatedBy).IsUnicode(false).HasMaxLength(100); // varchar(100)
});
// 反例：不写 HasMaxLength → nvarchar(max)，索引建不上、超长直到数据库才发现
// b.Entity<WorkItem>().HasIndex(x => x.Title);
```

```sql
CREATE TABLE [WorkItem] (
    [Id] int NOT NULL IDENTITY,
    [Title] nvarchar(200) NOT NULL,
    [Description] nvarchar(2000) NULL,
    [AssigneeId] int NULL,
    [DueDate] datetime2 NULL,
    [EstimateHours] decimal(9,2) NULL,
    CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id])
);
-- INSERT 超长标题的明确结果：Msg 8152 / 2628，语句被拒，SaveChanges 抛 DbUpdateException
```

## 19. `HasDefaultValue` / `HasDefaultValueSql` 的时机与陷阱

`DEFAULT` 只在**插入语句没有提供该列的值**时由引擎填充，不是"值为 NULL 时填"。EF Core 的 `HasDefaultValue(const)` 与 `HasDefaultValueSql("GETUTCDATE()")` 都生成 `DEFAULT (...)`，区别在于前者是 CLR 常量（EF 把它写进迁移的默认值文本），后者是 SQL 表达式（每次插入由数据库求值，适合时间、序列、函数）。生成的 DDL 形如 `[CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE())`，迁移里还会记录 `defaultValueSql` 供快照比对。

最大的陷阱来自值类型：EF 把 CLR 默认值（`0`、`false`、`DateTime.MinValue`）视为"未提供值"，于是省略该列的 `INSERT`，让数据库填 `DEFAULT`。这在你确实想插入 `0` 或 `false` 时会悄悄变成默认值——比如 `IsActive` 配了 `HasDefaultValue(true)`，代码里 `new TrainingUser { IsActive = false }` 插进去仍是 `true`。修复办法是把属性改成可空值类型（`bool?`，用 `null` 表示"交给默认值"、`false` 表示明确值），或 `ValueGeneratedNever()` 后由应用每次显式赋值。另一个成本是：改默认值会产生 `AlterColumn` 迁移，在 SQL Server 上可能重建表，属于第 31 节讲的"改模型比改代码贵"的典型。

```csharp
b.Entity<TrainingUser>(e =>
{
    e.Property(x => x.IsActive).HasDefaultValue(true);         // → DEFAULT (1)
    e.Property(x => x.CreatedAt).HasDefaultValueSql("GETUTCDATE()"); // → DEFAULT (GETUTCDATE())
});
b.Entity<WorkItemLog>(e =>
{
    e.Property(x => x.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
});
// 陷阱：IsActive = false 被当成"未提供"，插入后仍是 true
// 显式要 false 时：改成 bool? 或 ValueGeneratedNever() 并在应用里赋值
// e.Property(x => x.IsActive).ValueGeneratedNever();
```

```sql
CREATE TABLE [User] (
    [Id] int NOT NULL IDENTITY,
    [DisplayName] nvarchar(100) NOT NULL,
    [IsActive] bit NOT NULL DEFAULT (1),
    [CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE()),
    CONSTRAINT [PK_User] PRIMARY KEY ([Id])
);
INSERT INTO [User] ([DisplayName]) VALUES (N'张三');  -- 省略两列 → 由 DEFAULT 填
INSERT INTO [User] ([DisplayName], [IsActive]) VALUES (N'李四', 0); -- 显式给值，DEFAULT 不生效
```

## 20. `HasCheckConstraint`：把 PRD 5.2 变成数据库层防线

`CHECK` 是一条附着在表上的布尔表达式，引擎在 `INSERT` / `UPDATE` 时逐行求值，为假或 `UNKNOWN` 之外就拒绝（SQL 里 `NULL` 求值为 `UNKNOWN` 时**通过**，所以表达式里对可空列必须显式写 `IS NULL OR ...`）。它是 PRD 5.2「任务状态只能取约定枚举值」在数据库层的最后一道防线：应用有 bug、有人直接跑脚本、有别的系统写同一个库，都绕不过去。EF Core 侧对应 `ToTable(t => t.HasCheckConstraint(名字, sql))`，需要把 SQL 表达式以字符串给出（EF 不解析它，原样写进迁移），所以列名要写数据库里的实际列名，并且方括号、引号要正确。

与 `HasConversion<int>()` 的关系要说清：值转换器只负责 CLR 枚举 ↔ 整数之间的映射，**不校验范围**，EF 会愉快地把 `(WorkItemStatus)99` 写成 `99`；补上 `CHECK ([Status] >= 0 AND [Status] <= 3)` 才真正挡住非法值（Day 17 也提过这点）。用 `HasConversion<string>()` 时对应 `CHECK ([Status] IN (N'Open', N'InProgress', N'Done', N'Cancelled'))`，但字符串列更宽、改名会破坏已有数据。约束名必须由你给（如 `CK_WorkItem_Status`），改表达式会生成 `DropCheckConstraint` + `AddCheckConstraint` 迁移，不会静默生效。

```csharp
b.Entity<WorkItem>(e =>
{
    e.Property(x => x.Status).HasConversion<int>();     // 只做映射，不校验范围
    e.Property(x => x.Priority).HasConversion<int>();
    e.ToTable("WorkItem", t => t.HasCheckConstraint("CK_WorkItem_Status", "[Status] >= 0 AND [Status] <= 3"));
});
// 反例：只写 HasConversion<int>() 不加 CHECK，(WorkItemStatus)99 会写入 99
// Day 26 按状态分组统计时会出现幽灵分组
```

```sql
ALTER TABLE [WorkItem] ADD CONSTRAINT [CK_WorkItem_Status]
    CHECK ([Status] >= 0 AND [Status] <= 3);
-- 违反的明确结果：Msg 547，UPDATE/INSERT 被拒，不会写入非法枚举值
UPDATE [WorkItem] SET [Status] = 99 WHERE [Id] = 1;
-- Msg 547: The UPDATE statement conflicted with the CHECK constraint ...
```

## 21. `HasIndex` / `IsUnique` / `HasFilter` 与索引命名的生成规则

`HasIndex` 声明的索引在 Migration 里变成 `CreateIndexOperation`，SQL Server 提供程序生成 `CREATE [UNIQUE] INDEX [IX_<表>_<列1>_<列2>] ON [表] ([列1], [列2]) [WHERE ...]`。列名按 `HasIndex` 里属性的顺序拼接，这是"最左前缀"的直接来源；`IsUnique()` 加 `UNIQUE`，`HasDatabaseName` 固定名字，`HasFilter` 生成筛选索引（`WHERE`，SQL Server 特有），`IncludeProperties`（EF 9+ 的 `IncludeProperties`）可加包含列形成覆盖索引。EF Core 的约定**自动为外键列建非唯一索引**，所以 `IX_Comment_WorkItemId` 不写也会有；显式写只为改名、加筛选/包含列或明确表达意图。

唯一索引还有个容易被忽略的语义：`IsUnique()` 生成的是唯一**索引**，可被 `HasPrincipalKey` 引用（第 27 节）；而 `HasAlternateKey` 生成的是 `UNIQUE` **约束**。两者在 SQL Server 上都能保证唯一性，但迁移操作名与后续引用方式不同。SQL Server 唯一索引对 `NULL` 的处理是"NULL 也是一个值"，所以可空列上的唯一索引最多允许一行 `NULL`；要"多个 NULL 允许、非 NULL 唯一"就得用筛选唯一索引 `HasFilter("[Col] IS NOT NULL")`。

```csharp
b.Entity<WorkItem>(e =>
{
    e.HasIndex(x => new { x.Status, x.CreatedAt });       // → IX_WorkItem_Status_CreatedAt
    e.HasIndex(x => x.AssigneeId)
     .HasFilter("[AssigneeId] IS NOT NULL");              // → 筛选索引
    e.HasIndex(x => x.Title).IsUnique()
     .HasDatabaseName("UX_WorkItem_Title");               // → CREATE UNIQUE INDEX ... 自定义名
});
b.Entity<Comment>(e =>
{
    e.HasIndex(x => x.WorkItemId);                        // 约定也会生成，显式写便于固定名
});
```

```sql
CREATE INDEX [IX_WorkItem_Status_CreatedAt] ON [WorkItem] ([Status], [CreatedAt]);
CREATE INDEX [IX_WorkItem_AssigneeId] ON [WorkItem] ([AssigneeId]) WHERE [AssigneeId] IS NOT NULL;
CREATE UNIQUE INDEX [UX_WorkItem_Title] ON [WorkItem] ([Title]);
CREATE INDEX [IX_Comment_WorkItemId] ON [Comment] ([WorkItemId]);
-- 唯一索引违反的明确结果：Msg 2601（Cannot insert duplicate key in object）
```

## 22. `HasConversion`：枚举与 CLR 值怎么变成列里的值

值转换器工作在**提供程序与 CLR 之间的边界**：写库时把 CLR 值转成 provider 值（参数化），读库时把 provider 值转回 CLR 值（物化）。`HasConversion<int>()` 把 `WorkItemStatus` 枚举存成 `int`，`HasConversion<string>()` 存成名字，`HasConversion<ValueConverter<TModel, TProvider>>()` 可自定义。关键收益是查询侧不变：`Where(x => x.Status == WorkItemStatus.Done)` 仍用强类型枚举写，EF 在生成参数时套用转换器，SQL 里是 `WHERE [Status] = @__status_0`（参数值是 `3` 或 `'Done'`），不会出现"数据库存 int、代码里到处写魔法数字"的分裂。

选型要看长期成本：`int` 窄、索引小、比较快，但**枚举成员重排或插入会改变数值含义**（`Open=0, InProgress=1` 里插一个值就错位），可读性差（直接看库是数字），且必须配 `CHECK` 或集中定义来兜底；`string` 可读、重排安全，但列更宽、索引更大，且**改枚举成员名会破坏已有数据**（除非同步写数据迁移）。PRD 4 说「状态值应集中定义」，Day 17 的决策记录里用 `HasConversion<int>()` 落库，所以本专题沿用 `int` + `CHECK` 的组合，并把"枚举值不要随意重排"当作配置约束记住。转换器只影响列值与参数，不影响列名、可空性、索引——它和 `IsRequired` / `HasMaxLength` 是正交的。

```csharp
public enum WorkItemStatus { Open, InProgress, Done, Cancelled }
public enum WorkItemPriority { Low, Normal, High, Urgent }

b.Entity<WorkItem>(e =>
{
    e.Property(x => x.Status).HasConversion<int>();       // → [Status] int NOT NULL
    e.Property(x => x.Priority).HasConversion<int>();     // → [Priority] int NOT NULL
    e.ToTable("WorkItem", t => t.HasCheckConstraint("CK_WorkItem_Status", "[Status] >= 0 AND [Status] <= 3"));
});
// 查询侧仍是强类型，转换器在参数化时生效
var done = await db.WorkItems.AsNoTracking()
    .Where(x => x.Status == WorkItemStatus.Done)          // → WHERE [Status] = @p (值 2)
    .CountAsync();
// 自定义转换器示例：把 bool 存成 'Y'/'N'
// e.Property(x => x.IsActive).HasConversion(new BoolToStringConverter("N", "Y"));
```

```sql
-- int 转换 + CHECK：窄、快、需要约束与集中定义兜底
[Status] int NOT NULL,
CONSTRAINT [CK_WorkItem_Status] CHECK ([Status] >= 0 AND [Status] <= 3)
-- string 转换的等价形状（若改决策）
-- [Status] nvarchar(20) NOT NULL,
-- CONSTRAINT [CK_WorkItem_Status] CHECK ([Status] IN (N'Open',N'InProgress',N'Done',N'Cancelled'))
```

## 23. 关系 Fluent API 语法拆解：`HasOne` / `WithMany` / `HasForeignKey` 各管什么

这一节专门拆那串最容易让人一头雾水的链式调用。以 `b.Entity<Comment>().HasOne(x => x.WorkItem).WithMany(x => x.Comments).HasForeignKey(x => x.WorkItemId)` 为例，把它当成一句结构化的话读：

- **`b.Entity<Comment>()`**：从 `Comment` 这个实体类型开始配置（它不一定是"从表"，只是配置的起点）。
- **`HasOne(x => x.WorkItem)`**：声明 `Comment` 端有一个**引用导航**（单个对象），EF 由此知道这端是"多"或"一"中的单一一侧。`HasOne<TrainingUser>()` 不带 lambda 的写法表示**没有导航属性**，只有关系本身（项目里 `WorkItem.AssigneeId` 就是这么配的）。
- **`WithMany(x => x.Comments)`**：切到关系的另一端，声明那端是**集合导航**（多个对象）。`WithMany()` 空参数 = 另一端没有集合导航；`WithOne(...)` = 一对一；`WithMany` 的 lambda 形参 `x` 属于**另一端类型**（`WorkItem`）。
- **`HasForeignKey(x => x.WorkItemId)`**：指定**从表**上哪一列存主表键值。这里的 `x` 又回到从表类型（`Comment`）。它同时把"谁是主体/谁是依赖"确定下来——**调用 `HasForeignKey` 的这一端就是从表**。
- **`HasPrincipalKey(...)`**（可选）：指定主表哪一列被引用，默认主表主键；引用替代键/唯一键时才写。
- **`.OnDelete(...)`、`.IsRequired(...)`**：最后补删除行为与可选性。

所以整句话是："`Comment` 有一个 `WorkItem` 引用，`WorkItem` 有一个 `Comments` 集合，`Comment.WorkItemId` 是外键列。" 反过来从 `WorkItem` 起点写也合法：`b.Entity<WorkItem>().HasMany(x => x.Comments).WithOne(x => x.WorkItem).HasForeignKey(x => x.WorkItemId)` —— 注意 `HasForeignKey` 的形参仍是 `Comment`。**决定 FK 归属的是 `HasForeignKey` 表达式的类型，不是 `Entity<T>()` 的 T**。这解释了为什么 `HasOne<TrainingUser>().WithMany().HasForeignKey(x => x.AssigneeId)` 能成立：`x` 是 `WorkItem`，外键在 `WorkItem` 上，指向 `TrainingUser` 的主键。

```csharp
b.Entity<Comment>(e =>
{
    e.HasOne(x => x.WorkItem)        // ① 从表端：一个引用导航（Comment.WorkItem）
     .WithMany(x => x.Comments)      // ② 主表端：一个集合导航（WorkItem.Comments）
     .HasForeignKey(x => x.WorkItemId)   // ③ 外键列在从表 Comment 上（x 是 Comment）
     .HasPrincipalKey(x => x.Id)         // ④ 可省略，默认引用主表主键
     .IsRequired()                       // ⑤ 关系必需 → [WorkItemId] int NOT NULL
     .OnDelete(DeleteBehavior.Cascade);  // ⑥ → ON DELETE CASCADE
});

// 从主表起点写，等价；HasForeignKey 的 x 仍是 Comment
b.Entity<WorkItem>(e =>
{
    e.HasMany(x => x.Comments).WithOne(x => x.WorkItem)
     .HasForeignKey(x => x.WorkItemId).OnDelete(DeleteBehavior.Cascade);
});

// 无导航属性的关系（项目真实写法）：WithMany() 空参数
b.Entity<WorkItem>(e =>
{
    e.HasOne<TrainingUser>().WithMany()
     .HasForeignKey(x => x.AssigneeId)   // x 是 WorkItem → FK 在 WorkItem 上
     .OnDelete(DeleteBehavior.SetNull);
});

// 反例：把 HasForeignKey 写成主表属性，EF 会把它当作另一条关系或抛配置异常
// .HasForeignKey(x => x.Id)   // x 是 Comment 时 Id 是 Comment 自己的主键，语义错
```

## 24. 一对多的四种写法与选型：双向、单向、无导航、影子 FK

同一条一对多关系，导航属性可以配成四种形状，DDL **完全一样**（外键列与约束不变），差别只在 CLR 侧能怎么访问、以及 EF 是否能自动"关系修复"。① 双向：从表有引用导航 + 主表有集合导航（项目里 `Comment ↔ WorkItem`）；② 单向引用：只有从表引用导航，`WithMany()` 空参数；③ 单向集合：只有主表集合导航，`WithOne()` 空参数；④ 完全无导航：两端都没有导航属性，靠 `HasOne<T>().WithMany()` 加 `HasForeignKey` 或字符串列名。项目里 `WorkItem.AssigneeId → TrainingUser` 属于②的变体（`HasOne<TrainingUser>().WithMany()`），`WorkItemLog` 在 Day 17 里也是先只配索引、关系留给学习者补。

**影子外键**是第④种的自然延伸：从表类里连外键属性都没有，EF 按约定在模型里创建一个只存在于元数据中的属性，列名规则是 `<导航属性名><主表主键名>`（有导航时）或 `<主表类型名><主表主键名>`（无导航时），例如 `WorkItemId`；可用 `HasForeignKey("WorkItemId")` 字符串版显式指定。影子属性在 `Include`、变更跟踪里都能用，但代码里不能 `x.WorkItemId`，只能通过 `EF.Property<int>(x, "WorkItemId")` 访问。选型原则：业务代码需要按外键过滤/赋值（分页、批量更新、DTO 映射）就保留显式外键属性，公司项目基本都这么做；影子 FK 适合纯关联表或不想让持久化细节进领域模型的场景。

```csharp
// ① 双向（项目采用）
public class Comment { public int WorkItemId { get; set; } public WorkItem? WorkItem { get; set; } }
b.Entity<Comment>().HasOne(x => x.WorkItem).WithMany(x => x.Comments)
 .HasForeignKey(x => x.WorkItemId);

// ② 单向引用：主表端没有集合导航
b.Entity<Comment>().HasOne(x => x.WorkItem).WithMany().HasForeignKey(x => x.WorkItemId);

// ③ 单向集合：从表端没有引用导航
b.Entity<WorkItem>().HasMany(x => x.Comments).WithOne().HasForeignKey(x => x.WorkItemId);

// ④ 无导航 + 影子外键：类里没有 WorkItemId，EF 在模型里造一列
public class AuditEntry { public int Id { get; set; } public string Action { get; set; } = string.Empty; }
b.Entity<AuditEntry>().HasOne<WorkItem>().WithMany()
 .HasForeignKey("WorkItemId")                    // 字符串列名 → 影子属性
 .OnDelete(DeleteBehavior.Cascade);
// 查询影子外键：EF.Property<int>(x, "WorkItemId")
var ids = await db.Set<AuditEntry>().AsNoTracking()
    .Where(x => EF.Property<int>(x, "WorkItemId") == 42)
    .Select(x => x.Id).ToListAsync();
```

## 25. 一对一配置：泛型参数决定外键归属的原理

一对一的配置链是 `HasOne(...).WithOne(...).HasForeignKey<从表>(...)`，比其他关系多了一个**泛型参数**，原因在第 6 节：两端都只有一个导航属性时，EF 无法从"哪边是集合"判断主体/依赖，必须显式指定谁持有外键。`HasForeignKey<WorkItemDetail>(x => x.WorkItemId)` 里的 `WorkItemDetail` 就是从表；若写成 `HasForeignKey<WorkItem>(...)`，生成的 DDL 会把外键挪到 `WorkItem` 上，整条关系方向翻转。`IsRequired()` 在这里描述的是**依赖端是否必须有主体**：`true` 时外键列 `NOT NULL`，`false` 时 `NULL`。

一对一唯一性的来源不是 `HasOne`，而是**外键列上的唯一索引/约束**：不写 `HasIndex(...).IsUnique()`（或让 EF 从 `HasOne.WithOne` 约定自动加），生成的就是普通 `FK`，数据库允许多个从表行指向同一个主表行，所谓"一对一"只在 CLR 导航属性的形状上成立、数据层挡不住。EF Core 对一对一关系会**自动给依赖端外键建唯一索引**，这是约定层的特殊照顾；但把索引删掉或改成复合索引就会破坏它。共享主键变体（`HasForeignKey<T>(x => x.Id)`，外键即主键）天然唯一，不需要额外索引，代价是从表 Id 不能自增。

```csharp
public class WorkItem { public WorkItemDetail? Detail { get; set; } }
public class WorkItemDetail
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }
    public string? AcceptanceCriteria { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
}
b.Entity<WorkItemDetail>(e =>
{
    e.HasOne(x => x.WorkItem).WithOne(x => x.Detail)
     .HasForeignKey<WorkItemDetail>(x => x.WorkItemId)  // 泛型参数 = 从表，决定 FK 归属
     .IsRequired()
     .OnDelete(DeleteBehavior.Cascade);
    e.HasIndex(x => x.WorkItemId).IsUnique();            // 唯一性真正来自这里
});
// 反例：不写 HasForeignKey<T>，两端都无集合导航时 EF 抛
// "Unable to determine the principal end of an association"
// b.Entity<WorkItemDetail>().HasOne(x => x.WorkItem).WithOne(x => x.Detail);
```

```sql
CREATE TABLE [WorkItemDetail] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [AcceptanceCriteria] nvarchar(2000) NULL,
    CONSTRAINT [PK_WorkItemDetail] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_WorkItemDetail_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem]([Id]) ON DELETE CASCADE
);
CREATE UNIQUE INDEX [IX_WorkItemDetail_WorkItemId] ON [WorkItemDetail] ([WorkItemId]);
```

## 26. 多对多配置：`UsingEntity` 的三个 lambda 与显式关联实体

EF Core 5 起的"跳过导航"（skip navigation）让 `HasMany(...).WithMany(...)` 直接表达多对多：EF 在模型里**自动生成一个关联实体类型**（CLR 里没有对应类，属于影子/共享类型实体），表名按两端类型名拼接，两个外键列按 `<导航属性名><主键名>` 命名，复合主键由两列组成，两个外键默认 `ON DELETE CASCADE`。`UsingEntity` 就是用来定制这个隐式关联实体的，它有三个常用重载/参数：配中间实体本身的 lambda（表名、列名、额外列、索引）、以及配它到左端/右端关系的两个 lambda。理解成"先造出中间那张表，再给它补两条一对多"，就不会觉得三个 lambda 莫名其妙。

带载荷时（第 7 节）不要用简写：显式定义 `WorkItemTag` 类，写 `UsingEntity<WorkItemTag>(...)` 或干脆不写 `HasMany.WithMany`，而是给 `WorkItemTag` 配两条 `HasOne.WithMany`。这样 `CreatedAt`、`CreatedBy` 才能在代码里赋值，也才能被 `Include` 和查询。关联表重复行的防线是 `UNIQUE ([WorkItemId], [TagId])` 或复合主键，两者选一；用代理主键时**必须**额外加唯一约束，否则业务上能插入两条相同关联。

```csharp
public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ICollection<WorkItem> WorkItems { get; set; } = new List<WorkItem>();
}
b.Entity<WorkItem>(e =>
{
    e.HasMany(x => x.Tags).WithMany(x => x.WorkItems)
     .UsingEntity(j =>
     {
         j.ToTable("WorkItemTag");                        // 中间表名
         j.Property<int>("WorkItemId").HasColumnName("WorkItemId");
         j.Property<int>("TagId").HasColumnName("TagId");
         j.HasKey("WorkItemId", "TagId");                 // 复合主键防重复
         j.HasIndex("TagId");                            // 另一端外键也要索引
         j.Property<DateTime>("CreatedAt").HasDefaultValueSql("GETUTCDATE()"); // 附加列
     });
});

// 带载荷：显式关联实体（推荐用于公司业务）
public class WorkItemTag
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }
    public int TagId { get; set; }
    public DateTime CreatedAt { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public Tag Tag { get; set; } = null!;
}
b.Entity<WorkItemTag>(e =>
{
    e.HasKey(x => x.Id);
    e.HasIndex(x => new { x.WorkItemId, x.TagId }).IsUnique();  // 代理主键下必须补唯一
    e.HasOne(x => x.WorkItem).WithMany().HasForeignKey(x => x.WorkItemId).OnDelete(DeleteBehavior.Cascade);
    e.HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
});
```

```sql
-- UsingEntity 生成的形状
CREATE TABLE [WorkItemTag] (
    [WorkItemId] int NOT NULL,
    [TagId] int NOT NULL,
    [CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE()),
    CONSTRAINT [PK_WorkItemTag] PRIMARY KEY ([WorkItemId], [TagId]),
    CONSTRAINT [FK_WorkItemTag_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_WorkItemTag_Tag_TagId] FOREIGN KEY ([TagId])
        REFERENCES [Tag]([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_WorkItemTag_TagId] ON [WorkItemTag] ([TagId]);
```

## 27. 自引用、复合外键与 `HasPrincipalKey` 的配置分工

自引用只是"两端同类型"的一对多，配置语法同第 23 节，但必须显式给 `OnDelete(DeleteBehavior.Restrict)`，原因在第 8 节：SQL Server 不接受自引用 `ON DELETE CASCADE`。复合外键则用于"主表的身份由两列共同决定"的场景，例如多租户下 `(TenantId, Code)` 才是唯一编码：`HasForeignKey(x => new { x.TenantId, x.Code })` 配 `HasPrincipalKey(x => new { x.TenantId, x.Code })`，且主表那两列必须先有 `HasAlternateKey` 或唯一索引，否则数据库无法保证"指向唯一一行"。`HasPrincipalKey` 的作用就是**把默认引用的主键换成替代键/唯一键**，这是理解外键的完整闭环：外键 = 从表列 + 主表被引用键，两端都要指定。

复合外键的列数、顺序、类型必须与 `HasPrincipalKey` 完全一致，否则迁移会生成报错或悄悄生成错误的约束；从表上通常也要按相同的列顺序建索引以支撑查找。EF Core 里若只写 `HasForeignKey` 不写 `HasPrincipalKey`，EF 会去找主表主键，找不到匹配的复合键就抛"foreign key properties are not compatible with the principal key"，这是配置复合关系时最常见的两类报错之一（另一类是导航属性配对歧义）。

```csharp
b.Entity<WorkItem>(e =>
{
    e.HasOne(x => x.Parent).WithMany(x => x.Children)
     .HasForeignKey(x => x.ParentId)
     .OnDelete(DeleteBehavior.Restrict);       // 自引用禁 Cascade
    e.HasIndex(x => x.ParentId);

    e.HasAlternateKey(x => new { x.TenantId, x.Code });  // → UNIQUE ([TenantId],[Code])
});
b.Entity<WorkItemExternalRef>(e =>
{
    e.HasOne(x => x.WorkItem).WithMany()
     .HasForeignKey(x => new { x.TenantId, x.WorkItemCode })  // 复合外键（从表两列）
     .HasPrincipalKey(x => new { x.TenantId, x.Code })        // 主表被引用列（替代键）
     .OnDelete(DeleteBehavior.Cascade);
    e.HasIndex(x => new { x.TenantId, x.WorkItemCode });
});
```

```sql
ALTER TABLE [WorkItem] ADD CONSTRAINT [AK_WorkItem_TenantId_Code] UNIQUE ([TenantId], [Code]);
CREATE TABLE [WorkItemExternalRef] (
    [Id] int NOT NULL IDENTITY,
    [TenantId] int NOT NULL,
    [WorkItemCode] nvarchar(50) NOT NULL,
    CONSTRAINT [PK_WorkItemExternalRef] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_WorkItemExternalRef_WorkItem_TenantId_WorkItemCode]
        FOREIGN KEY ([TenantId], [WorkItemCode]) REFERENCES [WorkItem] ([TenantId], [Code])
        ON DELETE CASCADE
);
```

## 28. `OnDelete(DeleteBehavior)`：数据库端与内存端的两套语义

`DeleteBehavior` 的取值之所以让人晕，是因为它同时描述**两件事**：生成什么样的 `ON DELETE` 子句，以及 `SaveChanges` 时对**已被 ChangeTracker 跟踪**的从表实体做什么。带 `Client` 前缀的（ClientCascade / ClientSetNull / ClientNoAction）只在内存端生效，数据库端生成 `ON DELETE NO ACTION`；不带前缀的会翻译成对应的 DDL 子句。SQL Server 没有 `RESTRICT` 关键字，所以 `DeleteBehavior.Restrict` 生成的是 `ON DELETE NO ACTION`，两者的差异在内存端：`Restrict` 会让 EF 在检测到被跟踪的从表实体时提前抛 `InvalidOperationException`，`NoAction` 则把判断完全交给数据库（可能得到 `DbUpdateException`）。

必需关系（`IsRequired()` 且 FK 不可空）的默认行为是 `Cascade`；可选关系（可空 FK）默认是 `ClientSetNull`——即"加载过的从表实体 FK 被置 null，没加载的由数据库 `NO ACTION` 决定"，这就会造成"同一操作在不同加载状态下结果不同"的经典坑。所以公司里几乎总是**显式写 `.OnDelete(...)`**，让 DDL 与内存行为一致。还要注意级联删除的实体必须被加载或由数据库处理：`Cascade` 在数据库端执行，未加载的从表行照样被删，EF 侧的 `SaveChanges` 不会因此改变任何已跟踪实体；若之后代码还拿着被删实体的引用，它仍停留在 `Unchanged` 状态，这是"内存与数据库不同步"的常见来源。

| `DeleteBehavior` | 生成的 SQL | 内存端（已跟踪从表） |
|---|---|---|
| `Cascade` | `ON DELETE CASCADE` | 标记删除 |
| `ClientCascade` | `ON DELETE NO ACTION` | 标记删除（要求已加载） |
| `SetNull` | `ON DELETE SET NULL` | FK 置 null |
| `ClientSetNull`（可选关系默认） | `ON DELETE NO ACTION` | FK 置 null |
| `Restrict` | `ON DELETE NO ACTION` | 提前抛 `InvalidOperationException` |
| `NoAction` | `ON DELETE NO ACTION` | 不处理，交给数据库 |

```csharp
b.Entity<Comment>(e =>
{
    e.HasOne(x => x.WorkItem).WithMany(x => x.Comments)
     .HasForeignKey(x => x.WorkItemId)
     .IsRequired()                                  // 必需关系，默认就是 Cascade，仍显式写
     .OnDelete(DeleteBehavior.Cascade);
});
b.Entity<WorkItem>(e =>
{
    e.HasOne<TrainingUser>().WithMany().HasForeignKey(x => x.AssigneeId)
     .OnDelete(DeleteBehavior.SetNull);             // 可选关系：显式覆盖 ClientSetNull 默认
});
// 反例：必需 FK 配 SetNull → 生成 ON DELETE SET NULL 但列是 NOT NULL，
// 删除用户时要么数据库报错，要么 EF 提前抛 InvalidOperationException
```

```sql
-- 三种配置对应的 DDL
CONSTRAINT [FK_Comment_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
    REFERENCES [WorkItem]([Id]) ON DELETE CASCADE
CONSTRAINT [FK_WorkItem_User_AssigneeId] FOREIGN KEY ([AssigneeId])
    REFERENCES [User]([Id]) ON DELETE SET NULL
-- Restrict / NoAction / ClientSetNull 都翻译成：
-- CONSTRAINT [FK_...] FOREIGN KEY (...) REFERENCES ... ON DELETE NO ACTION
```

## 29. `OwnsOne` 与 TPH：两种"不像关系的表映射"

有些表结构看起来像关系，其实不是外键。`OwnsOne` 配置**owned type（值对象）**：被拥有的类型没有自己的主键、不能有 `DbSet`、不能被别处引用，它的列默认**平铺到主表里**（`Address_City`、`Address_Street`），或用 `OwnsOne(...).ToTable(...)` 拆到独立表但共享主键并由 EF 自动管理级联。它表达"这部分数据没有独立身份，离开主表行就没有意义"，与"一对多/一对一"的区别是：关系靠外键连接两张可独立查询的表，owned 靠列/共享键从属于一个所有者。把值对象误建成实体，会多出一张表、一个 `Id`、一次 `JOIN`；把实体误建成 owned，会失去独立查询与被引用的能力。

TPH（Table Per Hierarchy）继承则是另一种：`HasDiscriminator<string>("Kind").HasValue<OpenTask>("O").HasValue<DoneTask>("D")` 让**同一个继承层次的所有类型共用一张表**，加一个鉴别器列区分行，子类特有的列必须可空（因为其他子类的行没有这些值）。它不是关系，是"把类型信息编码成一列"。TPH 读快（无 JOIN）、写浪费（可空列多）；TPT / TPC 各有取舍，但训练阶段只需知道"看到 `Discriminator` 列就明白这一张表承载了多个 CLR 类型"，不要把它当成外键去配 `HasOne`。

```csharp
public class Address { public string? City { get; set; } public string? Street { get; set; } }
public class TrainingUser { public int Id { get; set; } public Address? Address { get; set; } }

b.Entity<TrainingUser>(e =>
{
    e.OwnsOne(x => x.Address, a =>
    {
        a.Property(p => p.City).HasMaxLength(50).HasColumnName("City");
        a.Property(p => p.Street).HasMaxLength(200).HasColumnName("Street");
    });  // 默认平铺到 [User] 表；a.ToTable("UserAddress") 则拆表共享主键
});
// TPH：一张表 + 鉴别器列
b.Entity<WorkItem>().HasDiscriminator<string>("Kind")
 .HasValue<WorkItem>("W").HasValue<UrgentWorkItem>("U");
```

```sql
-- OwnsOne 平铺：没有 [Address] 表、没有 FK
CREATE TABLE [User] (
    [Id] int NOT NULL IDENTITY,
    [City] nvarchar(50) NULL,
    [Street] nvarchar(200) NULL,
    CONSTRAINT [PK_User] PRIMARY KEY ([Id])
);
-- TPH：鉴别器 + 子类可空列
-- ALTER TABLE [WorkItem] ADD [Kind] nvarchar(max) NOT NULL, [UrgentReason] nvarchar(200) NULL;
```

## 30. 原理：约定引擎如何"猜"出一条关系

不改一行配置时，EF Core 的 `ConventionSet` 按固定顺序把 CLR 类型翻译成 `IModel`：先发现实体类型（`DbSet` + 导航可达），再跑主键约定（`Id` / `<类型名>Id`），接着跑**关系发现约定**——扫描所有导航属性，尝试把两个类型之间的引用导航与集合导航配对（一端 `HasOne`、一端 `WithMany` 就是一对多；两端都是引用就是一对一；两端都是集合就是多对多），配对失败或出现多个候选就抛 `InvalidOperationException`，报错文本形如「Unable to determine the relationship represented by navigation property 'X.Y' of type 'Z'」，此时必须用 Fluent API 明确指定。

配对成功后跑**外键属性发现约定**：按优先级在从表上找名为 `<导航属性名><主表主键名>`、`<主表类型名><主表主键名>`、`<主表主键名>` 的属性（如 `WorkItemId`），找到了就用它做外键属性，找不到就**创建一个影子属性**并沿用同样的命名。所以"命名对了就自动配上，命名错了就莫名多出一列"不是玄学：`Comment.WorkItemId` 正好命中第一条规则，于是 `HasForeignKey` 都可以不写（但公司里仍显式写以防重构改坏）。最后才跑类型映射、值生成、索引（外键列索引）等约定。Fluent API 之所以"最后赢"，是因为它在约定集执行完之后由 `OnModelCreating` 直接改 `IMutableModel`，属于显式覆盖。

```csharp
// 约定命中：无需任何关系配置
public class Comment
{
    public int Id { get; set; }                  // 主键约定
    public int WorkItemId { get; set; }          // 外键属性发现约定：<导航名>Id
    public WorkItem? WorkItem { get; set; }      // 引用导航
}
public class WorkItem
{
    public int Id { get; set; }
    public ICollection<Comment> Comments { get; set; } = new List<Comment>();
}
// 生成的模型等价于：HasOne(c => c.WorkItem).WithMany(w => w.Comments)
//                    .HasForeignKey(c => c.WorkItemId) + IX_Comment_WorkItemId

// 约定失败例：两个同类型导航无法配对，必须显式
public class WorkItem
{
    public TrainingUser? Assignee { get; set; }
    public TrainingUser? Reporter { get; set; }
}
b.Entity<WorkItem>(e =>
{
    e.HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeId);
    e.HasOne(x => x.Reporter).WithMany().HasForeignKey(x => x.ReporterId);
});
// 若只写 HasForeignKey 不写 HasOne，EF 会造出影子列 "WorkItemId" 而不是用现有属性
```

## 31. 原理：模型快照 → Migration 差异 → DDL 的完整链路

`OnModelCreating` 产出的是内存里的 `IModel`，数据库里已有什么则由 `AppDbContextModelSnapshot.cs` 记录（它是上一次迁移结束时模型的 C# 序列化表示）。`dotnet ef migrations add` 做的事是：**用 `ModelDiffer` 比较"当前 IModel"与"快照 IModel"，产出一组 `MigrationOperation`**（`CreateTableOperation`、`AddColumnOperation`、`CreateIndexOperation`、`AddForeignKeyOperation`、`AlterColumnOperation`、`DropTableOperation`…），把它们写进 `<时间戳>_InitialCreate.cs` 的 `Up`（正向）与 `Down`（逆向），同时更新快照。`dotnet ef migrations script` 再把操作列表交给 `SqlServerMigrationsSqlGenerator` 翻译成 `CREATE TABLE` / `CREATE INDEX` / `ALTER TABLE` 等 SQL 文本——**它只生成脚本不执行**，`dotnet ef database update` 才执行并把迁移 Id 写进 `__EFMigrationsHistory` 表。

这解释了几个现象：① 改一个 `HasMaxLength(200)` 会产生 `AlterColumn`，在 SQL Server 上可能重建表并丢数据，所以"改模型比改代码贵"；② 快照是**累积的**，来回改模型会留下一串翻转迁移，只能靠 `migrations remove`（仅限 Pending）或追加新迁移收拾；③ `EnsureCreated` 直接按当前模型建库、跳过迁移历史，之后无法增量演进，只适合一次性测试库；④ `Down` 里 `DROP TABLE` 必须**先删从表再删主表**，否则违反外键，这也是 Day 17 要求逐段审查 `Up`/`Down` 的原因。链路串起来就是：`Fluent API → IModel → 快照差异 → Up/Down → SQL 脚本 →（未执行）数据库`。

```csharp
// api/Data/Migrations/<时间戳>_InitialCreate.cs（生成物，节选）
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder m)
    {
        m.CreateTable(
            name: "WorkItem",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                          .Annotation("SqlServer:Identity", "1, 1"),
                Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                AssigneeId = table.Column<int>(type: "int", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkItem", x => x.Id);
                table.ForeignKey(
                    name: "FK_WorkItem_User_AssigneeId",
                    column: x => x.AssigneeId, principalTable: "User",
                    principalColumn: "Id", onDelete: ReferentialAction.SetNull);
                table.CheckConstraint("CK_WorkItem_Status", "[Status] >= 0 AND [Status] <= 3");
            });
        m.CreateIndex(name: "IX_WorkItem_Status_CreatedAt", table: "WorkItem",
            columns: new[] { "Status", "CreatedAt" });
    }
    protected override void Down(MigrationBuilder m)
    {
        m.DropTable("Comment");    // 先删从表，再删主表，否则 FK 阻止 DROP
        m.DropTable("WorkItemLog");
        m.DropTable("WorkItem");
        m.DropTable("User");
    }
}
```

```text
dotnet ef migrations add InitialCreate --project api/WorkTrackerPro.Api.csproj --output-dir Data/Migrations
dotnet ef migrations list --project api/WorkTrackerPro.Api.csproj --no-build     # InitialCreate (Pending)
dotnet ef migrations script --project api/WorkTrackerPro.Api.csproj --no-build -o Data/Migrations/InitialCreate.sql
-- 这一步只出脚本，数据库仍是 0 张表；执行才用 dotnet ef database update
```

## 32. 原理：外键约束的执行顺序、锁与多条级联路径

数据库不是"存完再检查"，而是在语句执行过程中按关系拓扑维护完整性。插入从表行时，引擎先按外键值去主表的被引用键上做一次查找（通常带共享锁，防止并发事务在你检查完之后删掉主表行），找不到就报 547 并回滚该语句；更新主表主键或删除主表行时，反查从表是否有引用，`NO ACTION` 拒绝、`CASCADE` 连带删、`SET NULL` 置空。整个 `DELETE` 及其级联动作在**同一条语句、同一个事务**里完成，任一步失败整条回滚——所以不会出现"评论删了、日志还在、主表删失败"的半截状态。SQL Server 的 `NO ACTION` 与标准 SQL 的 `RESTRICT` 区别在于检查时机：`NO ACTION` 在语句末检查（允许触发器/级联先修复引用），SQL Server 并不实现 `RESTRICT` 关键字，这也是 EF Core 把它翻译成 `ON DELETE NO ACTION` 的原因。

两条硬限制来自同一套检查机制：**多层级联路径**（错误 1785）——若从 A 出发存在两条不同的级联路径到达同一张表，SQL Server 拒绝建表，因为它无法保证级联动作的执行顺序不冲突；**自引用 CASCADE** 会形成循环，同样被拒。锁与成本上，外键检查是逐行的，批量插入 N 行从表就有 N 次主表键查找；`CASCADE` 删除主表时若从表外键列没有索引，就要全表扫描找引用行（第 11 节）。理解这些之后，"为什么外键列要建索引""为什么日志表用 NO ACTION 而评论用 CASCADE""为什么删不掉一个用户"就都是同一套机制的推论，而不是要背的规则。

```sql
BEGIN TRAN;
-- ① 插入从表：先查主表键存在，找不到 → 547，整条语句回滚
INSERT INTO [Comment] ([WorkItemId], [Content]) VALUES (999, N'孤儿');  -- Msg 547

-- ② 删除主表：CASCADE 连带删评论；NO ACTION 的日志存在则整条 DELETE 回滚
DELETE FROM [WorkItem] WHERE [Id] = 1;
-- Msg 547: The DELETE statement conflicted with the REFERENCE constraint
-- "FK_WorkItemLog_WorkItem_WorkItemId" ... 已 CASCADE 删除的评论随语句一起回滚
ROLLBACK;

-- ③ 多层级联路径：A→C 与 B→C 两条 CASCADE 都指向 C，建表/加约束时报 1785
-- Msg 1785: Introducing FOREIGN KEY constraint '...' on table '...'
-- may cause cycles or multiple cascade paths. Specify ON DELETE NO ACTION ...
```

```csharp
// 避开 1785 的配置：多条路径中至少一条不用 Cascade
b.Entity<WorkItemLog>(e =>
{
    e.HasOne<WorkItem>().WithMany(x => x.Logs)
     .HasForeignKey(x => x.WorkItemId)
     .OnDelete(DeleteBehavior.Restrict);       // → ON DELETE NO ACTION，切断第二条级联路径
});
b.Entity<Comment>(e =>
{
    e.HasOne(x => x.WorkItem).WithMany(x => x.Comments)
     .HasForeignKey(x => x.WorkItemId).OnDelete(DeleteBehavior.Cascade);
});
```

## 33. 原理：变更跟踪与关系修复（fixup）如何自动填外键

`DbContext` 的 `ChangeTracker` 给每个被跟踪实体保存状态（Added / Modified / Deleted / Unchanged）与原始值快照。**关系修复（fixup）** 是它的一项自动行为：当你设置某实体的导航属性时，EF 会同步反向导航、并把主表的主键值写进从表的外键属性；反之只设置外键属性时，若对应主实体已被跟踪，EF 也会把它挂到集合导航里。触发点是 `DetectChanges`（`Add`、`Attach`、`SaveChanges`、多数查询入口都会调用），所以"只 `new` 出对象、赋值给导航、从不 `Add`"不会产生任何 fixup，因为对象还没进跟踪器。

`SaveChanges` 插入时按**外键拓扑排序**：先插主表行拿到自增 Id，再插从表行，保证从表写 FK 时主表行已存在。这解释了两个常见现象：① 只设 `comment.WorkItem = workItem` 而不设 `WorkItemId`，`SaveChanges` 也能生成正确的 `INSERT`（fixup 在跟踪时已填好 FK）；② 从 `AsNoTracking` 查询或反序列化 DTO 得到的实体**没有被跟踪**，fixup 不会发生，只设导航不设 FK 会让外键列为 `NULL` 或 0 并触发 547/515。公司里写 Service 层时因此偏好"显式赋外键值"：它不依赖跟踪状态、能直接批量更新、DTO 映射也更直观。级联删除在内存端的行为（第 28 节）同样只作用于已跟踪实体，未加载的从表行由数据库 `ON DELETE` 处理。

```csharp
// ① 已跟踪：只设导航，fixup 自动填 WorkItemId，SaveChanges 按拓扑顺序插入
var workItem = new WorkItem { Title = "修复登录页", Status = WorkItemStatus.Open,
                              Priority = WorkItemPriority.High,
                              CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
var comment = new Comment { Content = "已复现", CreatedBy = "zhangsan", CreatedAt = DateTime.UtcNow };
comment.WorkItem = workItem;                 // 只设导航，不碰 WorkItemId
db.Comments.Add(comment);                    // Add 触发 DetectChanges → fixup
await db.SaveChangesAsync();
// 生成：INSERT [WorkItem] ... OUTPUT INSERTED.[Id];
//       INSERT [Comment] ([WorkItemId], ...) VALUES (@id, ...);  ← Id 来自上一句

// ② 显式 FK：不依赖跟踪，适合 DTO → 实体的 Service 写法
var log = new WorkItemLog { WorkItemId = workItem.Id, Action = "Created",
                            OldValue = null, NewValue = "Open",
                            Operator = "zhangsan", CreatedAt = DateTime.UtcNow };
db.Logs.Add(log);
await db.SaveChangesAsync();

// ③ 反例：AsNoTracking 出来的对象没被跟踪，fixup 不生效
var detached = await db.Comments.AsNoTracking().FirstAsync(x => x.Id == 1);
detached.WorkItem = workItem;                 // 无人跟踪，WorkItemId 不会变
// 正确：detached.WorkItemId = workItem.Id; db.Update(detached);
```

## 34. 原理：B 树、最左前缀与外键列的删除成本

非聚集索引是一棵按键值排序的 B 树：叶节点存键列 + 行定位符（堆 RID 或聚集键），所以"按 `Status` 查"能定位到连续区间，再按 `CreatedAt` 顺序读就已排好序，省掉一次 `Sort` 运算。复合索引 `(Status, CreatedAt)` 的排序是**先按 Status、再按 CreatedAt**，因此只有从最左列开始的连续前缀才能被利用：`WHERE Status = 1 ORDER BY CreatedAt` 命中，`WHERE Status = 1` 命中（前缀），`WHERE CreatedAt > ...` 用不上（跳过了最左列）。这也决定了列顺序原则：**等值条件列在前、范围/排序列在后**，与选择性高低一起权衡。若查询还要 `SELECT` 很多非键列，会额外做键查找（回表），此时用 `IncludeProperties` 加包含列形成覆盖索引，避免大量随机 IO。

外键列索引的成本推理来自第 32 节：删除主表行时引擎要判断"有没有从表行引用它"，即 `WHERE 从表.FK = @id`；没有索引就是全表扫描，`CASCADE` 删主表时还要扫全表找要删的行。数据量到百万级时，一个没索引的外键会让一次 `DELETE` 变成数十秒并长时间持锁。反过来索引不是免费的：每个 `INSERT`/`UPDATE`/`DELETE` 都要维护所有相关 B 树，列越宽（`nvarchar(max)` 不能作键）、索引越多，写放大越明显。EF Core 自动给外键建索引正是为了避免前一项灾难，而 `HasIndex` 手动补的是**业务查询模式**（Day 19 的状态筛选 + 时间排序、Day 21 的按负责人筛选），两者分工不同。

```sql
-- 复合索引能/不能用上的对照
CREATE INDEX [IX_WorkItem_Status_CreatedAt] ON [WorkItem] ([Status], [CreatedAt]);
SELECT * FROM [WorkItem] WHERE [Status] = 1 ORDER BY [CreatedAt] DESC;  -- Seek + 有序
SELECT * FROM [WorkItem] WHERE [Status] = 1;                            -- Seek（最左前缀）
SELECT * FROM [WorkItem] WHERE [CreatedAt] > '2026-01-01';               -- Scan（跳过最左列）
-- 覆盖索引：把常查列放进 INCLUDE，避免键查找
CREATE INDEX [IX_WorkItem_AssigneeId_Cover] ON [WorkItem] ([AssigneeId]) INCLUDE ([Title], [Status]);
-- 缺外键列索引时，删主表要扫从表（IX_Comment_WorkItemId 正是为此）
DELETE FROM [WorkItem] WHERE [Id] = 42;   -- 有 IX_Comment_WorkItemId → 索引查找；没有 → 全表扫描
```

```csharp
b.Entity<WorkItem>(e =>
{
    e.HasIndex(x => new { x.Status, x.CreatedAt });   // 等值列在前、排序列在后
    e.HasIndex(x => x.AssigneeId);                    // 外键列：支撑按负责人筛选 + 删用户时检查
});
// 只读列表按业务形状投影，避免 SELECT * 带来的键查找
var page = await db.WorkItems.AsNoTracking()
    .Where(x => x.Status == WorkItemStatus.Open)
    .OrderByDescending(x => x.CreatedAt)
    .Skip(0).Take(20)
    .Select(x => new { x.Id, x.Title, x.Status, x.CreatedAt })
    .ToListAsync();
```

## 35. 综合：PRD → ER → 完整 `OnModelCreating` → 生成的 DDL 逐行对照

把全篇收成一张对照表：左侧是 PRD 第 4 节的实体与第 5 节的规则，中间是 `AppDbContext.OnModelCreating` 的配置（Day 17 的真实形状），右侧是 `dotnet ef migrations script` 产出的 SQL。先看关系清单：`User 1 — * WorkItem`（`AssigneeId` 可空、`SET NULL`）、`WorkItem 1 — * Comment`（必填、`CASCADE`）、`WorkItem 1 — * WorkItemLog`（必填、`CASCADE`）；再看约束清单：四个 `IDENTITY` 主键、`Title` 等列的 `NOT NULL` + 长度、两个枚举的 `int` 转换与 `CHECK`、四个索引（两个业务、两个外键）。**每一行 C# 都能指到一行 SQL**，这就是"代码建表"的全部秘密。

```csharp
// api/Data/AppDbContext.cs（沿用 Day 17 形状，补全 WorkItemLog 关系与第 20 节的 CHECK）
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
        b.Entity<TrainingUser>(e =>                                  // → CREATE TABLE [User]
        {
            e.ToTable("User");
            e.HasKey(x => x.Id);                                      // → CONSTRAINT [PK_User]
            e.Property(x => x.DisplayName).IsRequired().HasMaxLength(100); // → nvarchar(100) NOT NULL
        });

        b.Entity<WorkItem>(e =>                                      // → CREATE TABLE [WorkItem]
        {
            e.ToTable("WorkItem", t => t.HasCheckConstraint("CK_WorkItem_Status",
                "[Status] >= 0 AND [Status] <= 3"));                 // → CONSTRAINT [CK_WorkItem_Status]
            e.HasKey(x => x.Id);                                      // → [Id] int NOT NULL IDENTITY / PK
            e.Property(x => x.Title).IsRequired().HasMaxLength(200);  // → [Title] nvarchar(200) NOT NULL
            e.Property(x => x.Description).HasMaxLength(2000);        // → [Description] nvarchar(2000) NULL
            e.Property(x => x.Status).HasConversion<int>();           // → [Status] int NOT NULL
            e.Property(x => x.Priority).HasConversion<int>();         // → [Priority] int NOT NULL
            e.HasOne<TrainingUser>().WithMany()                       // → FOREIGN KEY ([AssigneeId])
             .HasForeignKey(x => x.AssigneeId)                        //   REFERENCES [User]([Id])
             .OnDelete(DeleteBehavior.SetNull);                       // → ON DELETE SET NULL
            e.HasIndex(x => new { x.Status, x.CreatedAt });           // → IX_WorkItem_Status_CreatedAt
            e.HasIndex(x => x.AssigneeId);                            // → IX_WorkItem_AssigneeId
        });

        b.Entity<Comment>(e =>
        {
            e.ToTable("Comment");
            e.HasKey(x => x.Id);
            e.Property(x => x.Content).IsRequired().HasMaxLength(2000);
            e.HasOne(x => x.WorkItem).WithMany(x => x.Comments)       // → FK_Comment_WorkItem_WorkItemId
             .HasForeignKey(x => x.WorkItemId)
             .OnDelete(DeleteBehavior.Cascade);                       // → ON DELETE CASCADE
            e.HasIndex(x => x.WorkItemId);                            // → IX_Comment_WorkItemId
        });

        b.Entity<WorkItemLog>(e =>
        {
            e.ToTable("WorkItemLog");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).IsRequired().HasMaxLength(50);
            e.HasOne<WorkItem>().WithMany(x => x.Logs)
             .HasForeignKey(x => x.WorkItemId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.WorkItemId);                            // → IX_WorkItemLog_WorkItemId
        });
    }
}
```

```sql
CREATE TABLE [User] (
    [Id] int NOT NULL IDENTITY,
    [DisplayName] nvarchar(100) NOT NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_User] PRIMARY KEY ([Id])
);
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
    CONSTRAINT [PK_WorkItem] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_WorkItem_Status] CHECK ([Status] >= 0 AND [Status] <= 3),
    CONSTRAINT [FK_WorkItem_User_AssigneeId] FOREIGN KEY ([AssigneeId])
        REFERENCES [User] ([Id]) ON DELETE SET NULL
);
CREATE TABLE [Comment] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [Content] nvarchar(2000) NOT NULL,
    [CreatedBy] nvarchar(100) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Comment] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Comment_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem] ([Id]) ON DELETE CASCADE
);
CREATE TABLE [WorkItemLog] (
    [Id] int NOT NULL IDENTITY,
    [WorkItemId] int NOT NULL,
    [Action] nvarchar(50) NOT NULL,
    [OldValue] nvarchar(500) NULL,
    [NewValue] nvarchar(500) NULL,
    [Operator] nvarchar(100) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_WorkItemLog] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_WorkItemLog_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_WorkItem_Status_CreatedAt] ON [WorkItem] ([Status], [CreatedAt]);
CREATE INDEX [IX_WorkItem_AssigneeId] ON [WorkItem] ([AssigneeId]);
CREATE INDEX [IX_Comment_WorkItemId] ON [Comment] ([WorkItemId]);
CREATE INDEX [IX_WorkItemLog_WorkItemId] ON [WorkItemLog] ([WorkItemId]);
```

## 36. 综合：从原理反推写法 —— 错误配置会生成什么

把前面的原理反过来用：看到一段配置，先推它会生成什么 DDL、运行时会出什么结果，就能在跑 Migration 之前发现大部分问题。下面五组是"代码建表一头雾水"时最典型的错法，每条都给出具体的生成物或失败结果，而不是笼统说"这样不好"。这类推理的依据永远是三层：约定引擎怎么补默认（第 30 节）、`ModelDiffer` 会算出什么操作（第 31 节）、数据库约束在语句执行时怎么拦（第 32 节）。

```csharp
// ① 只写导航、不写 HasForeignKey，且属性名不合约定
public class Comment { public WorkItem? WorkItem { get; set; } public int RefKey { get; set; } }
// 结果：约定按 <导航名><主键名> 造影子列 [WorkItemId]，RefKey 变成普通 int 列；
// 外键与业务字段各存一份，永远不同步 → 显式 .HasForeignKey(x => x.RefKey)

// ② HasConversion<int>() 不加 CHECK
// 结果：[Status] int NOT NULL 无任何范围约束，(WorkItemStatus)99 可写入 → 统计出现幽灵分组

// ③ 必需 FK 配 SetNull / 可空 FK 未显式 OnDelete
// 结果：NOT NULL 列上生成 ON DELETE SET NULL 无意义；可选关系默认 ClientSetNull
//       → 生成的 DDL 是 ON DELETE NO ACTION，加载状态不同结果不同

// ④ 无 HasMaxLength 的 string 上建索引
// b.Entity<WorkItem>().HasIndex(x => x.Title);  // Title → nvarchar(max)
// 结果：索引键非法，Migration 执行报 "Column 'Title' ... invalid for use as a key column"

// ⑤ 多对多不配 UsingEntity，也不显式关联实体
// 结果：生成 [TagWorkItem] 与 [TagsId]/[WorkItemsId] 列名，与团队命名规范不符；
//       后续要加 CreatedAt 时升级成实体，产生改主键/重建表的迁移
```

```sql
-- ① 的实际生成物（对照：影子列 + 无关列并存）
CREATE TABLE [Comment] (
    [Id] int NOT NULL IDENTITY,
    [RefKey] int NOT NULL,                    -- 业务以为的外键，其实只是普通列
    [WorkItemId] int NULL,                    -- 约定造出的影子外键列
    CONSTRAINT [PK_Comment] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Comment_WorkItem_WorkItemId] FOREIGN KEY ([WorkItemId])
        REFERENCES [WorkItem]([Id]) ON DELETE NO ACTION
);
-- ④ 的报错形状
-- Msg 1919 / 1916: Column 'Title' in table 'WorkItem' is of a type that is invalid
-- for use as a key column in an index / cannot be used as an index key
```

## 37. 综合：边界与失败结果的明确值

表设计与映射的最后一环是"失败时到底发生什么"。数据库给的从来不是异常对象，而是**错误号 + 语句被拒 + 事务回滚**；EF Core 统一包成 `DbUpdateException`（`SqlException` 在 `InnerException` 里），业务层要按错误号翻译成明确的 `false` / `null` / 错误码返回，而不是让异常冒泡成 500，也不把异常当流程控制。SQL Server 常见号：547（外键或 CHECK 冲突）、2601/2627（唯一索引或主键重复）、515（不允许 NULL）、8152/2628（字符串或二进制截断）、1785（多条级联路径，属于建表期错误）。`SaveChanges` 内部有事务，一条语句失败时**整批回滚**，但 ChangeTracker 里实体仍保持原状态，重试前要清楚这一点（必要时 `ChangeTracker.Clear()` 或分离实体）。

边界值同样要给明确结果：可空 FK 在 `SET NULL` 后从表行的 `AssigneeId` 变成 `NULL`，查询"我的任务"要按 `IS NULL` 过滤，不要期望出现"未分配"这个字符串；`DEFAULT` 只在列缺席时生效，显式给 `NULL` 会被 `NOT NULL` 拒绝；`CHECK` 里 `NULL` 求值为 `UNKNOWN` 视为通过，所以可空列的检查必须自己写 `IS NULL OR ...`；唯一索引里 NULL 也算一个值，可空唯一列最多一行 NULL。软删除（若决策采用）下所有查询要统一 `HasQueryFilter`，否则"约束还在、行却查不到"会让人误以为外键失效——这是把"表设计"和"查询行为"连起来看的最后一块。

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;

// 业务级写法：把数据库约束失败翻译成明确结果，不让异常当流程控制
public static async Task<(bool ok, string? error)> TryDeleteUser(AppDbContext db, int userId)
{
    try
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null) return (false, "USER_NOT_FOUND");   // 明确失败值
        db.Users.Remove(user);
        await db.SaveChangesAsync();                          // 内部事务，失败整批回滚
        return (true, null);                                  // SET NULL：其任务 AssigneeId 变 NULL
    }
    catch (DbUpdateException ex) when (ex.InnerException is SqlException sql)
    {
        return sql.Number switch
        {
            547 => (false, "REFERENCED_BY_OTHER_ROWS"),       // FK / CHECK 冲突
            2601 or 2627 => (false, "DUPLICATE_KEY"),
            515 => (false, "REQUIRED_VALUE_MISSING"),
            8152 or 2628 => (false, "VALUE_TOO_LONG"),
            _ => (false, $"DB_ERROR_{sql.Number}")
        };
    }
    // 注意：回滚后 ChangeTracker 中实体状态未复位，重试前可 db.ChangeTracker.Clear();
}
```

```sql
-- 边界与失败结果一览（均为语句被拒 + 回滚，不产生半行数据）
INSERT INTO [Comment] ([WorkItemId], [Content]) VALUES (999, N'x');       -- 547 孤儿外键
UPDATE [WorkItem] SET [Status] = 99 WHERE [Id] = 1;                        -- 547 CHECK
INSERT INTO [WorkItem] ([Title], [Status], [Priority], [CreatedAt], [UpdatedAt], [AssigneeId])
VALUES (N'重复标题', 0, 1, GETUTCDATE(), GETUTCDATE(), NULL);              -- 2601 唯一索引（若配置）
INSERT INTO [Comment] ([WorkItemId], [Content]) VALUES (NULL, N'x');       -- 515 NOT NULL
INSERT INTO [WorkItem] ([Title], [Status], [Priority], [CreatedAt], [UpdatedAt])
VALUES (REPLICATE(N'a', 201), 0, 1, GETUTCDATE(), GETUTCDATE());           -- 8152/2628 截断
-- 软删除决策下：HasQueryFilter(x => !x.IsDeleted) 让"行还在但查不到"成为统一口径
-- 可空 FK 的明确结果：DELETE FROM [User] WHERE [Id] = 3; → WorkItem.AssigneeId = NULL
SELECT * FROM [WorkItem] WHERE [AssigneeId] IS NULL;                        -- "未分配"用 IS NULL，不是字符串
```
