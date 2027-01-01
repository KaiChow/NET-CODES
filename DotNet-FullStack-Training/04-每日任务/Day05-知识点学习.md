# Day 5 知识点：接口、实现、依赖关系

## 1. 接口是什么：编译期契约 + 运行时真实类型

`interface` 声明的是**能力契约**：一组方法、属性、事件、索引器的签名，没有实现体、不能存字段（不能有实例状态）。CLR 在元数据里为接口保留完整的类型定义，每个实现类的「接口映射表」记录了接口方法槽到实际方法体的对应关系，所以运行时可以 `is` 判断、`as` 转换、反射枚举接口成员、通过接口变量做虚分派调用。

这和 TypeScript 的 `interface` 完全不同：TS 是**结构化类型 + 编译期擦除**，只要形状对上就算实现，运行时不存在这个类型；C# 是**名义类型**，必须在类声明里显式写 `: 接口名`，编译器会逐个核对签名，少一个成员就编译失败。Vue 里靠 props 形状约束组件，也是编译期/运行时的形状检查，不存在「类型即契约对象」这层。命名习惯以 `I` 开头，成员默认 `public`，**不能**写访问修饰符（写 `public` 反而报错，除非是默认实现等新特性）。

```csharp
// 契约：只声明「能做什么」，不含字段、不含方法体
public interface ITaskStore
{
    TaskItem? GetById(int id);      // 返回可空引用，明确表达「可能找不到」
    void Add(TaskItem item);
    int Count { get; }              // 只读属性，实现类自己决定怎么算
}

// 接口本身是运行时类型，可以当变量类型、可以 is 判断
public static class InterfaceTypeDemo
{
    public static void Run()
    {
        ITaskStore store = new InMemoryTaskStore();
        Console.WriteLine(store is ITaskStore);                    // True
        Console.WriteLine(typeof(ITaskStore).IsInterface);          // True
        foreach (var m in typeof(ITaskStore).GetMethods())
            Console.WriteLine(m.Name);                             // 反射拿得到成员
    }
}
```

## 2. 接口能声明什么、不能声明什么

能声明：方法签名、属性（`get` / `set` 可只写一个）、事件、索引器，**以及从 C# 8 起的默认接口实现**（带方法体的成员，用于给已有接口加成员而不破坏所有实现类）。不能声明：实例字段、构造函数、静态构造函数、运算符重载（除静态抽象成员）、任何实例状态。属性在接口里只是 `get_Xxx` / `set_Xxx` 方法对，实现类可以用自动属性、计算属性或显式 `get`/`set` 任意实现，接口不关心。

默认接口实现是**版本演进**工具，不是拿来写业务逻辑的地方：接口加一个抽象成员会让所有实现类立刻编译失败，加一个有默认实现的成员则不会；但菱形继承（两个接口都提供同名默认实现）必须由实现类显式覆盖，否则编译报错。日常业务代码里优先写纯抽象接口。

```csharp
public interface IAuditable
{
    DateTime CreatedAt { get; set; }

    // 默认实现：老实现类不必改就能获得这个能力
    string Describe() => $"创建于 {CreatedAt:yyyy-MM-dd}";
}

public interface ITaskLookup
{
    string Describe() => "任务查询";   // 与 IAuditable 同名默认实现
}

public class AuditedTask : IAuditable, ITaskLookup
{
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // 两个接口都给了默认 Describe，必须显式消歧
    public string Describe() => $"审计任务：{CreatedAt:yyyy-MM-dd}";
}
```

## 3. 实现接口：隐式实现与显式实现

隐式实现要求方法 `public`、签名完全一致（返回类型、参数类型与顺序、名称），编译器按名称与签名自动建立接口映射。一个类可以实现多个接口，用逗号分隔；接口之间也能继承（`IChild : IParent`），实现类要把继承链上所有成员都实现。

显式实现写成 `返回值 接口名.方法名(...)`，**没有 `public`、只能通过接口类型的变量访问**。用途有两个：两个接口出现同名同签名但语义不同的成员时分别给实现；把「仅用于满足契约」的成员从类的公开面上藏起来，避免污染 IntelliSense 和误调用。代价是调用方必须先转接口，且值类型显式实现会装箱（见第 4 节）。

```csharp
public interface IExportable { string ToText(); }
public interface ILoggable   { string ToText(); }

public class WorkItemReport : IExportable, ILoggable
{
    // 两个接口都有 ToText，语义不同，用显式实现分开
    string IExportable.ToText() => "导出用文本";
    string ILoggable.ToText()   => "日志用文本";

    // 类自身的公开方法不受影响
    public string ToText() => "默认展示文本";
}

public static class ExplicitDemo
{
    public static void Run()
    {
        var report = new WorkItemReport();
        Console.WriteLine(report.ToText());                       // 默认展示文本
        Console.WriteLine(((IExportable)report).ToText());         // 必须转成接口
        ILoggable log = report;
        Console.WriteLine(log.ToText());                          // 日志用文本
    }
}
```

## 4. 接口变量与调用原理：虚分派、装箱、类型转换

通过接口变量调用方法时，CLR 走的是**接口分派**（先查接口映射表再间接调用），不是普通实例方法的直接调用，也不是虚方法表的直接槽位；这带来一次间接跳转，但现代 JIT 对「变量实际类型稳定」的常见场景会做去虚拟化优化，业务代码里这点开销远小于一次数据库 I/O，不该为了它放弃抽象。

**值类型实现接口会装箱**：把 `struct` 赋给接口变量，会在堆上复制一份装箱对象，产生分配和 GC 压力；在热路径（大循环、高频解析）里应避免，或直接用具体类型调用。`is` / `as` 与模式匹配都是运行时类型检查：`as` 失败返回 `null`（不抛异常），`(T)obj` 硬转失败抛 `InvalidCastException`，所以「可能不是」的分支一律用 `as` + null 判断或 `is T t`。

```csharp
public interface IHasId { int Id { get; } }
public readonly struct TaskKey : IHasId
{
    public int Id { get; }
    public TaskKey(int id) => Id = id;
}

public static class DispatchDemo
{
    public static void Run()
    {
        IHasId asInterface = new TaskKey(7);   // 值类型 → 接口：发生装箱
        Console.WriteLine(asInterface.Id);

        object? unknown = new InMemoryTaskStore();
        if (unknown is ITaskStore store)        // 模式匹配：成功时直接拿到强类型变量
            Console.WriteLine(store.Count);
        else
            Console.WriteLine("不是任务存储");   // 明确失败分支

        var maybe = unknown as ITaskStore;       // 失败返回 null，不抛异常
        Console.WriteLine(maybe?.Count ?? -1);
    }
}
```

## 5. 多实现与接口隔离

一个类实现多个接口是常态，但接口要**按调用方需要的能力拆细**（接口隔离原则）：把「读」「写」「统计」揉成一个胖接口，只想读的实现类也被迫实现写方法，只能抛 `NotSupportedException`，调用方还误以为自己能写。按角色拆成 `ITaskReader` / `ITaskWriter`，组合使用 `ITaskStore : ITaskReader, ITaskWriter`，调用方声明它真正需要的最小接口，实现可替换性最好、测试替身也最好写。

```csharp
public interface ITaskReader
{
    TaskItem? GetById(int id);
    IEnumerable<TaskItem> GetAll();      // 依赖 Day 4 的泛型与 IEnumerable<T>
}

public interface ITaskWriter
{
    void Add(TaskItem item);
    bool Remove(int id);
}

public interface ITaskStore : ITaskReader, ITaskWriter
{
    int Count { get; }
}

// 只读调用方：只依赖读能力，给它只读实现也不会误改数据
public static class ReaderDemo
{
    public static string Describe(ITaskReader reader, int id)
    {
        var item = reader.GetById(id);
        return item is null ? "任务不存在" : item.DisplayText;
    }
}
```

## 6. 依赖关系与依赖倒置

调用方把依赖声明为**接口类型**，实际对象由构造函数传入（构造函数注入的雏形，Day 13 会由容器自动完成）。这样依赖方向被反转：业务类不再 `new` 具体存储，而是由外部决定用哪个实现，业务类只依赖抽象。对标前端里组件依赖注入的契约 / props 形状，而不是在组件内部 `new` 一个具体 service。

判断依赖是否健康的标准：换实现（内存 → 数据库 → 远程 API）时，**业务类一行都不用改**。如果业务类里出现 `new InMemoryTaskStore()`、`if (store is InMemoryTaskStore)` 或对具体类特有方法的调用，抽象就已经漏了。接口方法要设计成「业务动作」而不是「存储细节」，别把 `Dictionary` / `SaveChanges` 之类的实现词汇写进契约。

```csharp
public class TaskService
{
    private readonly ITaskReader _reader;
    private readonly ITaskWriter _writer;

    public TaskService(ITaskReader reader, ITaskWriter writer)
    {
        _reader = reader;
        _writer = writer;
    }

    public string Describe(int id)
    {
        var item = _reader.GetById(id);
        return item is null ? "任务不存在" : item.DisplayText;   // 失败给明确结果
    }

    public bool TryAdd(TaskItem item)
    {
        if (item is null || item.Id <= 0) return false;          // 边界先挡掉
        _writer.Add(item);
        return true;
    }
}
```

## 7. 接口与可测试性：替身与行为验证

依赖接口后，可以提供一个**测试替身**（Fake / Stub）：不碰真实存储、不需要数据库，就能验证业务方法在正常、不存在、非法输入等分支的行为。替身还能记录「被调用了几次、传了什么」，用来验证业务层确实调用了写方法，而不是只检查返回值。这比在业务层里 `new` 具体类再想办法 mock 简单得多，是接口在公司里最实际的收益之一。

```csharp
public class FakeTaskStore : ITaskStore
{
    private readonly Dictionary<int, TaskItem> _items = new();
    public int AddCalls { get; private set; }        // 记录调用，用于行为验证

    public void Add(TaskItem item) { AddCalls++; _items[item.Id] = item; }
    public bool Remove(int id) => _items.Remove(id);
    public TaskItem? GetById(int id) => _items.TryGetValue(id, out var x) ? x : null;
    public IEnumerable<TaskItem> GetAll() => _items.Values;
    public int Count => _items.Count;
}

public static class FakeDemo
{
    public static void Run()
    {
        var fake = new FakeTaskStore();
        var service = new TaskService(fake, fake);

        Console.WriteLine(service.Describe(1));                       // 任务不存在
        Console.WriteLine(service.TryAdd(new TaskItem { Id = 0 }));   // False，边界被挡
        Console.WriteLine(service.TryAdd(new TaskItem { Id = 1, Title = "写讲义" }));
        Console.WriteLine(service.Describe(1));                       // 有内容
        Console.WriteLine(fake.AddCalls);                             // 1，确认只写了一次
    }
}
```

## 8. 接口与抽象类的区别：不只是「能不能多实现」

抽象类是**带状态和共享实现的基类**：可以有字段、构造函数、访问修饰符、非抽象方法、虚方法；类只能单继承，所以抽象类占掉唯一的继承名额。接口只给契约、可多实现、无实例状态（默认实现也不能访问实例字段，只能调用接口其他成员）。

选型上有一条很实际的判断：**要共享代码与状态用抽象类，要表达可替换的能力用接口**。还有版本演进的差异：给抽象类加一个非抽象虚方法不影响子类；给接口加一个抽象成员会让所有实现类立刻编译失败（默认实现可缓解，见第 2 节）。因此被广泛实现的对外契约，改动成本远高于一个内部基类。

```csharp
public abstract class StoreBase
{
    protected readonly List<TaskItem> Items = new();     // 共享状态
    public int Count => Items.Count;                     // 共享实现
    public abstract TaskItem? GetById(int id);           // 强制子类实现
    public virtual void Add(TaskItem item) => Items.Add(item);  // 可覆盖的默认实现
}

public class ListTaskStore : StoreBase, ITaskStore        // 单继承 + 多接口
{
    public override TaskItem? GetById(int id) => Items.Find(x => x.Id == id);
    public override void Add(TaskItem item)
    {
        if (item is null || item.Id <= 0) return;        // 覆盖时补边界处理
        base.Add(item);
    }
    public bool Remove(int id) => Items.RemoveAll(x => x.Id == id) > 0;
    public IEnumerable<TaskItem> GetAll() => Items;
}
```

## 9. 接口方法的返回契约：失败要有明确结果

接口一旦定下返回类型，所有实现都要遵守，所以**失败语义必须写进契约**：`T?`（找不到返回 null）、`bool`（成败）、`IEnumerable<T>`（无结果返回空序列，绝不返回 null）。不要在实现里用抛异常表达「键不存在 / 输入非法」这类可预期失败，也不要让不同实现有的返回 null、有的抛异常、有的返回空集合——调用方会为每个实现写不同分支，抽象就失去意义。返回集合时优先 `IEnumerable<T>` / `IReadOnlyList<T>`，别把内部可变 `List<T>` 直接交出去（Day 4 已讲引用语义）。

```csharp
public static class ContractDemo
{
    public static void Run(ITaskStore store)
    {
        // 契约统一后，调用方对任何实现都写同一套分支
        TaskItem? item = store.GetById(999);
        if (item is null)
        {
            Console.WriteLine("查无此任务");
            return;
        }

        foreach (var t in store.GetAll())          // 空序列直接 foreach，不需要判 null
            Console.WriteLine(t.Title);

        Console.WriteLine(store.Remove(999) ? "已删除" : "本来就不存在");
    }
}
```

## 10. BCL 里的常见接口：认得出、用得上

.NET 基础库大量能力以接口暴露，认出它们的用途比自己造接口更重要：`IEnumerable<T>` 表示「可枚举」（`foreach` 的契约，Day 4 已学）、`IDisposable` 表示「持有非托管资源、用完要释放」（`using` 会自动调用 `Dispose`）、`IEquatable<T>` 提供强类型相等比较（字典键、去重时影响性能，避免 `object.Equals` 装箱）、`IComparable<T>` 定义排序规则。这些都是**能力标记 + 契约**，运行时同样可 `is` 判断。泛型接口（依赖 Day 4 泛型）让契约带类型参数，避免 `object` 与强制转换。

```csharp
public class Money : IEquatable<Money>, IComparable<Money>
{
    public decimal Amount { get; }
    public Money(decimal amount) => Amount = amount;

    public bool Equals(Money? other) => other is not null && Amount == other.Amount;
    public override bool Equals(object? obj) => Equals(obj as Money);
    public override int GetHashCode() => Amount.GetHashCode();   // 相等对象必须哈希一致

    public int CompareTo(Money? other) =>
        other is null ? 1 : Amount.CompareTo(other.Amount);
}

public static class BclDemo
{
    public static void Run()
    {
        var a = new Money(10.50m);
        var b = new Money(10.50m);
        Console.WriteLine(a.Equals(b));                 // True，走 IEquatable<T>，无装箱
        Console.WriteLine(new List<Money> { a, b }.Contains(a));

        using var reader = new StringReader("a\nb");    // IDisposable：using 自动释放
        Console.WriteLine(reader.ReadLine());
    }
}
```

## 11. 综合：用接口抽象任务存储

把「内存版任务列表」的数据访问收进 `ITaskStore`：业务层只依赖接口，字典实现与列表实现可以互换，日后换成数据库实现时业务层不动。两段代码分别演示「同一业务层 + 不同实现」与「失败分支的完整处理」；`TaskItem?` 表达找不到，调用方用 `?.` / `??` 兜底，不靠异常控制流程。

```csharp
public class InMemoryTaskStore : ITaskStore
{
    private readonly Dictionary<int, TaskItem> _items = new();   // 依赖 Day 4 Dictionary

    public void Add(TaskItem item)
    {
        if (item is null || item.Id <= 0) return;
        _items[item.Id] = item;                  // 同 Id 覆盖，语义由业务约定
    }
    public bool Remove(int id) => _items.Remove(id);
    public TaskItem? GetById(int id) => _items.TryGetValue(id, out var x) ? x : null;
    public IEnumerable<TaskItem> GetAll() => _items.Values;      // 不交出可变字典
    public int Count => _items.Count;
}

public static class StoreDemo
{
    public static void Run()
    {
        ITaskStore store = new InMemoryTaskStore();       // 变量类型是接口，随时可换实现
        var service = new TaskService(store, store);

        service.TryAdd(new TaskItem { Id = 1, Title = "写讲义" });
        service.TryAdd(new TaskItem { Id = 2, Title = "跑验证" });

        Console.WriteLine(service.Describe(1));
        Console.WriteLine(service.Describe(99));          // 任务不存在，明确失败结果
        Console.WriteLine(store.Count);                   // 2
        Console.WriteLine(store.Remove(99) ? "已删除" : "不存在，无需删除");

        ITaskStore alternative = new ListTaskStore();     // 换实现，业务层一行不改
        var service2 = new TaskService(alternative, alternative);
        service2.TryAdd(new TaskItem { Id = 1, Title = "换存储后照常工作" });
        Console.WriteLine(service2.Describe(1));
    }
}
```

## 12. 虚分派、接口映射与装箱代价原理

接口变量的一次方法调用，CLR 做的事比直接调用多两步。每个类型有一张方法表（MethodTable），其中为它实现的每个接口保存一张**接口映射表**，把接口的方法槽位映射到本类型的实际方法入口；`callvirt` 先经这张表定位目标，再做一次间接跳转。JIT 对「变量静态类型就是密封类」的情形能做去虚拟化（devirtualization）甚至内联，但 `ITaskStore store` 这种静态类型是接口的调用无法内联，这是接口抽象的主要运行时代价：一次间接跳转加一次无法内联的机会成本，通常在纳秒级，远小于一次 I/O，所以「为了性能不用接口」在业务代码里几乎总是错误判断。

真正值得警惕的是**装箱**：值类型（struct）实现接口后赋给接口变量，CLR 必须在堆上分配一个对象、把值复制进去、再把接口变量指向它。此后通过接口调用改的是**装箱副本**，原值毫无变化；高频路径里这还会产生大量短命堆对象与 GC 压力。泛型约束是解法：`static void Run<T>(T store) where T : ITaskStore` 里 `T` 在运行时是具体值类型，JIT 用 `constrained.` 前缀直接在该值上调用，避免装箱，同时保留编译期的接口契约。`as` / 显式转换到接口失败时返回 `null`（不抛异常），`is` 则是纯类型测试；这些结果都要显式处理，别让它变成后面的 `NullReferenceException`。对标 TS，接口编译后完全消失，只有结构化类型检查、没有虚分派表，也没有装箱概念 —— 这是 C# 里「接口 + struct」组合特有的坑。

```csharp
// 装箱可见：值类型实现接口后赋给接口变量
struct Counter : ICounter
{
    public int Value;
    public void Increment() => Value++;
}
interface ICounter { void Increment(); }

var original = new Counter { Value = 0 };
ICounter boxed = original;        // 装箱：堆上产生副本
boxed.Increment();
Console.WriteLine(original.Value);  // 0，改的是装箱副本
Console.WriteLine(((Counter)boxed).Value); // 1，拆箱后才能看到副本的值

// 泛型约束：constrained callvirt，不装箱
static void Bump<T>(T counter) where T : ICounter
{
    counter.Increment();
    Console.WriteLine(counter.ToString());
}
Bump(new Counter { Value = 10 });

// 转换失败给明确结果，不用异常
ITaskStore? maybe = new InMemoryTaskStore() as ITaskStore;
Console.WriteLine(maybe is null ? "未实现该接口" : "可安全调用");

// 显式实现：只能通过接口变量访问
ITaskStore viaInterface = new ListTaskStore();
Console.WriteLine(viaInterface.Count);
```

## 13. 最后. 综合：从原理反推写法 / 边界与失败结果

把前 12 节的机制反推成选型规则：接口是**编译期契约 + 运行时真实类型** → 变量声明成接口、构造函数注入实现，业务层不 `new` 具体类；虚分派只多一次间接跳转 → 抽象处放心用接口，性能瓶颈应去查 I/O 而不是去掉接口；装箱会复制值并产生 GC → struct 实现接口时用泛型约束或改成 class；显式实现只经接口可见 → 用于「不希望被具体类型误用」的辅助方法；`as` 失败返回 `null` → 判空后给明确结果，别直接调用。

边界与失败结果清单：存储里没有该 Id → `TryGet` 返回 `false` + `null`、描述给「任务不存在」；删除不存在的 Id → `false` + 「不存在，无需删除」；注入 `null` 实现 → 构造时判定并给明确错误文案；`as` 转换失败 → `null` 支；同一对象多接口变量 → 指向同一实例，改动互相可见；值类型装箱副本 → 接口调用不影响原值。所有分支都返回可预期的值而不是靠异常传播，这与 Day 2 的异常处理、Day 12 的状态码、Day 15 的数据库失败分支是同一套判断标准在不同层的体现。

```csharp
// 从原理反推的最终形态：接口声明 + 明确失败结果 + 可替换实现
ITaskStore store = new InMemoryTaskStore();
var service = new TaskService(store, store);

bool added = service.TryAdd(new TaskItem { Id = 1, Title = "写讲义" });
Console.WriteLine(added ? "已新增" : "已存在，跳过");       // 重复键：明确结果

string desc = service.Describe(99);
Console.WriteLine(desc);                                  // 任务不存在

bool removed = store.Remove(99);
Console.WriteLine(removed ? "已删除" : "不存在，无需删除");

// 换实现：业务层一行不改（抽象的收益在此兑现）
ITaskStore swapped = new ListTaskStore();
var service2 = new TaskService(swapped, swapped);
service2.TryAdd(new TaskItem { Id = 1, Title = "换存储后照常工作" });
Console.WriteLine(service2.Describe(1));

// 边界：注入空实现要当场给出确定结果，而不是等到 NullReferenceException
static string SafeDescribe(ITaskStore? candidate, int id)
    => candidate is null ? "存储未初始化" : $"共 {candidate.Count} 项";
Console.WriteLine(SafeDescribe(null, 1));
```
