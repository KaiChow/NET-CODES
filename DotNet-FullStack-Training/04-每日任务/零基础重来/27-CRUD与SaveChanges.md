# 27 · CRUD 与 SaveChanges：增删改查怎么写

## 讲一点

EF Core 里「改数据库」都要靠 `SaveChangesAsync()` 落地。在这之前，改动只是被 `DbContext` **跟踪**着。

每个被跟踪的实体有**五种状态**：

| 状态 | 什么时候 |
|---|---|
| `Added` | `Add` / `AddRange` 之后 |
| `Unchanged` | 刚从库里查出来 |
| `Modified` | 查出来后改了某个属性 |
| `Deleted` | `Remove` 之后 |
| `Detached` | 没被跟踪（`AsNoTracking` 查出来的） |

`SaveChangesAsync()` 返回**受影响的行数**；它会把这次所有改动**包在一个事务里**，有一个失败就全部回滚。

## 跑一段（接第 26 课的项目，用 `EFCoreLesson` 库）

```csharp
await using var db = new LessonDbContext();

// 1 INSERT：加 3 本
db.Books.Add(new Book { Title = "C# 入门书", Price = 89.50m });
db.Books.AddRange(
    new Book { Title = "SQL 必知必会", Price = 69.00m },
    new Book { Title = "算法导论", Price = 128.00m });
Console.WriteLine(await db.SaveChangesAsync());   // 3

// 2 SELECT：按主键查（FindAsync 先看内存再看库）
var b = await db.Books.FindAsync(1);
Console.WriteLine($"{b!.Id} {b.Title} {b.Price}"); // 1 C# 入门书 89.50

// 3 UPDATE：查出来改属性，再存
b.Price = 99.00m;
Console.WriteLine(await db.SaveChangesAsync());   // 1

// 4 DELETE：先查出来再 Remove
var two = await db.Books.FindAsync(2);
db.Books.Remove(two!);
Console.WriteLine(await db.SaveChangesAsync());   // 1
```

## 先猜

第 3 步没写任何 `UPDATE` 语句，EF Core 怎么知道要改哪一列？如果第 3 步把 `b.Price` 改回原值 89.50，`SaveChangesAsync()` 会返回几？

## 对答案

- 因为 `b` 是**被跟踪的实体**，`DbContext` 记着它原来的值，`SaveChangesAsync()` 时对比出 `Price` 变了，自动生成：
  `UPDATE [Books] SET [Price] = @p0 WHERE [Id] = @p1;`
- 改回原值等于没变化，返回 **0**，也不会发 SQL。

查的几种写法：

```csharp
var one  = await db.Books.FirstOrDefaultAsync(x => x.Title == "SQL 必知必会"); // 没有返回 null
var all  = await db.Books.Where(x => x.Price >= 100).OrderBy(x => x.Price).ToListAsync();
var cnt  = await db.Books.CountAsync();
```

`FindAsync` 只能按主键查；`FirstOrDefaultAsync` 可以按任意条件查，没有就返回 `null`（`FirstAsync` 没有会抛异常）。

## 1 分钟练习

把「C# 入门书」的价格改成 79.00，并打印受影响行数（应该是 1）。

```csharp
var book = await db.Books.FirstAsync(x => x.Title == "C# 入门书");
book.Price = 79.00m;
Console.WriteLine(await db.SaveChangesAsync()); // 1
```

## 下一课

`28-LINQ查询.md`
