# Day 6 知识点：LINQ、Lambda、async/await 基础

## 1. 委托：Lambda 的类型到底是什么

`x => x.IsActive` 是 Lambda 表达式，但**Lambda 本身没有类型**，它需要被赋给一个委托或表达式树才有类型。委托是 CLR 里的类（继承 `MulticastDelegate`），内部持有目标对象与方法指针，调用是类型安全的间接调用；对标 TS 里「函数是一等值、可以直接传箭头函数」，C# 必须有一个具名的委托类型来承接（编译器按上下文推断，不写类型时看起来像直接传函数）。`Func<T, TResult>` 有返回值、`Action<T>` 无返回值、`Predicate<T>` 返回 `bool`（主要用于 `List<T>.Find` 等老 API），日常 LINQ 里几乎全是 `Func`。

编译器遇到 Lambda 会生成一个方法（无捕获时可以是静态方法并缓存），有捕获时生成**闭包类**：被捕获的局部变量从栈上的变量变成闭包对象的字段，生命周期因此被延长到委托存活为止。这是 Lambda 最容易被忽略的副作用。

```csharp
public static class DelegateDemo
{
    public static void Run()
    {
        Func<int, int> twice = x => x * 2;                 // 推断为 Func<int,int>
        Func<decimal, decimal, decimal> add = (a, b) => a + b;
        Action<string> print = s => Console.WriteLine(s);
        Predicate<TaskItem> isLong = t => t.EstimateHours > 8m;

        Console.WriteLine(twice(3));                        // 6
        Console.WriteLine(add(1.50m, 2.00m));               // 3.50
        print("hello");
        Console.WriteLine(isLong(new TaskItem { EstimateHours = 10m }));

        int threshold = 5;                                  // 被捕获 → 提升到闭包类字段
        Func<int, bool> over = x => x > threshold;
        threshold = 8;                                      // 闭包读的是同一个字段，看到新值
        Console.WriteLine(over(6));                         // False
    }
}
```

## 2. 捕获变量的边界与循环陷阱

闭包捕获的是**变量**而不是「当时的值」。`foreach` 的迭代变量在 C# 5 之后每次迭代都是新变量，捕获安全；`for` 的 `i` 是整个循环共用一个变量，把 `() => i` 存起来延后调用，全部会看到循环结束后的最终值。公司里常见修法是先复制一份局部变量再捕获。另一条实战规则：**别在长生命周期的委托里捕获大对象**（如整个 `DbContext`、大列表），会把本该回收的对象一起吊住。

```csharp
public static class CaptureDemo
{
    public static void Run()
    {
        var actions = new List<Action>();

        for (int i = 0; i < 3; i++)
        {
            int copy = i;                  // 每次迭代新建变量，各自捕获
            actions.Add(() => Console.Write(copy));
        }
        foreach (var a in actions) a();   // 012

        Console.WriteLine();

        var bad = new List<Action>();
        for (int i = 0; i < 3; i++)
            bad.Add(() => Console.Write(i));   // 全部捕获同一个 i
        foreach (var a in bad) a();            // 333
    }
}
```

## 3. LINQ 操作符的分类与选型

标准查询操作符作用在 `IEnumerable<T>` 上，按用途分组记比逐个背更快：**筛选** `Where`；**投影** `Select` / `SelectMany`；**排序** `OrderBy` / `ThenBy` / `OrderByDescending`；**分区** `Skip` / `Take`；**元素** `FirstOrDefault` / `SingleOrDefault` / `ElementAtOrDefault`；**判断** `Any` / `All` / `Contains`；**聚合** `Count` / `Sum` / `Average` / `Min` / `Max`；**集合** `Distinct` / `Union` / `Except` / `Intersect`；**分组** `GroupBy`；**具体化** `ToList` / `ToArray` / `ToDictionary`。

选型上几个高频判断：只判断是否存在用 `Any()` 而不是 `Count() > 0`（`Any` 命中第一行就停，`Count` 要遍历完）；取一条用 `FirstOrDefault`（可能没有 → `T?`）而不是 `First`（没有就抛异常）；确认唯一才用 `SingleOrDefault`（多于一条也抛异常，适合按 Id 查）；`OrderBy` 之后加次级排序用 `ThenBy`，连续两个 `OrderBy` 会让前一个排序作废。

```csharp
public static class OperatorDemo
{
    public static void Run(List<TaskItem> tasks)
    {
        bool hasBig = tasks.Any(x => x.EstimateHours > 8m);          // 短路判断
        TaskItem? first = tasks.FirstOrDefault(x => x.Id == 9);        // 找不到为 null
        Console.WriteLine(first?.Title ?? "无");

        var page = tasks.Where(x => x.EstimateHours > 0m)
                        .OrderBy(x => x.EstimateHours)
                        .ThenBy(x => x.Id)                              // 次级排序，保证稳定
                        .Skip(0).Take(10)
                        .Select(x => new { x.Id, x.Title })              // 投影，只取需要的字段
                        .ToList();                                       // 一次具体化

        decimal total = tasks.Sum(x => x.EstimateHours);                // 金额/工时用 decimal
        Console.WriteLine($"共 {page.Count} 条，合计 {total}");
    }
}
```

## 4. 延迟执行与迭代器状态机（原理）

多数 LINQ 方法返回 `IEnumerable<T>`，**不是结果集合，而是一个「取数方案」对象**。编译器把含 `yield return` 的方法改写成实现了 `IEnumerator<T>` 的状态机类，`MoveNext()` 推进到下一个元素；`Where` / `Select` 也是同样的迭代器嵌套：每调用一次 `MoveNext`，最外层向内层要元素，逐层过滤、投影，直到产出一项。因此链式调用只是把迭代器一层层包起来，真正遍历（`foreach` / `ToList` / `Count` / `FirstOrDefault`）时才执行。

好处是能组合、能提前终止（`FirstOrDefault` 命中就停，不必算完整个链）；代价是**同一个 `IEnumerable<T>` 枚举两次就执行两次**：内存里是两遍循环，数据库里就是两条 SQL。需要复用结果时先 `ToList()` 固定成快照；另外查询对象捕获了源引用，源集合在枚举前被修改，结果会包含新元素。

```csharp
public static class DeferredDemo
{
    public static void Run()
    {
        var tasks = new List<TaskItem>
        {
            new TaskItem { Id = 1, Title = "写讲义", EstimateHours = 3m },
            new TaskItem { Id = 2, Title = "跑验证", EstimateHours = 10m },
        };

        var query = tasks.Where(x => x.EstimateHours > 0m);   // 只建立了迭代器，没执行
        tasks.Add(new TaskItem { Id = 3, Title = "新任务", EstimateHours = 4m });
        Console.WriteLine(query.Count());                     // 3：此时才执行，含新加的

        var snapshot = query.ToList();                        // 固定成列表，之后与源无关
        tasks.Add(new TaskItem { Id = 4, Title = "再新", EstimateHours = 1m });
        Console.WriteLine(snapshot.Count);                    // 3

        // 反例：同一查询枚举两次 → 两遍计算
        Console.WriteLine(query.Count());
        Console.WriteLine(query.Count());
    }
}
```

## 5. 查询语法与编译转换

`from ... where ... orderby ... select` 是同一套操作符的另一种写法，编译器**直接翻译成方法调用**（`where` → `Where`、`orderby` → `OrderBy` / `ThenBy`、`select` → `Select`），生成的 IL 与手写方法语法基本一致，没有性能差别。方法语法覆盖全部操作符；查询语法在 `join`、`group ... by ... into`、`let` 引入中间变量时可读性更好。团队里选一种统一，别在同一段链式调用中间插一段查询语法。`let` 很有用：把重复计算（如 `x.EstimateHours * 40m`）算一次供后续条件复用。

```csharp
public static class QuerySyntaxDemo
{
    public static void Run(List<TaskItem> tasks)
    {
        var rows = from t in tasks
                   let cost = t.EstimateHours * 40m      // 中间变量，避免重复计算
                   where cost > 100m
                   orderby cost descending, t.Id
                   select new { t.Title, Cost = cost };

        foreach (var r in rows) Console.WriteLine($"{r.Title}: {r.Cost}");

        var groups = from t in tasks
                     group t by t.EstimateHours > 8m into g
                     select new { IsBig = g.Key, Count = g.Count() };
        foreach (var g in groups) Console.WriteLine($"{g.IsBig}: {g.Count}");
    }
}
```

## 6. LINQ to Objects 与 EF Core LINQ：委托 vs 表达式树

同样写 `Where(x => x.Status == "Open")`，作用在 `List<T>` 上 Lambda 编译成**委托**（`Func<T,bool>`），在内存里逐项执行；作用在 `DbSet<T>` 上是 `IQueryable<T>`，Lambda 编译成**表达式树**（描述代码结构的数据对象），由 EF Core 遍历这棵树翻译成 SQL 再到数据库执行（Day 14/15 才正式使用，这里只解释原理差异）。

由此产生两条硬规则：数据库查询里**不能调用本地方法**（表达式树里没有它的 SQL 对应物，要么翻译失败，要么触发客户端求值把整张表拉回内存）；`IQueryable` 的查询也要在具体化（`ToListAsync`）之后才发 SQL，链式组合期间只是不断往表达式树上加节点。内存集合可以随意用任何 C# 方法，`IQueryable` 不行。

```csharp
public static class ProviderDemo
{
    public static void Run(List<TaskItem> tasks)
    {
        // 内存集合：Lambda 是委托，可以调用本地方法
        bool IsLocal(TaskItem t) => t.Title.StartsWith("写");
        var local = tasks.Where(t => IsLocal(t)).ToList();

        // 数据库查询（示意，EF Core 在 Day 14/15）：表达式树 → SQL
        // var fromDb = await db.WorkItems
        //     .Where(x => x.EstimateHours > 8m)      // 可翻译
        //     .ToListAsync();
        // 反例：.Where(x => IsLocal(x)) 无法翻译成 SQL

        Console.WriteLine(local.Count);
    }
}
```

## 7. `async` / `await` 原理：状态机与不阻塞线程

`async` 方法被编译器改写成**状态机**：遇到 `await` 时把局部变量保存进状态机对象，注册「完成后继续」的回调，然后把线程还给调用方；I/O 完成后由线程池线程恢复状态机，从 `await` 之后继续。所以 `await` 不阻塞线程，这是它比同步等待吞吐量高的根本原因。代价是状态机对象本身有一次分配（热路径上可感知，但远小于一次真实 I/O）。

`Task` 表示「将来会完成的操作」，`Task<T>` 多了结果。恢复执行时默认会尝试回到原来的 `SynchronizationContext`（如 UI 上下文/经典 ASP.NET 请求上下文）；类库里常用 `ConfigureAwait(false)` 明确表示「不需要回原上下文」，避免不必要的上下文切换与潜在死锁。**不要**用 `.Result` / `.Wait()` 阻塞等待：在有同步上下文的环境里，异步方法想回原上下文却被阻塞的线程占着，就形成死锁；`async void` 只允许用于事件处理器，异常无法被 `try/catch` 捕获、调用方也无法等待。

```csharp
public static class AsyncBasicsDemo
{
    public static async Task Run()
    {
        Console.WriteLine(await LoadTotalAsync());
        await PrintAsync("完成");

        // ConfigureAwait(false)：类库里不要求回到原上下文
        decimal other = await LoadTotalAsync().ConfigureAwait(false);
        Console.WriteLine(other);
    }

    private static async Task<decimal> LoadTotalAsync()
    {
        await Task.Delay(100);          // 模拟 I/O 等待，线程已释放
        return 100.50m;
    }

    private static async Task PrintAsync(string text)
    {
        await Task.Delay(50);
        Console.WriteLine(text);
    }
}
```

## 8. 异步组合与取消

多个互不依赖的 I/O 用 `Task.WhenAll` **并发**发起，总耗时约等于最慢的一个；逐个 `await` 会串行累加耗时。`WhenAll` 只要有一个失败就抛异常（可用 `Task.WhenAll` 返回的 Task 统一 `try/catch`），其余任务仍会跑完，不是「一个失败就取消其他」。长时间操作应接受 `CancellationToken` 并传给底层 API，让调用方可以主动取消；取消在 .NET 里表现为 `OperationCanceledException`，属于**预期结果**，调用方要显式处理而不是当成崩溃。方法名以 `Async` 结尾、返回 `Task` / `Task<T>`，是团队一致约定。

```csharp
public static class AsyncComboDemo
{
    public static async Task Run(CancellationToken token)
    {
        try
        {
            decimal[] results = await Task.WhenAll(
                LoadAsync(10m, token),
                LoadAsync(20m, token),
                LoadAsync(30m, token));                 // 并发，不是串行
            Console.WriteLine(results.Sum());
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("已取消");               // 预期分支，给明确结果
        }
    }

    private static async Task<decimal> LoadAsync(decimal value, CancellationToken token)
    {
        await Task.Delay(50, token);                   // 把 token 传到底层
        return value;
    }
}
```

## 9. 综合：筛选、排序、异步与失败分支

把 Lambda、LINQ 延迟执行、异步组合串成公司里常见的「取数据 → 过滤 → 排序 → 汇总」流程：先具体化成快照避免重复枚举，金额/工时一律 `decimal`（字面量带 `m`），异步方法失败给明确结果而不是把异常当流程控制，`await` 只在 `async` 方法或顶层语句里使用。

```csharp
public static class CombinedDemo
{
    public static async Task Run()
    {
        var tasks = new List<TaskItem>
        {
            new TaskItem { Id = 1, Title = "写讲义", EstimateHours = 3m },
            new TaskItem { Id = 2, Title = "跑验证", EstimateHours = 10m },
        };

        var sorted = tasks.Where(x => x.EstimateHours > 0m)
                          .OrderBy(x => x.EstimateHours)
                          .ThenBy(x => x.Id)
                          .ToList();                         // 固定快照

        decimal total = await SumHoursAsync(sorted);
        Console.WriteLine($"合计工时：{total}");

        TaskItem? found = sorted.FirstOrDefault(x => x.Id == 99);
        Console.WriteLine(found?.Title ?? "查无此任务");      // 失败给明确结果
    }

    private static async Task<decimal> SumHoursAsync(IEnumerable<TaskItem> items)
    {
        await Task.Delay(50);
        decimal sum = 0m;
        foreach (var item in items) sum += item.EstimateHours;
        return sum;
    }
}
```

## 10. 最后. 综合：从原理反推写法 / 边界与失败结果

把前 9 节的机制反推成写法：Lambda 是委托或表达式树 → 传给 `IEnumerable<T>` 的是 `Func<>` 委托（编译后 IL、立即执行），传给 `IQueryable<T>` 的是 `Expression<Func<>>`（一棵可翻译的语法树，由 EF Core 转成 SQL，第 14 课展开）；迭代器是**状态机** → `Where` / `Select` 返回的是惰性序列，只有 `foreach` / `ToList` / `Count` 才真正执行，所以多次遍历会重复执行同一段查询，需要复用就先 `ToList()` 固定快照；`async` 也是状态机 → `await` 释放线程而非阻塞线程，CPU 密集操作套 `async` 不会变快，只有 I/O 才受益；`CancellationToken` 沿调用链传递 → 取消是**预期内分支**，应在边界处转成明确结果。

选型也能从原理推出：`First` 空序列抛异常、`FirstOrDefault` 给 `null`/默认值、`Single` 要求恰好一个（多一个也抛），所以「按 Id 点查」用 `FirstOrDefault` + 判空，`ToList` 只放在需要物化处，`Any()` 判空集合比 `Count() > 0` 少走一趟，排序要稳定用 `OrderBy(...).ThenBy(...)` 而不是 `List.Sort`。捕获变量的陷阱来自闭包把局部变量提升到编译器生成的类里：`for` 循环里捕获 `i` 要注意 C# 5 之后 `foreach` 变量每轮新副本而 `for` 变量是同一个，延迟执行时读到的可能是最终值。

边界与失败结果清单：空序列 → `FirstOrDefault` 返回 `null` + 文案「查无此任务」，聚合给 `0m`；`Task.WhenAll` 中任一失败 → 抛出的异常是第一个，但其余任务仍在跑，要用 `await Task.WhenAll` 并在外层统一处理；取消 → `OperationCanceledException`，在入口转成「已取消」结果；`EF Core` 无法翻译的表达式 → 运行时抛「could not be translated」，所以表达式树里别塞 C# 专有方法；多次枚举延迟序列 → 结果可能不一致，先物化。每条分支都给可读的确定结果，不靠异常传播到调用方。

```csharp
// 从原理反推的一屏速查：延迟执行、表达式树、异步失败分支
IEnumerable<TaskItem> query = items.Where(x => x.EstimateHours > 0m);  // 尚未执行
var snapshot = query.ToList();                       // 一次物化，之后复用不重复跑
Console.WriteLine($"共 {snapshot.Count} 项");

TaskItem? first = snapshot.FirstOrDefault(x => x.Id == 99);
Console.WriteLine(first?.Title ?? "查无此任务");       // 空结果：明确文案

decimal total = 0m;
foreach (var x in snapshot) total += x.EstimateHours;
Console.WriteLine(total == 0m ? "合计 0.00" : $"合计 {total:N2}");

// 表达式树形态：同一段谓词，EF Core 侧翻译成 SQL（Day 14）
System.Linq.Expressions.Expression<Func<TaskItem, bool>> expr
    = x => x.EstimateHours > 0m;
Console.WriteLine(expr.Body.NodeType);                // GreaterThan，说明是树不是委托

// 取消是预期内分支：在边界转成明确结果
static async Task<string> LoadAsync(IEnumerable<TaskItem> src,
                                   CancellationToken ct)
{
    try
    {
        await Task.Delay(10, ct);
        var list = src.ToList();
        return list.Count == 0 ? "无数据" : $"载入 {list.Count} 项";
    }
    catch (OperationCanceledException)
    {
        return "已取消";                              // 明确结果，不向上抛
    }
}
Console.WriteLine(await LoadAsync(snapshot, CancellationToken.None));
```
