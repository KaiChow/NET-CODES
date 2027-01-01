# 29 · 关系映射与 Include（细化版）：把编号变回对象

> 7 块结构见 `00-课程标准与读法.md`；19 课起按「先看见现象、再给术语」讲。前置：`13`（JOIN 细化版）、`18`（外键）、`25`（关系配置）、`24`（`LogTo`）、`28`（LINQ）。

## 这一课只要记住一句话

**`Include` 生成的就是第 13 课那条 `LEFT JOIN`；用 `LogTo` 打印出来对照，14 行结果一模一样。**

## 0 先跑这条（30 秒，看见现象）

接第 24 课的 `AppDbContext`（已带 `LogTo`），**先别加 Include**：

```csharp
await using var db = new AppDbContext(options);
var list = await db.Products.OrderBy(p => p.ProductId).ToListAsync();
Console.WriteLine(list.Count);                       // 14
Console.WriteLine(list[0].Category?.CategoryName);   // 空（null）
```

| 输出 | 说明 |
|---|---|
| `14` | 商品都查出来了 |
| （空行） | `Category` **是 null**，尽管库里 `CategoryId` 明明有值 |

**看到什么**：导航属性**默认不会自动加载**。这不是 bug，是设计。本课就学怎么让它加载，以及加载时 EF 到底发了什么 SQL。

---

## 1 是什么（从「编号变回对象」这件事里抽名字）

**① 导航属性（Navigation）**
指向另一个实体的引用（`Product.Category`）或集合（`Category.Products`）。前面 `Product` 里只有 `CategoryId`（编号），加上导航属性后才能直接拿到分类**对象**。

**② Include（预先加载 / Eager Loading）**
显式告诉 EF Core「查商品时把关联对象**一起查出来**」。

> **不是什么**：`Include` **不是** `SELECT` 列清单，它决定「额外带出哪些关联实体」，生成的 SQL 是 **JOIN**（第 13 课）；导航属性**默认不会自动加载**，不写 `Include`（或投影）时它是 `null` / 空集合。

**③ 投影（Projection）**
用 `.Select(...)` 直接挑出需要的列/表达式，不加载整个实体。**不是 Include 的等价替代**：投影不加载实体、不进跟踪器，只返回你要的匿名类型/DTO。

**④ `DeleteBehavior`**
删父行时子行怎么处理，对应 SQL 的 `ON DELETE`（第 18、25 课）。

---

## 2 语法规范（配置 + 两种取法）

### 2.1 配置三件套（第 25 课）

```csharp
mb.Entity<Product>()
  .HasOne(p => p.Category)            // 一个商品有一个分类
  .WithMany(c => c.Products)          // 一个分类有多个商品
  .HasForeignKey(p => p.CategoryId)   // 外键列
  .OnDelete(DeleteBehavior.SetNull);  // 删分类时把 CategoryId 置 NULL
```

两个类上**都要**补导航属性：

```csharp
// Category 里：public List<Product> Products { get; set; } = new();
// Product 里：public Category? Category { get; set; }
```

### 2.2 加载与投影

```csharp
var list = await db.Products
    .Include(p => p.Category)                    // 带出关联对象
    .ThenInclude(c => c.某导航属性)              // 多级（了解）
    .OrderBy(p => p.ProductId)
    .ToListAsync();

var rows = await db.Products
    .Select(p => new { p.ProductName,
                        CategoryName = p.Category != null ? p.Category.CategoryName : "未分类" })
    .ToListAsync();

var names = await db.Categories
    .Where(c => c.CategoryId == 1)
    .SelectMany(c => c.Products)                 // 把集合「摊平」成行
    .Select(p => p.ProductName)
    .ToListAsync();
```

**容易错的两条**：
- `Include` 生成 **LEFT JOIN**（外键可空 `int?`）或 **INNER JOIN**（外键必填）；本例外键可空 → LEFT JOIN。
- `OnDelete` 常用值：`Cascade`（父删子也删，必填外键默认）、`SetNull`（可空外键）、`Restrict`（有子记录就禁止删父）。

**多对多**（了解）：`mb.Entity<Product>().HasMany(p => p.Tags).WithMany(t => t.Products).UsingEntity(j => j.ToTable("ProductTag"));` —— EF 自动建中间表，因为关系模型一格只能放一个值（第 02、18 课）。

---

## 3 为什么这样设计（5 个能看见的实验）

### 实验 1 · 默认不加载，是设计不是 bug

0 号那段已跑过：`list[0].Category` 是 `null`，`LogTo` 打印 `SELECT [p].[ProductId], [p].[CategoryId], … FROM [Product] AS [p] ORDER BY [p].[ProductId]` —— **没有 JOIN**。

**结论**：若查 1 个商品就自动把分类、标签、订单全带出来，会引发不可控的 JOIN 爆炸 / N+1（第 30 课）。EF Core 让**调用方显式声明**要哪些关联，代价可控。

### 实验 2 · 加了 `Include`，`LogTo` 打印出第 13 课的 JOIN

```csharp
var list = await db.Products.Include(p => p.Category).OrderBy(p => p.ProductId).ToListAsync();
Console.WriteLine(list.Count);                       // 14
Console.WriteLine(list[0].Category?.CategoryName);  // 电子产品
Console.WriteLine(list[13].ProductName);            // 数据线
Console.WriteLine(list[13].Category == null);       // True
```

`LogTo` 打印（要点）：

```sql
SELECT [p].[ProductId], [p].[CategoryId], …, [c].[CategoryId], [c].[CategoryName]
FROM [Product] AS [p]
LEFT JOIN [Category] AS [c] ON [p].[CategoryId] = [c].[CategoryId]
ORDER BY [p].[ProductId]
```

| 观察点 | 结果 |
|---|---|
| 行数 | **14**（LEFT JOIN 不丢主表行） |
| `数据线` 的 `Category` | **null**（`CategoryId` 是 NULL，配不上） |

**结论**：这就是第 13 课第 3 步那条 JOIN。可空外键 → 「主表一行都不能少」→ LEFT JOIN；外键非空就是 INNER JOIN（第 13 课第 5 步）。**`Include` 生成的 SQL 是可以拿去 SSMS 里跑的**。

### 实验 3 · 投影只取两列，`LogTo` 看得见省了什么

```csharp
var rows = await db.Products
    .Select(p => new { p.ProductName,
                       CategoryName = p.Category != null ? p.Category.CategoryName : "未分类" })
    .ToListAsync();
```

`LogTo` 打印（要点）：

```sql
SELECT [p].[ProductName],
       CASE WHEN [c].[CategoryId] IS NOT NULL THEN [c].[CategoryName] ELSE N'未分类' END
FROM [Product] AS [p]
LEFT JOIN [Category] AS [c] ON [p].[CategoryId] = [c].[CategoryId]
```

| 写法 | SELECT 几列 | 是否跟踪实体 |
|---|---|---|
| `.Include(...)` | `Product` 全部列 + `Category` 全部列 | 是（两个实体） |
| 投影 `.Select(...)` | **2 列** | 否 |

**结论**：第 09 课的 `CASE WHEN` 和第 13 课的 `ISNULL` 都出现在生成的 SQL 里。`Include` 会取回整张 `Category` 的所有列并跟踪两个实体；投影网络和内存都省（第 30 课）。

### 实验 4 · 从集合端 Include

```csharp
var c1 = await db.Categories.Include(c => c.Products).FirstAsync(c => c.CategoryId == 1);
Console.WriteLine(c1.Products.Count);   // 6
```

**对答案**：**6**（分类 1 的 6 个商品：机械键盘、无线鼠标、显示器 27寸、降噪耳机、机械键盘 Pro、未上架样品）。这对应第 13 课第 8 步「一对多放大行数」—— 集合导航会把结果按行数放大，多个一对多集合同时 Include 要用 `.AsSplitQuery()`（第 30 课）。

### 实验 5 · `SelectMany` 把集合摊平

```csharp
var names = await db.Categories.Where(c => c.CategoryId == 1)
    .SelectMany(c => c.Products).Select(p => p.ProductName).ToListAsync();
```

**对答案**：6 个名字（同实验 4）。`LogTo` 里是 `INNER JOIN [Product] AS [p] ON [c].[CategoryId] = [p].[CategoryId]`。

**其余原理一句话**：`DeleteBehavior` 是数据库外键级联行为的模型侧表达（第 18 课）；`SetNull` 要求外键列可空（`int?`），`Cascade` 会静默删子行，**业务上想清楚再配**。

---

## 4 怎么用

**决策表**

| 需求 | 写什么 |
|---|---|
| 要「商品对象 + 它的分类对象」 | `.Include(p => p.Category)` |
| 要「分类对象 + 它的商品集合」 | `.Include(c => c.Products)` |
| **只要分类名几个字段** | **投影** `.Select(p => new { … })`，不要 Include |
| 从集合导航里摊平出多行 | `.SelectMany(...)` |
| 多级关联 | `.Include(...).ThenInclude(...)` |
| 多个一对多集合同时 Include | 考虑 `.AsSplitQuery()`（第 30 课） |
| 想看清生成什么 | `.LogTo(Console.WriteLine)` ← **本课最有用的一行** |
| 删父行时怎么处理子行 | `OnDelete(...)`，对应第 18 课 |

**固定步骤**：① 配好两端导航属性与 `HasOne/WithMany/HasForeignKey` → ② 问「要不要整个关联对象」→ ③ 要则 `Include`，只要几个字段则投影 → ④ 猜行数（LEFT JOIN 不丢主表行）并拿 `LogTo` 验证。

**新手只记两条**：① 忘了 `Include` 导航属性就是 null；② `Include` 的 SQL 拿去 SSMS 跑一遍，一切就懂了。

---

## 5 分步跑 → 先猜 → 对答案

| 步 | 代码 | 先猜 | 答案 |
|---|---|---|---|
| 1 | `.ToListAsync()` 不带 Include | `list[0].Category` 是什么 | `null`（实验 1） |
| 2 | `.Include(p => p.Category).ToListAsync()` | 几行？生成什么 JOIN？ | **14 行，LEFT JOIN**（实验 2） |
| 3 | `list[13].Category == null` | true / false | **True**（数据线，实验 2） |
| 4 | `.Include(c => c.Products).FirstAsync(c => c.CategoryId == 1)` | `Products.Count` | **6**（实验 4） |
| 5 | 投影 `.Select(...)` | `LogTo` 里 SELECT 几列 | **2 列**（实验 3） |

---

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 忘了 `Include` 就访问 `p.Category.CategoryName` | 导航属性是 `null`，**空引用异常**；或在投影里得到 NULL（0 号现象） |
| `Include` 多个一对多集合 | JOIN 结果按第 13 课第 8 步**放大行数**；用 `.AsSplitQuery()`（第 30 课） |
| `Include` 之后又 `.Select(...)` 投影 | 投影会让 `Include` 被忽略（不需要加载实体）；别混着写 |
| `SetNull` 配在非空外键上 | 删父行时报错/配置无效；可空外键才用 `SetNull` |
| `Cascade` 用在业务单据上 | 删分类静默删掉 6 个商品（第 18 课风险）；优先 `Restrict` / 软删除 |
| 导航属性只加一端 | EF 可能生成影子外键，列名与真实表不一致（第 25 课实验 5） |
| 序列化带双向导航的实体 | 循环引用（`Product.Category.Products…`）；返回 DTO 投影而不是实体 |
| 以为 `Include` 就是 `INNER JOIN` | 取决于外键可空性；本例是 **LEFT JOIN**（实验 2） |

---

## 7 练习与对照

**①** 查出「电子产品（CategoryId=1）」分类下的所有商品名：

```csharp
var names = await db.Categories
    .Where(c => c.CategoryId == 1)
    .SelectMany(c => c.Products)
    .Select(p => p.ProductName)
    .ToListAsync();
```

答案：**6 个** —— 机械键盘、无线鼠标、显示器 27寸、降噪耳机、机械键盘 Pro、未上架样品（实验 4、5）。

**②** 不执行，说出下面两句返回行数是否相同：

```csharp
var a = await db.Products.Include(p => p.Category).ToListAsync();
var b = await db.Products.ToListAsync();
```

答案：**相同（14 行）**。可空外键生成 LEFT JOIN，不丢主表行；区别只在 `a` 的每行 `Category` 有值（除 `数据线`），且 `a` 的 `LogTo` 里多一个 JOIN。

**③** 判断：只想显示「商品名 + 分类名」到列表页，用 `Include` 还是投影？答案：**投影**（`.Select(p => new { … })`），只取两列、不跟踪实体，比 `Include` 更省（实验 3、第 30 课）。

**这一课最小要会的一句话**：**`Include` = 一条 LEFT JOIN；要整个对象用 `Include`，只要几个字段用投影，两者生成的 SQL 都能用 `LogTo` 看见。**

**卡住了回头看**：`13`（LEFT JOIN、一对多放大行数）、`18`（外键与 `ON DELETE`）、`25`（`HasOne/WithMany`）、`28`（LINQ 与 `LogTo`）、`30`（`AsSplitQuery`、N+1、DTO）。

**下一课**：`30-性能与常见坑.md`
