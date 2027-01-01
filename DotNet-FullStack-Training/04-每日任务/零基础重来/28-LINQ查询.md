# 28 · LINQ 查询（细化版）：用 C# 写 SQL

> 7 块结构见 `00-课程标准与读法.md`；19 课起按「先看见现象、再给术语」讲。前置：`04`、`06`、`10`、`13`、`24`（`AppDbContext` 连 `EFCoreDiagnostic`，带 `LogTo`）。

## 这一课只要记住一句话

**LINQ 方法名几乎就是 SQL 关键字；每一步都拿 `LogTo` 打印的 SQL 去对照前 23 课，就不需要死记。**

## 0 先跑这条（30 秒，看见现象）

```csharp
await using var db = new AppDbContext(options);

var q = db.Products.Where(p => p.Price >= 100);   // ★ 只写这一行，先别加终结方法
Console.WriteLine("拼完查询了");
```

**看到什么**：控制台只有「拼完查询了」，`LogTo` **没有打印任何 SELECT**。再加一句：

```csharp
Console.WriteLine(await q.CountAsync());           // 8
```

这时 `LogTo` 才打印 `SELECT COUNT(*) FROM [Product] AS [p] WHERE [p].[Price] >= @__p_0;`。

**结论**：`Where` 只是**攒描述**，`CountAsync` 才真去查库。这个现象叫**延迟执行**，本课就从它开始。

---

## 1 是什么（从「攒描述 → 发 SQL」里抽名字）

**① LINQ to Entities**
EF Core 的查询写法：用 C# 链式方法描述查询，由 Provider **翻译成 SQL** 交给数据库执行。

**② `IQueryable<T>`**
「还没执行的查询描述」，可以继续 `.Where(...).OrderBy(...)` 组合。0 号那个 `q` 就是它。

**③ 表达式树（Expression Tree）**
`p => p.Price >= 100` 被保存成**数据结构**（不是编译好的 IL），Provider 才能把它读成「列 `Price` ≥ 100」并生成 `WHERE`。

**④ 延迟执行 / 终结方法**
只写 `.Where(...).Select(...)` 不发 SQL；调用 `ToListAsync` / `FirstAsync` / `CountAsync` / `AnyAsync` / `SumAsync` 等**终结方法**才真去查。

> **不是什么**：EF Core **不是**把整张表拉到内存再用 C# 筛（那是 `AsEnumerable()` 之后的 LINQ to Objects）；**不是**所有 C# 方法都能翻译 —— 自定义函数、正则等会抛「could not be translated」；`Include` **不是** `SELECT` 列清单，它是关系加载（第 29 课）。

---

## 2 语法规范（SQL ↔ LINQ 对照表，本课的核心工具）

| SQL（前面课学的） | LINQ（EF Core） | `LogTo` 里会看到 |
|---|---|---|
| `FROM Product` | `db.Products` | `FROM [Product] AS [p]` |
| `WHERE Price >= 100` | `.Where(p => p.Price >= 100)` | `WHERE [p].[Price] >= @__p_0` |
| `ORDER BY Price DESC` | `.OrderByDescending(p => p.Price)` | `ORDER BY [p].[Price] DESC` |
| `SELECT ProductName, Price` | `.Select(p => new { p.ProductName, p.Price })` | 只 `SELECT` 这两列 |
| `TOP 3` | `.Take(3)` | `TOP(3)` 或 `FETCH NEXT 3 ROWS ONLY` |
| `OFFSET 3 ROWS FETCH NEXT 3` | `.Skip(3).Take(3)` | `OFFSET … FETCH NEXT …` |
| `COUNT(*)` / `SUM` | `.CountAsync()` / `.SumAsync(p => p.Price)` | `SELECT COUNT(*)` / `SELECT SUM(...)` |
| `GROUP BY CategoryId` | `.GroupBy(p => p.CategoryId)` | `GROUP BY [p].[CategoryId]` |
| `INNER JOIN Category` | `.Include(p => p.Category)`（第 29 课） | `LEFT JOIN` |

```csharp
var query = db.Products.Where(p => p.Price >= 100);   // 还没查库
var list  = await query.ToListAsync();                 // 这里才发 SQL
```

**容易错的三条**：
- 查询以 `await ... ToListAsync()` / `FirstAsync()` / `CountAsync()` / `AnyAsync()` 结尾；异步优先。
- 分页**必须**先 `OrderBy` 再 `Skip/Take`（第 06 课集合无序）。
- lambda 里只写简单比较、属性访问、少量 EF 可翻译的函数（如 `EF.Functions.Like`）。

---

## 3 为什么这样设计（5 个能看见的实验）

每个实验：**先猜 SQL 和结果 → 跑 → 对 `LogTo`**。

### 实验 1 · 延迟执行：只发一条组合好的 SQL

```csharp
var query = db.Products.Where(p => p.Price >= 100);
if (true) query = query.Where(p => p.IsActive);   // 按条件动态拼
Console.WriteLine(await query.CountAsync());
```

| `LogTo` 打印 | 结果 |
|---|---|
| `SELECT COUNT(*) FROM [Product] AS [p] WHERE [p].[Price] >= @__p_0 AND [p].[IsActive] = @__p_1` | **6** |

**结论**：两个 `Where` 被**合并成一条 SQL**，只查一次库。若每写一步就查一次是灾难；这也是「按条件动态加 Where」能成立的原因。

核对：价格 >=100 的 8 个里，`IsActive=0` 的是 `降噪耳机`(199) 和 `未上架样品`(999)，剩 **6** 个。

### 实验 2 · 投影只取两列

```csharp
var rows = await db.Products.OrderByDescending(p => p.Price)
                            .Select(p => new { p.ProductName, p.Price })
                            .Take(3).ToListAsync();
foreach (var r in rows) Console.WriteLine($"{r.ProductName} {r.Price}");
```

| `LogTo` 打印（要点） | 输出 |
|---|---|
| `SELECT TOP(3) [p].[ProductName], [p].[Price] FROM [Product] AS [p] ORDER BY [p].[Price] DESC` | `显示器 27寸 1299` / `未上架样品 999` / `机械键盘 Pro 599` |

**结论**：`.Select` 是第 04 课的**投影**（只挑列），`.Take(3)` 是第 06 课的 `TOP`。**不带 `OrderBy` 的 `Take(3)` 是「任意 3 行」**。

### 实验 3 · `GroupBy` 就是第 10 课

```csharp
var byCat = await db.Products.GroupBy(p => p.CategoryId)
    .Select(g => new { CategoryId = g.Key, Count = g.Count(), Total = g.Sum(p => p.Price) })
    .ToListAsync();
```

| `LogTo` 打印（要点） | 结果（按 CategoryId） |
|---|---|
| `SELECT [p].[CategoryId], COUNT(*), SUM([p].[Price]) FROM [Product] AS [p] GROUP BY [p].[CategoryId]` | `1 → 6 / 3624.00`、`2 → 4 / 326.40`、`3 → 3 / 311.00`、`NULL → 1 / 25.00` |

**结论**：和第 10 课 `GROUP BY` 的 SQL **一模一样**。注意 `CategoryId` 为 NULL 的 `数据线` 也单独成一组（第 07 课 NULL 分组行为）。

### 实验 4 · `AnyAsync` 与 `CountAsync` 的代价不同

```csharp
Console.WriteLine(await db.Products.AnyAsync(p => p.Price > 1000));  // True
Console.WriteLine(await db.Products.CountAsync(p => p.Price > 1000));  // 1
```

| `LogTo` 打印 |
|---|
| `SELECT CASE WHEN EXISTS (SELECT 1 FROM [Product] AS [p] WHERE [p].[Price] > @__p_0) THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END` |
| `SELECT COUNT(*) FROM [Product] AS [p] WHERE [p].[Price] > @__p_0` |

**结论**：只问「有没有」用 `AnyAsync`，对应第 12 课 `EXISTS`；别用 `.ToListAsync().Count`（那会把整张表拉回来再数，第 10 课）。

### 实验 5 · 翻译不了会怎样

```csharp
// 自定义方法
var bad = await db.Products.Where(p => MyCheck(p.Price)).ToListAsync();
```

抛 `InvalidOperationException: could not be translated`。**结论**：数据库没有「C# 正则 / 自定义函数」的对应物。改写成可翻译表达式，或显式 `AsEnumerable()`（但会把全量数据拉回内存，实验 4 的反面）。

**其余原理一句话**：一个 `DbContext` 不能同时跑两个查询（底层连接一次只能有一个活动读取器，第 30 课），所以别 `Task.WhenAll` 并发查。

---

## 4 怎么用

**决策表**

| 需求 | 写什么 |
|---|---|
| 筛行 | `.Where(...)` |
| 排序 | `.OrderBy` / `.OrderByDescending` |
| 只要几列 | `.Select(p => new { ... })`（投影，第 30 课） |
| 前 n 条 / 分页 | `.Take(n)` / `.OrderBy(...).Skip(...).Take(...)` |
| 计数 / 合计 / 有没有 | `.CountAsync()` / `.SumAsync(...)` / `.AnyAsync(...)` |
| 分组统计 | `.GroupBy(...).Select(g => new { ... })` |
| 带出关联对象 | `.Include(...)`（第 29 课），**不是** `.Select` |
| **想看生成的 SQL** | `.LogTo(Console.WriteLine)` ← **本课最有用的一行** |

**固定步骤**：① 从 `db.Products` 起头 → ② `Where` → ③ `OrderBy`（分页时必需）→ ④ `Select` 投影 → ⑤ 终结方法 `ToListAsync` → ⑥ 拿 `LogTo` 的 SQL 去 SSMS 核对。

**新手只记两条**：① 忘记终结方法就什么都没查；② 每个方法都去对照表里找它的 SQL 关键字。

---

## 5 分步跑 → 先猜 → 对答案

把下面整段跑一遍，**每句先猜数字，再看 `LogTo`**：

```csharp
await using var db = new AppDbContext(options);

var high = await db.Products.Where(p => p.Price >= 100).CountAsync();
Console.WriteLine(high);

var top3 = await db.Products.OrderByDescending(p => p.Price)
    .Select(p => new { p.ProductName, p.Price }).Take(3).ToListAsync();

var byCat = await db.Products.GroupBy(p => p.CategoryId)
    .Select(g => new { CategoryId = g.Key, Count = g.Count(), Total = g.Sum(p => p.Price) })
    .ToListAsync();

var hasExpensive = await db.Products.AnyAsync(p => p.Price > 1000);
Console.WriteLine(hasExpensive);
```

| 变量 | 答案 | 对应课 |
|---|---|---|
| `high` | **8** | 第 05 课 `>=` |
| `top3` | 显示器 27寸 1299、未上架样品 999、机械键盘 Pro 599 | 第 06 课 `ORDER BY` + `TOP` |
| `byCat` 里 `CategoryId=1` | Count **6**，Total **3624.00** | 第 10 课 `GROUP BY` |
| `hasExpensive` | **true**（1299 > 1000） | 第 12 课 `EXISTS` |

---

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `.Where(p => MyCheck(p.Price))` 自定义方法 | 抛「could not be translated」（实验 5） |
| `.AsEnumerable().Where(...)` 提前落地 | 后续筛选在**内存**里做，可能拉回全表；放到最后 |
| 分页不写 `OrderBy` | 顺序不保证，翻页可能重复/漏数据（第 06 课） |
| `.Take(3)` 不带 `OrderBy` | 「任意 3 行」，不是「最贵 3 个」 |
| 一个 `DbContext` 里 `Task.WhenAll` 两个查询 | 不支持，报错；顺序 `await` |
| `.ToListAsync().Count` vs `.CountAsync()` | 前者拉回全部行再数，后者生成 `SELECT COUNT(*)`（实验 4） |
| `GroupBy` 里做复杂 C# 计算 | 可能翻译失败；先投影成简单列再分组 |
| 字符串比较大小写 | 取决于数据库排序规则（collation），不是 C# 默认行为 |
| **忘了终结方法** | 查询**从没执行**，变量只是 `IQueryable`（0 号现象） |

---

## 7 练习与对照

**①** 用 LINQ 查「分类 2 且价格大于 60」的商品名，按价格从高到低：

```csharp
var list = await db.Products
    .Where(p => p.CategoryId == 2 && p.Price > 60)
    .OrderByDescending(p => p.Price)
    .Select(p => p.ProductName)
    .ToListAsync();
```

答案：**3 个** —— 算法导论(128)、C# 入门书(89.5)、SQL 必知必会(69)（编程笔记本 39.9 不够 60）。`LogTo` 会打印 `WHERE [p].[CategoryId] = 2 AND [p].[Price] > 60 ORDER BY [p].[Price] DESC`，正好是第 05、06 课。

**②** 不执行，说出下面两句的区别：

```csharp
var a = await db.Products.Where(p => p.Price >= 100).ToListAsync();
var b = await db.Products.Where(p => p.Price >= 100).CountAsync();
```

答案：`a` 生成 `SELECT ... WHERE ...`（拉回 8 行实体并跟踪），`b` 生成 `SELECT COUNT(*) ... WHERE ...`（返回 1 个数字）。**只要个数就用 `CountAsync`。**

**③** 判断：`var q = db.Products.Where(...);` 执行完这行，数据库被查了吗？答案：**没有**，`q` 是 `IQueryable`（延迟执行），要 `await q.ToListAsync()` 才发 SQL（0 号现象、实验 1）。

**这一课最小要会的一句话**：**每写一句 LINQ，就在 `LogTo` 里找到它翻译成的 SQL，再去对照表认出对应的 SQL 关键字 —— 前 23 课的知识直接就能用。**

**卡住了回头看**：`04`（投影/选择）、`06`（`ORDER BY`/`TOP`/分页）、`10`（`GROUP BY`/聚合）、`12`（`EXISTS`）、`13`（JOIN 对照）、`24`（翻译与 `LogTo`）、`29`（`Include`）、`30`（`LogTo`、`AsNoTracking`、N+1）。

**下一课**：`29-关系映射与Include加载.md`
