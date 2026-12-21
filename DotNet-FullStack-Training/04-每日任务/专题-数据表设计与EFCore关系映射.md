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
    e.ToTable(t =>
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
