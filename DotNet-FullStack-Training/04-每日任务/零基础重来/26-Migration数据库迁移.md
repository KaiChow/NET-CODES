# 26 · Migration（细化版）：用 C# 模型改表结构

> 7 块结构见 `00-课程标准与读法.md`；19 课起按「先看见现象、再给术语」讲。前置：`02`（DDL / `ALTER`）、`19`、`25`（模型配置）。

## 这一课只要记住一句话

**`migrations add` 只生成文件，`database update` 才真的跑 SQL；用 `migrations script` 把要跑的 SQL 导出来看一眼，它就变回第 02、19 课的 `CREATE TABLE` / `ALTER TABLE`。**

## 0 先跑这条（30 秒，看见现象）

```sql
USE [EFCoreDiagnostic];
SELECT name FROM sys.tables ORDER BY name;
```

| name（示例） |
|---|
| `Category` |
| `Customer` |
| `Order` |
| `Product` |
| …（你第 02、03 课建的和原有的表） |

**看到什么**：库里的表是「看得见、数得清」的。本课要做的是：**用 C# 代码在另一个新库里造出一张表，并在 SSMS 里亲眼确认它出现了**，同时把 EF 偷偷执行的 SQL 导出来看。

> 本课一律用**新库 `EFCoreLesson`**，不碰你的 `EFCoreDiagnostic` 练习库。

---

## 1 是什么（从「谁改了表」这件事里抽名字）

**① Migration（迁移）**
改实体类或配置 → EF Core 对比**上次的模型快照**和**现在的模型** → 生成一份 C# 改动文件（`Up` 建/改结构、`Down` 撤销）→ `database update` 时把改动变成 SQL 跑到数据库上。

> **不是什么**：迁移**不是**备份，也**不是**数据迁移工具（改结构，不搬业务数据）；`migrations add` **不执行**任何 SQL，只生成文件；迁移**不会自动跑**。

**② `Up()` / `Down()`**
应用 / 撤销这次结构改动，成对出现。但**回退不等于无损** —— `Down` 里删一列，列里的数据就没了。

**③ 模型快照（`*ModelSnapshot.cs`）**
上次迁移后模型的完整描述，用来算差异。第 25 课 `GenerateCreateScript()` 打印的就是这份模型的 SQL 版。

**④ `__EFMigrationsHistory`**
数据库里记录**已应用过哪些迁移**的表，0 号那种 `sys.tables` 查询能看到它。

**⑤ Database First / scaffold**
反过来：从已有数据库生成实体类和 `DbContext`（第 24 课手写的那些，它能代劳）。

---

## 2 语法规范（分 3 小步）

### 2.1 一次性准备

```bash
dotnet tool install --global dotnet-ef
dotnet new console -n EfLesson
cd EfLesson
dotnet add package Microsoft.EntityFrameworkCore.SqlServer
dotnet add package Microsoft.EntityFrameworkCore.Design   # 设计时工具必需
```

### 2.2 最小模型（新建 `LessonDbContext.cs`，用新库）

```csharp
using Microsoft.EntityFrameworkCore;

public class LessonDbContext : DbContext
{
    public DbSet<Book> Books => Set<Book>();
    protected override void OnConfiguring(DbContextOptionsBuilder o) =>
        o.UseSqlServer("Server=localhost;Database=EFCoreLesson;Trusted_Connection=True;TrustServerCertificate=True;");
}

public class Book
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public decimal Price { get; set; }
}
```

`Program.cs` 里先只写 `Console.WriteLine("ready");`（`dotnet ef` 会自己找 `DbContext`）。

### 2.3 三条命令

```bash
dotnet ef migrations add InitialCreate     # 只生成文件，不动库
dotnet ef migrations script -o init.sql    # ★ 导出会跑的 SQL 给你看
dotnet ef database update                  # 才真的执行
```

**常用命令表**

| 命令 | 作用 |
|---|---|
| `dotnet ef migrations add 名字` | 生成新迁移 |
| `dotnet ef database update` | 应用未执行的迁移 |
| `dotnet ef database update 0` | 回滚所有迁移 |
| `dotnet ef migrations remove` | 删掉最近一次**还没执行**的迁移 |
| `dotnet ef migrations script -o init.sql` | 导出 SQL 给 DBA 审 ← **本课最有用的一条** |
| `dotnet ef dbcontext scaffold "连接串" Microsoft.EntityFrameworkCore.SqlServer -o Models` | 从已有库生成模型 |

---

## 3 为什么这样设计（4 个能看见的实验）

### 实验 1 · `migrations add` 之后，库里什么都没变

跑完 `dotnet ef migrations add InitialCreate`，目录里多了 `Migrations/<时间>_InitialCreate.cs` 和 `LessonDbContextModelSnapshot.cs`。这时去 SSMS：

```sql
SELECT name FROM sys.databases WHERE [name] = N'EFCoreLesson';   -- 0 行，库都还没建
```

**结论**：`migrations add` **只生成 C# 文件**。打开那个 `.cs`，`Up()` 里是 `migrationBuilder.CreateTable(...)`，`Down()` 里是 `DropTable(...)` —— 都只是「描述」，不是执行。

### 实验 2 · 把要跑的 SQL 导出来看

```bash
dotnet ef migrations script -o init.sql
```

打开 `init.sql`，里面是**你熟悉的 SQL**（第 02、19 课）：

```sql
CREATE TABLE [Books] (
    [Id] int NOT NULL IDENTITY,
    [Title] nvarchar(max) NOT NULL,
    [Price] decimal(18,2) NOT NULL,
    CONSTRAINT [PK_Books] PRIMARY KEY ([Id])
);
CREATE TABLE [__EFMigrationsHistory] ( ... );
INSERT INTO [__EFMigrationsHistory] ([MigrationId],[ProductVersion]) VALUES (N'…_InitialCreate', N'8.0.x');
```

**结论**：迁移最终就是 `CREATE TABLE` + 往历史表插一行。**这就是「知其所以然」**：C# 迁移文件 → 翻译成 DDL → 数据库执行。生产上把这份 `init.sql` 交给 DBA 审，而不是让程序直接 `ALTER TABLE`。

### 实验 3 · `database update` 之后去 SSMS 数表

```sql
USE [EFCoreLesson];
SELECT name FROM sys.tables ORDER BY name;
SELECT * FROM __EFMigrationsHistory;
```

| sys.tables | `__EFMigrationsHistory` |
|---|---|
| `Books` | 一行 `…_InitialCreate` |
| `__EFMigrationsHistory` | （`ProductVersion` 是 EF 版本） |

**结论**：数据库自己记住哪些迁移跑过了，`database update` 才能**幂等**地只补没跑过的。删掉这张表或手改记录会导致重复建表。

### 实验 4 · 改一次模型，看差异怎么算出来

给 `Book` 加 `public string? Author { get; set; }`，然后：

```bash
dotnet ef migrations add AddAuthor
dotnet ef migrations script -o addauthor.sql
```

`addauthor.sql` 里是：

```sql
ALTER TABLE [Books] ADD [Author] nvarchar(max) NULL;
INSERT INTO [__EFMigrationsHistory] … VALUES (N'…_AddAuthor', …);
```

**结论**：EF 不去看数据库长什么样，而是对比**快照里的旧模型**和**现在的新模型**算出 `ALTER TABLE ADD`。所以快照文件和迁移文件**必须一起提交**到版本库；手改表结构会造成**模型漂移**（代码以为表长 A 样、库里是 B 样），别人拉代码跑起来就错。

---

## 4 怎么用

**决策表**

| 需求 | 用哪个 |
|---|---|
| 新项目、让 EF 建表 | `migrations add` + `database update` |
| 改了实体/配置 | **加一个新 Migration**，不要改已应用的旧文件 |
| 已有数据库、想生成实体类 | `dbcontext scaffold`（第 24 课手写的代码它能代劳） |
| 生产发布 | `migrations script -o init.sql` 交给 DBA |
| 想撤销一次还没执行的迁移 | `migrations remove` |
| **想看清会跑什么 SQL** | `migrations script` 或 `database update --verbose` |

**固定步骤**：① 改实体/配置 → ② `migrations add 有意义的名字` → ③ **看一眼生成的 `Up`/`Down`，再 `migrations script` 看 SQL** → ④ `database update` → ⑤ SSMS 里核对 `sys.tables` / 列定义 / `__EFMigrationsHistory`。

**本课最有用的一行**：`dotnet ef migrations script -o init.sql` —— 把迁移会跑的 `CREATE TABLE` / `ALTER TABLE` 导出来看，C# 迁移文件就不再是黑箱（实验 2）。

**新手只记两条**：① `add` 不执行、`update` 才执行；② 交付前一定 `migrations script` 审一遍 SQL。

---

## 5 分步跑 → 先猜 → 对答案

### 第 1 步 · 生成迁移

```bash
dotnet ef migrations add InitialCreate
```

**先猜**：SSMS 里 `EFCoreLesson` 库出现了吗？答案：**没有**（实验 1）。目录里多了两个 `.cs` 文件。

### 第 2 步 · 导出 SQL

```bash
dotnet ef migrations script -o init.sql
```

**对答案**：`init.sql` 里有 `CREATE TABLE [Books]`、`CREATE TABLE [__EFMigrationsHistory]` 和一条 `INSERT`（实验 2）。

### 第 3 步 · 执行

```bash
dotnet ef database update
```

然后跑实验 3 的两句 SQL。

**先猜**：出现哪几张表？`Books` 有哪几列？

**对答案**：**两张表** —— `dbo.Books`、`dbo.__EFMigrationsHistory`。`Books` 三列：`Id`（主键，自增）、`Title`（`nvarchar(max)`，因为没配 `HasMaxLength`，第 25 课实验 3）、`Price`（`decimal(18,2)`）。`__EFMigrationsHistory` 里有一行 `InitialCreate`。

### 第 4 步 · 加一列，再走一遍

```csharp
public string? Author { get; set; }
```

```bash
dotnet ef migrations add AddAuthor
dotnet ef migrations script -o addauthor.sql
dotnet ef database update
```

**对答案**：`Books` 多一列 `Author`（`nvarchar(max)`，可空）；`__EFMigrationsHistory` 多一行 `AddAuthor`；`addauthor.sql` 里是 `ALTER TABLE [Books] ADD [Author] nvarchar(max) NULL;`（实验 4）。

---

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 手改了表结构又跑迁移 | 模型与库漂移，可能生成错误 `ALTER` 或直接报错；先同步再跑 |
| `migrations remove` 已执行的迁移 | 删不掉；先 `database update <上一个>` 回退，再 remove |
| `database update 0` 在生产上跑 | **删表丢数据**；只在练习库用 |
| 忘了装 `Microsoft.EntityFrameworkCore.Design` | `dotnet ef` 报「无法创建设计时 DbContext」 |
| 多人同时 `migrations add` | 快照冲突；按顺序合并、必要时重新生成一次迁移 |
| 连接串里的库名写错 | 迁移跑到别的库上；执行前核对 `Database=` |
| `Down` 回滚含删列/删表的迁移 | **数据丢失**不可恢复；先备份 |
| **改了配置却没加新迁移** | 运行时按旧快照生成 SQL，出现列对不上等怪错，**不一定立刻报错** |
| 迁移文件没进版本库 | 别人拉代码后模型快照缺失，后续差异算错 |

---

## 7 练习与对照

**①** 给 `Book` 加 `public string? Author { get; set; }`，然后跑 `migrations add AddAuthor` + `database update`。答案：`Books` 多一列 `Author`（`nvarchar(max)`，可空）；`__EFMigrationsHistory` 多一行 `AddAuthor`。

**②** 不执行，说出 `migrations add` 与 `database update` 的区别。答案：前者只**生成 C# 迁移文件和更新快照**，不动数据库（实验 1）；后者才把未应用的迁移变成 SQL 执行，并写历史表（实验 3）。

**③** 判断：已有 `EFCoreDiagnostic` 库（里面有 `Order`、`Product`、`Category` 和数据），想用 EF Core 操作它，该跑 Migration 还是 scaffold？答案：**scaffold**（Database First）—— 库已存在且是别人建的，跑 Migration 会试图改它的结构。第 24 课就是手写等价代码连已有库。

**这一课最小要会的一句话**：**迁移 = 模型快照比对 → 生成 `Up`/`Down` → `migrations script` 导出 SQL 审 → `database update` 执行 → 历史表记一笔；全程都能在 SSMS 里核对。**

**卡住了回头看**：`02`（DDL、`ALTER TABLE`）、`19`（执行计划与结构变更）、`24`（DbContext 连已有库）、`25`（配置决定模型快照）、`29`/`30`（后续查询与性能）。

**下一课**：`27-CRUD与SaveChanges.md`
