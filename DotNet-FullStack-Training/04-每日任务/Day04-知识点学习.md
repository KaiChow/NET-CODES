# Day 4 知识点：集合、List、Dictionary、泛型

## 1. 泛型 `<T>`

`<T>` 是类型参数占位符，`List<T>` 叫泛型类型，`List<TaskItem>` 叫已构造的泛型类型。C# 泛型是运行时真实类型（reified），而 TS 泛型编译后被擦除，所以 `typeof(List<int>)` 与 `typeof(List<string>)` 不相等、反射能拿到 `T`。类型由编译器强制检查，对标 `Array<any>` 靠人自觉；值类型配合泛型还能避免 `ArrayList` 那种装箱/拆箱。

```csharp
List<int> ids = [1, 2, 3];              // 集合表达式
var tasks = new List<TaskItem>();       // 只能放 TaskItem
var map = new Dictionary<int, Customer>();

static void PrintAll<T>(List<T> items)  // 泛型方法，T 由调用时推断
{
    foreach (var item in items) Console.WriteLine(item);
}
```

## 2. `List<T>`

对标 JS `Array`，内部是可扩容数组，所以等价于「可变长度数组」，而 `T[]` 数组长度固定。`Count` 是当前元素数（属性），`Capacity` 是内部数组容量，两者不是一回事。集合初始化器 `new List<T> { ... }` 里可以嵌套对象初始化器。

```csharp
var tasks = new List<TaskItem>
{
    new TaskItem { Id = 1, Title = "写讲义" },
    new TaskItem { Id = 2, Title = "跑验证" },
};

tasks.Add(new TaskItem { Id = 3, Title = "写记录" });
tasks.AddRange(new List<TaskItem>());
tasks.RemoveAt(0);
Console.WriteLine(tasks.Count);          // 2
Console.WriteLine(tasks.Contains(tasks[0]));
TaskItem first = tasks[0];               // 索引器，越界抛 ArgumentOutOfRangeException
```

## 3. `Dictionary<TKey, TValue>`

对标 JS `Map`，键可以是任意类型且带类型约束。`Add` 遇到重复键抛 `ArgumentException`，索引器赋值则是「不存在就新增、存在就覆盖」。取值优先用 `TryGetValue`：`bool` 表示成败 + `out` 带出结果，一次查找、不会抛 `KeyNotFoundException`。字典不保证遍历顺序。

```csharp
var customers = new Dictionary<int, Customer>();
customers.Add(1, new Customer(1, "John Doe"));
customers[2] = new Customer(2, "Jane Smith");   // 索引器赋值

if (customers.TryGetValue(1, out Customer? c))
    Console.WriteLine(c.Name);
else
    Console.WriteLine("客户不存在");              // 键不存在：不崩，提示可读

Console.WriteLine(customers.ContainsKey(2));
```

## 4. `IEnumerable<T>` 与 foreach

`foreach` 能工作是因为集合实现了 `IEnumerable<T>`。接口层次是 `IEnumerable<T>`（可遍历）→ `ICollection<T>`（加 `Count` / `Add` / `Remove` / `Contains`）→ `IList<T>`（加索引器 / `Insert` / `RemoveAt`）。把参数声明成 `IEnumerable<T>` 比声明成 `List<T>` 更宽松，数组、`List<T>` 等都能传进去。遍历过程中不要 `Add` / `Remove`，否则下一次迭代会抛 `InvalidOperationException`。

```csharp
static void PrintAll<T>(IEnumerable<T> items)
{
    foreach (var item in items) Console.WriteLine(item);
}

var tasks = new List<TaskItem> { new TaskItem { Title = "A" } };
PrintAll(tasks);
PrintAll(new[] { 1, 2, 3 });           // 数组也能传

foreach (var t in new List<TaskItem>(tasks))   // 要边遍历边删，先复制一份
    tasks.Remove(t);
```

## 5. 集合中的引用语义

`List<T>` 本身是引用类型，`var b = a` 复制的是列表的引用；列表里存的也是对象引用，所以改元素属性会影响所有持有它的地方。`new List<Customer>(a)` 只是**浅拷贝**：新建了列表容器，元素仍指向同一批对象。

```csharp
var a = new List<Customer> { new Customer(1, "John") };
var b = a;
b.Add(new Customer(2, "Jane"));
Console.WriteLine(a.Count);             // 2，同一个列表

a[0].Name = "改名";
Console.WriteLine(b[0].Name);           // 改名，同一个对象

var copy = new List<Customer>(a);       // 浅拷贝：新列表，共享元素
copy.Add(new Customer(3, "Mike"));
Console.WriteLine(a.Count);             // 2，不受影响
```

## 6. 空集合 vs null

空集合是合法状态，null 是「没有这个集合」。用 `new()` 或集合初始化器把集合属性初始化好，就可以安全 `foreach`、读 `Count`，不必处处判空。判空用 `Count == 0`；合计金额用 `decimal`，空集合结果是 `0m`，不要返回 null 或抛异常。上游确实可能给 null 时用 `??` 兜底。

```csharp
List<Order> orders = new();             // 推荐：空集合
decimal total = 0m;

foreach (var o in orders)               // 空集合：循环体不执行，不报错
    total += o.Amount;

Console.WriteLine(total);               // 0m
Console.WriteLine(orders.Count == 0);   // True

foreach (var o in orders ?? new List<Order>())
    Console.WriteLine(o.Amount);
```
