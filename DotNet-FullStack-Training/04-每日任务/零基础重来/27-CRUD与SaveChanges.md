# 27 · CRUD 与 SaveChanges（细化版）：改动什么时候才落地

> 7 块结构见 `00-课程标准与读法.md`；19 课起按「先看见现象、再给术语」讲。前置：`14`（UPDATE / `@@ROWCOUNT`）、`20`（事务）、`24`（`LogTo`）、`26`（`EFCoreLesson` 项目）。

## 这一课只要记住一句话

**`Add` / 改属性 / `Remove` 都只在内存里改「状态」，只有 `SaveChangesAsync()` 才发 SQL；用 `ChangeTracker.DebugView.ShortView` 能直接看见这些状态。**

## 0 先跑这条（30 秒，看见现象）

在第 26 课 `LessonDbContext.cs` 的 `OnConfiguring` 里加上 `.LogTo(Console.WriteLine)`：

```csharp
protected override void OnConfiguring(DbContextOptionsBuilder o) =>
    o.UseSqlServer("Server=localhost;Database=EFCoreLesson;Trusted_Connection=True;TrustServerCertificate=True;")
     .LogTo(Console.WriteLine);
```

`Program.cs` 里跑这一段：

```csharp
await using var db = new LessonDbContext();
db.Books.Add(new Book { Title = "状态演示", Price = 1.00m });
Console.WriteLine("=== Add 之后 ===");
Console.WriteLine(db.ChangeTracker.DebugView.ShortView);
```

| 输出 |
|---|
| `Book {Id: 0} Added` |

**看到什么**：`Added` 是**内存里的一个状态**，此时 `LogTo` 没打印任何 `INSERT`，SSMS 里 `Books` 表也没多这行。本课就把「状态 → SQL → 落地」这条链讲透。跑完这段不需要保存，程序结束就丢了。

---

## 1 是什么（从「状态」这件事里抽名字）

**① 变更跟踪（Change Tracking）**
`DbContext` 记住每个被查出来的实体的**原始值**；`SaveChangesAsync()` 时对比当前值与原始值，只生成必要的 `INSERT` / `UPDATE` / `DELETE` 并一次性发出。

**② 五种状态**（0 号那个 `DebugView.ShortView` 打印的就是它）

| 状态 | 什么时候 |
|---|---|
| `Added` | `Add` / `AddRange` 之后 |
| `Unchanged` | 刚从库里查出来 |
| `Modified` | 查出来后改了某个属性 |
| `Deleted` | `Remove` 之后 |
| `Detached` | 没被跟踪（`AsNoTracking` 查出来的，第 30 课） |

**③ `SaveChangesAsync()`**
把本次所有改动**包在一个事务里**一次性发出，返回**受影响行数**（等价于 `@@ROWCOUNT` 的合计，第 14 课）。

> **不是什么**：`Add(...)` **不是**立刻执行 `INSERT`；`SaveChangesAsync()` **不是**「每条改动各开一个事务」，而是**一个事务全成或全不成**（第 20 课）；`FindAsync` **不是** SQL 的 `FIND`，它是「先查内存跟踪器再查主键」。

---

## 2 语法规范（先会这 5 句）

```csharp
await using var db = new LessonDbContext();

db.Books.Add(new Book { Title = "...", Price = 89.50m });       // → Added
db.Books.AddRange(书1, 书2);                                      // → Added ×2
var b = await db.Books.FindAsync(1);                               // 只按主键
var one = await db.Books.FirstOrDefaultAsync(x => x.Title == "…"); // 任意条件，无结果返回 null
db.Books.Remove(b!);                                              // → Deleted
int n = await db.SaveChangesAsync();                              // 返回受影响行数
Console.WriteLine(db.ChangeTracker.DebugView.ShortView);          // ★ 看状态
```

**容易错的三条**：
- `FindAsync` **只能按主键**；`FirstOrDefaultAsync` 可按任意条件、没有就 `null`；`FirstAsync` 没有会**抛异常**。
- 金额用 `decimal`，字面量写 `89.50m`（`m` 后缀，第 02 课）；写成 `89.50` 是 `double`。
- 新增实体的自增 `Id` 在 `SaveChangesAsync()` **之后**才被回填（之前是 0，见 0 号输出）。

---

## 3 为什么这样设计（5 个能看见的实验）

> 每次实验前先 `dotnet ef database update 0` 再 `dotnet ef database update` 把 `Books` 清空重来（只在 `EFCoreLesson` 练习库里做）。

### 实验 1 · `Add` 之后，库里没多一行

```csharp
db.Books.Add(new Book { Title = "C# 入门书", Price = 89.50m });
Console.WriteLine(db.ChangeTracker.DebugView.ShortView);   // Book {Id: 0} Added
Console.WriteLine(await db.Books.CountAsync());          // 0（新库是空的）
```

**结论**：`Add` 只改内存状态。`LogTo` 会打印 `SELECT COUNT(*)`，但**没有 INSERT**。这对应第 14 课的「集合式思维」：把多条改动攒成一次往返。

### 实验 2 · `SaveChangesAsync()` 才发 SQL

```csharp
db.Books.AddRange(
    new Book { Title = "C# 入门书", Price = 89.50m },
    new Book { Title = "SQL 必知必会", Price = 69.00m },
    new Book { Title = "算法导论", Price = 128.00m });
Console.WriteLine(await db.SaveChangesAsync());          // 3
Console.WriteLine(db.ChangeTracker.DebugView.ShortView); // 3 个 Unchanged，Id 已回填
```

`LogTo` 打印的是**参数化 SQL**（不是字符串拼接，第 30 课）：

```sql
INSERT INTO [Books] ([Title], [Price]) VALUES (@p0, @p1);  -- 三条
```

| 观察点 | 结果 |
|---|---|
| 返回值 | `3` |
| `DebugView` | 3 个 `Unchanged {Id: 1/2/3}` |
| SSMS `SELECT COUNT(*) FROM [Books]` | `3` |

**结论**：一次 `SaveChangesAsync()` = 一个事务 + 3 条 INSERT。这和 `@@ROWCOUNT` 的合计是同一个数（第 14 课）。

### 实验 3 · 改属性后，`Modified` 与「最小 UPDATE」

```csharp
var b = await db.Books.FindAsync(1);
Console.WriteLine(db.ChangeTracker.DebugView.ShortView);   // Book {Id: 1} Unchanged
b!.Price = 99.00m;
Console.WriteLine(db.ChangeTracker.DebugView.ShortView);   // Book {Id: 1} Modified
Console.WriteLine(await db.SaveChangesAsync());            // 1
```

`LogTo` 打印：

```sql
UPDATE [Books] SET [Price] = @p0 WHERE [Id] = @p1;
```

**结论**：你没写任何 `UPDATE`，EF 靠**对比原始值**发现只有 `Price` 变了，生成**最小 UPDATE**（只 `SET` 变过的列）。这就是跟踪的价值：不记原始值就只能整行 `UPDATE`。

### 实验 4 · 改回原值，不发 SQL

```csharp
var b = await db.Books.FindAsync(1);
b!.Price = b.Price;                          // 值没变
Console.WriteLine(await db.SaveChangesAsync());   // 0
```

**结论**：变更检测后 `Modified` 退回 `Unchanged`，返回 **0**、**不发 SQL**（`LogTo` 里没有 UPDATE）。

### 实验 5 · 一次保存里有一条失败，全部回滚

```csharp
db.Books.Add(new Book { Title = "A", Price = 10m });
db.Books.Add(new Book { Title = null!, Price = 10m });   // Title 是 NOT NULL
try { await db.SaveChangesAsync(); }
catch (Exception ex) { Console.WriteLine(ex.GetType().Name); }
Console.WriteLine(await db.Books.CountAsync());           // 仍是 3，A 也没插进去
```

**结论**：对应第 20 课 ACID 的**原子性**。一次 `SaveChangesAsync()` 自带事务，第 3 条违反约束时前两条也要撤销；跨多个 `SaveChanges` 才需要 `BeginTransactionAsync`（第 30 课）。

**其余原理一句话**：`FindAsync` 先查内存「身份映射」（同一主键只对应同一个对象实例），省一次查询也避免同一行出现两个状态矛盾的对象。

---

## 4 怎么用

**决策表**

| 需求 | 写什么 |
|---|---|
| 插一行/多行 | `Add` / `AddRange` → `SaveChangesAsync()` |
| 按主键取一行 | `FindAsync(id)` |
| 按任意条件取一行 | `FirstOrDefaultAsync(predicate)` |
| 改数据 | **先查出被跟踪的实体** → 改属性 → `SaveChangesAsync()` |
| 删数据 | 查出实体 → `Remove` → `SaveChangesAsync()` |
| **想知道 EF 现在怎么看待这些对象** | `db.ChangeTracker.DebugView.ShortView` ← **本课最有用的一行** |
| 多条改动要么全成要么全不成 | 直接靠 `SaveChangesAsync()` 自带事务 |
| 只想看不改 | `AsNoTracking()`（第 30 课） |

**固定步骤**：① 取出/构造实体 → ② 改状态（Add / 改属性 / Remove）→ ③ `DebugView` 看状态 → ④ `SaveChangesAsync()` → ⑤ 看返回值是否符合预期，并拿 `LogTo` 的 SQL 去 SSMS 核对。

**新手只记两条**：① 不 `SaveChanges` 就不会落地；② 返回值对不上就去看 `DebugView` 和 `LogTo`。

---

## 5 分步跑 → 先猜 → 对答案

按实验 2~4 的顺序跑，每步**先猜**返回值和 `LogTo` 里会出现哪种 SQL：

| 步 | 代码要点 | 返回值 | `LogTo` 里出现的 SQL |
|---|---|---|---|
| 1 | `AddRange` 3 本 + `SaveChangesAsync()` | `3` | 3 条 `INSERT` |
| 2 | `FindAsync(1)` 后改 `Price = 99.00m` + 保存 | `1` | `UPDATE [Books] SET [Price] = @p0 WHERE [Id] = @p1` |
| 3 | `FindAsync(2)` → `Remove` + 保存 | `1` | `DELETE FROM [Books] WHERE [Id] = @p0` |
| 4 | 把 `b.Price` 改回当前值 + 保存 | `0` | **没有 SQL** |

**其他查法**（都对应前 23 课的 SQL）：

```csharp
var one = await db.Books.FirstOrDefaultAsync(x => x.Title == "SQL 必知必会"); // LEFT JOIN 式条件，无结果 null
var all = await db.Books.Where(x => x.Price >= 100).OrderBy(x => x.Price).ToListAsync();
var cnt = await db.Books.CountAsync();
```

| C# | 等价 SQL |
|---|---|
| `.Where(x => x.Price >= 100).OrderBy(x => x.Price)` | `WHERE [Price] >= 100 ORDER BY [Price]`（第 04、06 课） |
| `.CountAsync()` | `SELECT COUNT(*)`（第 10 课） |
| `.FirstOrDefaultAsync(x => …)` | `SELECT TOP(1) … WHERE …`（第 06 课） |

---

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `AsNoTracking()` 查出来后改属性再 `SaveChangesAsync()` | **不会保存**，实体是 `Detached`；用跟踪查询或 `Attach` + 标记 |
| `FindAsync` 传非主键值 | 查不到/报错；它只按主键 |
| `FirstAsync` 没结果 | **抛异常**；可空用 `FirstOrDefaultAsync` |
| `SaveChangesAsync()` 中一条违反约束 | 抛异常，**本次所有改动回滚**（实验 5、第 20 课） |
| 并发下别人先改了同一行 | `DbUpdateConcurrencyException`；用并发令牌/重试（第 21 课隔离） |
| 新增后立刻读 `b.Id` | `SaveChangesAsync()` 前是 0（0 号输出 `Id: 0`） |
| 循环里逐条 `SaveChangesAsync()` | 多次往返 + 多个事务；攒一批一次保存 |
| 金额写成 `89.50`（无 `m`） | 是 `double` 不是 `decimal`，类型/精度问题（第 02 课） |
| **改了属性但忘了 `SaveChangesAsync()`** | **不报错、数据没变**；这是 EF Core 新手最常见的坑 |

---

## 7 练习与对照

**①** 把「C# 入门书」的价格改成 79.00，打印受影响行数：

```csharp
var book = await db.Books.FirstAsync(x => x.Title == "C# 入门书");
book.Price = 79.00m;
Console.WriteLine(await db.SaveChangesAsync());
```

答案：**1**（若当前是 99.00，改成 79.00 仍是 1；只有改回当前值才是 0，实验 4）。

**②** 不执行，说出下面这段返回几：

```csharp
var b = await db.Books.FindAsync(1);
b!.Price = b.Price;
Console.WriteLine(await db.SaveChangesAsync());
```

答案：**0**，且不发 SQL —— 值没变，变更检测后实体仍是 `Unchanged`（实验 4）。

**③** 判断：`SaveChangesAsync()` 返回 3 表示什么？答案：**本次有 3 行受影响**（加了 3 本），对应 SQL 侧 `@@ROWCOUNT` 的合计（第 14 课），也是事务已提交的信号。

**这一课最小要会的一句话**：**`DebugView.ShortView` 看状态、`LogTo` 看 SQL、`SaveChangesAsync()` 的返回值看行数 —— 三个可见信号对上了，改动就真的落地了。**

**卡住了回头看**：`14`（UPDATE / `@@ROWCOUNT` / `OUTPUT`）、`20`（ACID 与 `SaveChanges` 事务）、`24`（DbContext 与 `LogTo`）、`28`（LINQ 查法）、`30`（`AsNoTracking`、显式事务）。

**下一课**：`28-LINQ查询.md`
