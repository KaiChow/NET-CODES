# 10 · EF Core：同一件事用 C# 怎么写

## 这课只解决一个问题

`DbContext` = 连到 `EFCoreDiagnostic` 这个库的对象；`DbSet<Order>` = `[dbo].[Order]` 这张表；**LINQ 那一串方法，就是前 9 课的 SQL 换了个写法**。EF Core 把 C# 翻译成 SQL 交给数据库执行，所以 SQL 想通了，EF Core 只是换皮。

## 一一对照（先把这张表看懂）

| 前 9 课 | C# / LINQ |
|---|---|
| `FROM [dbo].[Order]` | `_db.Orders` |
| `WHERE [CustomerId]=1 AND [IsDeleted]=0` | `.Where(o => o.CustomerId == 1 && !o.IsDeleted)` |
| `ORDER BY [TotalAmount] DESC` | `.OrderByDescending(o => o.TotalAmount)` |
| `SELECT [OrderNo], [TotalAmount]` | `.Select(o => new { o.OrderNo, o.TotalAmount })` |
| `TOP 3` | `.Take(3)` |
| `COUNT(*)` / `SUM(...)` | `.CountAsync()` / `.SumAsync(o => o.TotalAmount)` |
| `GROUP BY [Status]` | `.GroupBy(o => o.Status)` |
| `CASE WHEN ... THEN N'大单'` | `o.TotalAmount >= 1000 ? "大单" : ...` |
| `INNER JOIN [Customer]` | 导航属性 `o.Customer.Name` / `.Include(o => o.Customer)` |

## 一段对照代码（看形状，不必现在跑通）

```csharp
public class Order
{
    public int OrderId { get; set; }
    public string OrderNo { get; set; } = "";
    public int CustomerId { get; set; }
    public decimal TotalAmount { get; set; }
    public byte Status { get; set; }
    public bool IsDeleted { get; set; }
    public string? Remark { get; set; }
    public DateTime CreatedAt { get; set; }
    public Customer? Customer { get; set; }
}

public class AppDbContext : DbContext
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Customer> Customers => Set<Customer>();
}

var list = await _db.Orders
    .Where(o => o.CustomerId == 1 && !o.IsDeleted)
    .OrderByDescending(o => o.TotalAmount)
    .Select(o => new { o.OrderNo, o.TotalAmount })
    .ToListAsync();
```

最后这段等价于第 02、03 课合起来那条 SQL：**筛行 → 排序 → 挑列**，返回 41 行。

三个对应点：**类 = 表，属性 = 列**；`Order.CustomerId` 是编号、`Customer?` 导航属性是第 05/06 课那条外键线；`ToListAsync()` 之前只是在攒句子，**执行到它才真的去查库**。

## 1 分钟练习

把第 07 课的 `GROUP BY [Status]` 翻成 LINQ，对照着看：

```csharp
var g = await _db.Orders
    .GroupBy(o => o.Status)
    .Select(x => new { Status = x.Key, Count = x.Count(), Sum = x.Sum(o => o.TotalAmount) })
    .ToListAsync();
```

先猜 `Status=1` 那组的 `Count`：还是 25。跑完 10 课，回头再看那 5 份文档的 Fluent API、Migration、索引章节，每个词都能挂到具体操作上了。

## 卡住了查哪

- `00数据表设计基础讲解.md` → 3.5 EF Core 在这里的位置、4.2 EF Core 侧最小 API
- `专题-数据表设计与EFCore关系映射.md` → 14 三种配置方式、16 名字与类型、23 关系 Fluent API 语法拆解
