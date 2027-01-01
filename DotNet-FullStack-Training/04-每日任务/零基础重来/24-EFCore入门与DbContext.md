# 24 · EF Core 入门（细化版）：DbContext 是连到库的那座桥

> 7 块结构见 `00-课程标准与读法.md`；19 课起按「先看见现象、再给术语」讲。前置：`01`–`23` 全部 SQL 课。从第 24 课起需要 .NET SDK 8+ 与 `dotnet` 命令行。

## 这一课只要记住一句话

**EF Core 只是把你的 C# 翻译成第 01–23 课那些 SQL；数据库里跑的还是 SQL。本课用一行 `LogTo` 把这层翻译打印出来，让它不再神秘。**

## 0 先跑这条（30 秒，看见现象）

```bash
dotnet --version
```

| 输出（示例） | 含义 |
|---|---|
| `8.0.xxx` | 装好了，能往下走 |

再在 SSMS 里跑一句，记下这个数：

```sql
USE [EFCoreDiagnostic];
SELECT COUNT(*) AS [Cnt] FROM [dbo].[Product];    -- 14
```

**看到什么**：14 行。本课所有 C# 代码的唯一目标，就是**用另一种写法得到同一个 14**，并把中间生成的 SQL 打印出来给你看。

---

## 1 是什么（从「翻译」这件事里抽名字）

**① ORM / EF Core**
**对象关系映射**：把「类」映射成「表」，把 **LINQ 查询翻译成 SQL** 交给数据库执行。你不再手写 SQL，但数据库里跑的仍是前 23 课的 SQL。

> **不是什么**：EF Core **不是**数据库，也不替你建库建表（那是第 26 课 Migration）；**不是**「不用懂 SQL」——生成的 SQL 仍需用第 19 课的执行计划去判断好坏。

**② 实体类（Entity）**
映射到一张表的 C# 类；**一个实例 ≈ 一行**。第 03 课插入的 14 行商品，在 C# 里就是 14 个 `Product` 对象。

**③ `DbSet<T>`**
映射到一张表的集合，是 LINQ 查询的入口。`db.Products.CountAsync()` 会被翻译成 `SELECT COUNT(*) FROM [Product] AS [p]`。

**④ `DbContext`**
**一次数据库会话**：连接 + **变更跟踪器**（记住查出来的每个实体的原始值，第 27 课）+ 模型；也是工作单元（Unit of Work）。

> **不是什么**：`DbContext` **不是**连接本身，它内部按需打开/关闭连接；**不是**全局单例，`await using` 用完就释放。

**⑤ 模型（Model）与 Provider**
模型 = EF Core 对「类 ↔ 表」映射关系的内在描述（第 25 课配置它）；**Provider** = 数据库驱动（`Microsoft.EntityFrameworkCore.SqlServer`），负责把 LINQ 翻成 T-SQL。

**⑥ 约定（Convention）**
不写配置时 EF 按固定规则猜：默认主键取 `Id` / `<类名>Id`，默认表名取 `DbSet` 属性名（`Products`）。**约定不是魔法，猜错就得显式覆盖**（`ToTable("Product")`）。

---

## 2 语法规范（分 4 小步，每步都能单独跑）

### 2.1 建项目、装包

```bash
dotnet new console -n EfLesson
cd EfLesson
dotnet add package Microsoft.EntityFrameworkCore.SqlServer
```

### 2.2 最小可跑版本（只做一件事：连库、数行数）

把下面**整段**替换 `Program.cs`，然后 `dotnet run`：

```csharp
using Microsoft.EntityFrameworkCore;

var conn = "Server=localhost;Database=EFCoreDiagnostic;Trusted_Connection=True;TrustServerCertificate=True;";
var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseSqlServer(conn)
    .LogTo(Console.WriteLine)          // ★ 把 EF 生成的 SQL 打印出来
    .Options;

await using var db = new AppDbContext(options);
Console.WriteLine("商品数 = " + await db.Products.CountAsync());

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Product>().ToTable("Product");
        mb.Entity<Category>().ToTable("Category");
    }
}

public class Product
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public int? CategoryId { get; set; }
    public decimal Price { get; set; }
    public int Stock { get; set; }
    public bool IsActive { get; set; }
    public string? Remark { get; set; }
    public DateTime CreatedAt { get; set; }
}
public class Category
{
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
}
```

### 2.3 连接串与命名规范

- `Trusted_Connection=True` 用 Windows 身份验证；`TrustServerCertificate=True` 只给本地开发证书用，**别上生产**。
- `Server=localhost` 换成你 SSMS 登录窗口里的「服务器名称」。
- 实体属性名/类型要与表列对应；`int?` 对应可为 NULL 的列，`string?` 对应 `nvarchar NULL`（第 02 课）。
- `DbSet<T>` 属性名是**默认表名**（`Products` → 表名 `Products`），所以要用 `ToTable("Product")` 覆盖成真实表名。
- 查询用 `async` 方法（`CountAsync` / `ToListAsync` / `FirstOrDefaultAsync`）并 `await`。

### 2.4 完整骨架里「暂时不用管」的部分

`DbContextOptionsBuilder` → 造配置；`OnModelCreating` → 配映射（第 25 课展开）；`await using` → 用完释放（释放时归还连接，不释放会耗尽连接池）。**24 课只要 2.2 那段能跑出 14 就行。**

---

## 3 为什么这样设计（用 LogTo 看见翻译）

### 实验 1 · 那句 `CountAsync()` 到底发了什么给数据库

跑 2.2 的代码，控制台除了 `商品数 = 14`，`LogTo` 还会打印出类似：

```
Executed DbCommand ...
SELECT COUNT(*)
FROM [Product] AS [p]
```

| 你写的 | 数据库收到的 |
|---|---|
| `await db.Products.CountAsync()` | `SELECT COUNT(*) FROM [Product] AS [p];` |

**结论**：**一模一样的 SQL**（第 10 课）。EF Core 只做翻译，计算仍发生在数据库 —— 因为数据库擅长集合运算与索引（第 01、19 课），把数据全拉到内存再筛是灾难。所以**SQL 学通了，第 28 课的 LINQ 只是换皮**。

### 实验 2 · 去掉 `ToTable("Product")` 会怎样

删掉那行再 `dotnet run`，`LogTo` 打印：

```
SELECT COUNT(*) FROM [Products] AS [p]
```

然后报「对象名 'Products' 无效」（**208**）。

**结论**：默认表名取 `DbSet` 属性名。约定与真实库不一致时**必须显式覆盖** —— 这就是第 25 课要解决的问题。

### 实验 3 · 加个 `Where`，看 SQL 怎么变

把那行改成：

```csharp
Console.WriteLine("贵的 = " + await db.Products.Where(p => p.Price >= 1000).CountAsync());
```

| 你写的 | 数据库收到的 |
|---|---|
| `.Where(p => p.Price >= 1000).CountAsync()` | `SELECT COUNT(*) FROM [Product] AS [p] WHERE [p].[Price] >= 1000;`（参数化形式可能是 `>= @__p_0`） |

**对答案**：控制台 `贵的 = 1`（只有 `显示器 27寸` 1299.00）；SSMS 里 `SELECT COUNT(*) FROM [dbo].[Product] WHERE [Price] >= 1000;` 也是 1（第 04、10 课）。

### 实验 4 · 为什么 `await using`

`DbContext` 实现 `IAsyncDisposable`，释放时归还连接；它内部还持有**变更跟踪器**（记住查出来的每个实体的原始值，第 27 课），活得越久占内存越多、越容易拿到过期数据。ASP.NET Core 里按请求（Scoped）创建（第 30 课）。

---

## 4 怎么用

**决策表**

| 需求 | 写什么 |
|---|---|
| 新建一个 EF Core 项目 | `dotnet new console` + `add package …SqlServer` |
| 连到已有的库 | 连接串 + `ToTable` 对齐真实表名（**不跑 Migration**） |
| 想确认连对了 | `await db.Products.CountAsync()` 对比 SSMS 里的 `COUNT(*)` |
| 想知道 EF 发了什么 SQL | `.LogTo(Console.WriteLine)` ← **本课最有用的一行** |
| 配置映射 | 第 25 课 `OnModelCreating` |
| 让 EF 帮建库建表 | 第 26 课 Migration |
| 在 Web 项目里用 | `AddDbContext`（第 30 课） |

**固定步骤**：① 建项目装包 → ② 按表结构写实体类 → ③ 写 `AppDbContext` 并 `ToTable` → ④ 连库加 `LogTo` → ⑤ 用 `CountAsync()` 自检 → ⑥ 再写查询。

**新手只记两条**：① 每次换写法都看一眼 `LogTo` 打印的 SQL；② 结果对不上时，先拿那句 SQL 去 SSMS 里跑一遍。

---

## 5 分步跑 → 先猜 → 对答案

### 第 1 步 · 数行数

```csharp
Console.WriteLine(await db.Products.CountAsync());
```

| 输出 | 对应 SQL |
|---|---|
| `14` | `SELECT COUNT(*) FROM [Product] AS [p]` |

**为什么是 14**：第 03 课插入的 `Product` 表共 14 行（0 号在 SSMS 里已核对）。

### 第 2 步 · 取第一行

```csharp
var p = await db.Products.FirstOrDefaultAsync();
Console.WriteLine(p?.ProductName);
```

| 输出 |
|---|
| `机械键盘` |

**注意**：按聚集索引顺序的第一行（第 19 课），这是「这次恰好」；要稳定顺序得写 `.OrderBy(p => p.ProductId)`（第 06 课集合无序）。`LogTo` 会打印 `SELECT TOP(1) … FROM [Product] AS [p]`。

### 第 3 步 · 取一批

```csharp
var list = await db.Products.Where(p => p.Price >= 1000).ToListAsync();
foreach (var x in list) Console.WriteLine($"{x.ProductName} {x.Price}");
```

| 输出 |
|---|
| `显示器 27寸 1299` |

`ToListAsync()` 是**真正执行查询**的那一句（在它之前只是在拼表达式）；对应第 04 课 `WHERE` + 第 06 课 `TOP`/排序。

### 第 4 步 · 对照 SSMS

把 `LogTo` 打印的那句 SQL 复制到 SSMS 里跑，确认结果一致。**这一步是 24–30 课所有「看不懂」时的通用解法。**

---

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 连接串服务器名/库名错 | 连接失败异常；按 SSMS 登录窗口的「服务器名称」填 |
| 忘了 `ToTable("Product")` | 去查不存在的 `Products` 表，报「对象名无效」（实验 2） |
| 实体属性类型与列不符 | 读/写时报转换异常；按 `INFORMATION_SCHEMA.COLUMNS` 核对（第 02 课） |
| `FirstOrDefaultAsync()` 不带 `OrderBy` | 能跑，但**哪一行不保证**（第 06 课） |
| 一个 `DbContext` 同时跑两个查询 | 不支持，不是线程安全的（第 30 课） |
| 同步 `.Count()` 与异步 `.CountAsync()` | 功能相同；Web 项目优先异步，避免阻塞线程 |
| 以为跑起来就会自动建表 | 不会；连已有库只做映射，建表是第 26 课 |
| `TrustServerCertificate=True` 上生产 | 只是本地开发证书用的；生产按 DBA 给的连接串 |
| 长期持有 `DbContext` | 跟踪器内存增长、数据可能过期（第 27、30 课） |

---

## 7 练习与对照

**①** 把 `CountAsync()` 换成 `FirstOrDefaultAsync()`，打印第一行的 `ProductName`。答案：`机械键盘`（要稳定得写 `.OrderBy(...)`）。

**②** 不执行，说出这句生成的 SQL 大概是什么：

```csharp
var n = await db.Products.Where(p => p.Price >= 100).CountAsync();
```

答案：`SELECT COUNT(*) FROM [Product] AS [p] WHERE [p].[Price] >= 100;`（参数化形式 `>= @__p_0`），对应第 04、10 课；结果是 **8**（`>=100` 的 8 个价格：399、129、1299、199、599、128、168、999）。用 `LogTo` 或 SSMS 核对。

**③** 判断：实体类里 `public int? CategoryId` 的 `?` 对应数据库里什么？答案：`CategoryId` 列**允许 NULL**（第 02 课 `[CategoryId] int NULL`），`数据线` 就是 NULL；写成 `int` 就对不上了。

**这一课最小要会的一句话**：**给 `DbContextOptionsBuilder` 加 `.LogTo(Console.WriteLine)`，EF Core 就不再黑箱 —— 每句 C# 都能看见它翻译成了哪句 SQL，拿去 SSMS 里对一遍就懂了。**

**卡住了回头看**：`01`（库/表/行/列、声明式）、`02`（列类型与 `NULL`）、`03`（14 行基线）、`04`/`10`（`WHERE` / `COUNT`）、`06`（集合无序）、`19`（聚集索引与执行计划）、`25`（映射配置）、`28`（LINQ 对照表）。

**下一课**：`25-实体类与Fluent-API.md`
