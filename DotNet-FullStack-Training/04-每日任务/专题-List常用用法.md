# 专题：`List<T>` 常用讲解和使用

## 1. 装载业务数据

实际代码里列表很少从零手敲，常见来源是「已有集合拷贝」「批量导入」「方法返回 `IEnumerable<T>` 后落地」。`AddRange` 接 `IEnumerable<T>`，数组、`List<T>`、查询结果都能直接灌进来；`AsReadOnly()` 可以对外暴露只读视图，避免调用方绕过业务方法直接改内部数据。`x => ...` 这类判断条件写法见 Day 6，本专题直接用它做筛选。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "写讲义", EstimateHours = 3m },
    new TaskItem { Id = 2, Title = "跑验证", EstimateHours = 10m },
};

TaskItem[] incoming = [new TaskItem { Id = 3, Title = "写记录", EstimateHours = 2m }];
tasks.AddRange(incoming);                       // 批量导入，接 IEnumerable<T>

var snapshot = new List<TaskItem>(tasks);       // 浅拷贝，用于快照
IReadOnlyList<TaskItem> readOnly = tasks.AsReadOnly();   // 只读视图，不能 Add/Remove

static List<TaskItem> Load(IEnumerable<TaskItem> source) => new List<TaskItem>(source);
```

## 2. 增：单条、批量与「先判断再新增」

`Add` / `AddRange` / `Insert` / `InsertRange` 分别对应追加单个、追加一批、指定位置插单个、指定位置插一批。业务里新增往往带判断：Id 重复不新增、必填字段为空不新增、插入位置必须落在 `0..Count`。用 `Exists`（或 `Contains`）做存在性判断，返回 `bool` 后自行决定分支，不要让调用方去猜异常。

```csharp
static bool TryAddTask(List<TaskItem> tasks, TaskItem item)
{
    if (item is null || item.Id <= 0 || string.IsNullOrWhiteSpace(item.Title))
        return false;
    if (tasks.Exists(x => x.Id == item.Id))    // 判断 Id 是否已存在
        return false;
    tasks.Add(item);
    return true;
}

var tasks = new List<TaskItem>();
Console.WriteLine(TryAddTask(tasks, new TaskItem { Id = 1, Title = "A" }));  // True
Console.WriteLine(TryAddTask(tasks, new TaskItem { Id = 1, Title = "A2" })); // False，重复 Id
tasks.InsertRange(0, new[] { new TaskItem { Id = 0, Title = "首位" } });
```

## 3. 删：按值、按索引、按范围、按条件

`Remove(x)` 按值删并返回 `bool`；`RemoveAt(i)` 按索引删；`RemoveRange(index, count)` 批量删一段；`RemoveAll(条件)` 按条件批量删并**返回被删条数**，适合状态清理；`Clear` 清空但保留列表对象。索引类操作越界会抛 `ArgumentOutOfRangeException`，先判断再删。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "A", EstimateHours = 0m },
    new TaskItem { Id = 2, Title = "B", EstimateHours = 10m },
    new TaskItem { Id = 3, Title = "C", EstimateHours = 0m },
};

var target = tasks.Find(x => x.Id == 2);
Console.WriteLine(tasks.Remove(target!));       // True，按值删

int removed = tasks.RemoveAll(x => x.EstimateHours == 0m);  // 按条件批量删
Console.WriteLine($"删了 {removed} 条，剩余 {tasks.Count}");  // 删了 2 条，剩余 1

if (tasks.Count > 0) tasks.RemoveAt(0);        // 先判断再按索引删
tasks.Clear();
```

## 4. 改：定位后更新与批量更新

改数据先要定位：`Find` 返回对象、`FindIndex` 返回索引、`IndexOf` 按值找索引。找到后改属性即可（列表里存的是引用，改对象属性会直接反映到列表里）；找不到时返回 `null` 或 `-1`，必须显式处理，否则容易踩 `NullReferenceException`。批量更新用 `foreach` 改属性，不要在 `foreach` 里 `Add` / `Remove` 改结构。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "A", EstimateHours = 3m },
    new TaskItem { Id = 2, Title = "B", EstimateHours = 10m },
};

TaskItem? found = tasks.Find(x => x.Id == 2);
if (found is null) Console.WriteLine("任务不存在");
else { found.Title = "B（已修订）"; found.EstimateHours = 8m; }

int idx = tasks.FindIndex(x => x.Id == 1);
if (idx >= 0) tasks[idx].EstimateHours = 5m;   // -1 表示没找到

foreach (var t in tasks) t.EstimateHours += 1m;  // 批量改属性，安全
```

## 5. 查找与判断 API 的分工

`Contains` 判断有没有（用相等性）；`IndexOf` / `LastIndexOf` 给位置，找不到 `-1`；`Find` / `FindIndex` / `FindLast` 用条件找对象或位置，找不到返回 `default` 或 `-1`；`Exists` / `TrueForAll` 只给 `bool` 结论。要区分「返回对象」（可能为 null）与「返回 bool」（一定有结论），业务分支写法不同。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "A", EstimateHours = 3m },
    new TaskItem { Id = 2, Title = "B", EstimateHours = 10m },
};

Console.WriteLine(tasks.Contains(tasks[0]));              // True
Console.WriteLine(tasks.IndexOf(tasks[1]));               // 1
Console.WriteLine(tasks.FindIndex(x => x.Title == "Z"));  // -1
Console.WriteLine(tasks.Exists(x => x.EstimateHours > 8m));   // True，有超长任务
Console.WriteLine(tasks.TrueForAll(x => x.EstimateHours >= 0m)); // True，全部合法
Console.WriteLine(tasks.Find(x => x.Id == 99)?.Title ?? "无");    // 无
```

## 6. 排序、去重与顺序控制

`Sort` 原地排序、`Reverse` 原地反转；LINQ 的 `OrderBy` / `ThenBy` 返回新序列、不改原列表，适合「查询展示」而不影响存储顺序。多条件排序用 `ThenBy`，按字段去重可用 `DistinctBy`（.NET 6+）。`BinarySearch` 要求列表**已按同一规则排序**，否则结果无意义。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "A", EstimateHours = 10m },
    new TaskItem { Id = 2, Title = "B", EstimateHours = 3m },
    new TaskItem { Id = 3, Title = "C", EstimateHours = 10m },
};

var byHours = tasks.OrderBy(x => x.EstimateHours)
                   .ThenBy(x => x.Id)
                   .ToList();                  // 新列表，tasks 顺序不变

tasks.Sort((a, b) => a.EstimateHours.CompareTo(b.EstimateHours));  // 原地排序
tasks.Reverse();

var uniqueByHours = tasks.DistinctBy(x => x.EstimateHours).ToList(); // 按字段去重
```

## 7. 筛选、投影与聚合

业务查询基本是「筛选 → 投影 → 聚合」的组合：`Where` 过滤、`Select` 取需要的字段、`Any` / `All` 判断整体、`Count` 计数、`Sum` / `Max` / `Min` 聚合。金额合计一律 `decimal`，空集合 `Sum` 返回 `0` 而不是抛异常，但 `Max` / `Min` 在空集合上要小心，先判断 `Count` 或用 `DefaultIfEmpty`。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "A", EstimateHours = 3m },
    new TaskItem { Id = 2, Title = "B", EstimateHours = 10m },
};

var titles = tasks.Where(x => x.EstimateHours > 5m).Select(x => x.Title).ToList();
decimal total = tasks.Sum(x => x.EstimateHours);
int count = tasks.Count(x => x.EstimateHours > 0m);
decimal max = tasks.Count == 0 ? 0m : tasks.Max(x => x.EstimateHours);  // 空集合保护

Console.WriteLine(tasks.Any());                       // 是否有数据
Console.WriteLine(tasks.All(x => x.EstimateHours >= 0m)); // 是否全部合法
```

## 8. 分组统计

`GroupBy` 按字段分组后统计每组数量、合计，是「按状态/优先级汇总」这类统计接口的核心写法。分组结果 `IGrouping<K, T>` 带 `Key`，可再 `Select` 成扁平结果，或用 `ToDictionary` 变成字典供快速查。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, EstimateHours = 3m },
    new TaskItem { Id = 2, EstimateHours = 10m },
    new TaskItem { Id = 3, EstimateHours = 10m },
};

var summary = tasks.GroupBy(x => x.EstimateHours)
                   .Select(g => new { Hours = g.Key, Count = g.Count(), Sum = g.Sum(x => x.EstimateHours) })
                   .ToList();

Dictionary<decimal, int> countByHours = tasks.GroupBy(x => x.EstimateHours)
                                             .ToDictionary(g => g.Key, g => g.Count());
```

## 9. 分页与边界限制

列表 API 的「第几页、每页几条」用 `Skip` / `Take`，但必须先限制 `page` 与 `pageSize` 范围，避免负数或超大页码把内存打满；同时返回 `total` 给前端算总页数。排序字段应做白名单，不能让外部输入直接决定排序表达式。

```csharp
static (List<TaskItem> Items, int Total) Page(List<TaskItem> source, int page, int pageSize)
{
    page = Math.Max(1, page);
    pageSize = Math.Clamp(pageSize, 1, 100);        // 限制范围
    int total = source.Count;
    var items = source.OrderBy(x => x.Id)
                      .Skip((page - 1) * pageSize)
                      .Take(pageSize)
                      .ToList();
    return (items, total);
}

var result = Page(new List<TaskItem>(), 1, 20);
Console.WriteLine($"{result.Items.Count}/{result.Total}");   // 0/0，空集合不报错
```

## 10. 复制、转换与只读保护

`ToList()` / `ToArray()` 落地成新集合；`ConvertAll` 做类型/形状转换；`GetRange` 截取一段；`CopyTo` 拷进已有数组；`new List<T>(other)` 是浅拷贝。对外返回内部列表时，返回副本或只读视图，避免调用方直接改动内部状态。

```csharp
var tasks = new List<TaskItem> { new TaskItem { Id = 1, Title = "A" } };

List<string> titles = tasks.ConvertAll(x => x.Title);
TaskItem[] array = tasks.ToArray();
List<TaskItem> slice = tasks.GetRange(0, 1);
var buffer = new TaskItem[4];
tasks.CopyTo(buffer, 1);                        // 从数组下标 1 开始放

List<TaskItem> SafeCopy() => new List<TaskItem>(tasks);   // 返回副本
```

## 11. 综合：内存版任务列表的增删改查

把前面的 API 串成一次完整的业务操作：新增带判断、按 Id 查、条件筛选 + 分页、批量改、按条件删、统计合计。每一步都先判断再操作，失败返回可读结果而不是抛异常给调用方。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "写讲义", EstimateHours = 3m },
    new TaskItem { Id = 2, Title = "跑验证", EstimateHours = 10m },
};

TaskItem? GetById(int id) => tasks.Find(x => x.Id == id);

bool TryAdd(TaskItem item)
{
    if (item.Id <= 0 || tasks.Exists(x => x.Id == item.Id)) return false;
    tasks.Add(item);
    return true;
}

bool TryRemove(int id)
{
    int index = tasks.FindIndex(x => x.Id == id);
    if (index < 0) return false;
    tasks.RemoveAt(index);
    return true;
}

var page = tasks.Where(x => x.EstimateHours > 0m)
                .OrderBy(x => x.Id)
                .Skip(0).Take(10).ToList();

foreach (var t in page) t.EstimateHours += 1m;            // 批量改
decimal totalHours = tasks.Sum(x => x.EstimateHours);
Console.WriteLine($"共 {tasks.Count} 条，合计 {totalHours} 小时");
```

## 12. 实际使用中的判断清单

`Contains` / `Find` / `Exists` 都是 **O(n)** 线性扫描，数据量大或按 Id 高频查找时应该换 `Dictionary<int, T>` 建索引，不要靠加大 `Capacity` 解决。空集合上 `foreach`、`Where`、`Sum`、`Skip/Take` 都安全，但索引器 `[0]`、`First()`、`Max()` 会出错，要么先判 `Count`，要么用 `FirstOrDefault` / `DefaultIfEmpty`。`foreach` 中不要 `Add` / `Remove`（抛 `InvalidOperationException`），需要删就先 `ToList()` 复制一份再删。`List<T>` 是引用类型，把列表传给方法后方法内 `Add` 会影响外部；不想被改就传副本或 `AsReadOnly()`。

```csharp
var tasks = new List<TaskItem> { new TaskItem { Id = 1 }, new TaskItem { Id = 2 } };

// 边遍历边删：先复制
foreach (var t in tasks.ToList())
    if (t.Id == 1) tasks.Remove(t);

// 高频按 Id 查：建索引，而不是反复 Find
var index = tasks.ToDictionary(x => x.Id);     // 重复 Id 会抛 ArgumentException
Console.WriteLine(index.TryGetValue(2, out TaskItem? hit) ? hit.Title : "无");

// 空集合的安全写法
Console.WriteLine(tasks.FirstOrDefault()?.Title ?? "无");
Console.WriteLine(tasks.Count == 0 ? 0m : tasks.Max(x => x.EstimateHours));
```

## 13. 方法返回契约：别把可变集合暴露出去

公司里的公共方法基本不返回 `List<T>`——返回具体可变类型等于把内部存储交出去，调用方绕过业务方法直接 `Add` / `Remove`，且以后想换成数组或查询结果就要改签名。对外给 `IReadOnlyList<T>` / `IEnumerable<T>` 只读契约，内部实现随便换。**无数据时返回空集合，绝不返回 null**，调用方可以直接 `foreach` / `Count` 而不用判空，这是接口层最常见的约定。

```csharp
// 对外只给只读契约，内部可换实现
static IReadOnlyList<TaskItem> GetActive(IReadOnlyList<TaskItem> source) =>
    source.Where(x => x.EstimateHours > 0m).ToList();

// 无数据返回空集合，不返回 null
static IReadOnlyList<TaskItem> FindByTitle(IReadOnlyList<TaskItem> source, string keyword) =>
    string.IsNullOrWhiteSpace(keyword)
        ? Array.Empty<TaskItem>()
        : source.Where(x => x.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)).ToList();

IReadOnlyList<TaskItem> empty = [];          // 集合表达式也能表示空集合
foreach (var t in FindByTitle(empty, "")) { } // 安全，不需要 if (result != null)
```

## 14. 取单条：`First` / `FirstOrDefault` / `Single` 的选型

按 Id 查单条是接口层最高频的操作。`FirstOrDefault` 允许不存在（拿到 `null` 走兜底）；`Single` 表达「业务上必须唯一」，重复或不存在都抛异常——这属于数据错误，该暴露而不是静默取第一条；`First` / 索引器只在已确认存在时用。列表元素是引用类型时还可能出现 `null` 元素，投影前先 `OfType<T>()` 过滤掉。

```csharp
var tasks = new List<TaskItem> { new TaskItem { Id = 1 }, new TaskItem { Id = 2 } };

TaskItem? one = tasks.FirstOrDefault(x => x.Id == 99);
Console.WriteLine(one?.Title ?? "无");                  // 无，走兜底分支

// var only = tasks.Single(x => x.Id == 1);           // 必须唯一时才用
if (tasks.Count > 0) Console.WriteLine(tasks[0].Id);  // 已确认存在，索引器安全

var withNull = new List<TaskItem?> { new TaskItem { Id = 1 }, null };
List<TaskItem> clean = withNull.OfType<TaskItem>().ToList();   // 过滤掉 null 元素
```

## 15. 投影到 DTO：不要把实体列表直接返回给前端

接口返回前通常要 `Select` 成 DTO / `record`，只带前端需要的字段：既避免暴露实体内部字段，也避免把格式化字符串、导航对象塞进响应。这也是 Day 12 DTO 的日常形态，集合侧就是一次投影 + 落地。

```csharp
public record TaskDto(int Id, string Title, decimal EstimateHours);

var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "A", EstimateHours = 3m },
};

List<TaskDto> dto = tasks.Select(x => new TaskDto(x.Id, x.Title, x.EstimateHours)).ToList();
Console.WriteLine(dto.Count);                        // 1，只带需要的字段
```

## 16. 批处理、白名单与延迟执行陷阱

`Chunk`（.NET 6+）按固定大小切块，用于批量调外部接口或分批入库；大量 Id 的存在性判断用 `HashSet<T>`，`Contains` 平均 O(1)，`List.Contains` 是 O(n)。**延迟执行**是 LINQ 最常踩的坑：`Where` 只是查询描述，每次枚举都会重新算一遍，要复用就 `ToList()` 落地一次；数据库查询更要注意过滤发生在库里还是内存里。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, EstimateHours = 3m },
    new TaskItem { Id = 2, EstimateHours = 10m },
};

// 按固定大小切块批量处理
foreach (TaskItem[] batch in tasks.Chunk(100))
    Console.WriteLine($"本批 {batch.Length} 条");

// 白名单 / 权限 Id 集合：用 HashSet 而不是 List
var allowedIds = new HashSet<int> { 1, 2, 3 };
var visible = tasks.Where(x => allowedIds.Contains(x.Id)).ToList();

// 延迟执行：要复用就落地一次
var query = tasks.Where(x => x.EstimateHours > 0m);  // 此时还没执行
int first = query.Count();                          // 枚举一次
var snapshot = query.ToList();                      // 落地，后续都用 snapshot

// 数据库场景（Day 14+）：先过滤再 ToList，别把整表拉回内存再 Where
// var b = db.Tasks.Where(x => x.Id > 0).ToList();     // 正确：库里过滤
// var c = db.Tasks.ToList().Where(x => x.Id > 0);     // 错误：全表加载
```
