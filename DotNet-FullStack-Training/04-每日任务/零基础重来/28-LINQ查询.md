# 28 · LINQ 查询：用 C# 写 SQL

## 讲一点

EF Core 里查询用 LINQ 链式写法，方法名几乎就是 SQL 关键字。**SQL 学会，LINQ 只是换个写法。**

| SQL（前面课学的） | LINQ（EF Core） |
|---|---|
| `FROM Product` | `db.Products` |
| `WHERE Price >= 100` | `.Where(p => p.Price >= 100)` |
| `ORDER BY Price DESC` | `.OrderByDescending(p => p.Price)` |
| `SELECT ProductName, Price` | `.Select(p => new { p.ProductName, p.Price })` |
| `TOP 3` | `.Take(3)` |
| `OFFSET 3 ROWS FETCH NEXT 3` | `.Skip(3).Take(3)`（前面要 `OrderBy`） |
| `COUNT(*)` / `SUM` | `.CountAsync()` / `.SumAsync(p => p.Price)` |
| `GROUP BY CategoryId` | `.GroupBy(p => p.CategoryId)` |
| `INNER JOIN Category` | `.Include(p => p.Category)`（第 29 课） |

查询是**延迟执行**的：光写 `.Where(...).Select(...)` 不会发 SQL，只有 `ToListAsync()` / `FirstAsync()` / `CountAsync()` 这些「要结果」的方法被调用时才真正去查。

## 跑一段（接第 24 课的 `AppDbContext`，连 `EFCoreDiagnostic`）

```csharp
await using var db = new AppDbContext(options);

var high = await db.Products.Where(p => p.Price >= 100).CountAsync();
Console.WriteLine(high);   // 8

var top3 = await db.Products
    .OrderByDescending(p => p.Price)
    .Select(p => new { p.ProductName, p.Price })
    .Take(3)
    .ToListAsync();

var byCat = await db.Products
    .GroupBy(p => p.CategoryId)
    .Select(g => new { CategoryId = g.Key, Count = g.Count(), Total = g.Sum(p => p.Price) })
    .ToListAsync();

var hasExpensive = await db.Products.AnyAsync(p => p.Price > 1000);
```

## 先猜

- `high` 是几？
- `top3` 是哪 3 个？
- `byCat` 里 `CategoryId = 1` 那组的 `Count` 和 `Total` 是几？
- `hasExpensive` 是 true 还是 false？

## 对答案

- `high` = **8**（价格 >= 100 的 8 个）。
- `top3`：显示器 27寸 1299、未上架样品 999、机械键盘 Pro 599。
- `CategoryId = 1`：Count = **6**，Total = **3624.00**（跟第 10 课 SQL 的结果一样）。
- `hasExpensive` = **true**（显示器 27寸 1299 > 1000）。

## 常见坑

- 写在 `.Where(...)` 里的 lambda 里**尽量只做简单比较**；复杂的 C# 方法（自定义函数、正则）EF 翻译不了，会抛「could not be translated」错误。
- 做分页**一定要先 `OrderBy`** 再 `Skip/Take`，不然顺序不保证。
- 一个 `DbContext` 同一时刻只能跑一个查询（不能 `Task.WhenAll` 并发查）。

## 1 分钟练习

用 LINQ 查出「分类 2 且价格大于 60」的商品名，按价格从高到低：

```csharp
var list = await db.Products
    .Where(p => p.CategoryId == 2 && p.Price > 60)
    .OrderByDescending(p => p.Price)
    .Select(p => p.ProductName)
    .ToListAsync();
```

答案：3 个 —— 算法导论(128)、C# 入门书(89.5)、SQL 必知必会(69)（编程笔记本 39.9 不够 60）。

## 下一课

`29-关系映射与Include加载.md`
