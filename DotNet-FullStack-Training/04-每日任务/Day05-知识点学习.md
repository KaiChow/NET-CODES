# Day 5 知识点：接口、实现、依赖关系

## 1. 接口是什么

`interface` 只声明**能力契约**（方法、属性签名），不写实现、不存状态。对标 TS 的 `interface` 描述形状，但 C# 接口是运行时真实类型，可以被变量声明、被 `is` 判断、被反射拿到。命名习惯以 `I` 开头。接口成员默认 `public`，不能写访问修饰符。

```csharp
public interface ITaskStore
{
    TaskItem? GetById(int id);
    void Add(TaskItem item);
    int Count { get; }
}
```

## 2. 实现接口

类用 `:` 实现接口，必须实现**全部**成员，且签名（返回类型、参数、名称）完全一致，否则编译报错。一个类可以实现多个接口，用逗号分隔。

```csharp
public class InMemoryTaskStore : ITaskStore
{
    private readonly Dictionary<int, TaskItem> _items = new();

    public TaskItem? GetById(int id) =>
        _items.TryGetValue(id, out var item) ? item : null;

    public void Add(TaskItem item) => _items[item.Id] = item;

    public int Count => _items.Count;
}
```

## 3. 依赖关系与面向接口编程

调用方声明依赖为**接口类型**，实际对象通过构造函数传进来（构造函数注入的雏形）。这样调用方只知道「能做什么」，不知道「怎么做」；换实现时不用改调用方代码。对标前端里依赖一个 props / 注入的契约，而不是直接 `new` 一个具体组件。

```csharp
public class TaskService
{
    private readonly ITaskStore _store;

    public TaskService(ITaskStore store)   // 依赖通过构造函数传入
    {
        _store = store;
    }

    public string Describe(int id)
    {
        var item = _store.GetById(id);
        return item is null ? "任务不存在" : item.DisplayText;
    }
}

ITaskStore store = new InMemoryTaskStore();   // 变量类型是接口
var service = new TaskService(store);
```

## 4. 接口与可测试性

依赖接口后可以提供一个「测试替身」实现，在不碰真实存储、不需要数据库的情况下验证业务方法的行为。这是接口最实际的用途之一，也是写单元测试时替换外部依赖的基本手法。

```csharp
public class EmptyTaskStore : ITaskStore      // 测试替身：永远返回空
{
    public TaskItem? GetById(int id) => null;
    public void Add(TaskItem item) { }
    public int Count => 0;
}

var service = new TaskService(new EmptyTaskStore());
Console.WriteLine(service.Describe(1));      // 任务不存在
```

## 5. 接口与抽象类的区别

接口是能力契约、可以多实现、不含状态；抽象类是「有共同代码和状态的基类」，只能单继承，可以带字段和已实现的方法。C# 不支持多继承类，但可以实现多个接口。业务代码里优先用接口表达依赖，只有确实要共享实现代码时才用抽象类。

```csharp
public abstract class StoreBase
{
    protected readonly List<TaskItem> Items = new();   // 可以带状态
    public int Count => Items.Count;                  // 可以带实现
    public abstract TaskItem? GetById(int id);        // 抽象成员由子类实现
}

public class ListTaskStore : StoreBase, ITaskStore
{
    public override TaskItem? GetById(int id) => Items.Find(x => x.Id == id);
    public void Add(TaskItem item) => Items.Add(item);
}
```

## 6. 用接口抽象任务存储

把「内存版任务列表」的数据访问收进接口：业务层只依赖 `ITaskStore`，具体存储可以是字典实现、列表实现，日后换成数据库实现时业务层不用改。注意接口方法返回 `TaskItem?`，把「找不到」表达成 null，调用方用 `?.` / `??` 处理。

```csharp
public interface ITaskStore
{
    void Add(TaskItem item);
    bool Remove(int id);
    TaskItem? GetById(int id);
    IEnumerable<TaskItem> GetAll();
    int Count { get; }
}

public class InMemoryTaskStore : ITaskStore
{
    private readonly Dictionary<int, TaskItem> _items = new();

    public void Add(TaskItem item) => _items[item.Id] = item;
    public bool Remove(int id) => _items.Remove(id);
    public TaskItem? GetById(int id) => _items.TryGetValue(id, out var x) ? x : null;
    public IEnumerable<TaskItem> GetAll() => _items.Values;
    public int Count => _items.Count;
}

ITaskStore store = new InMemoryTaskStore();
store.Add(new TaskItem { Id = 1, Title = "写讲义" });
Console.WriteLine(store.GetById(1)?.DisplayText ?? "无任务");
```
