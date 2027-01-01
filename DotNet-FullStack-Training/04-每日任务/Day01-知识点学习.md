# Day 1 知识点：C# 类型、条件、循环、订单金额计算器

## 1. 值类型与引用类型：赋值时到底复制了什么

C# 的类型系统第一刀切在**值类型**与**引用类型**上。`int`、`decimal`、`bool`、`char`、`DateTime`、结构体是值类型，变量里直接装着数据；`string`、数组、类是引用类型，变量里装的是「对象在托管堆上的引用」。所以 `int a = 1; int b = a; b = 2;` 之后 `a` 仍是 1 —— 赋值复制了值的副本；而 `string s = "A"; string t = s; t = "B";` 里 `t` 被改成指向另一个对象，`s` 没跟着变，因为改的是引用本身而不是堆上的对象。

底层机制上，局部变量通常在栈帧里（或被 JIT 优化进寄存器），引用类型的对象在托管堆，由 GC 负责回收；值类型**内联在它声明的位置**：作为局部变量就在线上，作为引用类型的字段就在堆上对象内部。这一点决定了后面所有关于「改了会不会影响别处」的判断：值类型赋值天然隔离，引用类型要问「改的是引用还是引用指向的对象」。对标 TS，TS 里对象赋值一律是引用、没有 struct 概念，也没有「赋值复制整块数据」这回事，C# 里 `decimal` 这类值类型参数传进方法默认就是复制一份。

```csharp
int quantity = 3;
int copy = quantity;          // 值类型：复制一份数据
copy = 9;
Console.WriteLine(quantity);  // 3，不受影响

string customer = "张三";
string alias = customer;     // 引用类型：复制的是引用
alias = "李四";              // 让 alias 指向新对象，customer 不变
Console.WriteLine(customer);  // 张三

decimal[] amounts = [10.50m, 20.00m];   // 数组本身是引用类型
decimal[] same = amounts;
same[0] = 99.00m;
Console.WriteLine(amounts[0]);          // 99.00，同一个数组对象被改了

// 想改引用本身，两边互不影响
same = [1.00m];
Console.WriteLine(amounts[0]);          // 99.00，amounts 仍指向原数组
```

## 2. `decimal` 与金额：为什么不能用 `double`

金额一律 `decimal`，字面量带 `m`。`decimal` 是 128 位**十进制**浮点（1 位符号、96 位整数部分、按 10 的幂缩放），因此 `0.1m + 0.2m == 0.3m` 成立；`double` / `float` 是 IEEE 754 二进制浮点，0.1 在二进制里是无限循环小数，只能存近似值，`0.1 + 0.2` 得到 `0.30000000000000004`。对账、合计、折扣计算里这种误差会累积，且「相等比较」会莫名其妙失败。

代价要讲清：`decimal` 运算比 `double` 慢一个量级（没有专门的硬件浮点指令，走软件实现），占 16 字节；但金额场景正确性优先，且这个量级的算术在业务代码里从来不是瓶颈。`decimal` 精度和标度会影响除法与四舍五入：`decimal` 保留标度，`1.00m / 3` 得到 `0.333333...`（舍入到 28 位有效数字），业务上要自己决定「保留到分」的时机，通常用 `Math.Round(x, 2, MidpointRounding.AwayFromZero)`，别在中途每一步都舍入，否则多步折扣会放大偏差。对标 TS 只有 `number`（双精度浮点），没有内置十进制类型，这是后端金额代码最容易照搬前端经验翻车的地方。

```csharp
decimal unitPrice = 268.50m;
int count = 3;
decimal total = unitPrice * count;                       // 805.50
decimal discount = total * 0.88m;                        // 708.84
decimal rounded = Math.Round(discount, 2, MidpointRounding.AwayFromZero);

double a = 0.1 + 0.2;
Console.WriteLine(a);                                    // 0.30000000000000004
Console.WriteLine(a == 0.3);                              // False：二进制浮点的坑
Console.WriteLine(0.1m + 0.2m == 0.3m);                  // True：十进制浮点
Console.WriteLine($"{total} / {discount} / {rounded}");  // 805.50 / 708.84 / 708.84

// 反例：每一步都舍入会放大偏差
decimal bad = Math.Round(Math.Round(total * 0.88m, 2) * 1.1m, 2);
decimal good = Math.Round(total * 0.88m * 1.1m, 2);
Console.WriteLine($"{bad} vs {good}");
```

## 3. 整数、溢出与 `checked`：边界不是靠运气

`int` 是 4 字节有符号，范围 `-2147483648 ~ 2147483647`；`long` 8 字节；`short` 2 字节；`byte` 1 字节无符号。C# 默认**算术溢出不检查**（为性能），`int.MaxValue + 1` 静默回绕成 `int.MinValue`；`checked` 块或 `checked(...)` 表达式会让溢出抛 `OverflowException`，`unchecked` 强制回绕。项目里对「数量 × 单价」这类可能溢出的计算要么提前用 `long` / `decimal` 抬类型，要么显式 `checked` 把意外变成可诊断的失败，而不是让一个负数金额流进数据库。

整数除法也属边界：`5 / 2` 得 `2`（截断），`5 % 2` 得 `1`；除数为 0 抛 `DivideByZeroException`，而 `decimal` 同样如此（不像 `double` 会得到 Infinity）。`int` 到 `decimal` 是隐式转换（无精度损失），`decimal` 到 `int` 必须显式且会截断小数，这两条转换规则决定了「把金额转成整数分」时要不要先 `Math.Round`。对标 TS 一切数字都是双精度，不存在整数溢出回绕，也没有 `checked` 概念。

```csharp
int max = int.MaxValue;
Console.WriteLine(max + 1);                 // -2147483648：静默回绕

try
{
    int boom = checked(max + 1);            // 显式检查
}
catch (OverflowException)
{
    Console.WriteLine("数量溢出，应改用 long 或 decimal");
}

int qty = 5;
decimal price = 19.99m;
decimal safe = (decimal)qty * price;        // 先抬类型再乘，避免 int 溢出
Console.WriteLine($"{qty / 2} / {qty % 2} / {safe}");

decimal cents = Math.Round(safe * 100m, 0);  // 转成「分」前先明确舍入
int centsAsInt = (int)cents;                // 显式转换，故意截断小数
Console.WriteLine(centsAsInt);
```

## 4. 字符串：不可变、内插与比较

`string` 是引用类型但**不可变**：`s += "x"` 不是修改原字符串，而是分配新对象再让变量指向它，循环里反复拼接会产生大量临时对象和 GC 压力，业务上批量拼字符串要用 `StringBuilder`（后续集合章节会展开）。编译器对字面量做**字符串驻留**（interning），相同字面量可能指向同一对象，所以 `string` 的 `==` 虽然被重载为**按值比较**，也不该依赖引用相等去判断业务相等。

内插字符串 `$"{name} 共 {count} 单"` 编译后是 `string.Format` 风格的格式化，可以带格式说明符 `$"{total:N2}"`（千分位、两位小数）或对齐 `$"{name,10}"`。比较要显式给规则：`StringComparison.OrdinalIgnoreCase` 适合编号、状态码这类机器字符串，`StringComparison.CurrentCulture` 适合给用户看的排序；`string.Equals(a, b, rule)` 比 `a.ToUpper() == b.ToUpper()` 更可靠，后者依赖当前区域设置且有额外分配。对标 TS 的模板字符串和 `===`，C# 的 `==` 已被重载为值比较，这一点更接近直觉，但区域性问题 TS 里没有。

```csharp
string orderNo = "SO-20260105-0001";
string label = $"订单 {orderNo} 金额 {total:N2}";   // 内插 + 格式说明符
Console.WriteLine(label);

string input = "  so-20260105-0001 ";
bool sameNo = string.Equals(input.Trim(), orderNo,
                            StringComparison.OrdinalIgnoreCase);
Console.WriteLine(sameNo);                          // True

// 反例：循环拼接产生大量临时字符串
string bad = "";
for (int i = 0; i < 5; i++) bad += i.ToString();   // 5 次分配
Console.WriteLine(bad);

var sb = new System.Text.StringBuilder();
for (int i = 0; i < 5; i++) sb.Append(i);
Console.WriteLine(sb.ToString());                   // 同一块缓冲区内追加
```

## 5. 可空值类型 `T?` 与 `null`：区分「没有」和「零」

`Nullable=enable` 下，引用类型默认不可为 null，要写 `string?`；值类型默认不可为 null，`int?` / `decimal?` 是 `Nullable<T>` 的语法糖，内部是 `HasValue` + `T value` 两个字段，所以可空值类型**仍然没有额外的堆分配**。`null` 表示「没有值」，和 `0` / `0m` / `""` 是完全不同的业务状态：折扣未填写与折扣为 0，对账含义相反。

取值的三种写法要分清：`??` 给兜底值、`?.` 安全访问成员、`GetValueOrDefault()` 给 `T` 的默认值。直接 `.Value` 在 `HasValue == false` 时抛 `InvalidOperationException`，**不要用异常当流程控制**，业务上应先判断再取值并给出明确结果。对标 TS 的 `?` / `??`，C# 的可空引用是编译期静态分析（会出警告，不是运行时保证），而 TS 的 strictNullChecks 也是编译期；差别在于 C# 有「值类型可空」这条 TS 完全没有的路径。

```csharp
decimal? discountRate = null;          // 未填写，不是 0
decimal rate = discountRate ?? 0m;     // 兜底成 0m，明确结果
Console.WriteLine($"{discountRate.HasValue} / {rate}");

string? remark = null;
int len = remark?.Length ?? 0;        // 安全访问 + 兜底
Console.WriteLine(len);                // 0

// 反例：用异常当流程控制
// decimal forced = discountRate.Value;   // 抛 InvalidOperationException

if (discountRate is decimal d)        // 模式匹配取值，失败走 else
    Console.WriteLine($"实际折扣 {d}");
else
    Console.WriteLine("无折扣，按原价结算");
```

## 6. `if` / `else` 与短路求值：分支的代价与顺序

`if` 的条件必须是 `bool`，C# **没有** JS 那种真值/假值转换：写 `if (count)` 直接编译失败，必须写 `if (count > 0)`。这是刻意的类型安全设计，避免 `0` / `""` / `null` 被静默当成 false。`&&`、`||` 是**短路**求值：左边已能定结果就不计算右边，因此可以把「先判空、再用值」和「便宜的判断放前面」写进同一个表达式；`&`、`|` 对 `bool` 是非短路的（对整数是按位运算），业务判断里一律用 `&&` / `||`。

多分支要按「先排除失败、再走主流程」排布（guard clause），而不是层层嵌套：异常输入先返回明确结果，主逻辑保持一层缩进，可读性和后续加校验都更好。短路顺序还有性能含义：把开销大的检查（字符串解析、内存查找）放在开销小且更容易为 false 的判断之后。对标 TS，`&&` / `||` 会返回操作数本身而不是布尔值，C# 里它们**只返回 bool**，别照抄前端 `const name = input && input.name` 的写法。

```csharp
int count = 3;
decimal price = 268.50m;
bool isVip = true;

// 短路：先判空/便宜条件，再做贵判断
if (count > 0 && price > 0m && isVip)
{
    decimal vipTotal = count * price * 0.9m;
    Console.WriteLine($"VIP 合计 {vipTotal:N2}");
}
else
{
    Console.WriteLine("参数不合法或非 VIP，按原价");     // 明确的失败结果
}

// guard clause：先排除失败，主流程不嵌套
decimal? inputAmount = null;
if (inputAmount is null) { Console.WriteLine("金额缺失"); return; }
if (inputAmount <= 0m)   { Console.WriteLine("金额必须为正"); return; }
Console.WriteLine($"有效金额 {inputAmount:N2}");

// 反例：if (count) —— C# 不允许非 bool 条件，编译错误 CS0029
```

## 7. `switch` 表达式与模式：多分支选型

`switch` 语句适合有副作用的多分支，`switch` **表达式**（`x switch { ... => ... }`）适合「按输入算出一个值」，它必须穷尽所有情况，通常用 `_ =>` 兜底，编译器会检查遗漏（对枚举尤其有用），这是比一串 `if/else if` 更难漏分支的写法。传统 `switch` 语句的 `case` 需要 `break` / `return`，C# 不允许贯穿到下一个 case（消除了 C/Java 里忘写 break 的经典 bug）。

模式匹配让 `switch` 不只比常量：`is int n`、`is >= 1000`、`is null`、属性模式都能用。业务上「订单状态 → 展示文案」「金额区间 → 折扣率」这类映射用 switch 表达式，比三层嵌套 `if` 更好核对；但**取值规则由需求确定**，讲义只演示分支组织方式，不替业务定义状态枚举（枚举是后续主题）。

```csharp
decimal amount = 1250.00m;

string tier = amount switch
{
    >= 1000m => "大单",
    >= 200m  => "常规",
    > 0m     => "小额",
    _        => "无效金额"           // 兜底，穷尽性要求
};
decimal discount = tier switch
{
    "大单" => 0.85m,
    "常规" => 0.95m,
    _      => 1.00m
};
Console.WriteLine($"{tier} 折扣 {discount}");

// 属性/类型模式：处理 object 形态的输入
object raw = "SO-20260105-0001";
string text = raw switch
{
    string s when s.StartsWith("SO-") => $"订单号 {s}",
    int n                             => $"编号 {n}",
    null                              => "空输入",
    _                                 => "未知类型"
};
Console.WriteLine(text);
```

## 8. 循环选型：`for` / `while` / `foreach` 与终止条件

三种循环对应三种已知条件：**已知次数**用 `for`（初始化/条件/迭代集中在一行，便于审查终止条件）；**未知次数、按条件停**用 `while`；**至少执行一次**用 `do-while`；**遍历序列且不关心下标**用 `foreach`（数组同样支持，本讲只用数组字面量做载体，集合 API 留给 Day 4）。`break` 跳出、`continue` 跳过本轮，嵌套循环里不要靠它们表达复杂业务，先化简条件。

原理上循环体在 IL 里是无条件跳转 `br` 加条件分支，`for` 与 `while` 编译结果几乎一样；真正影响性能的是**循环体里的分配**（字符串拼接、装箱）而不是循环语法本身。边界错误集中在三处：`<` 与 `<=` 差一个、空序列时循环体不执行（结果应给明确默认值而不是异常）、累加器初值类型（`int` 累加器装 `decimal` 会丢精度）。对标 TS 的 `for...of` / `forEach`，C# 的 `foreach` 走 `IEnumerable` 迭代器，Day 4/6 会展开版本校验与延迟执行。

```csharp
decimal[] amounts = [268.50m, 399.00m, 125.80m, 860.25m, 74.90m];

decimal sum = 0m;                       // 累加器与元素同类型，不丢精度
int bigCount = 0;
for (int i = 0; i < amounts.Length; i++)   // 已知次数：i < Length，别写 <=
{
    if (amounts[i] >= 1000m) bigCount++;
    sum += amounts[i];
}
Console.WriteLine($"合计 {sum:N2} 大单 {bigCount}");

// 未知次数：按条件停，并给最大尝试次数兜底，避免死循环
int retry = 0;
while (retry < 3)
{
    retry++;
    if (retry == 2) continue;           // 跳过本轮
    Console.WriteLine($"第 {retry} 次尝试");
}

// 遍历不关心下标
foreach (decimal a in amounts)
    if (a < 100m) Console.WriteLine($"小额 {a:N2}");

// 空序列：循环体不执行，结果必须是明确默认值 0m，不抛异常
decimal[] none = [];
decimal emptySum = 0m;
foreach (decimal a in none) emptySum += a;
Console.WriteLine(emptySum);           // 0
```

## 9. 综合：订单金额计算器

把前面 8 节合成一条真实业务链路：输入一组单价与数量、可选折扣率、客户等级，输出合计、大单标记、可读文案与失败结果。要点是**每一步的边界都有明确结果**：空输入返回 `0m` 与「无明细」，非法数量跳过并计入提示，没有折扣按原价，金额始终 `decimal`，最后才做一次舍入。

这里刻意不使用方法、类、集合 API、LINQ —— 这些是 Day 2–6 的主题，本讲只用顶层语句把类型、条件、循环三件事练到能独立算对一笔账。失败分支返回可读文案而不是抛异常，和模板「失败结果的明确值」一致；`checked` 用于数量×单价可能溢出的位置，把静默回绕变成可诊断结果。

```csharp
// 教学用：顶层语句，不引入方法/类/集合/LINQ
decimal[] unitPrices = [268.50m, 399.00m, 125.80m, 860.25m, 74.90m];
int[] quantities    = [1, 2, 0, -1, 3];
decimal? discountRate = null;         // 未填写
bool isVip = true;
int skipped = 0;

decimal gross = 0m;
for (int i = 0; i < unitPrices.Length; i++)
{
    decimal price = unitPrices[i];
    int qty = quantities[i];

    // guard：非法明细跳过并计数，不抛异常、不污染合计
    if (qty <= 0 || price <= 0m) { skipped++; continue; }

    // 先抬类型再乘，checked 把溢出变成可诊断失败
    decimal line;
    try { line = checked((decimal)qty * price); }
    catch (OverflowException) { skipped++; continue; }
    gross += line;
}

decimal rate = discountRate ?? 1.00m;
if (isVip) rate *= 0.95m;             // VIP 叠加，仍在中途不舍入
decimal payable = Math.Round(gross * rate, 2, MidpointRounding.AwayFromZero);

string tier = payable switch
{
    >= 1000m => "大单",
    >= 200m  => "常规",
    > 0m     => "小额",
    _        => "无有效明细"
};
string result = unitPrices.Length == 0
    ? "无明细：合计 0.00"
    : $"毛额 {gross:N2} 折后 {payable:N2} 分档 {tier} 跳过 {skipped} 行";

Console.WriteLine(result);
```

## 10. 类型转换原理：隐式、显式与 `TryParse`

转换分三类：**隐式**（不会丢信息，编译器自动做，如 `int → long → decimal`）、**显式**（可能丢信息，必须写 `(int)x`，如 `decimal → int` 截断小数）、**非类型系统的转换**（字符串到数值，靠 `Parse` / `Convert` / `TryParse`）。隐式/显式的分界是「是否可能静默丢数据」，这解释了为什么 `decimal` 转 `double` 要显式而 `int` 转 `decimal` 不用。

`int.Parse` 失败抛 `FormatException` / `OverflowException`；`int.TryParse` 返回 `bool` 并用 `out` 带出结果，失败时把 `out` 设为 `default(int)` 即 `0`。业务输入一律用 `TryParse`：用户输入非法是**预期内**的分支，不是异常；异常开销高（捕获、堆栈展开）且打断了正常的控制流。注意 `decimal.TryParse` 受当前区域设置影响（小数点是 `.` 还是 `,`），处理外部数据要显式传 `CultureInfo.InvariantCulture` 与 `NumberStyles`。对标 TS 的 `parseInt` / `Number()`，JS 失败给 `NaN` 而不是布尔结果，C# 的 `TryXxx` 模式把「成败」和「值」显式分开（后续有专门专题）。

```csharp
int n = 5;
decimal d = n;                  // 隐式：无精度损失
int back = (int)268.50m;         // 显式：截断成 268
Console.WriteLine($"{d} / {back}");

string? raw = "abc";
if (decimal.TryParse(raw, System.Globalization.NumberStyles.Number,
                     System.Globalization.CultureInfo.InvariantCulture,
                     out decimal parsed))
{
    Console.WriteLine($"解析成功 {parsed:N2}");
}
else
{
    Console.WriteLine("解析失败：按 0.00 处理");   // 明确失败结果，不抛异常
}

// 反例：把预期内失败交给异常
// decimal forced = decimal.Parse("abc");   // 抛 FormatException
```

## 11. 条件求值与执行顺序原理：为什么短路能防崩

`&&` / `||` 在 IL 里编译成条件跳转 `brfalse` / `brtrue`，右侧表达式是一段**只有跳转过去才会执行**的代码块，这就是短路的物理含义；`&` / `|` 对布尔则是先两侧都求值再按位合并，所以 `s != null && s.Length > 0` 安全，写成 `s != null & s.Length > 0` 会在 `s` 为 null 时抛 `NullReferenceException`。同理 `?.` 编译成「先判空、为 null 直接把结果设为 null 并跳过后续取值」。

`switch` 表达式的编译结果通常是跳转表（整型/枚举密集取值）或一串比较，编译器会按常量分布选择策略；条件运算符 `?:` 只计算被选中的那一支。理解这些「跳过执行」的机制，就能推出一条通用判断：**任何依赖「前面条件成立」才安全的表达式，必须放在短路运算符的右侧或分支体内**，不能靠 `&`、`|` 或先求值到临时变量的方式绕过。这也解释了第 9 课 SQL 里 `WHERE` 三值逻辑与 C# `bool` 的差异：C# 只有 true/false，没有 UNKNOWN，null 判断必须显式写。

```csharp
string? maybe = null;

bool safe = maybe is not null && maybe.Length > 0;    // False，右侧不执行
Console.WriteLine(safe);

// 反例对照：非短路会真的求值右侧
// bool crash = maybe is not null & maybe.Length > 0;  // NullReferenceException

int? qty = null;
decimal finalQty = qty is > 0 ? (decimal)qty.Value : 0m;   // ?: 只算选中支
Console.WriteLine(finalQty);

// 短路顺序还决定开销：便宜且更容易失败的判断放前面
bool ok = qty is > 0 && decimal.TryParse("268.50", out decimal p) && p > 100m;
Console.WriteLine(ok);        // False，TryParse 根本没执行
```

## 12. 最后. 综合：从原理反推写法 / 边界与失败结果

把前 11 节的机制逐条反推成写法：`decimal` 是十进制浮点 → 金额一路 `decimal` 且只在最后舍入一次；值类型赋值复制 → 累加器要 `0m` 起步且类型匹配，别用 `int` 装 `decimal`；`string` 不可变 → 批量拼接用 `StringBuilder`；短路是跳转 → 判空必须放 `&&` 左侧；`TryParse` 是布尔 + `out` → 外部输入不抛异常；`switch` 表达式要求穷尽 → 一定写 `_ =>` 兜底；可空值类型是 `HasValue + value` → 用 `??` 或模式取值，别碰 `.Value`。

再看边界清单与它们各自**明确的失败结果**：空输入 → 合计 `0m` + 文案「无明细」；数量 ≤ 0 或单价 ≤ 0 → 跳过该行并计数；溢出 → `checked` 捕获后跳过并计数；折扣未填 → `?? 1.00m` 按原价；解析失败 → `0.00` 兜底文案；金额为 0 → 分档「无有效明细」；`null` 字符串 → `?.` + `?? 0`。没有一条靠异常传播出去，也没有一条静默产出错误金额 —— 这就是「失败结果的明确值」在类型与流程层面的落地，也是后面 Day 2（异常）、Day 6（异步失败分支）、Day 12（状态码）、Day 15（数据库失败分支）反复出现的同一套判断标准。

```csharp
// 从原理反推的最终形态：每条边界都有确定结果，金额只在末尾舍入一次
decimal[] prices = [268.50m, 399.00m, 0m, -1m];
int[] qtys      = [1, 2, 5, 1];
decimal? rate   = null;
int bad = 0;
decimal gross = 0m;

for (int i = 0; i < prices.Length; i++)
{
    if (prices[i] <= 0m || qtys[i] <= 0) { bad++; continue; }  // guard：跳过
    gross += (decimal)qtys[i] * prices[i];                       // 先抬类型
}

decimal effective = rate ?? 1.00m;                                // 可空兜底
decimal payable = Math.Round(gross * effective, 2, MidpointRounding.AwayFromZero);
string label = payable switch                                      // 穷尽 + 兜底
{
    >= 1000m => "大单",
    >= 200m  => "常规",
    > 0m     => "小额",
    _        => "无有效明细"
};

string? external = "not-a-number";
decimal parsedRate = decimal.TryParse(external,
    System.Globalization.NumberStyles.Number,
    System.Globalization.CultureInfo.InvariantCulture, out decimal pr) ? pr : 0m;

Console.WriteLine($"毛额 {gross:N2} 应付 {payable:N2} 分档 {label} 跳过 {bad} 解析折扣 {parsedRate}");
Console.WriteLine(prices.Length == 0 ? "无明细：合计 0.00" : "计算完成");
```
