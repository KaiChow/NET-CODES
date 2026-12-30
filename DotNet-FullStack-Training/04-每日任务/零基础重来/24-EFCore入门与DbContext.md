# 24 · EF Core 入门：DbContext 就是「连到库的那座桥」

## 讲一点

EF Core 是 .NET 的 ORM：**把「类」映射成「表」，把「LINQ 查询」翻译成 SQL** 交给数据库执行。你不再手写 SQL，但执行的东西还是第 01–23 课那些 SQL。

三个核心名词：

- `DbContext`：一次数据库会话（连接 + 变更跟踪）
- `DbSet<T>`：一张表
- 实体类：一行数据

## 建项目、装包

```bash
dotnet new console -n EfLesson
cd EfLesson
dotnet add package Microsoft.EntityFrameworkCore.SqlServer
```

## 最小可跑代码（Program.cs）

```csharp
using Microsoft.EntityFrameworkCore;

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseSqlServer("Server=localhost;Database=EFCoreDiagnostic;Trusted_Connection=True;TrustServerCertificate=True;")
    .Options;

await using var db = new AppDbContext(options);
Console.WriteLine(await db.Products.CountAsync());   // 14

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

把 `Server=localhost` 换成本机实例名（SSMS 登录窗口里那个「服务器名称」），先跑一遍看是否输出 `14`。

## 先猜

`db.Products.CountAsync()` 为什么是 14？它偷偷生成了哪句 SQL？

## 对答案

**14**（`Product` 表一共 14 行）。EF Core 生成的就是：

```sql
SELECT COUNT(*) FROM [Product] AS [p];
```

`OnModelCreating` 里 `ToTable("Product")` 是因为**默认表名 = DbSet 属性名**（`Products`），不写会和你的真实表名对不上。第 25 课会系统讲配置。

## 两个提醒

- 连接字符串里的 `TrustServerCertificate=True` 是给本地开发证书用的；连公司库按 DBA 给的写。
- `DbContext` 用完要释放（`await using`）。在 ASP.NET Core 里由依赖注入管理，第 30 课提。

## 1 分钟练习

把 `CountAsync()` 换成 `FirstOrDefaultAsync()`，打印第一行的 `ProductName`。

```csharp
var p = await db.Products.FirstOrDefaultAsync();
Console.WriteLine(p?.ProductName);
```

答案：`机械键盘`（按聚集索引顺序的第一行）。

## 下一课

`25-实体类与Fluent-API.md`
