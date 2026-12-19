# Day 2 学习计划与知识点讲义

> 生成时间：2026-12-17
> 状态：**计划与讲义已输出，等待确认后实施**。本轮未修改任何代码、未创建项目、未执行数据库操作。
> 依据：`01-学习路线/60天学习计划.md`（Day 2）、`04-每日任务/每日任务清单.md`（Day 2）、`02-课程教材/C01-CSharp基础.md` §2 与练习 2/5、`06-Codex规范/01-每日课程执行提示词.md`、`06-Codex规范/AGENTS.md`、`README.md` §7。

---

## 0. 前置状态与风险（实证，不假设）

| 项 | 现状 | 证据 / 影响 |
|---|---|---|
| Day 0 | 已完成 | `环境基线报告.md`，`dotnet build api -warnaserror` 0 警告 0 错误 |
| Day 1 教学 | 已讲解、语法实验代码跑通 | `practice/Day01OrderCalculator/Program.cs`：double/decimal 对比、集合表达式 `[1,2,3,4,-1,-3]`、foreach + if/else + 字符串插值 |
| **Day 1 作业** | **未完成** | 缺「订单金额计算器」业务部分（decimal 单价 × int 数量、3 条明细逐行打印、负数拒绝、累加合计）、正常 + 非法两次手工验证、独立验收题、`05-学习记录/` 下的学习记录 |
| 练习项目 | `practice/Day01OrderCalculator/`，`net10.0`，控制台模板，无 NuGet 依赖 | `Day01OrderCalculator.csproj`（`ImplicitUsings` / `Nullable` 开启） |
| `api/` | 模板骨架，本轮不动 | Day 11 起才处理 WeatherForecast；Day 14 才接数据库 |
| 环境约束 | SDK 11.0.101，目标框架 `net10.0`，代理 502、`api.nuget.org` 不可达 | Day 2 只用控制台模板 + BCL，**不需要还原任何新包**；`NuGetAudit` 相关处置已在 Day 0 定案，不重复折腾 |
| Git | `main` 领先 origin 1 个提交；`api/`、`practice/` 未跟踪 | 本轮不提交、不改 `.gitignore` |

**最大风险：Day 1 未通过完成定义就进入 Day 2。** `README.md` §7 规定一天必须同时满足 5 条才算完成，`60天学习计划.md` 明确「遇到基础薄弱点允许延长，不要为了赶日期跳过验收」。Day 2 的方法拆分正好以 Day 1 的订单计算逻辑为素材，所以推荐把 Day 1 收尾作为 Day 2 的前置 20 分钟，而不是跳过。

---

## 1. 今日目标与边界

### 目标（来自路线原文）
> Day 2：方法、参数、返回值、异常；拆分计算逻辑并处理非法输入。

对应任务清单：`Day 2：方法、参数、异常；输入校验`；对应 C01 §2 与练习 2、5。

### 完成今天后，你应该能
1. 说清方法签名里每一部分的含义（`static`、返回类型、参数、`void`、局部变量作用域）；
2. 把一段过程式代码拆成职责单一、可单独调用的方法；
3. 用 `TryParse` + 卫语句做输入校验，用 `throw` + `try/catch/finally` 处理非法输入；
4. 解释「校验放在边界、异常在哪一层捕获」，而不是到处 try/catch；
5. 说出 C# 异常与 TypeScript / JavaScript 错误处理的关键差异。

### 明确不在今天范围（避免超前）
类与对象（Day 3）、List/Dictionary/泛型（Day 4）、接口（Day 5）、LINQ / async（Day 6）、SQL（Day 7–10）、EF Core 与连接串（Day 14）、Swagger（Day 13）、`api/` 目录任何改动、任何 Migration 或数据库操作。

---

## 2. 时间分配

`60天学习计划.md` 的每日建议：20 分钟概念 / 60 分钟自己实现 / 25 分钟运行测试排错 / 15 分钟脱离 AI 解释与记录。

**方案 A（推荐，约 2h20m）**：先花 20 分钟结清 Day 1，再走标准 120 分钟。

| 段 | 时长 | 内容 |
|---|---:|---|
| 前置 | 20 min | 结清 Day 1：订单金额计算器、正常 + 非法两次手工验证、独立验收题、学习记录 |
| 概念 | 20 min | 读本文件 §3，对照 TS/Vue 经验理解方法、参数、异常 |
| 实现 | 60 min | 自己写 §4 的 Step 1–4；不会时只要分步提示，不一次性要完整答案 |
| 验证 | 25 min | `dotnet build -warnaserror`、3 组手工输入、错误场景排错记录 |
| 复盘 | 15 min | 脱离 AI 口述核心概念、完成独立验收题、写 Day 2 学习记录 |

**方案 B（严格 2h）**：若 Day 1 已在课后自行补完，直接走标准 120 分钟。
**方案 C（顺延）**：若 Day 1 未补完且今天只有 2 小时，按路线规则把 Day 2 顺延一天，不跳过验收打勾。

---

## 3. 知识点讲义（对照前端经验）

### 3.1 方法：从 TS 函数到 C# 方法

| TypeScript / Vue | C# | 差异要点 |
|---|---|---|
| `function calc(a: number, b: number): number` | `static decimal Calc(decimal a, int b)` | 类型写在参数名**前**，返回值写在方法名**前** |
| `const f = (x) => x * 2` | `static int Twice(int x) => x * 2;` | 表达式体方法，`.NET` 里没有独立箭头函数语法（Lambda 在 Day 6） |
| 模块顶层直接写语句 | 顶层语句（top-level statements） | Day 1 的 `Program.cs` 就是顶层语句；编译器把它们塞进生成的 `Program.Main` |
| `undefined` / 不写 return | `void` | C# 有 `void`；声明了返回类型就**所有分支都必须返回**，编译器会检查 |
| JS 函数是一等公民 | 方法必须属于类型（类 / 结构 / 局部函数） | C# 没有游离的全局函数；顶层语句里可以声明**局部函数**作为过渡 |

签名拆解（C01 §2 的例子）：

```csharp
static decimal CalculateTotal(decimal unitPrice, int quantity)
{
    if (quantity < 0) throw new ArgumentOutOfRangeException(nameof(quantity));
    return unitPrice * quantity;
}
```

- `static`：属于类型本身，不需要先创建对象就能调用（Day 3 讲实例方法）。顶层语句中调用 `static` 方法要放在一个类型里，或者用局部函数。
- `decimal` / `int`：参数类型 + 返回类型都是**编译期契约**，不是运行时猜测。
- `nameof(quantity)`：取参数名的字符串，重命名参数时不会漏改，比手写字面量 `"quantity"` 安全。
- 局部变量只在 `{}` 块内可见，`if` 里声明的变量出了 `if` 就用不了（与 TS 的块级作用域一致）。

顶层语句 + 局部函数的最小形态（今天的推荐写法，避免过早引入类）：

```csharp
// 顶层语句
decimal result = CalculateLineAmount(125.50m, 3);
Console.WriteLine(result);

// 局部函数：写在顶层语句之后，编译器仍把它当作 Main 内的局部函数
static decimal CalculateLineAmount(decimal unitPrice, int quantity)
{
    return unitPrice * quantity;
}
```

### 3.2 参数与返回值

- **值传递是默认**：`int`、`decimal`、`DateTime`、`bool` 等值类型传的是副本，方法内改参数不会影响调用方；`string` 是不可变引用类型；类实例（Day 3）传的是引用的副本。今天只需知道「改 `decimal` 参数不会回写」，深入放到 Day 3。
- **可选参数 / 命名参数**：`static decimal Calc(decimal price, int qty = 1)` 可写 `Calc(price: 10m)`，对标 TS 的默认参数与对象参数，但 C# 的命名参数按**名字**匹配，顺序可换。
- **`out` 与 TryParse 模式**（今天的重点）：C# 不用「返回 `null` 表示失败」，而常用 `bool TryXxx(..., out T result)`：

```csharp
string input = "abc";
if (!decimal.TryParse(input, out decimal price))
{
    Console.WriteLine("单价不是合法数字");
    return;
}
// 只有解析成功，price 才保证被赋值
```

对照 TS 里 `Number(input)` 得到 `NaN` 需要自己 `isNaN` 判断 —— C# 把「能否解析」和「解析结果」一次返回，编译器还保证 `out` 变量在成功路径上已赋值。
- `ref` / `in` / `params`：Day 2 只需认识，不要在业务代码里炫技。`checked` 可让溢出抛 `OverflowException`（`decimal` 溢出默认就抛，不用 `checked`）。

### 3.3 异常：与 TS try/catch 的关键差异

```csharp
try
{
    decimal amount = CalculateLineAmount(price, qty);
    Console.WriteLine($"金额：{amount}");
}
catch (ArgumentOutOfRangeException ex) when (ex.ParamName == "quantity")
{
    Console.WriteLine($"数量非法：{ex.Message}");
}
catch (ArgumentException ex)          // 基类放后面，先具体后一般
{
    Console.WriteLine($"参数错误：{ex.ParamName}");
}
finally
{
    Console.WriteLine("本次计算结束");   // 无论是否异常都会执行
}
```

差异清单：

| 点 | TypeScript / JS | C# |
|---|---|---|
| 抛什么 | 可以 `throw "oops"` 抛任意值 | 只能抛 `Exception` 派生对象 |
| 捕获方式 | 一个 `catch` 自己 `instanceof` 判断 | **多个 `catch` 按异常类型匹配**，从具体到一般，顺序错了编译报错 |
| 过滤 | 无 | `catch (...) when (条件)` 异常过滤器 |
| 编译期检查 | 无 | 不强制声明 throws，但编译器会检查 `void` 之外所有路径都有返回值 |
| 重新抛出 | `throw e`（会丢栈） | `throw;` 保留原始堆栈；`throw ex;` 会重置堆栈（**反模式**） |

常见异常类型（今天会用到前四个）：

| 异常 | 触发场景 |
|---|---|
| `ArgumentException` / `ArgumentOutOfRangeException` | 参数不合法、负数数量 / 负数单价 |
| `FormatException` | `decimal.Parse("abc")`（用 `TryParse` 可避免） |
| `OverflowException` | 数值超出 `decimal` 范围 |
| `InvalidOperationException` | 当前状态下操作不合法（Day 38 状态流转会再用） |
| `NullReferenceException` | 访问 null 引用（`Nullable=enable` 下编译器会提前警告） |

**异常 vs 返回错误码**：校验用户输入这种「可预期的失败」，优先用 `TryParse` / 卫语句在边界拦住；真正意外的情况才抛异常。不要 `catch (Exception) { }` 吞掉异常 —— 那是后面所有排错里最难查的一类问题。

### 3.4 输入校验：卫语句 + 专用异常

```csharp
static decimal CalculateLineAmount(decimal unitPrice, int quantity)
{
    if (quantity < 0)
        throw new ArgumentOutOfRangeException(nameof(quantity), "数量不能为负数");
    if (unitPrice < 0)
        throw new ArgumentOutOfRangeException(nameof(unitPrice), "单价不能为负数");

    return unitPrice * quantity;   // 走到这里，输入一定合法
}
```

要点：先拒绝非法输入再算业务（guard clause），避免层层嵌套 `if`；`throw` 之后的代码不会执行；异常里的 `ParamName` 让调用方能定位是哪个参数错了。
**分层直觉**（为 Day 12 DTO 校验、Day 49 统一异常处理铺垫）：`CalculateLineAmount` 只负责「算 + 拒绝非法参数」，不负责打印、不负责 catch；`try/catch` 放在靠近用户输入的边界（今天的 `Program` 顶层），业务方法保持干净、可测试。

### 3.5 方法职责与可测试性（铺垫 Day 27 / C08）

一个方法尽量只做一件事：把「读输入」「校验」「计算」「打印」分开。这样 Day 27 写 xUnit 时可以直接对 `CalculateLineAmount` 传入边界值断言，而不用模拟控制台。C01 练习 5「将计算逻辑写成可测试的方法」就是今天要达标的点。

### 3.6 与 Day 1 现有代码的具体连接（今天的改造素材）

`practice/Day01OrderCalculator/Program.cs` 里已经出现过、今天要修正的 4 个点：

1. `Console.Write(db3)` 不换行，导致 `0.30000000000000004decimal：0.3` 粘连 → 用 `Console.WriteLine`。
2. `double` 的 `0.1 + 0.2 = 0.30000000000000004`；`decimal` 的 `0.1m + 0.2m = 0.3` → **金额一律 `decimal`**，且字面量必须带 `m`。
3. 负数分支只是打印「不符合条件」，**并没有真正拒绝输入** → 今天改成抛 `ArgumentOutOfRangeException` 并在边界捕获。
4. `d1` / `d2` 是散落在顶层的魔法数字 → 改成方法参数，让计算逻辑可复用、可传不同单价。

---

## 4. 今日最小实现方案（分步提示，不倾倒完整答案）

### 4.1 拟修改文件与影响范围（实施前需确认）

| 操作 | 路径 | 影响 |
|---|---|---|
| 新建（推荐） | `practice/Day02OrderCalculator/`（`dotnet new console -n Day02OrderCalculator -f net10.0`） | 独立控制台项目，无 NuGet 依赖，不影响 Day 1 产物与 `api/` |
| 编辑 | `practice/Day02OrderCalculator/Program.cs` | 唯一需要手写代码的文件 |
| 只读 | `practice/Day01OrderCalculator/Program.cs` | 作为重构前对照，不修改 |
| 新建 | `05-学习记录/Day02-学习记录.md` | 按 `每日学习记录模板.md` 填写 |
| 不改动 | `api/**`、`04-每日任务/每日任务清单.md`（不打勾）、`*.csproj` 依赖、数据库 | 遵循最小改动 |

> 备选：不新建项目，直接在 `practice/Day01OrderCalculator/Program.cs` 上重构。好处是少一个目录，坏处是 Day 1 与 Day 2 的产出无法分别对照。**推荐新建**，在 §7 确认。

### 4.2 分步任务

**Step 0（5 min）** 运行基线：`dotnet run --project practice/Day01OrderCalculator/Day01OrderCalculator.csproj`，确认 Day 1 代码仍能跑；记录实际输出。

**Step 1（15 min）自己先写**：定义一个计算单行金额的方法，签名自己定（提示：返回类型用什么？单价和数量各用什么类型？`static` 需不需要？）。先只做乘法，不加校验。

**Step 2（20 min）加校验**：用卫语句拒绝负数单价和负数数量，抛合适的异常并带上 `nameof`。自己想：两个参数分别该用哪个异常类型？

**Step 3（15 min）加输入边界**：从 `Console.ReadLine()` 读单价与数量，用 `decimal.TryParse` / `int.TryParse` 处理「非数字」「空输入」，在顶层用 `try/catch` 捕获并打印友好信息，`finally` 打印结束提示。

**Step 4（10 min）串起来**：3 条明细循环调用该方法，逐行打印明细金额，累加合计并输出。对照 §3.6 修正 Day 1 的 4 个坑。

**Step 5（验证，25 min）** 三组手工验证必须留证据：
- 正常：`125.50 × 3`、`80 × 2`、`9.99 × 10` → 合计正确；
- 非法数值：单价 `-1` 或数量 `-2` → 捕获到 `ArgumentOutOfRangeException`，程序不崩、信息可读；
- 非法格式：单价 `abc`、空行 → `TryParse` 拦下，不出现 `FormatException` 崩溃。
命令：`dotnet build practice/Day02OrderCalculator/Day02OrderCalculator.csproj -p:NuGetAudit=false -warnaserror`（控制台模板无包，`NuGetAudit` 参数只为与 Day 0 定案保持一致）。

**Step 6（15 min）** 独立验收题（§5）+ 脱离 AI 口述「参数、返回值、异常、TryParse 各自解决什么问题」。

**Step 7** 按模板写 Day 2 学习记录，含验证证据、错误场景、未掌握点、明日计划（Day 3：类、对象、属性、构造函数）。

### 4.3 可验证验收标准

1. `dotnet build -warnaserror` 0 警告 0 错误；
2. 计算逻辑在独立方法里，顶层语句里没有重复的乘法表达式；
3. 负数单价 / 负数数量被拒绝且抛出带 `ParamName` 的异常；
4. `abc` / 空输入被 `TryParse` 拦下，程序以可读提示退出而非崩溃堆栈；
5. 3 组手工验证输出留存，合计金额用 `decimal` 计算且精度正确；
6. 至少记录 1 个真实错误场景（现象 / 根因 / 修复 / 下次如何识别）。

---

## 5. 独立验收题（先不看 AI，答案不写在本文件）

> 写一个 `CalculateDiscount(decimal total, decimal rate)` 方法：
> 1. `total` 不能为负；`rate` 必须在 `0` 到 `1` 之间（含边界），否则抛合适的异常并带 `ParamName`；
> 2. 返回折扣后金额（金额一律 `decimal`）；
> 3. 在顶层读两次用户输入，用 `TryParse` 校验，用 `try/catch` 输出结果或错误提示；
> 4. 用 3 组输入手工验证：正常、`rate = 1.5`、输入非数字；
> 5. 用你自己的话回答：`throw` 放在哪一层、`catch` 放在哪一层，为什么不能把 `try/catch` 写进计算方法内部。

先自己写、自己跑，完成后再对照讲解复盘。

---

## 6. 完成定义（对照 README §7）

一天只有同时满足以下 5 条才算完成，缺任何一条不打勾：
1. 能用自己的话解释当天核心概念（方法签名、参数传递、异常类型匹配、TryParse）；
2. 代码在本地运行成功（含 `dotnet build -warnaserror`）；
3. 至少一个相关测试通过，或有明确的人工验证记录（今天走 3 组手工验证）；
4. 完成当天独立验收题；
5. 在 `05-学习记录/` 留下按模板填写的记录。

Day 2 达标同时贡献于 `07-验收标准/阶段验收清单.md` 阶段 1 的「能独立写类、方法、接口和集合操作」中的**方法**一项，以及 C01 练习 2、5。

---

## 7. 需要确认的事项（确认后才实施代码改动）

1. **Day 1 收尾方式**：采用方案 A（20 分钟前置收尾，总约 2h20m）、方案 B（已自行补完，严格 2h）还是方案 C（Day 2 顺延一天）？
2. **练习项目位置**：新建 `practice/Day02OrderCalculator/`，还是直接重构 `practice/Day01OrderCalculator/Program.cs`？（推荐新建）
3. 是否同意今天**只动 `practice/` 与 `05-学习记录/`**，不碰 `api/`、不打勾任务清单、不改依赖与数据库？

---

## 8. 本轮交付物

| 交付物 | 路径 | 状态 |
|---|---|---|
| Day 2 学习计划与知识点讲义 | `04-每日任务/Day02-学习计划与知识点.md` | **已产出（本文件）** |
| Day 2 可运行练习 | `practice/Day02OrderCalculator/` | 待确认后实施 |
| Day 2 学习记录 | `05-学习记录/Day02-学习记录.md` | 实施后按模板生成 |
| 每日任务清单打勾 | `04-每日任务/每日任务清单.md` | 验收通过后由学习者确认 |
