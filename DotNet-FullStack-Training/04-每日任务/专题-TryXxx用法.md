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

## 9. `out` 的底层原理与确定性赋值

`out` 不是「返回第二个值」的语法糖：它在 IL 里是**按引用传递的参数**（`&` 修饰的参数类型），调用方把局部变量的地址传进去，方法内每次写 `out 参数` 都是直接写调用方的栈槽。所以不需要初始化——变量在方法调用前可以是未赋值的状态，但编译器执行**确定性赋值分析（definite assignment）**：方法所有可能的返回路径都必须先给 `out` 赋值，否则编译报错；方法返回后，只有成功路径上编译器才认为该变量已赋值（在 `if` 的 `true` 分支里可直接用）。

`ref` 与 `out` 的区别只在于契约：`ref` 要求调用方先初始化、方法可读可写；`out` 由方法负责写、调用方不必初始化。内联声明 `out int x` 会把变量作用域扩展到**包含它的语句块**（不只是 if 内部），所以 else 分支里也能读到 `x`——但那时它是 `default`，别当有效值。C# 还允许 `out var` 让编译器推断类型，以及 `out _` 丢弃（Discard 不分配存储）。

```csharp
// 确定性赋值：所有路径都赋值，编译通过；少一条就编译失败
static bool TryGetFirst(IReadOnlyList<int> source, out int value)
{
    if (source.Count == 0) { value = 0; return false; }   // 失败路径也要赋值
    value = source[0];
    return true;
}

if (TryGetFirst(new List<int> { 7 }, out var first))
    Console.WriteLine(first * 2);        // true 分支：编译器确认已赋值
else
    Console.WriteLine($"空列表，默认值 {first}");  // 作用域在外层，但值是 default

int seeded = 5;
static void Bump(ref int x) => x++;
Bump(ref seeded);                        // ref：先初始化，方法读得到旧值 5
Console.WriteLine(seeded);               // 6
```

## 10. 异常的真实成本：为什么可预期失败不该用 `Parse` + `try/catch`

抛异常要分配异常对象、填充堆栈轨迹、进入 CLR 的异常处理（SEH）流程做**栈展开**、逐层找 catch、最后恢复执行；这是为「少见且需要中断流程」设计的**冷路径**，比一次普通方法调用贵几个数量级。`Parse` + `try/catch (FormatException)` 在输入合法时确实不抛（成本接近零），但一旦导入文件里有 30% 脏数据，异常开销就会主导整个批处理，而且 catch 块容易误吞别的异常类型（如 `OverflowException` 之外的 `ArgumentNullException`），把 bug 伪装成「格式错误」。

Try 模式把失败变成**普通的布尔分支**：没有异常对象、没有栈展开、控制流线性可读，编译器还能优化成卫语句。经验规则：失败率超过百分之几、且失败属于可预期的输入/状态问题，就用 Try；真正意外（文件不存在、网络断、数据库连接失败）才让异常往上冒，由统一异常处理层（Day 49）兜住。

```csharp
// 反例：脏数据多时异常开销主导，且 catch 范围容易写宽
static decimal ParseBad(string? s)
{
    try { return decimal.Parse(s); }
    catch (FormatException) { return 0m; }    // 只吞了 FormatException，OverflowException 漏了
}

// 推荐：失败是普通分支
static decimal ParseGood(string? s) =>
    decimal.TryParse(s, out decimal value) ? value : 0m;

string[] inputs = { "1.50", "abc", "", "99999999999999999999999999999999999", "2.00" };
decimal sum = 0m;
int failed = 0;
foreach (string s in inputs)
{
    if (decimal.TryParse(s, out decimal v)) sum += v;
    else failed++;
}
Console.WriteLine($"合计 {sum}，跳过 {failed} 条");   // 3.50，跳过 3 条
```

## 11. `TryParse` 内部做了什么：样式、文化、溢出

`TryParse` 不是简单包一层 try/catch，它走的是**数字解析状态机**：按 `NumberStyles` 允许的成分（前导/尾随空白、符号、千分位、小数点、指数）逐字符扫描，同时用 `CultureInfo` 决定小数分隔符（`1,234.50` 在 `en-US` 与 `de-DE` 含义完全相反）、负号与货币符号；每一步都用**溢出检测**累积到目标类型，超过范围直接返回 `false` 而不是抛 `OverflowException`。`null`、空串、纯空白、非法字符、溢出全部收敛成 `false`，`out` 值为 `default`。

金额解析务必用 `decimal.TryParse` 并显式给 `CultureInfo.InvariantCulture`（或业务约定文化），否则同一份 CSV 在不同区域设置的机器上会算出不同金额；`decimal` 字面量带 `m`。`DateTime.TryParse` 有歧义风险（`03/04/2026` 是 3 月 4 日还是 4 月 3 日），格式固定的接口用 `TryParseExact` 配精确格式与 `DateTimeStyles`。`Enum.TryParse` 有个坑：数字字符串即使不在枚举定义里也可能返回 `true`（转成底层整数），要用 `Enum.IsDefined` 再确认——本讲不定义 PRD 业务枚举，只说明解析层面的行为。

```csharp
using System.Globalization;

const NumberStyles Styles = NumberStyles.Number;   // 允许千分位、小数点、空白
var culture = CultureInfo.InvariantCulture;

bool ok = decimal.TryParse("1,234.50", Styles, culture, out decimal amount);
Console.WriteLine($"{ok} / {amount}");             // True / 1234.50

// 文化影响：同一字符串在 de-DE 下含义不同
decimal.TryParse("1,234.50", Styles, new CultureInfo("de-DE"), out decimal german);
Console.WriteLine(german);

// 金额字面量仍用 m，解析结果参与精确计算
decimal total = amount + 0.50m;

bool exact = DateTime.TryParseExact("2026-12-20", "yyyy-MM-dd",
    culture, DateTimeStyles.None, out DateTime day);
Console.WriteLine($"{exact} / {day:yyyy-MM-dd}");
```

## 12. Try 模式与返回契约的取舍

Try 模式的强项是「成败 + 结果」一次给全且零异常；弱项是**只有一个 bool，无法说明失败原因**。公司里按需求选：

- `bool TryXxx(out T)`：调用方只关心「有没有」，失败统一兜底（键不存在、格式不对）；
- `T?`（返回可空引用 / `Nullable<T>`）：只需要值、失败就是「没有」，语义最轻；
- 自定义 `Result<T>`（含错误码/错误列表）：需要区分「不存在 / 状态冲突 / 权限不足」并映射成不同状态码（Day 13 的服务层结果类型）；
- 异常：真正意外、且调用链上层会统一处理。

不要把 Try 方法设计成「失败时还可能抛异常」——那会毁掉调用方写卫语句的前提。也不要用魔法值表达失败（`return -1` 表示找不到），`-1` 与合法数据无法区分，正是 `out` + `bool` 要解决的问题。

```csharp
public enum ImportError { None, BadFormat, OutOfRange, Duplicate }

public class ParseResult
{
    public bool IsSuccess => Error == ImportError.None;
    public ImportError Error { get; init; }
    public decimal Amount { get; init; }
}

// 需要区分失败原因时，bool 就不够用了
static ParseResult ParseAmount(string? text)
{
    if (!decimal.TryParse(text, NumberStyles.Number,
            CultureInfo.InvariantCulture, out decimal amount))
        return new ParseResult { Error = ImportError.BadFormat };
    if (amount < 0m || amount > 1_000_000m)
        return new ParseResult { Error = ImportError.OutOfRange };
    return new ParseResult { Amount = amount };
}

Console.WriteLine(ParseAmount("abc").Error);       // BadFormat
Console.WriteLine(ParseAmount("2000000").Error);   // OutOfRange
Console.WriteLine(ParseAmount("125.50").Amount);   // 125.50
```

## 13. 卫语句链与多层组合

真实业务里 Try 方法很少单独出现，而是**层层递进的卫语句链**：先解析输入 → 再查索引 → 再校验业务条件 → 最后写回。每层 `if (!Try...) return 明确结果;`，整个方法没有嵌套深渊、没有异常控制流程，读起来就是一条直线。多层字典查找要逐层给兜底（键不存在 ≠ 值为 null），不要把 `TryGetValue` 的 `true` 当成「值一定可用」——值类型可为 `default`，引用类型可为 `null`。

```csharp
static string DescribeOrder(
    IReadOnlyDictionary<int, string> customers,
    IReadOnlyDictionary<int, decimal> amounts,
    string? orderIdText)
{
    if (!int.TryParse(orderIdText, out int orderId) || orderId <= 0)
        return "订单号无效";

    if (!customers.TryGetValue(orderId, out string? customer) || customer is null)
        return $"订单 {orderId} 没有客户";

    if (!amounts.TryGetValue(orderId, out decimal amount))
        return $"客户 {customer} 的订单金额缺失";

    return $"{customer}：{amount}";
}

var names = new Dictionary<int, string> { [1] = "John", [2] = null! };
var money = new Dictionary<int, decimal> { [1] = 100.50m };
Console.WriteLine(DescribeOrder(names, money, "1"));      // John：100.50
Console.WriteLine(DescribeOrder(names, money, "2"));      // 订单 2 没有客户
Console.WriteLine(DescribeOrder(names, money, "abc"));    // 订单号无效
```

## 14. 原子性 TryXxx：返回 false 时状态不变

`TryAdd`、`TryUpdate`、`TryRemove(key, out value)`、`TryDequeue`、`TryPop` 这类方法除了「不抛异常」，还有一层**原子性契约**：返回 `false` 表示这一轮操作没生效，**原状态保持不变**（`TryAdd` 失败不覆盖原值、`TryRemove` 失败不删任何东西）。这让调用方可以安全地写「尝试失败就走兜底」，不必担心副作用已经发生一半。

在多线程下这层契约由内部同步保证（`ConcurrentDictionary` 用分段/细粒度锁与原子比较交换），但要注意 `GetOrAdd` 的**工厂可能被调用多次**，只是最终只有一个值生效——工厂里别做有副作用的操作。普通 `Dictionary` 的 `TryAdd` 不是线程安全的，并发写入仍要用并发集合（第 14 节专题内容）。

```csharp
var map = new Dictionary<int, string> { [1] = "A" };

Console.WriteLine(map.TryAdd(1, "B"));       // False
Console.WriteLine(map[1]);                   // A，原值未被覆盖

if (map.TryRemove(1, out string? removed))
    Console.WriteLine($"移除：{removed}");    // 拿到被删的值做后续处理
Console.WriteLine(map.TryRemove(1, out _));  // False，状态无变化

// 条件更新：先读旧值、判断业务条件、再写回（Try 家族与索引器配合）
if (map.TryGetValue(2, out string? current) && current.Length > 0)
    map[2] = current + "·已审核";
```

## 15. BCL 里的 Try 变体与命名约定

「Try」在 .NET 里是一个**稳定约定**：看到 `Try` 开头基本可以预期「返回 `bool`、用 `out` 带结果、失败不抛异常」，但结果参数的位置与附加参数不固定。常见变体：`int.TryParse` / `decimal.TryParse`（解析）、`Dictionary.TryGetValue`（查找）、`HashSet<T>.TryGetValue`（拿集合里实际存着的等价对象）、`CollectionExtensions.TryAdd` / `TryUpdate`（写入）、`Queue<T>.TryDequeue` / `Stack<T>.TryPop` / `TryPeek`（消费）、`Enumerable.TryGetNonEnumeratedCount`（不枚举就能拿到 Count 时返回 true）、`Utf8Formatter.TryFormat` / `Span<T>.TryCopyTo`（零分配写入缓冲区）、`ConcurrentDictionary.TryRemove`。

`TryGetNonEnumeratedCount` 这类「优化型 Try」很实用：能白拿 Count 就避免一次 `Count()` 枚举，不能就老实枚举，失败不是错误而是「走慢路径」。别把所有失败都当成异常，也别把 `Try` 方法包装成抛异常的辅助方法——那等于把约定反过来用。

```csharp
IEnumerable<int> source = new List<int> { 1, 2, 3 };
if (source.TryGetNonEnumeratedCount(out int count))
    Console.WriteLine($"无需枚举：{count}");       // 3
else
    Console.WriteLine($"枚举后：{source.Count()}");

var buffer = new char[8];
if (125.50m.TryFormat(buffer.AsSpan(), out int written,
        provider: CultureInfo.InvariantCulture))
    Console.WriteLine(new string(buffer, 0, written));   // 125.50，无中间字符串分配

var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ABC" };
if (set.TryGetValue("abc", out string? actual))
    Console.WriteLine(actual);                          // ABC，拿到集合里存的原值
```

## 16. 综合：批量导入解析器

把 `TryParse` 家族、卫语句链、多层 `TryGetValue`、自定义 `TryXxx`、`TryAdd` 的原子性合成公司里常见的 CSV/接口批量导入：逐行解析、逐行给结果（成功数/跳过数/原因），**不因一条脏数据中断整批**，不抛异常当流程控制，金额用 `decimal` 带 `m`、可空写 `T?`。

```csharp
using System.Globalization;

public record ImportRow(string? IdText, string? Title, string? AmountText);
public record ImportOutcome(int Succeeded, int Skipped, IReadOnlyList<string> Errors);

static ImportOutcome Import(
    IReadOnlyList<ImportRow> rows,
    Dictionary<int, decimal> store)
{
    int ok = 0, skipped = 0;
    var errors = new List<string>();

    for (int i = 0; i < rows.Count; i++)
    {
        var row = rows[i];
        if (!int.TryParse(row.IdText, out int id) || id <= 0)
        { skipped++; errors.Add($"第 {i + 1} 行：Id 无效"); continue; }

        if (string.IsNullOrWhiteSpace(row.Title))
        { skipped++; errors.Add($"第 {i + 1} 行：标题为空"); continue; }

        if (!decimal.TryParse(row.AmountText, NumberStyles.Number,
                CultureInfo.InvariantCulture, out decimal amount))
        { skipped++; errors.Add($"第 {i + 1} 行：金额格式错误"); continue; }

        if (amount < 0m || amount > 1_000_000m)
        { skipped++; errors.Add($"第 {i + 1} 行：金额超出范围"); continue; }

        if (!store.TryAdd(id, amount))        // 原子性：重复 Id 不覆盖原值
        { skipped++; errors.Add($"第 {i + 1} 行：Id {id} 重复"); continue; }

        ok++;
    }
    return new ImportOutcome(ok, skipped, errors);
}

var rows = new List<ImportRow>
{
    new ImportRow("1", "报价 A", "1,234.50"),
    new ImportRow("2", "报价 B", "abc"),
    new ImportRow("2", "报价 C", "50.00"),
    new ImportRow("x", "报价 D", "10.00"),
};

var store = new Dictionary<int, decimal>();
ImportOutcome result = Import(rows, store);
Console.WriteLine($"成功 {result.Succeeded}，跳过 {result.Skipped}");
foreach (string e in result.Errors) Console.WriteLine(e);
Console.WriteLine(store.TryGetValue(1, out decimal a) ? a : 0m);   // 1234.50
```

## 17. 综合：从原理反推写法 / 边界与失败结果

把前面 16 节的机制反推成一条可判断的规则链。`out` 是**别名传递**、不是堆分配：CLR 把调用方局部变量的地址传给被调方，被调方直接写那块栈空间，因此 `TryGetValue` / `TryParse` 比「先查一次再取一次」少一趟哈希或解析，也没有装箱成本；但 `out` 参数要求**确定性赋值** —— 被调方法在每条返回路径上都必须给 `out` 赋值，否则编译不通过，这正是「失败时 `out` 必为 `default(T)`」由语言规则保证、而不是靠实现者自觉的原因。异常路径的成本则高得多：抛出时会收集堆栈、做两遍栈展开、进入 CLR 的异常处理管线，比一次 `TryParse` 贵几个数量级，所以判据不是「异常能不能用」，而是「这个失败是否在预期内」：用户输入非法、键不存在、格式不符属于预期内，用 Try；文件被删、连接断开、程序状态被破坏属于意外，才让异常冒泡。

再反推组合写法：多层 `TryXxx` 用**卫语句链**逐层下降，别把布尔结果套进三层嵌套 `if`；`Try` 方法必须**原子** —— 返回 `false` 时不能留下部分修改（先全部校验通过、再一次性写入），否则调用方拿到 `false` 却已经改了状态，比异常更难排查；自己写 `TryXxx` 时命名遵循 BCL 约定（`bool TryXxx(输入..., out T result)`），`result` 只在成功时有效，失败给 `default` 且**不附带错误消息**（需要原因时返回枚举或结果对象，别把 `out string error` 塞进签名）；`TryParse` 要显式传 `NumberStyles` 与 `InvariantCulture`，否则同一段导入脚本在不同区域设置的机器上会把 `1,234.50` 解析成不同结果。对标 TS 的 `Number()` / `parseInt()` 返回 `NaN`，C# 把「成败」与「值」分开，好处是值类型也能用、且能区分「键存在但值为 0」与「键不存在」。

```csharp
// 从原理反推的一屏速查：卫语句链 + 原子 Try + 每条边界给确定结果
public static class ImportGuards
{
    // 原子 TryXxx：失败时 store 完全不变；out 在每条返回路径都被赋值
    public static bool TryAddLine(string idText, string amountText,
                                  Dictionary<int, decimal> store,
                                  out int newId)
    {
        newId = 0;
        if (!int.TryParse(idText, System.Globalization.NumberStyles.Integer,
                          System.Globalization.CultureInfo.InvariantCulture,
                          out int id)) return false;            // 失败：newId 保持 0
        if (store.ContainsKey(id)) return false;               // 重复键：预期内失败
        if (!decimal.TryParse(amountText, System.Globalization.NumberStyles.Number,
                              System.Globalization.CultureInfo.InvariantCulture,
                              out decimal amount)) return false;
        if (amount <= 0m) return false;                        // 业务边界：金额必须为正

        store[id] = amount;                                  // 所有校验通过后才写入
        newId = id;
        return true;
    }

    // 卫语句链：每层只处理一种失败，主流程保持一层缩进
    public static string Describe(string? idText, string? amountText,
                                  Dictionary<int, decimal> store)
    {
        if (string.IsNullOrWhiteSpace(idText)) return "缺少编号";
        if (string.IsNullOrWhiteSpace(amountText)) return "缺少金额";
        if (!int.TryParse(idText, out int id)) return "编号格式不合法";
        if (!store.TryGetValue(id, out decimal existing)) return "编号不存在";
        if (!decimal.TryParse(amountText,
                System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture,
                out decimal incoming)) return "金额格式不合法";
        if (incoming <= 0m) return "金额必须为正";
        return $"编号 {id} 原 {existing:N2} 新 {incoming:N2}";
    }
}

var store = new Dictionary<int, decimal> { [1] = 1234.50m };
Console.WriteLine(ImportGuards.TryAddLine("2", "50.00", store, out int id)); // True
Console.WriteLine(ImportGuards.TryAddLine("2", "60.00", store, out int dup)); // False
Console.WriteLine(store.Count);                       // 2：false 时状态未变（原子性）
Console.WriteLine(ImportGuards.Describe(null, "10", store));      // 缺少编号
Console.WriteLine(ImportGuards.Describe("x", "10", store));       // 编号格式不合法
Console.WriteLine(ImportGuards.Describe("1", "abc", store));      // 金额格式不合法
Console.WriteLine(ImportGuards.Describe("1", "0", store));        // 金额必须为正
Console.WriteLine(ImportGuards.Describe("1", "2000", store));    // 编号 1 原 1234.50 新 2000.00
```

边界与失败结果清单：`null` / 空白输入 → 对应文案，不进解析；格式不合法 → `false` + `default(T)`（`0` / `0m` / `null`）；键不存在 → `false` + 文案「编号不存在」；重复键 → `false`，且**不覆盖**也不插入；金额 ≤ 0 → `false`；区域设置差异 → 用 `InvariantCulture` 固定结果；`Try` 返回 `false` 后 `out` 值无业务含义，调用方绝不能再读它做判断；自己实现的 `TryXxx` 若某条路径漏赋值 `out` → 编译错误 CS0177，属于编译期保证；只有「意外」才抛异常，且一旦抛出就说明调用方的假设被破坏，应在最外层统一记录而不是逐层吞掉。这套结果与 Day 1 的 `TryParse`、Day 4 的 `TryGetValue`、Day 12 的状态码、Day 15 的 `DeleteOutcome` 是同一套「失败结果的明确值」标准在 API 设计层的收口。
