# 专题：TryXxx 模式用法

## 1. Try 模式是什么

`TryXxx` 是一类固定写法的方法：**返回 `bool` 表示成败，用 `out` 参数带出结果**。调用方先判断成功与否，再使用结果，不需要依赖异常处理。对标前端里 `JSON.parse` 抛异常、或 `Number(x)` 返回 `NaN` 需要额外判断，Try 模式把「能否成功」和「结果」一次给全，编译器还保证成功路径上结果已赋值。

```csharp
// 固定形态：bool 返回值 + out 结果参数
if (int.TryParse("3", out int qty))
    Console.WriteLine(qty * 2);
else
    Console.WriteLine("不是合法整数");
```

## 2. `out` 参数与声明方式

`out` 表示「由方法负责赋值」，调用方不需要先初始化；方法**所有返回路径都必须给它赋值**，否则编译报错。可以内联声明、先声明、或用 `_` 丢弃不需要的结果。失败时结果是 `default(T)`（数值 0、引用类型 null），**不能当有效值使用**。

```csharp
decimal.TryParse("1.5", out decimal price);        // 内联声明
Console.WriteLine(price);

int qty;
if (int.TryParse("abc", out qty))
    Console.WriteLine(qty);
else
    Console.WriteLine($"失败，qty 是默认值 {qty}");   // 0，不是有效结果

int.TryParse("9", out _);                          // 只关心成败，丢弃结果
```

## 3. `TryParse` 家族

数值、日期、枚举等类型都有 `TryParse`。`null`、空字符串、空白、格式不对、超出范围都返回 `false`，不会抛 `FormatException` / `OverflowException`。金额继续用 `decimal.TryParse`，字面量带 `m`。

```csharp
decimal.TryParse("125.50", out decimal amount);    // true
decimal.TryParse("abc", out _);                    // false
decimal.TryParse(null, out _);                     // false
decimal.TryParse("  ", out _);                     // false
decimal.TryParse("99999999999999999999999999999999999", out _); // false，溢出

DateTime.TryParse("2026-12-19", out DateTime date);
Console.WriteLine(date.Year);

// 需要指定格式 / 文化时可传 provider 与 styles
decimal.TryParse("1,234.50", System.Globalization.NumberStyles.Number,
    System.Globalization.CultureInfo.InvariantCulture, out decimal usAmount);
```

## 4. `Dictionary.TryGetValue`

按键取值时用 `TryGetValue`，一次查找就得到「是否存在」和「值」。不要写 `ContainsKey` 再索引 —— 那是两次查找；更不要用索引器硬取，键不存在会抛 `KeyNotFoundException`。

```csharp
var customers = new Dictionary<int, Customer>();
customers[1] = new Customer(1, "John Doe");

if (customers.TryGetValue(1, out Customer? c))
    Console.WriteLine(c.Name);
else
    Console.WriteLine("客户不存在");     // 键不存在：不崩、提示可读

// 反例：customers[99] 会抛 KeyNotFoundException
```

## 5. 其他常见 TryXxx

同一套约定遍布 BCL：`TryAdd`（键已存在返回 false，不抛异常）、`Queue<T>.TryDequeue` / `Stack<T>.TryPop`、`ConcurrentDictionary` 的 `TryUpdate` 等。看到以 `Try` 开头的方法，基本可以预期它是「返回 bool + out 结果、失败不抛异常」。

```csharp
var map = new Dictionary<int, string>();
Console.WriteLine(map.TryAdd(1, "A"));    // True
Console.WriteLine(map.TryAdd(1, "B"));    // False，键已存在，原值不变
Console.WriteLine(map[1]);                // A

var queue = new Queue<string>();
queue.Enqueue("first");
if (queue.TryDequeue(out string? item))
    Console.WriteLine(item);
Console.WriteLine(queue.TryDequeue(out _));   // False，空队列不抛异常
```

## 6. 与异常的取舍

**可预期的失败**用 Try 模式（用户输入格式不对、键不存在、集合为空），**意外情况**才抛异常。不要用 `try/catch (FormatException)` 包住 `Parse` 来当流程控制 —— 异常开销大、意图不清晰，也容易误吞别的异常。

```csharp
// 推荐
if (!decimal.TryParse(input, out decimal price))
{
    Console.WriteLine("单价无效");
    return;
}

// 不推荐：把异常当判断条件
// try { price = decimal.Parse(input); }
// catch (FormatException) { Console.WriteLine("单价无效"); }
```

## 7. 自己写 TryXxx 方法

自定义方法也能遵循同样约定：返回 `bool`，用 `out T?`（或 `out T` 配 `default!`）带出结果；**失败时也要给 out 赋值**，并保持「不抛异常」的承诺。这样调用方可以用统一的 `if (!Try...(...)) return;` 卫语句。

```csharp
public class TaskStore
{
    private readonly Dictionary<int, TaskItem> _items = new();

    public bool TryGetTask(int id, out TaskItem? task)
    {
        return _items.TryGetValue(id, out task);
    }

    public bool TryAddTask(TaskItem item)
    {
        if (item is null || item.Id <= 0) return false;
        return _items.TryAdd(item.Id, item);
    }
}

var store = new TaskStore();
if (store.TryGetTask(1, out TaskItem? task))
    Console.WriteLine(task?.DisplayText ?? "无内容");
else
    Console.WriteLine("任务不存在");
```

## 8. 常见误区

`out` 在每条返回路径都要赋值（编译期检查）；失败时结果是 `default`，别当成有效值；`TryParse` 的结果受当前 `CultureInfo` 影响（小数点是 `.` 还是 `,`），跨环境要显式传 provider；`TryXxx` 返回 false 不代表"程序出错"，只代表"这次操作没成功"，业务上仍要给出可读提示。

```csharp
// 编译错误示例（不要这样写）：
// static bool TryDivide(int a, int b, out int result)
// {
//     if (b == 0) return false;      // result 未赋值，编译不过
//     result = a / b;
//     return true;
// }

static bool TryDivide(int a, int b, out int result)
{
    if (b == 0)
    {
        result = 0;                 // 失败也要赋值
        return false;
    }
    result = a / b;
    return true;
}

Console.WriteLine(TryDivide(6, 2, out int r) ? r : 0);
```
