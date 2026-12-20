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

## 17. 底层结构：动态数组、Capacity 与扩容代价

`List<T>` 内部就是一个 **`T[] _items` 数组 + `_size`（实际元素个数） + `_version`（结构版本号）**，不是链表。索引器 `list[i]` 直接算数组偏移，O(1)；`Count` 是 `_size`，O(1)；`Capacity` 是 `_items.Length`，永远 `>= Count`。

`Add` 在 `_size < Capacity` 时只是写数组 + `_size++`；容量用尽时**新建一个约两倍容量的数组，把旧数组整体 `Array.Copy` 过去**，再替换 `_items`。单次扩容是 O(n)，但因为容量按倍数增长，n 次 `Add` 的**摊还复杂度仍是 O(1)**（几何级数求和）。代价是扩容瞬间的内存峰值：旧数组 + 新数组同时存在，且旧数组变成待回收垃圾；大批量灌数据时反复扩容会产生一串越来越大的临时数组，给 GC 明显压力。

所以已知规模时**构造函数传容量**或 `EnsureCapacity(n)` 一次性预分配，是最 cheap 的优化；数据量稳定后 `TrimExcess()` 把容量收缩到接近 `Count`（内部也是一次新数组复制，别在热路径反复调）。

```csharp
var tasks = new List<TaskItem>();          // Capacity = 0，首次 Add 扩到 4
Console.WriteLine(tasks.Capacity);

tasks.EnsureCapacity(1000);                // 一次预分配，避免后续多次扩容
Console.WriteLine(tasks.Capacity);          // >= 1000

for (int i = 0; i < 1000; i++)
    tasks.Add(new TaskItem { Id = i });    // 全程无扩容，摊还 O(1)
Console.WriteLine($"{tasks.Count}/{tasks.Capacity}");

tasks.RemoveRange(0, 990);
tasks.TrimExcess();                        // 回收多余容量（内部一次数组复制）
Console.WriteLine(tasks.Capacity);          // 接近 10
```

## 18. 各操作的复杂度与「为什么 List 不适合按 Id 高频查」

理解数组结构后，所有 API 的代价可以直接推出来：

| 操作 | 复杂度 | 原因 |
|---|---|---|
| 索引器 / `Count` | O(1) | 数组偏移 / 直接读 `_size` |
| `Add` | 摊还 O(1) | 容量不足时才复制数组 |
| `Insert(0, x)` / `RemoveAt(0)` | O(n) | 后面所有元素整体平移一位 |
| `Contains` / `Find` / `Exists` / `IndexOf` | O(n) | 线性扫描，逐个调 `Equals` / 谓词 |
| `Sort` | O(n log n) | 内省排序，见第 20 节 |
| `ToList()` / `ToArray()` / `GetRange` | O(n) | 复制一段到新数组 |

`Remove` 是「先 `IndexOf` 找到位置再 `RemoveAt`」，等于 **O(n) 查找 + O(n) 搬移**。所以「按 Id 找一条再删」在列表上是两次线性操作，数据量上千就该换 `Dictionary<int, T>`（平均 O(1)）——这不是风格偏好，是数组物理结构决定的。批量按条件删用 `RemoveAll`（内部一次扫描 + 一次紧凑搬移，O(n)），比在循环里反复 `Remove` 的 O(n²) 好得多；自己写循环删时**倒序遍历索引**，避免删除后索引错位。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1 }, new TaskItem { Id = 2 }, new TaskItem { Id = 3 },
};

// 批量删：一次扫描 + 一次搬移
int removed = tasks.RemoveAll(x => x.Id < 3);
Console.WriteLine($"{removed}/{tasks.Count}");

// 手写循环删：倒序，避免索引错位
for (int i = tasks.Count - 1; i >= 0; i--)
    if (tasks[i].Id == 3) tasks.RemoveAt(i);

// 按 Id 高频查：建索引而不是反复 Find（依赖字典专题）
var byId = tasks.ToDictionary(x => x.Id);
Console.WriteLine(byId.TryGetValue(2, out TaskItem? hit) ? hit.Title : "无");
```

## 19. `foreach` 与枚举器版本校验 `_version`（原理）

`List<T>` 维护 `_version`，每次 `Add` / `Insert` / `Remove` / `Clear` / `Sort` / 索引器赋值都会 `++`。枚举器创建时记下当时的 `_version`，`MoveNext()` 每次先比较：不一致就抛 `InvalidOperationException: Collection was modified`。这解释了第 12 节「foreach 中不要改集合」的**根因**——不是 foreach 有什么魔法限制，而是枚举器主动做了版本检查，防止在数组已平移/扩容后继续按旧下标取值，读出错误或越界数据。

`List<T>.Enumerator` 是 **struct**（值类型），直接 `foreach` 一个 `List<T>` 变量时编译器生成的是结构体枚举器的 `MoveNext`/`Current` 调用，**无装箱、无分配**；但若把列表声明成 `IEnumerable<T>` / `IList<T>`，编译器取的是接口枚举器（引用类型），会产生一次装箱/接口分派。另外 `foreach` 只是语法糖，编译后大致是 `try { while (e.MoveNext()) { var item = e.Current; ... } } finally { e.Dispose(); }`；用 `for (int i = 0; i < Count; i++)` 按索引读不走枚举器，因此**不会**触发版本校验（但也意味着你在循环里改集合时不会得到保护，需要自己控制索引）。

```csharp
var tasks = new List<TaskItem> { new TaskItem { Id = 1 }, new TaskItem { Id = 2 } };

// 结构体枚举器：无装箱
foreach (var t in tasks) Console.WriteLine(t.Id);

// 反例：MoveNext 时发现 _version 变了 → InvalidOperationException
// foreach (var t in tasks) { if (t.Id == 1) tasks.Add(new TaskItem { Id = 3 }); }

// 按索引遍历不走枚举器，可以在循环内改（但要自己控制索引）
for (int i = tasks.Count - 1; i >= 0; i--)
    if (tasks[i].Id == 1) tasks.RemoveAt(i);

// 需要「边遍历边删」且保持 foreach 可读性：先落地一份副本
foreach (var t in tasks.ToList())
    if (t.Id == 2) tasks.Remove(t);
```

## 20. 排序原理：不稳定排序与 tie-breaker

`List<T>.Sort` 用的是**内省排序（introsort）**：快排为主，递归过深转堆排保证 O(n log n) 最坏情况，小区间用插入排序。**它是不稳定排序**——相等元素的相对顺序可能被打乱，所以「先按 A 排、再按 B 排」这种分步排序得不到正确结果，必须在一次比较里把两个键都写进去。LINQ 的 `OrderBy` / `ThenBy` 则是**稳定排序**（内部保存原始索引作最终 tie-breaker），这也是第 9 节分页用 `OrderBy(...).ThenBy(...)` 的物理原因：稳定排序 + 唯一键才能保证翻页不重复不漏行。

默认比较器 `Comparer<T>.Default` 会优先用 `IComparable<T>`，否则抛异常；自定义规则传 `Comparison<T>` 或 `IComparer<T>`。字符串比较受 `CultureInfo` 影响（`StringComparison.Ordinal` 与当前文化排序结果不同），接口排序白名单要固定规则，别让前端字符串直接决定比较器（第 9 节已讲白名单）。金额/工时排序用 `decimal` 原生比较，不要用 `float` 中间值。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, EstimateHours = 3m },
    new TaskItem { Id = 2, EstimateHours = 3m },
    new TaskItem { Id = 3, EstimateHours = 10m },
};

// Sort 不稳定：比较器里必须自己补 tie-breaker
tasks.Sort((a, b) =>
{
    int byHours = a.EstimateHours.CompareTo(b.EstimateHours);
    return byHours != 0 ? byHours : a.Id.CompareTo(b.Id);
});

// LINQ OrderBy 稳定，ThenBy 明确次级键
var stable = tasks.OrderBy(x => x.EstimateHours).ThenBy(x => x.Id).ToList();

// 固定字符串规则，避免文化差异
var titles = tasks.OrderBy(x => x.Title, StringComparer.Ordinal).ToList();
Console.WriteLine($"{stable.Count}/{titles.Count}");
```

## 21. 大列表与内存：引用、GC 与 LOH

`List<TaskItem>` 的数组里存的是**引用**（64 位下 8 字节一个槽），`TaskItem` 对象本身散落在堆上，所以「列表很大」时内存由两部分组成：连续的大数组 + 大量独立对象（后者产生 GC 遍历成本，且不连续、缓存不友好）。值类型 `T` 才会真正把值内联存在数组里（但结构体较大时复制成本上升）。数组是**连续内存**，超过约 85KB 会分配到**大对象堆（LOH）**，LOH 默认不压缩、只有 Gen2 全量 GC 才回收，频繁创建/丢弃大列表容易造成内存碎片与停顿。

实用对策：已知规模就预分配容量（减少临时大数组）；复用列表而不是每次新建；`Clear()` 对引用类型会把槽内引用置 null，让对象可被回收（但**容量不缩**，想回收数组本身要 `TrimExcess()` 或丢弃整个列表）；超大批量处理用 `Chunk` 分批（第 16 节）把峰值压小，而不是一次灌进一个巨列表。这些不是微优化，是数据量上来后唯一能救场的手段。

```csharp
// 已知规模：预分配 + 复用，避免 LOH 上反复出现临时大数组
var buffer = new List<TaskItem>(capacity: 10_000);
for (int i = 0; i < 10_000; i++) buffer.Add(new TaskItem { Id = i });

buffer.Clear();                  // 槽内引用置 null，Count=0，Capacity 仍是 10000
Console.WriteLine($"{buffer.Count}/{buffer.Capacity}");

// 分批：峰值只有 batch 大小（依赖第 16 节 Chunk）
var rows = new List<TaskItem>(capacity: 10_000);
foreach (TaskItem[] batch in rows.Chunk(500))
    Console.WriteLine($"本批 {batch.Length} 条");

buffer.TrimExcess();             // 数据稳定后再收缩容量
```

## 22. 综合：从原理反推写法

把容量预分配、倒序批量删、稳定排序 + tie-breaker、只读返回契约、空集合兜底、按 Id 建索引合在一次业务操作里，每一处写法都对应上面某条原理：预分配避开扩容复制；倒序删避开索引错位与 O(n²) 搬移；`ThenBy` 避开不稳定排序导致的分页错乱；`IReadOnlyList<T>` 不交出可变内部数组；空集合直接返回，调用方不用判 null。

```csharp
static IReadOnlyList<TaskItem> BuildReport(IReadOnlyList<TaskItem> source, int maxHours)
{
    var result = new List<TaskItem>(capacity: source.Count);   // 预分配，无扩容
    foreach (var item in source)
        if (item.EstimateHours <= maxHours) result.Add(item);

    // 倒序批量删，一次紧凑搬移
    for (int i = result.Count - 1; i >= 0; i--)
        if (result[i].EstimateHours < 0m) result.RemoveAt(i);

    // 不稳定 Sort 的替代：稳定排序 + 唯一 tie-breaker
    var ordered = result.OrderBy(x => x.EstimateHours).ThenBy(x => x.Id).ToList();
    return ordered.Count == 0 ? Array.Empty<TaskItem>() : ordered;   // 空集合不返回 null
}

var source = new List<TaskItem>
{
    new TaskItem { Id = 1, EstimateHours = 3m },
    new TaskItem { Id = 2, EstimateHours = 3m },
    new TaskItem { Id = 3, EstimateHours = -1m },
};

IReadOnlyList<TaskItem> report = BuildReport(source, 10m);
var index = report.ToDictionary(x => x.Id);          // 后续按 Id 查走 O(1)
foreach (var item in report) Console.WriteLine($"{item.Id}:{item.EstimateHours}");
Console.WriteLine(index.TryGetValue(2, out TaskItem? hit) ? hit.Title : "无");
```
