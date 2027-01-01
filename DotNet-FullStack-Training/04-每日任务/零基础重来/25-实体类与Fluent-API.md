# 25 · 实体类与 Fluent API（细化版）：告诉 EF「类怎么对应表」

> 7 块结构见 `00-课程标准与读法.md`；19 课起按「先看见现象、再给术语」讲。前置：`02`（列类型与约束）、`17`/`18`（约束与外键）、`24`（`LogTo`）。

## 这一课只要记住一句话

**EF Core 心里有一份「它以为的表结构」（模型）；配置就是把这份结构改成和你真实表一致。用 `GenerateCreateScript()` 能把它打印出来看。**

## 0 先跑这条（30 秒，看见现象）

在 SSMS 里看**真实表**长什么样：

```sql
USE [EFCoreDiagnostic];
SELECT [COLUMN_NAME], [DATA_TYPE], [CHARACTER_MAXIMUM_LENGTH], [IS_NULLABLE]
FROM INFORMATION_SCHEMA.COLUMNS
WHERE [TABLE_NAME] = N'Product' ORDER BY [ORDINAL_POSITION];
```

| COLUMN_NAME | DATA_TYPE | CHARACTER_MAXIMUM_LENGTH | IS_NULLABLE |
|---|---|---|---|
| `ProductId` | `int` | NULL | `NO` |
| `ProductName` | `nvarchar` | 100 | `NO` |
| `CategoryId` | `int` | NULL | `YES` |
| `Price` | `decimal` | NULL | `NO` |
| `Stock` | `int` | NULL | `NO` |
| `IsActive` | `bit` | NULL | `NO` |
| `Remark` | `nvarchar` | 200 | `YES` |
| `CreatedAt` | `datetime2` | NULL | `NO` |

**看到什么**：这是数据库里**真的**结构。再在第 24 课的项目里跑一句，看 EF **心里以为**的结构：

```csharp
Console.WriteLine(db.Database.GenerateCreateScript());
```

会打印出 `CREATE TABLE [Product] ( ... )` 之类的 SQL。**两份结构对得上，EF 才能正确干活。**本课全部内容就是「怎么让它们对上」。

---

## 1 是什么（从「猜错了」这件事里抽名字）

**① 模型配置（Model Configuration）**
告诉 EF Core「类怎么对应表、属性怎么对应列、类之间怎么关联」。三种方式：

| 方式 | 定义 | 写在哪 |
|---|---|---|
| **约定（Convention）** | 不用写，EF 按规则猜：`Id` / `<类名>Id` → 主键；`CategoryId` → 外键；`Category` 导航属性 → 关系 | 无处 |
| **特性（Data Annotations）** | `[Table]` / `[Key]` / `[Required]` 标在类/属性上 | 实体类里 |
| **Fluent API** | `OnModelCreating` 里的链式调用 | `DbContext` 里 |

**优先级**：**Fluent API > 特性 > 约定**。一个项目选一种风格，别混着写。

**② 导航属性（Navigation）**
指向另一个实体的引用（`Product.Category`）或集合（`Category.Products`）。它对应第 13 课 JOIN 的「把编号换回名字」，但**导航属性不是外键列** —— 外键列仍然是 `CategoryId`（`int?`）。

**③ `HasOne` / `WithMany`**
描述关系两端：「一个商品有一个分类」/「一个分类有多个商品」，对应第 18 课的一对多外键。

**④ `DeleteBehavior`**
删父行时子行怎么处理，对应 SQL 的 `ON DELETE`（第 18 课）。

**⑤ 模型快照（Model Snapshot）**
配置汇总成的模型描述，第 26 课 Migration 靠它比对差异。

> **不是什么**：配置**只描述映射，不改数据库**（改库是第 26 课）；约定**不是魔法**，是固定的一套规则，猜错就得显式覆盖。

---

## 2 语法规范（先会 Fluent API 这一套）

### 2.1 特性写法（了解，本课不用）

```csharp
[Table("Product")]
public class Product
{
    [Key] public int ProductId { get; set; }
    [Required, MaxLength(100)] public string ProductName { get; set; } = "";
    [Column(TypeName = "decimal(18,2)")] public decimal Price { get; set; }
    public int? CategoryId { get; set; }
    [ForeignKey(nameof(CategoryId))] public Category? Category { get; set; }
}
```

### 2.2 Fluent API 写法（推荐，放进 `AppDbContext`）

```csharp
protected override void OnModelCreating(ModelBuilder mb)
{
    mb.Entity<Category>(e =>
    {
        e.ToTable("Category");
        e.HasKey(x => x.CategoryId);
        e.Property(x => x.CategoryName).HasMaxLength(50).IsRequired();
    });

    mb.Entity<Product>(e =>
    {
        e.ToTable("Product");
        e.HasKey(x => x.ProductId);
        e.Property(x => x.ProductName).HasMaxLength(100).IsRequired();
        e.Property(x => x.Price).HasColumnType("decimal(18,2)").IsRequired();
        e.Property(x => x.Remark).HasMaxLength(200);

        e.HasOne(x => x.Category)             // 一个商品有一个分类
         .WithMany(c => c.Products)             // 一个分类有多个商品
         .HasForeignKey(x => x.CategoryId)      // 外键列
         .OnDelete(DeleteBehavior.SetNull);     // 对应 ON DELETE SET NULL
    });
}
```

**两端都要补导航属性**（少了 EF 会自己造影子外键，容易和真实列名对不上）：

```csharp
public class Product  { public Category? Category { get; set; } }
public class Category { public List<Product> Products { get; set; } = new(); }
```

**常用方法**：`ToTable` / `HasKey` / `Property(...).HasMaxLength(n)` / `.IsRequired()` / `.HasColumnType("decimal(18,2)")` / `.HasColumnName("列名")`。
`string?` 对应可空列；`IsRequired()` 对应 `NOT NULL`（第 02、17 课）。关系三件套：`HasOne(...).WithMany(...).HasForeignKey(...)`；一对一用 `.WithOne(...)`。

---

## 3 为什么这样设计（5 个能看见的实验）

### 实验 1 · 把「EF 心里的表」打印出来

在第 24 课项目里：

```csharp
Console.WriteLine(db.Database.GenerateCreateScript());
```

对照 0 号那张 `INFORMATION_SCHEMA` 结果表逐列比。没配 `HasMaxLength(100)` 的地方，打印出来会是 `nvarchar(max)` —— 和真实表的 `nvarchar(100)` 不一致。

**结论**：EF 的模型是「它以为的表结构」。配置不一致时，跑 Migration 它会去**改表结构**（第 26 课），或查询时按错误类型生成参数。

### 实验 2 · 表名猜错，`LogTo` 立刻现形

去掉 `ToTable("Product")` 再跑 `CountAsync()`，`LogTo` 打印 `SELECT COUNT(*) FROM [Products] AS [p]` 然后报「对象名无效」（208，第 24 课实验 2）。

**结论**：默认表名取 `DbSet` 属性名。**约定优于配置**是为了让简单场景零配置，只在偏离时覆盖 —— 不是省事，是「先猜、猜错再改」。

### 实验 3 · 长度少配一个，看模型漂移

把 `.HasMaxLength(100)` 注释掉，再跑 `GenerateCreateScript()`：

| 配置 | 模型以为 | 真实表 |
|---|---|---|
| 有 `.HasMaxLength(100)` | `nvarchar(100)` | `nvarchar(100)` ✓ |
| 去掉 | `nvarchar(max)` | `nvarchar(100)` ✗ |

`decimal` 是个例外：`HasColumnType` 去掉后默认仍是 `decimal(18,2)`，**恰好一样**；若表里是 `decimal(10,4)` 就必须显式写。

**结论**：类型/长度必须跟真实表一致，`GenerateCreateScript()` 是核对工具。

### 实验 4 · `HasOne.WithMany` 就是第 18 课那条外键

配好导航属性与三件套后，在 `GenerateCreateScript()` 输出里能看到：

```sql
ALTER TABLE [Product] ADD CONSTRAINT [FK_Product_Category_CategoryId]
FOREIGN KEY ([CategoryId]) REFERENCES [Category] ([CategoryId]) ON DELETE SET NULL;
```

**结论**：和第 18 课手写的 `ALTER TABLE … ADD CONSTRAINT … FOREIGN KEY` 是同一件事。`OnDelete(DeleteBehavior.SetNull)` → `ON DELETE SET NULL`；`Cascade` ≈ `ON DELETE CASCADE`，`Restrict` ≈ `NO ACTION`。**别让数据库替你背锅，业务上想清楚再配**（可空外键上配 Cascade，删分类会连带删商品）。

### 实验 5 · 只加一端导航属性会怎样

只在 `Product` 里加 `Category`、不加 `Category.Products`，`WithMany(c => c.Products)` 就没法写 → 改成 `.WithMany()`，EF 可能生成**影子外键**，列名与真实表不一致。

**结论**：`WithMany(c => c.Products)` 需要集合端才能确定「一对多」的基数；两端都补，模型才和第 18 课的表设计对得上。

---

## 4 怎么用

**决策表**

| 需求 | 写什么 |
|---|---|
| 表名不是 `DbSet` 属性名 | `e.ToTable("真实表名")` |
| 主键不叫 `Id` | `e.HasKey(x => x.主键)` |
| 列名/类型/长度与默认不同 | `.HasColumnName` / `.HasColumnType` / `.HasMaxLength` |
| 列必须非空 | `.IsRequired()`（或 C# 不可空类型） |
| 一对多/一对一/多对多 | `HasOne.WithMany` / `HasOne.WithOne` / `HasMany.WithMany`（第 29 课） |
| 想看真实列定义 | `INFORMATION_SCHEMA.COLUMNS`（第 02 课） |
| 想看 EF 心里的定义 | `db.Database.GenerateCreateScript()` ← **本课最有用的一行** |
| 已有库想自动生成实体 | `dotnet ef dbcontext scaffold`（第 26 课） |

**固定步骤**：① 查真实表结构 → ② 写实体类（类型/可空性对齐）→ ③ `OnModelCreating` 里逐项覆盖约定 → ④ 配关系与 `DeleteBehavior` → ⑤ 用 `GenerateCreateScript()` 对照 → ⑥ 用 `LogTo` + `CountAsync()` 自检。

**新手只记两条**：① 不确定 EF 怎么映射，就打印 `GenerateCreateScript()` 对照真实表；② 一个项目只用 Fluent API 一种风格。

---

## 5 分步跑 → 先猜 → 对答案

### 第 1 步 · 加导航属性两端

```csharp
// Product 类里
public Category? Category { get; set; }
// Category 类里
public List<Product> Products { get; set; } = new();
```

**对答案**：光加属性不改数据库，第 24 课的 `CountAsync()` 仍是 14。导航属性只在**查询需要 JOIN 时**用（第 29 课 `Include`）。

### 第 2 步 · 配关系三件套，打印脚本

把 2.2 的 `OnModelCreating` 整段替换进去，再跑 `GenerateCreateScript()`。

**先猜**：输出里有没有 `FOREIGN KEY`？`ON DELETE` 是什么？

**对答案**：有 `FK_Product_Category_CategoryId`，`ON DELETE SET NULL`（实验 4）。

### 第 3 步 · 再查一次行数

```csharp
Console.WriteLine(await db.Products.CountAsync());
```

**对答案**：仍是 **14**。配置只改**模型**，不动数据库（第 26 课才动）。

### 第 4 步 · 故意漏一个配置，观察差异

注释掉 `HasMaxLength(100)`，重跑 `GenerateCreateScript()`，对比输出里 `ProductName` 的类型。

**对答案**：`nvarchar(100)` → `nvarchar(max)`（实验 3）。改完记得把注释去掉。

---

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 特性与 Fluent API 混用且冲突 | Fluent API 胜出，排查时容易困惑；统一一种风格 |
| 实体是 `int CategoryId` 而列允许 NULL | 读到 `数据线` 时转换报错；用 `int?` |
| `string` 没配 `HasMaxLength` | 模型以为是 `nvarchar(max)`；与真实表漂移（实验 3） |
| 只在一端加导航属性 | EF 可能生成影子外键，列名与真实表不一致（实验 5） |
| `DeleteBehavior.Cascade` 配在可空外键上 | 删分类会连带删商品（第 18 课风险）；可空外键用 `SetNull` / `Restrict` |
| **配置和真实表不一致还去跑 Migration** | EF 会生成 `ALTER TABLE` 去改你的练习表；**不报错但结构被改**，先核对再执行 |
| 改了配置但没重新生成模型 | 运行时模型缓存/快照仍是旧的（第 26 课） |

---

## 7 练习与对照

**①** 给 `Remark` 配上限长 200、可空，写出这一行：

```csharp
e.Property(x => x.Remark).HasMaxLength(200);
```

答案：`string?` 类型本身就表示可空，不用再写 `IsRequired(false)`。

**②** 不执行，说出下面这句配置表达的关系：

```csharp
e.HasOne(x => x.Category).WithMany(c => c.Products).HasForeignKey(x => x.CategoryId);
```

答案：**一对多**，一个分类对应多个商品，`Product.CategoryId` 是外键，指向 `Category.CategoryId`（第 18 课实验 4 的 `FOREIGN KEY`）。

**③** 判断：`.IsRequired()` 对应 SQL 里的什么？答案：`NOT NULL`（第 02、17 课）；在 C# 侧用非空引用类型 `string` 也能表达，`.IsRequired()` 是模型侧的显式声明。

**这一课最小要会的一句话**：**`INFORMATION_SCHEMA.COLUMNS` 看真实表、`GenerateCreateScript()` 看 EF 心里的表，两份对上了，配置就对了。**

**卡住了回头看**：`02`（列类型/长度 `NULL`）、`17`（约束）、`18`（外键与 `ON DELETE`）、`24`（`ToTable` 与 `LogTo`）、`26`（Migration 与模型快照）、`29`（导航属性与 `Include`）。

**下一课**：`26-Migration数据库迁移.md`
