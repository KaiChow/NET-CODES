# Day 6 知识点：LINQ、Lambda、async/await 基础

## 1. Lambda 表达式

`x => x.IsActive` 是 Lambda：`=>` 左边是参数，右边是表达式或语句块。对标 TS 箭头函数，但 C# Lambda 的类型是委托，常用 `Func<T, TResult>`（有返回值）与 `Action<T>`（无返回值）。参数类型通常由上下文推断，也可以显式写。

```csharp
Func<int, int> twice = x => x * 2;
Func<decimal, decimal, decimal> add = (a, b) => a + b;
Action<string> print = s => Console.WriteLine(s);

Console.WriteLine(twice(3));        // 6
print("hello");

Func<TaskItem, bool> isLong = item =>
{
    return item.EstimateHours > 8m;
};
```

## 2. LINQ 方法语法

`Where`（筛选）、`Select`（投影）、`OrderBy` / `OrderByDescending`（排序）、`Any`（是否存在）、`FirstOrDefault`（取第一个，没有则默认值）、`ToList`（落地成列表）。对标 JS 的 `filter` / `map` / `sort` / `some` / `find`，但参数用 Lambda 且类型由编译器检查。`FirstOrDefault` 返回 `T?`，找不到时是 null，用 `?.` / `??` 处理。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "写讲义", EstimateHours = 3m },
    new TaskItem { Id = 2, Title = "跑验证", EstimateHours = 10m },
};

var longTasks = tasks
    .Where(x => x.EstimateHours > 5m)
    .OrderByDescending(x => x.EstimateHours)
    .Select(x => x.Title)
    .ToList();

Console.WriteLine(tasks.Any(x => x.Id == 2));                // True
Console.WriteLine(tasks.FirstOrDefault(x => x.Id == 9)?.Title ?? "无");
```

## 3. 延迟执行与 `ToList`

多数 LINQ 方法返回 `IEnumerable<T>`，只是**描述查询**，真正遍历（foreach / `ToList` / `Count` / `FirstOrDefault`）时才执行。好处是能链式组合，代价是同一个查询遍历两次就执行两次；需要固定结果时用 `ToList()` 落地。

```csharp
var query = tasks.Where(x => x.EstimateHours > 0m);   // 还没执行
tasks.Add(new TaskItem { Id = 3, Title = "新任务", EstimateHours = 4m });

Console.WriteLine(query.Count());                     // 3，此时才执行，包含新加的
var snapshot = query.ToList();                        // 固定成列表
tasks.Add(new TaskItem { Id = 4, Title = "再新", EstimateHours = 1m });
Console.WriteLine(snapshot.Count);                    // 3，不受后续改动影响
```

## 4. 查询语法

`from ... where ... orderby ... select` 是同一个 LINQ 的另一种写法，编译器会翻译成方法调用。方法语法能覆盖全部操作符，查询语法在复杂 `join` / `group` 时可读性更好；两种写法不要混着炫技，团队用哪种就统一哪种。

```csharp
var titles = from t in tasks
             where t.EstimateHours > 2m
             orderby t.Title
             select t.Title;

foreach (var title in titles) Console.WriteLine(title);
```

## 5. LINQ to Objects 与 EF Core LINQ

同样的 `Where` / `Select`，作用在 `List<T>` 上时在内存里执行（LINQ to Objects，Lambda 是普通委托）；作用在 `DbSet<T>` 上时会被翻译成 SQL 再到数据库执行（表达式树）。所以内存里能跑的 Lambda 不一定能翻译成 SQL，也不要在数据库查询里调用本地方法。

```csharp
// 内存集合：Lambda 直接执行
var inMemory = tasks.Where(x => x.Title.StartsWith("写")).ToList();

// 数据库查询（示意，EF Core 主题在后续课程）：会被翻译成 SQL
// var fromDb = db.WorkItems.Where(x => x.Status == "Open").ToListAsync();
```

## 6. `async` / `await` 基础

异步方法用 `async` 修饰、返回 `Task`（无结果）或 `Task<T>`（有结果），方法名习惯以 `Async` 结尾。`await` 会等待 I/O 完成但**不阻塞线程**；对标 JS 的 `async` / `await` 与 Promise。不要用 `.Result` / `.Wait()` 阻塞等待，也不要 `async void`（事件处理器除外）。

```csharp
Console.WriteLine(await LoadTotalAsync());

static async Task<decimal> LoadTotalAsync()
{
    await Task.Delay(100);          // 模拟一次 I/O 等待
    return 100.50m;
}

static async Task PrintAsync(string text)
{
    await Task.Delay(50);
    Console.WriteLine(text);
}
```

## 7. 筛选、排序与异步方法组合

把当天三块内容串起来：先用 LINQ 做筛选排序，再用异步方法模拟「从外部取数据」，最后合计金额用 `decimal`。注意 `await` 只能在 `async` 方法（或顶层语句）里使用。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "写讲义", EstimateHours = 3m },
    new TaskItem { Id = 2, Title = "跑验证", EstimateHours = 10m },
};

var sorted = tasks.Where(x => x.EstimateHours > 0m)
                  .OrderBy(x => x.EstimateHours)
                  .ToList();

decimal total = await SumHoursAsync(sorted);
Console.WriteLine($"合计工时：{total}");

static async Task<decimal> SumHoursAsync(IEnumerable<TaskItem> items)
{
    await Task.Delay(50);
    decimal sum = 0m;
    foreach (var item in items) sum += item.EstimateHours;
    return sum;
}
```
