# Day 4 知识点：集合、List、Dictionary、泛型

## 1. 泛型 `<T>`：运行时真实类型与装箱的消失

`<T>` 是类型参数占位符，`List<T>` 叫泛型类型（开放类型），`List<TaskItem>` 叫已构造泛型类型（封闭类型）。C# 泛型是**运行时具体化**（reified）：CLR 为 `List<int>` 与 `List<string>` 生成不同的方法表，`typeof(List<int>) != typeof(List<string>)`，反射能拿到 `T`，`is List<int>` 判断有意义。TS 泛型编译后类型被擦除，运行时只剩 `Array`，所以不能 `instanceof List<number>`，也不能靠人自觉之外的方式 enforcement 元素类型。

泛型对值类型还有一层性能含义：非泛型 `ArrayList` 内部是 `object[]`，放 `int` 要**装箱**（在堆上分配一个对象、复制值）、取出来要拆箱并做类型检查；`List<int>` 内部是真的 `int[]`，无装箱、无类型检查、内存连续、缓存友好。引用类型参数则共享同一份代码（CLR 用 `__Canon` 规范化代码，只按引用分发），这是「泛型具体化」在引用类型上的优化折衷：既保住类型安全，又不让每种引用类型都复制一份机器码。对标 TS 的 `Array<any>`，泛型把「元素类型」变成了编译期契约而不是注释。

```csharp
List<int> ids = [1, 2, 3];                    // 集合表达式，编译后仍是 List<int>
var tasks = new List<TaskItem>();             // 只能放 TaskItem
var map = new Dictionary<int, Customer>();

Console.WriteLine(typeof(List<int>) == typeof(List<string>));   // False：reified
Console.WriteLine(typeof(List<int>).GetGenericArguments()[0]); // System.Int32

static void PrintAll<T>(IEnumerable<T> items) // 泛型方法，T 由实参推断
{
    foreach (var item in items) Console.WriteLine(item);
}
PrintAll(ids);
```

## 2. `List<T>` 的内部结构：`Count` 与 `Capacity` 不是一回事

`List<T>` 内部就三样东西：`T[] _items`、`int _size`（元素数）、`int _version`（结构版本）。`Count` 返回 `_size`，`Capacity` 返回 `_items.Length`。用 `new List<T>()` 时 `_items` 是**空数组单例**，第一次 `Add` 才分配容量 4；此后满了就扩容到 2 倍并 `Array.Copy` 到新数组，旧数组变成垃圾。所以 `Count <= Capacity` 恒成立，且 `Capacity` 常常大于 `Count` —— 它代表「已经付过内存、还没用上的槽位」。

对标 JS `Array`，两者都是可变长度，但 JS 引擎的稀疏数组/元素种类（elements kind）优化是黑盒，C# 侧 `Capacity` 是可读可写的显式旋钮：已知要装 N 条数据时 `new List<T>(N)` 一次分配到位，避免多次扩容复制；批量塞完再 `TrimExcess()` 把多余容量还回去（但会再复制一次，只在数据不再增长时用）。索引器 `list[i]` 是 O(1) 随机访问，`Contains` / `Remove` 是 O(n) 线性扫描，`RemoveAt(i)` 需要把后面元素整体前移一位，也是 O(n) —— 这些代价都由「连续数组」这一个结构决定。

```csharp
var list = new List<decimal>();
Console.WriteLine($"初始 Count={list.Count} Capacity={list.Capacity}");   // 0 / 0

for (int i = 0; i < 5; i++) list.Add(i * 1.5m);
Console.WriteLine($"加 5 个后 Count={list.Count} Capacity={list.Capacity}"); // 5 / 8

var pre = new List<TaskItem>(1000);      // 已知规模：一次分配，避免扩容
Console.WriteLine(pre.Capacity);          // 1000，Count 仍是 0

list.RemoveAt(0);                        // O(n)：后面元素整体前移
Console.WriteLine(list.Contains(6.0m)); // O(n) 线性扫描
list.TrimExcess();                       // 只在不再增长时调用
Console.WriteLine(list.Capacity);
```

## 3. 动态数组扩容原理：均摊 O(1) 与复制代价

`Add` 看起来是 O(1)，扩容那一次却是 O(n)，为什么还能说「均摊 O(1)」？因为容量按**几何级数**（2 倍）增长：容量序列 4、8、16、32… 到第 n 个元素时，历史上所有复制总量是 `4+8+...+n/2 < n`，平摊到 n 次 `Add` 上每次不到 2 次复制。若改成每次 +1 的线性扩容，总复制量是 `1+2+...+n = O(n²)`，这是 `List<T>` 选择 2 倍而不是固定增量的根本原因。

代价还有 GC 侧：每次扩容分配的**新数组**是连续内存，超过 85,000 字节会进大对象堆（LOH），LOH 不压缩、只在 Gen2 GC 时回收，频繁扩容大列表会产生 LOH 碎片。所以大批量场景的正确姿势是：预估容量 → 一次分配 → 填充；或者用 `CollectionsMarshal.AsSpan(list)` 拿到底层数组的 `Span<T>` 做无边界检查的批量写（写前要用 `EnsureCapacity`）。`_version` 字段在每次结构修改时自增，是下一节枚举器版本校验的基础，也解释了为什么「边遍历边删」不是偶发 bug 而是**设计上的强制检查**。

```csharp
// 观察扩容节奏：每次 Capacity 变化就是一次 Array.Copy
var nums = new List<int>();
int last = nums.Capacity;
for (int i = 0; i < 40; i++)
{
    nums.Add(i);
    if (nums.Capacity != last)
    {
        Console.WriteLine($"第 {i + 1} 次 Add 后扩容：{last} -> {nums.Capacity}");
        last = nums.Capacity;
    }
}

// 反例：不预估容量的批量加载（触发约 log2(N) 次整体复制）
var bad = new List<OrderLine>();
for (int i = 0; i < 10000; i++) bad.Add(new OrderLine { Amount = 1.00m });

// 正确：已知行数一次到位
var good = new List<OrderLine>(10000);
for (int i = 0; i < 10000; i++) good.Add(new OrderLine { Amount = 1.00m });
Console.WriteLine($"{good.Count} / {good.Capacity}");
```

## 4. `Dictionary<TKey, TValue>`：哈希桶、entries 与冲突解决

字典不是「键值对数组」，而是 **buckets + entries** 两个数组：`entries` 顺序存放 `Entry { int hashCode; int next; TKey key; TValue value; }`，`buckets[i]` 存「哈希到桶 i 的 entry 链头下标（-1 表示空）」。插入时算 `hashCode = comparer.GetHashCode(key)`，取模定位桶，把新 entry 挂到链头并更新 `buckets`，`next` 指向原链头 —— 冲突用**链地址法**在同桶内串成单链表，不是开放寻址的线性探测。查找同路：定位桶 → 沿 `next` 链逐个比 `hashCode` 再比 `comparer.Equals`。

删除不真的压缩数组，而是把 entry 标进 `freeList`（空闲链表），`freeCount` 记数，下次插入优先复用空位；`Count` 是 `entries` 已用槽位数减 `freeCount`，而 `Capacity`（内部）是可容纳的 entry 总数。这套结构让插入/查找在哈希均匀时是 **O(1) 平均**，但最坏情况（所有键哈希冲突、或攻击者构造同哈希键）退化成 O(n) 链扫描；.NET 对 `string` 用随机化哈希种子缓解哈希洪水攻击，这也是「不要自己写个幼稚的 `GetHashCode`」的安全理由。对标 JS `Map`，规范只要求「亚线性平均」不规定实现，V8 用有序哈希表，遍历顺序稳定；**C# Dictionary 不保证遍历顺序**，不要依赖它输出报表。

```csharp
var prices = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
prices["SO-0001"] = 268.50m;                       // 索引器赋值：不存在则新增
prices["SO-0001"] = 299.00m;                       // 已存在则覆盖，不抛异常
prices.Add("SO-0002", 399.00m);                     // Add：重复键抛 ArgumentException

// 一次查找拿到值，不抛 KeyNotFoundException
if (prices.TryGetValue("SO-0003", out decimal v))
    Console.WriteLine(v);
else
    Console.WriteLine("订单不存在，按 0.00 处理");   // 明确失败结果：0.00

// 反例：两次查找 + 异常
// if (prices.ContainsKey("SO-0003")) Console.WriteLine(prices["SO-0003"]);
// Console.WriteLine(prices["SO-0004"]);   // KeyNotFoundException
```

## 5. 重哈希原理：容量、质数桶与负载因子

字典扩容不叫「加倍」而叫**重哈希**（resize/Rehash）：当 `freeList` 用尽、entries 满时，把容量扩到「大于 2 倍当前容量的最小质数」（用质数做桶数能让取模后分布更均匀），然后**重建整个 buckets 数组**并逐条按新桶数重挂 entries 链（entries 数组本身扩展并复制，但顺序保留）。这是一次 O(n) 的停顿，且发生在某次看似平常的 `Add` 上，所以高并发或大字典初始化时应当 `new Dictionary<TK,TV>(expectedCount)` 预判容量。

负载因子在这里不是显式阈值（不像 Java `HashMap` 的 0.75），.NET 的判据是「entries 槽位是否用尽」，因为桶数被选为 ≥ entries 容量的质数，链长平均很短。理解重哈希能推出两条实战判断：① 键的 `GetHashCode` 必须**便宜且稳定**（对象放进字典后，参与哈希的字段不能改，否则再也找不到它）；② 字典适合「按键点查」，不适合「范围查询 / 排序 / 按顺序输出」—— 那些场景该用 `SortedDictionary`（红黑树 O(log n)）或排序后的 `List`。对标 TS 的 `Record`/`Map`，JS 隐藏了扩容与哈希细节，也没有自定义 `IEqualityComparer` 的口子。

```csharp
// 预判容量：避免多次 O(n) 重哈希
var byNo = new Dictionary<string, OrderLine>(10000, StringComparer.Ordinal);
for (int i = 0; i < 10000; i++)
    byNo[$"SO-{i:D5}"] = new OrderLine { Amount = 1.00m };
Console.WriteLine(byNo.Count);

// 键参与哈希的字段不可变，否则条目「丢」在旧桶里
var mutable = new Dictionary<Customer, decimal>();
var c = new Customer { Id = 1, Name = "张三" };
mutable[c] = 268.50m;
Console.WriteLine(mutable.TryGetValue(c, out decimal before));  // True
c.Name = "改名";                          // 若 Name 参与 GetHashCode，此处将变 False
Console.WriteLine(mutable.TryGetValue(c, out decimal after));

// 需要有序输出：先按键排序，不要依赖字典遍历顺序
var keys = new List<string>(byNo.Keys);
keys.Sort(StringComparer.Ordinal);
Console.WriteLine($"{keys[0]} ... {keys[^1]}");
```

## 6. `TryGetValue` / 索引器 / `ContainsKey` 的分工与 `out` 成本

三个 API 对应三种意图，选错的代价不同：`TryGetValue` 是**一次哈希查找**同时给出「有没有」和「值」，失败把 `out` 置 `default(TValue)` 并返回 `false`；索引器读取是**一次查找**但失败抛 `KeyNotFoundException`；`ContainsKey` + 索引器是**两次查找**，且两次之间若有并发修改还会出现「刚查到就被删」的窗口。所以点查一律 `TryGetValue`，只有「键必然存在，不存在即为程序 bug」时才用索引器让异常暴露问题。

成本要讲透：`out` 参数不产生额外堆分配，`TValue` 是值类型时直接写栈，是引用类型时写一个引用；异常路径的代价则高得多 —— 抛出 `KeyNotFoundException` 会导致 CLR 收集堆栈、展开栈帧，通常比一次哈希查找贵几个数量级，所以**不要把异常当流程控制**。这与 `int.TryParse`（Day 1）同属 `TryXxx` 模式：把「预期内的失败」编码成布尔返回值而不是异常，业务上再给明确结果。对标 TS 的 `map.get()` 返回 `undefined`，TS 用「值本身」表达缺失，C# 把两者分开，好处是 `TValue` 可以是值类型、也能区分「键存在但值为默认值」。

```csharp
var stock = new Dictionary<string, int> { ["A"] = 10, ["B"] = 0 };

// 正确：一次查找，成功/失败都明确
if (stock.TryGetValue(requested, out int qty) && qty > 0)
    Console.WriteLine($"可发货 {qty}");
else
    Console.WriteLine("缺货或无此商品，返回 0");       // 明确失败结果

// 反例 1：两次哈希查找 + 竞态窗口
// if (stock.ContainsKey(requested)) Console.WriteLine(stock[requested]);

// 反例 2：异常当流程控制（昂贵且打断控制流）
// try { Console.WriteLine(stock[requested]); } catch (KeyNotFoundException) { ... }

// 「键必然存在」才用索引器，让 bug 立刻暴露
int guaranteed = stock["A"];
Console.WriteLine(guaranteed);
```

## 7. 相等比较器与 `GetHashCode` / `Equals` 契约

字典默认的 `EqualityComparer<T>.Default` 对 `string` 是**序号（ordinal）区分大小写**比较，对数值按值比较，对自定义类默认按**引用相等**（`object.Equals`），除非你重写 `Equals`/`GetHashCode` 或传入 `IEqualityComparer<T>`（接口本身 Day 5 展开，这里只作为字典的构造参数使用）。契约只有两条却必须同时满足：**相等的对象必须有相同的哈希码**；**哈希码相同不要求对象相等**（冲突由链地址法处理）。反过来，只重写 `Equals` 不重写 `GetHashCode` 会让两个「相等」的对象落到不同桶，字典里出现逻辑重复键 —— 编译器会给出 CS0659 警告。

比较器的选型也是业务决策：`StringComparer.OrdinalIgnoreCase` 适合订单号、状态码这类机器字符串；`CurrentCulture` 适合展示给用户的名称排序，但受区域设置影响，跨机器结果可能不同，绝不能拿它做持久化数据的键。`GetHashCode` 应当只读取**不可变字段**（见第 5 节），且进程内随机化的字符串哈希意味着**不要把哈希码存进数据库或跨进程比较**。对标 TS 的 `Map` 用 `SameValueZero`（`NaN` 等于自身、`+0` 等于 `-0`），没有自定义比较器，对象键一律按引用 —— 后端常用「按 Id 聚合」的写法在 TS 里要自己包一层 Map，C# 直接换比较器即可。

```csharp
// 违反契约：只重写 Equals
class BadKey
{
    public int Id;
    public override bool Equals(object? obj) => obj is BadKey k && k.Id == Id;
    // 忘了 GetHashCode：相等的两个 BadKey 可能落在不同桶 → 逻辑重复键
}

// 正确：成对重写，且只用不可变字段
sealed class GoodKey : IEquatable<GoodKey>
{
    public GoodKey(int id) => Id = id;
    public int Id { get; }
    public bool Equals(GoodKey? other) => other is not null && other.Id == Id;
    public override bool Equals(object? obj) => Equals(obj as GoodKey);
    public override int GetHashCode() => Id;      // 与 Equals 一致、稳定、便宜
}

var byKey = new Dictionary<GoodKey, decimal>();
byKey[new GoodKey(1)] = 268.50m;
Console.WriteLine(byKey.TryGetValue(new GoodKey(1), out decimal val));  // True

var ignoreCase = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
ignoreCase["SO-0001"] = 10m;
Console.WriteLine(ignoreCase.TryGetValue("so-0001", out decimal x));    // True
```

## 8. `IEnumerable<T>` 与 foreach 原理：迭代器与版本校验

`foreach` 不认识 `List<T>`，它只要求 `GetEnumerator()` 返回带 `Current` / `MoveNext()` 的对象，编译后是 `try/finally` 包住的 `while (e.MoveNext()) { var x = e.Current; ... }`（若枚举器实现 `IDisposable` 则 finally 里 Dispose）。`List<T>` 的枚举器是 **struct**（避免堆分配），内部记着 `_version` 的快照，每次 `MoveNext` 都比对 `list._version`；`Add` / `Remove` / `Clear` / `Sort` 会自增 `_version`，于是下一轮 `MoveNext` 抛 `InvalidOperationException: Collection was modified`。这不是偶发竞态，而是**设计上强制的失效检查**，防止在数组已搬家的情况下继续按旧下标读。

`Dictionary` 同样有 `_version` 校验，但有个例外：.NET Core 3.0 起**覆盖已存在键的索引器赋值不算结构修改**（不增版本），而 `Add` / `Remove` / `Clear` 算。要边遍历边删，标准写法是「先复制一份再删」或「倒序 `for` + `RemoveAt`」；后者不经过枚举器，但下标变化要自己算对。对标 TS 的 `for...of` 与 `Array.prototype.splice`，JS 允许遍历中修改数组且行为是明确定义的（索引会跟着变），C# 直接禁止 —— 这是「快速失败」与「静默得到奇怪结果」的取舍。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Title = "A", Done = false },
    new TaskItem { Title = "B", Done = true  },
    new TaskItem { Title = "C", Done = true  }
};

// 反例：遍历中删除 → 下一轮 MoveNext 抛 InvalidOperationException
// foreach (var t in tasks) if (t.Done) tasks.Remove(t);

// 写法一：复制一份再删
foreach (var t in new List<TaskItem>(tasks))
    if (t.Done) tasks.Remove(t);

// 写法二：倒序 for + RemoveAt，不经过枚举器
for (int i = tasks.Count - 1; i >= 0; i--)
    if (tasks[i].Done) tasks.RemoveAt(i);

Console.WriteLine(tasks.Count);   // 1

// Dictionary：覆盖已有键不触发版本校验
var d = new Dictionary<string, int> { ["A"] = 1 };
foreach (var kv in d) d["A"] = 2;    // 允许（.NET Core 3.0+）
Console.WriteLine(d["A"]);
```

## 9. 接口层次与参数选型：`IEnumerable<T>` / `ICollection<T>` / `IList<T>`

BCL 的集合接口是分层的：`IEnumerable<T>` 只承诺「可遍历」；`ICollection<T>` 加 `Count` / `Add` / `Remove` / `Contains` / `CopyTo`；`IList<T>` 再加索引器 / `Insert` / `RemoveAt`；`IReadOnlyCollection<T>` / `IReadOnlyList<T>` 是只读视图。`List<T>` 实现全部，`T[]` 实现 `IList<T>`（固定长度，`Add` 抛 `NotSupportedException`），`Dictionary<TK,TV>` 实现 `ICollection<KeyValuePair<TK,TV>>` 而非 `IList`。接口是 Day 5 的主题，这里只作为**参数类型的选型工具**使用。

选型原则是「参数声明取所需的最小能力，返回值给够用的具体性」：只读遍历用 `IEnumerable<T>`，调用方可传数组、`List<T>`、字典的 `Keys`；需要 `Count` 但只读用 `IReadOnlyCollection<T>`；要按索引修改才用 `IList<T>`。声明成 `List<T>` 会把调用方锁死在 `List` 上，也挡住了后续换成更高效结构的可能。还要区分 `IEnumerable<T>` 的**延迟执行**特性（Day 6 展开）：传给方法的可能是一段尚未执行的查询，多次 `foreach` 会重复执行它，方法内若需要多次遍历应先物化成 `List<T>`。对标 TS，接口是纯编译期结构类型、`readonly T[]` 只是类型标注，C# 的接口是运行时真实类型且有 `IReadOnly*` 的名义区分。

```csharp
// 参数是「能被遍历的东西」即可，不要绑死 List<T>
static decimal Sum(IEnumerable<decimal> amounts)
{
    decimal total = 0m;
    foreach (decimal a in amounts) total += a;
    return total;
}

decimal[] arr = [1.00m, 2.00m];
var list = new List<decimal> { 3.00m };
var keys = new List<string> { "A" };
Console.WriteLine(Sum(arr));
Console.WriteLine(Sum(list));

// 需要 Count 且只读：IReadOnlyCollection<T> 更贴切
static string Describe(IReadOnlyCollection<TaskItem> items)
    => items.Count == 0 ? "无任务" : $"共 {items.Count} 项";

// 反例：声明 List<T> 挡住数组与只读视图
// static decimal Sum2(List<decimal> xs) ...   // Sum2(arr) 编译失败

// 多次遍历前先物化，避免重复执行延迟序列
static void Report(IEnumerable<TaskItem> src)
{
    var snapshot = new List<TaskItem>(src);     // 一次物化
    Console.WriteLine($"共 {snapshot.Count}");
    foreach (var t in snapshot) Console.WriteLine(t.Title);
}
Report(tasks);
```

## 10. 集合中的引用语义、浅拷贝与 GC/LOH

`List<T>` 本身是引用类型，`var b = a` 复制的是**列表的引用**；列表里的元素若是引用类型，存的也只是**对象引用**。`new List<Customer>(a)` 是**浅拷贝**：新建了列表容器和新的内部数组，但数组里每个槽位仍指向同一批对象。因此「改容器结构」（Add/Remove）互不影响，而「改元素属性」处处可见；要真正隔离必须逐元素重建（深拷贝），业务上通常靠不可变对象或投影出新 DTO 来避免，而不是到处深拷贝。

GC 侧：`List<T>` 的内部数组是连续引用数组，元素对象各自独立分配，所以「一个大列表」在堆上其实是 1 个数组 + N 个对象，回收时要遍历数组里的每个引用；超过 85,000 字节的内部数组进 **LOH**（大对象堆），LOH 不压缩、只在 Gen2 回收，长生命周期的大列表容易造成碎片。这也解释了第 3 节「预估容量」为什么不只是省一次复制：它还减少 LOH 上的临时大数组。对标 TS，对象一律引用、没有 struct，也没有 LOH 概念，但 V8 也有类似的「大对象空间」与元素种类退化，只是对开发者不可见。

```csharp
var a = new List<Customer> { new Customer { Id = 1, Name = "John" } };
var b = a;                                   // 复制引用：同一列表
b.Add(new Customer { Id = 2, Name = "Jane" });
Console.WriteLine(a.Count);                   // 2

a[0].Name = "改名";
Console.WriteLine(b[0].Name);                 // 改名，同一对象

var copy = new List<Customer>(a);             // 浅拷贝：新容器，共享元素
copy.Add(new Customer { Id = 3, Name = "Mike" });
Console.WriteLine(a.Count);                   // 2，结构互不影响
copy[0].Name = "副本改名";
Console.WriteLine(a[0].Name);                 // 副本改名 —— 元素仍共享

// 真隔离：投影出新的对象（业务上更常用）
var deep = new List<Customer>(a.Count);
foreach (var c in a)
    deep.Add(new Customer { Id = c.Id, Name = c.Name });
deep[0].Name = "独立";
Console.WriteLine(a[0].Name);                 // 副本改名，不受影响
```

## 11. 空集合 vs null：失败结果的明确值

空集合是**合法状态**（「查得到，但一条都没有」），null 是「没有这个集合」，两者语义不同，混用会让每个消费方都写判空分支。把集合字段用 `new()` 或集合初始化器初始化好，就能无条件 `foreach`、读 `Count`、`TryGetValue` 都不必先判空；上游确实可能给 null 时用 `?? new()` 或 `?? []` 兜底，转成空集合再走同一条主流程。

失败结果的明确值要按类型给：合计金额给 `0m`，条数给 `0`，文案给「无数据」，查找给 `false` + `default(T)`，**不要返回 null 也不要抛异常**。`Count == 0` 是判断空集合最直接的形式（对 `List<T>` O(1)；对任意 `IEnumerable<T>` 不要为了判空而枚举两边，Day 6 会讲 `Any()`）。对标 TS，`[]` 与 `null` 的差别同样存在，但 TS 里 `undefined` 还会从 `map.get()` 混进来，C# 靠 `Nullable=enable` 把「可能为 null」写进类型，编译期就能逼你处理。

```csharp
List<TaskItem> orders = new();          // 推荐：空集合，不是 null
decimal total = 0m;
foreach (var o in orders) total += o.Amount;   // 循环体不执行，不报错
Console.WriteLine($"{total} / {orders.Count == 0}");   // 0 / True

static string Render(IEnumerable<TaskItem>? src)
{
    var items = src ?? new List<TaskItem>();  // null 兜底成空集合
    if (items is ICollection<TaskItem> col && col.Count == 0)
        return "无任务";                       // 明确失败文案
    var sb = new System.Text.StringBuilder();
    foreach (var t in items) sb.AppendLine(t.Title);
    return sb.ToString();
}
Console.WriteLine(Render(null));        // 无任务
Console.WriteLine(Render(orders));      // 无任务

// 反例：返回 null 让调用方处处判空
// static List<TaskItem>? Query() => null;
```

## 12. 排序稳定性、比较器与 `List<T>.Sort` 的代价

`List<T>.Sort()` 用**内省排序**（introsort：快排 + 堆排退化保护 + 小段插入排序），平均 O(n log n)、最坏 O(n log n)，是**不稳定排序**：键相同的元素相对顺序不保证保持。业务上「先按创建时间排好，再按状态排」这种两步排序，不稳定排序会把第一步的顺序打乱；需要稳定时要么在比较器里把次要键（如 Id）写进同一条比较规则，要么改用稳定的 `OrderBy`（Day 6 的 LINQ，本讲不提前使用）。

比较器有三种形态：`Comparer<T>.Default`（按 `IComparable<T>`，值类型与 string 可用）、`Comparison<T>` 委托（本讲只作为 `Sort` 的入参形式出现，Lambda 是 Day 6 主题，这里用现成方法组/静态比较方法）、`IComparer<T>` 实现。`Sort` 是**原地**修改 `_items` 并自增 `_version`，会让正在进行的 `foreach` 失效（第 8 节）；还会在比较器不一致（返回自反、反对称、传递性被破坏）时抛 `ArgumentException`。对标 JS `Array.prototype.sort`，ES2019 之后规范保证稳定，V8 用 Timsort，C# 的默认 `Sort` 不稳定 —— 这是把前端排序习惯搬过来最容易踩的差别。

```csharp
var rows = new List<OrderLine>
{
    new OrderLine { Amount = 100.00m, Seq = 1 },
    new OrderLine { Amount = 100.00m, Seq = 2 },
    new OrderLine { Amount = 300.00m, Seq = 3 }
};

// 只在比较器里写主键：同金额两行顺序不保证
rows.Sort(static (x, y) => x.Amount.CompareTo(y.Amount));

// 正确：把次要键写进同一条规则，结果与顺序都可预期
rows.Sort(static (x, y) =>
{
    int byAmount = x.Amount.CompareTo(y.Amount);
    return byAmount != 0 ? byAmount : x.Seq.CompareTo(y.Seq);
});
foreach (var r in rows) Console.WriteLine($"{r.Amount:N2} #{r.Seq}");

// string 比较要显式规则，别依赖当前区域
var names = new List<string> { "张三", "Alice", "李四" };
names.Sort(StringComparer.Ordinal);
Console.WriteLine(string.Join(",", names));

// 反例：比较器不满足传递性 → Sort 可能抛 ArgumentException
// rows.Sort(static (x, y) => Random.Shared.Next(-1, 2));
```

## 13. 综合：内存任务列表的一条真实业务链路

把前 12 节合成公司里会提交的形状：按客户编号建索引（`Dictionary` 预判容量）、批量装载明细（`List` 预估容量）、可选筛选条件、分组统计、按键点查、按金额排序分页、边界与失败分支。每一处选型都能回推到原理：点查用 `TryGetValue`（一次哈希）、批量装载预估容量（避免扩容/重哈希）、只读遍历声明 `IEnumerable<T>`（最小能力）、同金额排序补次要键（不稳定排序）、缺失给 `0m`/`false`/「无数据」而不是 null 或异常。

注意这一段只用到 Day 1–4 的语法：顶层语句、类与属性、`if`/`switch`、`for`/`foreach`、泛型集合；局部静态函数与元组复用 Day 2 的方法语法（元组只是值类型的多值返回形式）；**不使用 Lambda、LINQ、接口自定义实现**（Day 5–6 主题）。失败分支全部有明确结果，且所有会改结构的动作都不在 `foreach` 内进行。

```csharp
// 教学用数据形状（类与属性来自 Day 3）
var lines = new List<OrderLine>(1000);
for (int i = 1; i <= 40; i++)
    lines.Add(new OrderLine
    {
        No = $"SO-{i:D4}",
        CustomerId = i % 3 + 1,
        Amount = 45.60m + i * 12.30m,
        Status = i % 4 == 0 ? "已取消" : "有效"
    });

// 按客户建索引：预判容量 + 一次查找
var byCustomer = new Dictionary<int, List<OrderLine>>(3);
foreach (var line in lines)
{
    if (!byCustomer.TryGetValue(line.CustomerId, out List<OrderLine>? bucket))
    {
        bucket = new List<OrderLine>();
        byCustomer[line.CustomerId] = bucket;   // 结构修改不在枚举 byCustomer 时发生
    }
    bucket.Add(line);
}

// 可选条件 + 统计：只读遍历声明 IEnumerable<T>
static (int Count, decimal Total, decimal Max) Stat(IEnumerable<OrderLine> src,
                                                     string? status, decimal min)
{
    int count = 0; decimal total = 0m, max = 0m;
    foreach (var l in src)
    {
        if (status is not null && l.Status != status) continue;
        if (l.Amount < min) continue;
        count++; total += l.Amount;
        if (l.Amount > max) max = l.Amount;
    }
    return (count, total, max);   // 空集：0 / 0.00 / 0.00，明确结果
}

var stat = Stat(lines, "有效", 100.00m);
Console.WriteLine($"有效单 {stat.Count} 合计 {stat.Total:N2} 最大 {stat.Max:N2}");

// 点查某个客户：TryGetValue 一次哈希，失败给空集合
int target = 2;
var targetLines = byCustomer.TryGetValue(target, out var found)
    ? found
    : new List<OrderLine>();
Console.WriteLine(targetLines.Count == 0 ? "该客户无订单" : $"客户 {target} 共 {targetLines.Count} 单");

// 排序 + 分页：补次要键保证顺序确定，边界给明确结果
var page = new List<OrderLine>(lines);        // 复制一份，避免改动原列表
page.Sort(static (x, y) =>
{
    int byAmount = y.Amount.CompareTo(x.Amount);
    return byAmount != 0 ? byAmount : string.CompareOrdinal(x.No, y.No);
});
int pageSize = 5, pageNo = 3;
int start = (pageNo - 1) * pageSize;
if (start >= page.Count) { Console.WriteLine("页码越界：返回空页"); return; }
for (int i = start; i < Math.Min(start + pageSize, page.Count); i++)
    Console.WriteLine($"{page[i].No} {page[i].Amount:N2} {page[i].Status}");
```

## 14. 最后. 综合：从原理反推写法 / 边界与失败结果

把每节的机制反推成可判断的规则：连续数组 → `Add` 均摊 O(1)、`Contains`/`RemoveAt` O(n)、随机访问 O(1)，所以「频繁按值删」要换结构而不是怪 `List` 慢；几何扩容 → 已知规模先传容量，避免 O(n) 复制与 LOH 碎片；buckets+entries → 点查 O(1) 平均、遍历无序，范围查询换 `SortedDictionary`；`_version` 快照 → 遍历中改结构必抛，先复制或倒序 `for`；`Equals`/`GetHashCode` 契约 → 自定义键必须成对重写且只用不可变字段；`out` 无分配而异常昂贵 → 预期内失败一律 `TryGetValue`；引用语义 → 浅拷贝只隔离容器不隔离元素；不稳定排序 → 比较器里补次要键。

边界与失败结果清单：空集合 → `Count == 0`，合计 `0.00`，文案「无数据」；null 入参 → `?? new()` 兜底成空集合；键不存在 → `false` + `default(TValue)` + 「按 0.00 处理」；重复键 `Add` → 抛 `ArgumentException`（属于程序 bug，不该用 try 吞掉，改用索引器或先 `TryGetValue`）；遍历中改结构 → `InvalidOperationException`（同样属于写法错误，改「复制后删」）；页码越界 → 返回空页而不是抛异常；金额边界 → 只在末尾舍入一次。这些结果全部可预期、可测试，也正是后续 Day 6（延迟序列的失败分支）、Day 12（HTTP 状态码）、Day 15（数据库 CRUD 失败分支）会换一层外衣反复出现的同一套判断。

```csharp
// 从原理反推的一屏速查：每条边界都有确定结果
var map = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
{
    ["SO-0001"] = 268.50m
};

// 1) 预期内失败：TryGetValue，不抛异常
decimal value = map.TryGetValue("SO-9999", out decimal v) ? v : 0.00m;

// 2) 重复键是写法问题：用索引器表达「覆盖」意图，而不是 try/catch Add
map["SO-0001"] = 299.00m;

// 3) 遍历中改结构：先物化再删
var snapshot = new List<OrderLine>(lines);
foreach (var l in snapshot) if (l.Status == "已取消") lines.Remove(l);

// 4) 空集合/页码越界/null 入参都给明确值
static string PageText(IEnumerable<OrderLine>? src, int pageNo, int size)
{
    var items = new List<OrderLine>(src ?? new List<OrderLine>());
    int start = (pageNo - 1) * size;
    if (items.Count == 0) return "无数据";
    if (start >= items.Count) return "页码越界：空页";
    var sb = new System.Text.StringBuilder();
    for (int i = start; i < Math.Min(start + size, items.Count); i++)
        sb.Append(items[i].No).Append(' ');
    return sb.ToString();
}

Console.WriteLine($"{value:N2} / {map["SO-0001"]:N2} / {PageText(null, 1, 5)}");
Console.WriteLine(PageText(lines, 99, 5));
```
