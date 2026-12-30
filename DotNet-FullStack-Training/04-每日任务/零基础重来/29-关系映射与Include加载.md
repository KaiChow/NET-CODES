# 29 · 关系映射与 Include：把「编号」变回「对象」

## 讲一点

前面 `Product` 里只有 `CategoryId`（编号）。给两个实体加上**导航属性**之后，就能直接从商品拿到分类对象，不用手写 JOIN：

- `Product.Category`：指向一个 `Category`（多对一 / 一对一的一端）
- `Category.Products`：一个 `List<Product>`（一对多）

配置（`OnModelCreating`）：

```csharp
mb.Entity<Product>()
  .HasOne(p => p.Category)            // 一个商品有一个分类
  .WithMany(c => c.Products)          // 一个分类有多个商品
  .HasForeignKey(p => p.CategoryId)   // 外键
  .OnDelete(DeleteBehavior.SetNull);  // 删分类时，商品 CategoryId 置 NULL
```

查询时，导航属性**默认不会自动加载**，要 `Include` 显式带出来：

```csharp
var list = await db.Products
    .Include(p => p.Category)
    .OrderBy(p => p.ProductId)
    .ToListAsync();
```

## 跑一段（接第 24 课的 `AppDbContext`，补上导航属性和配置）

```csharp
// Category 里加：public List<Product> Products { get; set; } = new();
// Product 里加：public Category? Category { get; set; }

var list = await db.Products.Include(p => p.Category).OrderBy(p => p.ProductId).ToListAsync();
Console.WriteLine(list.Count);                       // 14
Console.WriteLine(list[0].Category?.CategoryName);   // 电子产品
Console.WriteLine(list[13].ProductName);             // 数据线
Console.WriteLine(list[13].Category == null);        // True

var c1 = await db.Categories.Include(c => c.Products).FirstAsync(c => c.CategoryId == 1);
Console.WriteLine(c1.Products.Count);                // 6
```

## 先猜

- `list.Count` 是几？`数据线` 的 `Category` 是 null 吗？
- `c1.Products.Count` 是几？
- `Include` 生成的 SQL 用的是什么 JOIN？

## 对答案

- `list.Count` = **14**，`数据线` 没有分类（`CategoryId` 为 NULL），所以 `Category == null` 为 True。
- `c1.Products.Count` = **6**。
- 因为外键可空（`int? CategoryId`），EF Core 生成的是 **LEFT JOIN**；如果外键非空就是 INNER JOIN。

## 只想拿几个字段？用投影，别 Include

```csharp
var rows = await db.Products
    .Select(p => new { p.ProductName, CategoryName = p.Category != null ? p.Category.CategoryName : "未分类" })
    .ToListAsync();
// 14 行，每行两个属性
```

## 多对多与级联删除（了解）

```csharp
// 多对多：EF Core 会自动建中间表 ProductTag
mb.Entity<Product>().HasMany(p => p.Tags).WithMany(t => t.Products).UsingEntity(j => j.ToTable("ProductTag"));
```

`OnDelete` 三种常用值：`Cascade`（父删子也删，默认用于必填外键）、`SetNull`（父删子外键置空，用于可空外键）、`Restrict`（有子记录就禁止删父）。**别让数据库替你背锅，业务上想清楚再配。**

## 1 分钟练习

查出「电子产品（CategoryId = 1）」分类下的所有商品名：

```csharp
var names = await db.Categories
    .Where(c => c.CategoryId == 1)
    .SelectMany(c => c.Products)
    .Select(p => p.ProductName)
    .ToListAsync();
```

答案：6 个 —— 机械键盘、无线鼠标、显示器 27寸、降噪耳机、机械键盘 Pro、未上架样品。

## 下一课

`30-性能与常见坑.md`
