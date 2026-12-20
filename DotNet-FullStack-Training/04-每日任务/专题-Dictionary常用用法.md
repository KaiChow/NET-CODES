# 专题：`Dictionary<TKey, TValue>` 常用讲解和使用

## 1. 从业务数据建索引

字典在业务里通常不是手敲出来的，而是从列表**建索引**：`ToDictionary(x => x.Id)` 一行搞定，但**键重复会抛 `ArgumentException`**。数据源可能有重复键时，先 `GroupBy` 取每组一条再建，或用 `ToLookup` 保留一对多关系（键不存在时返回空序列，不抛异常）。`ToLookup` 结果只读，适合「按客户分组查订单」这类场景。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "A" },
    new TaskItem { Id = 2, Title = "B" },
};

Dictionary<int, TaskItem> byId = tasks.ToDictionary(x => x.Id);   // 重复 Id 会抛异常

// 有重复键时先分组
var safe = tasks.GroupBy(x => x.Id)
                .ToDictionary(g => g.Key, g => g.First());

var orders = new List<Order>
{
    new Order(1, new Customer(1, "A"), 10m),
    new Order(2, new Customer(1, "A"), 20m),
};
var byCustomer = orders.ToLookup(o => o.Id % 2);   // ILookup<int, Order>，键不存在返回空序列
Console.WriteLine(byCustomer[0].Count());
```

## 2. 增 / 改：`Add`、索引器、`TryAdd` 与条件更新

`Add` 遇到重复键抛 `ArgumentException`（适合「重复即 bug」）；索引器赋值是「不存在就新增、存在就覆盖」（适合更新）；`TryAdd` 键已存在返回 `false` 且**不改动原值**（适合并发/导入去重）。条件更新要先 `TryGetValue` 拿到旧值，判断业务条件后再写回，不要盲覆盖。

```csharp
var map = new Dictionary<int, Customer>();
map.Add(1, new Customer(1, "John"));
map[2] = new Customer(2, "Jane");               // 新增
map[1] = new Customer(1, "John（改）");          // 覆盖
Console.WriteLine(map.TryAdd(1, new Customer(1, "X")));  // False，原值不动

// 条件更新：只有当前值满足条件才写
if (map.TryGetValue(1, out Customer? current) && current.Id > 0)
    map[1] = new Customer(current.Id, current.Name + "·已审核");
```

## 3. 查找判断：`TryGetValue` 及其它分支写法

`TryGetValue` 是首选：`bool` 表示成败 + `out` 带出结果，一次查找、不抛异常。`ContainsKey` 只回答「有没有」，适合只需要判断不需值的场景；`GetValueOrDefault` 在「取不到就用默认值」时最简洁；索引器 `map[key]` 取不存在的键会抛 `KeyNotFoundException`，只用在「键一定存在」的分支里。

```csharp
var map = new Dictionary<int, string> { [1] = "A" };

if (map.TryGetValue(1, out string? value))
    Console.WriteLine(value);                       // A
else
    Console.WriteLine("键不存在，走兜底分支");

Console.WriteLine(map.ContainsKey(2));              // False，只判断不取值
Console.WriteLine(map.GetValueOrDefault(99) ?? "默认值");  // 默认值
if (map.ContainsKey(1)) Console.WriteLine(map[1]);  // 已确认存在，索引器才安全

// 多级查找：客户存在 → 再查其订单字典，每层都要有失败分支
static string Describe(Dictionary<int, string> names, int id) =>
    names.TryGetValue(id, out string? name) ? name : $"客户 {id} 不存在";
```

## 4. 删：`Remove`、`Remove(key, out value)`、按条件批量删

`Remove(key)` 返回 `bool`；`Remove(key, out value)` 还能把被删的值带出来做后续处理（如记录日志）；`Clear` 清空但保留字典对象。字典没有「按值删」的单个方法，要按条件批量删就先收集键再删，不要在遍历过程中改结构。

```csharp
var map = new Dictionary<int, TaskItem>
{
    [1] = new TaskItem { Id = 1, EstimateHours = 0m },
    [2] = new TaskItem { Id = 2, EstimateHours = 10m },
};

Console.WriteLine(map.Remove(99));                  // False，不抛异常
if (map.Remove(1, out TaskItem? removed))
    Console.WriteLine($"已删 {removed?.Title}");     // 拿到被删对象

var keysToRemove = map.Where(p => p.Value.EstimateHours == 0m)
                      .Select(p => p.Key).ToList();
foreach (int key in keysToRemove) map.Remove(key);
```

## 5. 遍历、筛选、排序与投影

`foreach` 拿到 `KeyValuePair<K,V>`，用 `.Key` / `.Value`；`Keys` / `Values` 可单独遍历；对值的筛选、排序、投影走 LINQ（`Where` / `OrderBy` / `Select`），结果需要字典时用 `ToDictionary` 重建。字典**不保证遍历顺序**，展示前必须显式 `OrderBy`。

```csharp
var map = new Dictionary<int, TaskItem>
{
    [1] = new TaskItem { Id = 1, Title = "A", EstimateHours = 3m },
    [2] = new TaskItem { Id = 2, Title = "B", EstimateHours = 10m },
};

foreach (var pair in map)
    Console.WriteLine($"{pair.Key} = {pair.Value.Title}");

foreach (int key in map.Keys) Console.WriteLine(key);

var heavy = map.Values.Where(x => x.EstimateHours > 5m)
                      .OrderByDescending(x => x.EstimateHours)
                      .Select(x => x.Title)
                      .ToList();

var rebuilt = map.OrderBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value);
```

## 6. 分组统计与计数器模式

两种高频用法：一是用 `Dictionary<K, int>` / `Dictionary<K, decimal>` 做**累加计数器**（边遍历边 `TryGetValue` 取旧值再累加）；二是 `GroupBy` + `ToDictionary` 做一次性汇总统计。金额统计一律 `decimal`。`ToLookup` 适合一对多分组，比 `Dictionary<K, List<V>>` 手工维护更省事。

```csharp
var orders = new List<Order>
{
    new Order(1, new Customer(1, "A"), 100.50m),
    new Order(2, new Customer(1, "A"), 200.75m),
    new Order(3, new Customer(2, "B"), 50m),
};

// 计数器模式：按 key 累加金额
var sumByBucket = new Dictionary<int, decimal>();
foreach (var o in orders)
{
    int bucket = o.Id % 2;
    decimal old = sumByBucket.TryGetValue(bucket, out decimal v) ? v : 0m;
    sumByBucket[bucket] = old + o.Amount;
}

// 一次性分组统计
Dictionary<int, int> countByBucket = orders.GroupBy(o => o.Id % 2)
                                           .ToDictionary(g => g.Key, g => g.Count());
decimal total = orders.Sum(o => o.Amount);
```

## 7. `List<T>` + `Dictionary<K,V>` 组合使用与一致性

实际业务常同时保留「顺序列表」和「Id 索引」：列表负责顺序与展示，字典负责按 Id 快速查。**新增、删除必须同时更新两处**，否则会出现「列表里有但索引查不到」或反过来；把这对操作封装成方法，别让调用方自己维护。只有查找频繁、数据量大时才值得建索引，小列表直接 `Find` 更简单。

```csharp
public class TaskIndex
{
    private readonly List<TaskItem> _items = new();
    private readonly Dictionary<int, TaskItem> _byId = new();

    public bool TryAdd(TaskItem item)
    {
        if (item.Id <= 0 || _byId.ContainsKey(item.Id)) return false;
        _items.Add(item);
        _byId[item.Id] = item;              // 两处同时写
        return true;
    }

    public bool TryRemove(int id)
    {
        if (!_byId.Remove(id, out TaskItem? item)) return false;
        _items.Remove(item!);                // 两处同时删
        return true;
    }

    public TaskItem? GetById(int id) => _byId.TryGetValue(id, out var x) ? x : null;
    public IReadOnlyList<TaskItem> All => _items.AsReadOnly();
}
```

## 8. 键的相等性：`StringComparer` 与自定义比较器

键用 `int` / `string` 最稳妥。字符串键默认**区分大小写**，需要忽略大小写就传 `StringComparer.OrdinalIgnoreCase`；用自己写的类当键时，默认按引用比较，查不到「内容相同但对象不同」的键，此时实现 `IEqualityComparer<T>` 传入构造函数。键对象放进字典后不要修改参与相等性判断的字段，否则哈希桶对不上就再也查不到。

```csharp
var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
byName["ABC"] = 1;
Console.WriteLine(byName.ContainsKey("abc"));    // True

public sealed class TaskItemComparer : IEqualityComparer<TaskItem>
{
    public bool Equals(TaskItem? a, TaskItem? b) => a?.Id == b?.Id;
    public int GetHashCode(TaskItem obj) => obj.Id.GetHashCode();
}

var byItem = new Dictionary<TaskItem, string>(new TaskItemComparer());
byItem[new TaskItem { Id = 1 }] = "备注";
Console.WriteLine(byItem.ContainsKey(new TaskItem { Id = 1 }));  // True，按 Id 比较
```

## 9. 容量、性能与并发场景判断

`ContainsKey` / `TryGetValue` 平均 O(1)，`List.Contains` / `Find` 是 O(n)，这是建索引的主要理由；批量灌数据前可用 `EnsureCapacity(n)` 预分配减少扩容，`TrimExcess()` 在数据量稳定后回收多余容量。多线程读写要用 `ConcurrentDictionary` 的 `TryAdd` / `GetOrAdd`，普通 `Dictionary` 不是线程安全的。

```csharp
var map = new Dictionary<int, string>(capacity: 3);
map.EnsureCapacity(1000);                   // 预分配，避免多次扩容
map.TrimExcess();                            // 数据量稳定后回收

// 并发场景（示意）：GetOrAdd 保证只加一次
// var concurrent = new ConcurrentDictionary<int, string>();
// string v = concurrent.GetOrAdd(1, _ => "A");
```

## 10. 综合：客户索引 + 查找 + 统计的完整分支

把「建索引 → 按 Id 查 → 找不到兜底 → 分组统计 → 重复键/空值处理」串成一次业务操作，每个失败点都有明确结果，而不是让异常冒到调用方。

```csharp
var customers = new List<Customer> { new Customer(1, "John"), new Customer(2, "Jane") };
var index = customers.ToDictionary(x => x.Id);     // 重复 Id 直接暴露为异常（数据应保证唯一）

static string FindName(Dictionary<int, Customer> index, int id) =>
    index.TryGetValue(id, out Customer? c) ? c?.Name ?? "名字为空" : "客户不存在";

var orders = new List<Order>
{
    new Order(1, customers[0], 100.50m),
    new Order(2, customers[0], 200.75m),
    new Order(3, customers[1], 50m),
};

// 按客户累计金额，并兼容「订单里出现索引外客户」
var totals = new Dictionary<int, decimal>();
foreach (var o in orders)
{
    if (o.Customer is null || !index.ContainsKey(o.Customer.Id)) continue;  // 无效关联跳过
    int customerId = o.Customer.Id;
    decimal old = totals.TryGetValue(customerId, out decimal v) ? v : 0m;
    totals[customerId] = old + o.Amount;
}

foreach (var pair in totals.OrderBy(p => p.Key))
    Console.WriteLine($"{FindName(index, pair.Key)}：{pair.Value}");
Console.WriteLine(totals.Count == 0 ? 0m : totals.Values.Sum());
```

## 11. 实际使用中的判断清单

`Add` / `ToDictionary` 的重复键抛 `ArgumentException`，导入外部数据前先 `GroupBy` 或 `TryAdd` 去重；索引器取不存在的键抛 `KeyNotFoundException`，一律优先 `TryGetValue` / `GetValueOrDefault`；值类型是引用时可能为 `null`，取值后仍要 `?.` / `??`；字典无序，展示与分页前必须 `OrderBy`；不要在 `foreach` 里改字典结构，先收集键再删；`Dictionary` 是引用类型，传给方法后方法内改动会影响外部，需要隔离就 `new Dictionary<K,V>(other)` 浅拷贝。

```csharp
var map = new Dictionary<int, Customer?> { [1] = null };

// 键存在但值为 null：TryGetValue 返回 true，值仍需判空
if (map.TryGetValue(1, out Customer? c))
    Console.WriteLine(c?.Name ?? "客户为空");

Console.WriteLine(map.GetValueOrDefault(99)?.Name ?? "键不存在或值为空");

var keys = map.Keys.ToList();                 // 遍历中改结构：先固化键
foreach (int key in keys) map.Remove(key);
```

## 12. 返回契约、空字典与复合键

和列表一样，公共方法返回 `IReadOnlyDictionary<K,V>` 而不是 `Dictionary<K,V>`，无数据返回空字典而不是 `null`。字符串键忽略大小写时，`ToDictionary` 也有带比较器的重载；需要「客户 Id + 任务 Id」这类复合键时用 `ValueTuple`，比拼字符串可靠且无哈希冲突隐患。

```csharp
static IReadOnlyDictionary<int, TaskItem> BuildIndex(IEnumerable<TaskItem> source) =>
    source.ToDictionary(x => x.Id);

static IReadOnlyDictionary<int, TaskItem> EmptyIndex() => new Dictionary<int, TaskItem>();

// 复合键用 ValueTuple
var byPair = new Dictionary<(int CustomerId, int TaskId), decimal>();
byPair[(1, 2)] = 100.50m;
Console.WriteLine(byPair.TryGetValue((1, 2), out decimal amount) ? amount : 0m);

// 字符串键忽略大小写（ToDictionary 带 comparer 重载）
var byCode = new[] { "ABC" }.ToDictionary(x => x, StringComparer.OrdinalIgnoreCase);
Console.WriteLine(byCode.ContainsKey("abc"));        // True
```

## 13. 策略表：用字典替代 switch 分发

公司里处理「按类型走不同逻辑」时，`switch` 分支一多就难维护，常见做法是把处理函数存进字典，用 `TryGetValue` 分发，未知类型走默认分支而不是抛异常。这是字典除「索引」之外的第二大用途。

```csharp
var handlers = new Dictionary<string, Func<decimal, decimal>>
{
    ["normal"]   = x => x,
    ["discount"] = x => x * 0.9m,
    ["fee"]      = x => x + 5m,
};

static decimal Apply(IReadOnlyDictionary<string, Func<decimal, decimal>> map,
                     string type, decimal amount) =>
    map.TryGetValue(type, out var handler) ? handler(amount) : amount;  // 未知类型走默认

Console.WriteLine(Apply(handlers, "discount", 100m));  // 90
Console.WriteLine(Apply(handlers, "unknown", 100m));   // 100，不抛异常
```

## 14. 缓存与并发：`GetOrAdd` 与只读冻结字典

多线程共享缓存不能用普通 `Dictionary`：`GetOrAdd` 保证同一个键只计算一次，工厂只在缺失时执行。配置表、字典表这类「构建一次、只读高频查」的场景可以用 `FrozenDictionary`（.NET 8+，`net10.0` 可用），读取性能更好，但构建后不可修改。

```csharp
using System.Collections.Concurrent;
using System.Collections.Frozen;

var cache = new ConcurrentDictionary<int, string>();
string a = cache.GetOrAdd(1, id => $"客户{id}");   // 工厂只在缺失时执行
string b = cache.GetOrAdd(1, _ => "别的");         // 已有键，返回原值
Console.WriteLine(a == b);                        // True，都是 "客户1"

var config = new Dictionary<string, string> { ["PageSize"] = "20" }
    .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
Console.WriteLine(config.TryGetValue("pagesize", out string? v) ? v : "默认");  // 20
```

## 15. 与数据库查询的边界（企业最常见的性能坑）

内存集合与 EF Core 查询的写法看起来一样，但执行位置完全不同：`IEnumerable<T>` 在内存里跑，`IQueryable<T>` 翻译成 SQL 在库里跑。循环里按 Id 逐条查库（N+1）或先 `ToList()` 再过滤（全表加载）都是典型事故。正确做法是**先把需要的数据一次性取回、建索引，再在内存里关联**。

```csharp
IEnumerable<TaskItem> inMemory = new List<TaskItem> { new TaskItem { Id = 1 } };
var a = inMemory.Where(x => x.Id > 0).ToList();       // 内存里过滤，数据已备齐

// EF Core 场景（Day 14+）：
// var b = db.Tasks.Where(x => x.Id > 0).ToList();     // 正确：库里过滤
// var c = db.Tasks.ToList().Where(x => x.Id > 0);     // 错误：全表拉回内存

// 关联同理：一次取回 + 建索引，别在循环里逐条查
var customers = new List<Customer> { new Customer(1, "John"), new Customer(2, "Jane") };
Dictionary<int, Customer> index = customers.ToDictionary(x => x.Id);
var allowedIds = new HashSet<int> { 1, 2 };
var allowedTasks = inMemory.Where(x => allowedIds.Contains(x.Id))
                           .ToDictionary(x => x.Id);

foreach (int id in allowedIds)
    Console.WriteLine(index.TryGetValue(id, out Customer? c) ? c.Name : "客户不存在");
```

## 16. 哈希表结构与一次查找到底做了什么

`Dictionary<TKey,TValue>` 的内部不是「一堆键值对」，而是**两个数组**：`int[] buckets`（桶，长度是素数）与 `Entry[] entries`（连续存放 `hashCode` / `next` / `key` / `value`）。`Entry.next` 把哈希到同一个桶的条目串成一条链（冲突链），删除产生的空槽用 `freeList` 串起来复用，避免数组里出现空洞。

一次 `TryGetValue(key, out value)` 的过程：
1. 用比较器算 `key.GetHashCode()`，取非负后 `hashCode % buckets.Length` 得到**桶下标**；
2. 沿 `buckets[i]` 指向的 `entries` 冲突链逐个走 `next`；
3. 先比 `hashCode` 快速跳过，再用比较器的 `Equals` **二次确认**（哈希相同不代表键相同）；
4. 命中返回 `true` + 值，链走完返回 `false`，`value = default`。

所以平均是 O(1)（哈希均匀时链极短），最坏是 O(n)（所有键哈希冲突，退化成链表扫描）。这也解释了为什么「键的哈希质量」比「字典容量」更影响性能，以及为什么 `ContainsKey` + 索引器是**两次完整查找**而 `TryGetValue` 只有一次。

```csharp
// 同样的查找语义，走一次还是两次哈希 + 链遍历，差别在原理层
var map = new Dictionary<int, string> { [1] = "A" };

// 反例：ContainsKey 一次查找，map[1] 又一次查找
if (map.ContainsKey(1)) Console.WriteLine(map[1]);

// 正解：一次查找同时拿成败与值
if (map.TryGetValue(1, out string? v)) Console.WriteLine(v);

// 自定义键的哈希质量差 → 全部挤在一个桶，退化成 O(n)（类定义放在片段末尾）
public sealed class BadKey
{
    public int Id { get; init; }
    public override int GetHashCode() => 1;                 // 所有键同哈希
    public override bool Equals(object? obj) => obj is BadKey k && k.Id == Id;
}
```

## 17. 扩容、重哈希与「为什么枚举顺序不确定」

插入时若 `entries` 用满，字典会**扩容到下一个更大的素数容量并整体重哈希**：重新分配 `buckets` 与 `entries`、把每个键按新容量重新算桶下标、重建冲突链。这是一次 O(n) 的暂停，批量灌数据前用 `EnsureCapacity(n)` 或构造函数容量可完全避开；`TrimExcess()` 则是反向收缩（又一次重哈希），只在数据量稳定后调用。

删除不会移动其他元素，只是把槽位挂进 `freeList` 复用；**新插入的条目可能占用被删条目留下的槽位**。因此 `foreach (var kv in map)` 的顺序是 `entries` 数组的物理槽序，受插入/删除/扩容历史影响，**不是插入顺序、也不是键的排序结果，且不做任何保证**。展示、分页、生成报表前必须显式 `OrderBy`（第 5 节已讲），不要把枚举顺序当契约——这也是「字典无序」的物理原因。

```csharp
var map = new Dictionary<int, string>();
map.EnsureCapacity(10_000);          // 一次预分配，避免灌数据时反复扩容重哈希

map[1] = "A"; map[2] = "B"; map[3] = "C";
map.Remove(2);
map[4] = "D";                        // 可能复用 2 留下的槽位

foreach (var kv in map)
    Console.WriteLine($"{kv.Key}:{kv.Value}");   // 顺序不保证，别依赖

foreach (var kv in map.OrderBy(x => x.Key))      // 展示前显式排序
    Console.WriteLine($"{kv.Key}:{kv.Value}");

Console.WriteLine(map.Count);
```

## 18. `GetHashCode` / `Equals` 契约与键不可变

哈希表的正确性依赖一条硬契约：**`Equals` 判定相等的两个对象必须返回相同的 `GetHashCode`**；反过来哈希相同不要求相等（所以第 16 节还要二次确认）。自定义比较器 `IEqualityComparer<T>` 必须同时实现 `Equals` 与 `GetHashCode`，且两者用**同一组字段**；只改 `Equals` 会造出「内容相同却查不到」的键（第 8 节已讲现象，这里是根因）。

**键放进字典后，参与哈希/相等判断的字段不能变**：插入时按旧哈希放进某个桶，改字段后新哈希指向另一个桶，`TryGetValue` 永远找不到，但条目还在 `entries` 里占着 `Count`——典型的「幽灵键」。要改就先 `Remove` 再重新 `Add`。字符串键在 .NET 里默认使用**随机化哈希**（进程级种子），防止攻击者构造大量同哈希字符串把字典退化成 O(n)（哈希碰撞 DoS），所以字符串哈希值不跨进程稳定、也不要持久化。`ValueTuple` 复合键（第 12 节）由运行时把各字段哈希组合，比手工拼字符串可靠且无分隔符歧义。

```csharp
public sealed class CustomerKey : IEquatable<CustomerKey>
{
    public int CustomerId { get; init; }
    public int TaskId { get; init; }

    public bool Equals(CustomerKey? other) =>
        other is not null && CustomerId == other.CustomerId && TaskId == other.TaskId;
    public override bool Equals(object? obj) => Equals(obj as CustomerKey);
    public override int GetHashCode() => HashCode.Combine(CustomerId, TaskId);  // 同一组字段
}

var byKey = new Dictionary<CustomerKey, decimal>();
byKey[new CustomerKey { CustomerId = 1, TaskId = 2 }] = 100.50m;
Console.WriteLine(byKey.TryGetValue(new CustomerKey { CustomerId = 1, TaskId = 2 },
    out decimal amount) ? amount : 0m);     // 100.50

// 键可变 = 幽灵键（反例，别这么写）
var mutable = new Dictionary<string, int>();
string key = "A";
mutable[key] = 1;
key = "B";                                  // string 本身不可变，变量换指向不影响已存的键
Console.WriteLine(mutable.TryGetValue("A", out int x) ? x : -1);   // 1，键仍是 "A"
```

## 19. 三种字典的选型：普通 / 并发 / 冻结

| 类型 | 适用 | 关键差异 |
|---|---|---|
| `Dictionary<K,V>` | 单线程、请求内局部索引 | 最快、最省内存，**非线程安全**，并发写会破坏内部结构 |
| `ConcurrentDictionary<K,V>` | 多线程共享缓存 | 细粒度锁/原子操作，`TryAdd`/`TryUpdate`/`GetOrAdd` 线程安全；枚举是快照式弱一致，不抛版本异常 |
| `FrozenDictionary<K,V>` | 构建一次、只读高频查 | 构建期花成本重排数据优化读取，构建后不可改，读性能最好 |

`GetOrAdd` 有个容易踩的点：**工厂可能被调用多次**（多个线程同时发现键缺失，各算一次），最终只有一个值被接纳，其余结果丢弃——工厂里别做写库、发消息、累加计数这类副作用。`ConcurrentDictionary` 的 `AddOrUpdate` 更新工厂同理可能重试。请求内的临时索引用普通 `Dictionary` 即可（每次请求新建、无共享），全局缓存才需要并发字典（第 14 节）。另外 `Dictionary` 的 `_version` 与 `List<T>` 类似：foreach 期间改结构会抛 `InvalidOperationException`，并发字典不会。

```csharp
using System.Collections.Concurrent;
using System.Collections.Frozen;

// 请求内索引：普通字典，无共享、最快
var local = new Dictionary<int, decimal> { [1] = 10m };

// 全局缓存：并发字典，工厂只做纯计算
var cache = new ConcurrentDictionary<int, string>();
string name = cache.GetOrAdd(1, id => $"客户{id}");

// 只读配置表：冻结字典
var config = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{ ["PageSize"] = "20" }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

Console.WriteLine($"{local.Count}/{name}/{config.Count}");
```

## 20. 真实用法：批量导入的重复键策略与失败收集

`ToDictionary` 遇重复键抛 `ArgumentException`（适合「重复即数据错误、必须暴露」），但**外部导入数据几乎总有重复**，正确做法是先决定策略：保留第一条（`GroupBy` + `First`）、保留最后一条（循环 `TryAdd` 后索引器覆盖）、或把冲突**收集成可读结果**交给调用方，而不是让整批因一条数据崩掉。`TryAdd` 的原子性（返回 false 不改原值）正好用来做「重复检测 + 保留原值」；要覆盖则显式用索引器，意图清楚。

分组统计时字典是累加器的天然容器：`TryGetValue` 拿旧值 → 加新值 → 写回，比 `GroupBy` 更适合流式处理（不必先把整个列表装进内存）。金额累加一律 `decimal`（字面量带 `m`），失败给明确结果（`false` / 空集合 / 错误列表），不把异常当流程控制。

```csharp
public record ImportResult(int Added, IReadOnlyList<string> Conflicts);

static ImportResult ImportRows(IReadOnlyList<(int Id, string Title, decimal Amount)> rows,
                               Dictionary<int, decimal> target)
{
    int added = 0;
    var conflicts = new List<string>();

    foreach (var row in rows)
    {
        if (row.Id <= 0) { conflicts.Add($"Id {row.Id} 无效"); continue; }

        if (!target.TryAdd(row.Id, row.Amount))     // 原子：重复不覆盖原值
        { conflicts.Add($"Id {row.Id} 重复，保留原值 {target[row.Id]}"); continue; }

        added++;
    }
    return new ImportResult(added, conflicts);
}

var target = new Dictionary<int, decimal>();
var result = ImportRows(
    new[] { (1, "A", 100.50m), (2, "B", 200m), (1, "C", 300m), (0, "D", 10m) }, target);
Console.WriteLine($"新增 {result.Added}，冲突 {result.Conflicts.Count}");
foreach (string c in result.Conflicts) Console.WriteLine(c);

// 字典当累加器：流式统计，不装整个列表
var totals = new Dictionary<string, decimal>();
foreach (var row in new[] { ("A", 10m), ("B", 20m), ("A", 5m) })
{
    decimal old = totals.TryGetValue(row.Item1, out decimal v) ? v : 0m;
    totals[row.Item1] = old + row.Item2;
}
Console.WriteLine(totals["A"]);      // 15
```

## 21. 综合：一次索引构建 + 查找 + 统计 + 失败收集

把哈希原理、容量预分配、比较器、一次查找、无序性、并发边界、失败收集串成公司里完整的一段：从外部列表建索引（重复键给明确结果而非异常）、按 Id 查并逐层兜底、按字符串键忽略大小写查、分组累加金额、展示前显式排序、对外返回只读契约。每个失败点都有可读结果，金额 `decimal` 带 `m`，可空写 `T?`。

```csharp
static IReadOnlyDictionary<int, decimal> BuildIndex(
    IReadOnlyList<(int Id, decimal Amount)> rows, List<string> errors)
{
    var index = new Dictionary<int, decimal>(capacity: rows.Count);   // 预分配，避免重哈希
    foreach (var row in rows)
        if (!index.TryAdd(row.Id, row.Amount))                        // 一次哈希查找
            errors.Add($"Id {row.Id} 重复，保留 {index[row.Id]}");
    return index;
}

var errors = new List<string>();
IReadOnlyDictionary<int, decimal> index = BuildIndex(
    new[] { (1, 100.50m), (2, 200m), (1, 300m) }, errors);
foreach (string e in errors) Console.WriteLine(e);

static string Describe(IReadOnlyDictionary<int, decimal> index, int id) =>
    index.TryGetValue(id, out decimal amount) ? $"{id}: {amount}" : $"Id {id} 不存在";

Console.WriteLine(Describe(index, 1));       // 1: 100.50
Console.WriteLine(Describe(index, 99));      // Id 99 不存在

// 忽略大小写的字符串键 + 展示前排序
var byCode = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
{ ["ABC"] = 10m, ["abd"] = 20m };
foreach (var kv in byCode.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
    Console.WriteLine($"{kv.Key}:{kv.Value}");

// 分组累加：字典当累加器
var byGroup = new Dictionary<string, decimal>();
foreach (var (group, amount) in new[] { ("A", 10m), ("B", 20m), ("A", 5m) })
{
    decimal old = byGroup.TryGetValue(group, out decimal v) ? v : 0m;
    byGroup[group] = old + amount;
}
Console.WriteLine(byGroup["A"]);             // 15
```
