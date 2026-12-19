# Day 3 知识点学习：类、对象、属性、构造函数

> 生成时间：2026-12-19
> 状态：**知识点讲义已输出，等待确认后实施练习代码**。本轮未修改任何代码、未创建项目、未执行数据库操作。
> 依据：`01-学习路线/60天学习计划.md`（Day 3）、`04-每日任务/每日任务清单.md`（Day 3）、`02-课程教材/C01-CSharp基础.md` §3 与练习 1 / 独立验收题、`03-项目需求/WorkTracker-Pro-PRD.md` §4、`06-Codex规范/01-每日课程执行提示词.md`、`06-Codex规范/AGENTS.md`、`README.md` §7。

---

## 0. 前置状态（实证，不假设）

| 项 | 现状 | 证据 / 影响 |
|---|---|---|
| Day 0 | 已完成 | `环境基线报告.md` |
| Day 1 | 教学 + 语法实验跑通，作业未结清 | `practice/Day01OrderCalculator/Program.cs` 仍是实验代码，无订单金额计算器业务部分 |
| Day 2 | **项目已建、代码成形，验收未结清** | `practice/Day02OrderCalculator/Program.cs`：局部函数 `CalculateLineAmount`（卫语句 + `ArgumentOutOfRangeException` + `nameof`）、`decimal.TryParse` / `int.TryParse`、`try/catch` 已具备；但第 1 行仍是 `Hello, World!`、无 `finally`、无 3 条明细循环、无 3 组手工验证、无独立验收题、无学习记录 |
| 学习记录 | `05-学习记录/` 只有两份模板 | Day 1 / Day 2 记录均未生成，README §7 完成定义未满足 |
| `api/` | 模板骨架，本轮不动 | Day 11 起才处理 WeatherForecast；Day 14 才接数据库 |
| 环境 | SDK 11.0.101，`net10.0`，代理 502、`api.nuget.org` 不可达 | Day 3 只用控制台模板 + BCL，无需还原新包；`Nullable=enable`、`ImplicitUsings=enable` 已开 |
| Git | `main` 领先 origin 1 提交；`api/`、`practice/` 未跟踪 | 本轮不提交 |

**承接关系**：Day 2 讲义 §3.2 埋过伏笔「值类型改参数不会回写，类实例（Day 3）传的是引用的副本」——今天正式兑现。Day 2 的 `CalculateLineAmount(unitPrice, quantity)` 两个散参数，正是今天要打包成对象的动机。

---

## 1. 今日目标与边界

### 目标（路线原文）
> Day 3：类、对象、属性、构造函数；建模 Customer、TaskItem。

任务清单：`Day 3：类、对象、属性；Customer / TaskItem`；教材 C01 §3、练习 1（`OrderLine` 类）、独立验收题（客户 + 订单两个类，一个客户多个订单，计算累计金额并处理空集合）。

### 完成后你应该能
1. 说清类（模板）与对象（实例）的关系，以及 C# 引用类型与 TS 对象/类的异同；
2. 区分字段与属性，看懂 `public int Id { get; set; }`、`private set`、`init`、`string?`；
3. 用构造函数与对象初始化器创建对象，知道两者取舍；
4. 解释「为什么把两个变量赋给同一个对象后，改一个另一个也变」，并能避开 `NullReferenceException`；
5. 独立建模 `Customer` 与 `TaskItem`，说明每个成员的类型和可空性选择理由。

### 不在今天范围
集合 `List<T>` / `Dictionary` / 泛型（Day 4）、接口（Day 5）、LINQ / async（Day 6）、SQL（Day 7–10）、枚举 / 状态值集中定义（PRD §5，Day 16 起）、DTO / EF Core Entity / Migration（Day 12 / 14）、`api/` 改动、任何数据库操作。
> C01 独立验收题里「一个客户可有多个订单」需要集合，今天只做到**能用一个对象持有另一个对象**（如 `TaskItem` 上挂 `Customer`），多对象集合的完整实现放到 Day 4，不提前用没学过的语法凑答案。

---

## 2. 时间分配（约 2h，沿用路线建议）

| 段 | 时长 | 内容 |
|---|---:|---|
| 概念 | 20 min | 读本文件 §3，对照 TS/Vue 理解类 / 属性 / 构造函数 / 引用语义 |
| 实现 | 60 min | 自己写 §4 的 Step 1–4；不会时只要分步提示，不一次性要完整答案 |
| 验证 | 25 min | `dotnet build -warnaserror`、正常 / 空值 / 非法值三组手工验证、排错记录 |
| 复盘 | 15 min | 脱离 AI 口述核心概念、完成 §5 独立验收题、写 Day 3 学习记录 |

> 若 Day 1 / Day 2 的验收与记录仍未结清，按 `60天学习计划.md`「允许延长、不要为了赶日期跳过验收」的原则，先用 20 分钟补记录再进入今天；不跳过、不打勾。

---

## 3. 知识点讲义

### 3.1 类与对象：从 TS / Vue 到 C#

| TypeScript / Vue | C# | 差异要点 |
|---|---|---|
| `class User { ... }` 或对象字面量 `{ id: 1 }` | `public class Customer { ... }` + `new Customer()` | C# **没有对象字面量**；`{ }` 只是对象初始化器，必须跟在 `new` 后面 |
| `interface User` 描述形状，编译后消失 | `class` 是运行时真实存在的类型，带元数据 | C# 类型是编译期 + 运行时契约，不做结构类型兼容（duck typing） |
| `const c = new User()` | `var c = new Customer();` | `var` 仍是编译期推断的静态类型，不是 JS 的 `var`（Day 1 已讲） |
| `reactive({})` / `ref({})` 代理对象 | 普通对象，没有响应式包装 | Vue 的响应式是运行时代理，C# 属性只是普通的方法调用 |
| 引用类型，赋值传引用 | 引用类型，赋值传**引用的副本** | 概念相近，但 C# 还有值类型（`int`、`decimal`、`DateTime`、`struct`），两者内存行为不同 |

最小形态（C01 §3 原文，逐项拆解）：

```csharp
public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
}
```

- `public class Customer`：定义一个引用类型；`public` 决定谁能看见它。
- `{ get; set; }`：属性（不是字段），编译器生成 `get_Id` / `set_Id` 访问器方法与一个隐藏后备字段。
- `= string.Empty`：属性初始化器，保证 `Name` 永不为 null。
- `string?`：`Nullable=enable` 下显式声明「允许为 null」；不加 `?` 就是「编译器认为不应为 null」。

**类 = 图纸，对象 = 按图纸造出来的实例。** `Customer` 本身不装数据，`new Customer()` 才在堆上分配一份数据；一个类可以 `new` 出任意多个互不干扰的对象。

### 3.2 字段 vs 属性

```csharp
public class TaskItem
{
    private int _id;                       // 字段：通常 private，类内部使用
    public int Id { get => _id; private set => _id = value; }  // 属性：对外只读、内部可写
    public string Title { get; set; } = string.Empty;          // 自动属性
    public decimal EstimateHours { get; init; }                // init：仅构造 / 初始化时可写
    public string Display => $"{Id}: {Title}";                 // 表达式体只读属性（计算属性）
}
```

对照表：

| 写法 | 含义 | TS 类比 |
|---|---|---|
| `public int Id;` | **字段**，直接暴露 | `public id`（无 getter） |
| `public int Id { get; set; }` | 自动属性，读写 | 普通属性 |
| `public int Id { get; private set; }` | 外部只读 | `private set` / `readonly` |
| `public int Id { get; }` | 只读，只能在构造函数赋值 | `readonly` |
| `public int Id { get; init; }` | 仅对象初始化期间可写 | 构造时一次性赋值 |
| `public string Display => ...;` | 计算属性，无后备字段 | `get display()` / `computed` |

要点：
- **业务代码对外一律用属性，不用 public 字段**。属性可以在不破坏调用方的前提下加校验、加日志，还能被 EF Core / JSON 序列化 / 模型绑定统一识别（Day 12 / Day 14 会依赖这一点）。
- `Nullable=enable` 下，声明了非空属性却没初始化会得到 **CS8618 警告**；今天要求 `-warnaserror` 通过，所以 `string` 属性必须 `= string.Empty`、或在构造函数里赋值、或显式写 `string?`。
- `value` 是 setter 里的隐式参数，代表赋进来的值；`get` 里没有 `value`。
- **不要在属性 getter/setter 里塞复杂业务规则或抛一堆异常**——今天校验仍放在方法/构造里（延续 Day 2 的卫语句习惯），Day 12 讲 DTO 校验、Day 23 讲统一校验时再系统化。

### 3.3 构造函数与对象初始化器

```csharp
public class Customer
{
    public int Id { get; }
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }

    public Customer() { }                       // 无参构造
    public Customer(int id, string name)        // 带参构造，重载
    {
        Id = id;
        Name = name;
    }
}

// 两种创建方式
var a = new Customer(1, "ABC Logistics");
var b = new Customer { Id = 2, Name = "XYZ" };   // 对象初始化器，调用无参构造
```

- 构造函数名必须与类名相同、**没有返回类型**；不写构造函数时编译器送一个 public 无参构造；一旦自己写了带参构造，无参构造就**不再自动存在**（要显式写出来）。
- `this` 指当前实例，对标 TS 的 `this`；`this.Name = name` 用来区分同名参数与属性。
- 构造重载 = 同名不同参数列表，调用时按实参类型匹配；别做靠参数顺序区分的重载。
- 对象初始化器 `new X { ... }` 对标 TS 的对象字面量，但**类型由 `new X` 决定**，`{ }` 里只能出现该类可写的属性，写错名字编译期就报错。
- 取舍：**必填且必须一起给的值走构造函数**（保证对象一出生就合法），可选项走初始化器。`init` 属性配合初始化器可以在「构造后不可变」和「写法灵活」之间取平衡。
- `required` 成员（C# 11+）能强制初始化器必须赋值，今天只认识、不强制使用；`record` / 主构造函数同理，留到后续需要时再讲，避免超前。

### 3.4 访问修饰符与封装

| 修饰符 | 可见范围 | TS 类比 |
|---|---|---|
| `public` | 任何地方 | `public`（TS 默认） |
| `private` | 仅本类内部 | `private` / `#field` |
| `protected` | 本类 + 子类 | `protected` |
| `internal` | 同一程序集（项目）内 | 无直接对应，近似「包内可见」 |
| 不写 | 类成员默认 `private`；顶层类默认 `internal` | TS 类成员默认 `public`，**相反** |

**这是最容易踩的差异**：TS 里 `class A { id = 1 }` 的 `id` 是 public，C# 里不加修饰符就是 private。训练营要求「类描述数据和行为，对外暴露属性」，所以数据成员记得写 `public`。

### 3.5 引用语义与 null（兑现 Day 2 的伏笔）

```csharp
var a = new Customer(1, "ABC");
var b = a;              // 复制的是「引用」，不是复制一份对象
b.Name = "XYZ";
Console.WriteLine(a.Name);   // 输出 XYZ，a 和 b 指向同一个对象
```

对照 Day 2 讲过的值类型：`decimal x = 1m; decimal y = x; y = 2m;` 不会影响 `x`，因为值类型变量直接装值；类实例变量装的是「指向堆上对象的引用」。

```csharp
Customer? c = null;           // ? 表示允许为空
// Console.WriteLine(c.Name);  // 编译器警告 CS8602；真跑了会抛 NullReferenceException
Console.WriteLine(c?.Name ?? "无客户");   // ?. 空条件访问 + ?? 空合并，对标 TS 的 ?. 与 ??
```

- `?.` 与 `??` 与 TS 的可选链 / 空值合并几乎同名同义，是今天最顺手的迁移点。
- `Nullable=enable` 是**编译期静态分析**，不是运行时保证：外部输入、反序列化、数据库可空列仍可能给出 null，所以 `string?` 与 `?.` 该写就写。
- `==` 对 `string` 被重载为**值比较**（内容相同即 true），对普通类默认是**引用比较**（同一对象才 true）。这一点与 JS 的 `===` 直觉不同，别想当然。
- `null` 与 `string.Empty` 不同：PRD 里 `Description` 可空、`Title` 必填，今天建模时就要用 `string?` / `= string.Empty` 把这种区别表达出来。

### 3.6 建模实践：Customer 与 TaskItem

**教学简化模型**（今天的练习目标，字段自定但必须说明类型与可空性理由）：

| 类 | 建议成员 | 为什么这样选类型 |
|---|---|---|
| `Customer` | `int Id`、`string Name`、`string? Email` | 主键用 `int`；名称必填，`= string.Empty` 避开 CS8618；邮箱可空，用 `string?` |
| `TaskItem` | `int Id`、`string Title`、`string? Description`、`decimal? EstimateHours`、`DateTime? DueDate`、`Customer? Owner` | 标题必填；描述/工时/截止日/负责人都可为「没有」；金额沿用 `decimal`（绝不用 `double`）；持有另一个对象体现引用类型 |

> **边界声明**：以上是**教学用简化模型**，不是业务规则定义。`03-项目需求/WorkTracker-Pro-PRD.md` §4 的真实实体叫 `WorkItem`，字段为 `Id / Title / Description / Status / Priority / AssigneeId / DueDate / CreatedAt / UpdatedAt / IsDeleted`，且 §5 规定「标题去空格后不能为空」「状态只能取约定枚举值」等规则、§9 还有 5 项待确认。**今天不提前定义状态枚举、不替 PRD 决定待确认项**（`AGENTS.md`：不得编造业务规则），PRD 拆解在 Day 16。今天的 `TaskItem` 只用来练语法，命名上与 PRD 区分开，避免以后混淆。

C01 独立验收题要求「定义客户和订单两个类、一个客户可有多个订单、计算累计金额并处理空集合」。今天先做到**客户对象与任务对象互相持有**；「多个」与「空集合」的正确写法要用 Day 4 的 `List<T>`，届时再回头把这道题做完整，符合路线循序渐进的安排。

### 3.7 与 Day 2 代码的连接（今天的改造动机）

`practice/Day02OrderCalculator/Program.cs` 目前是：

```csharp
static decimal CalculateLineAmount(decimal unitPrice, int quantity) { ... }
// 顶层读取 unitPrice1 / quantity1，TryParse → 调用该方法
```

今天要理解的三件事（**不要求现在改这段代码**，Step 4 会做小范围迁移）：

1. 两个散参数 `unitPrice` + `quantity` 总是一起出现、一起校验 → 它们其实是一个概念「订单明细」，可以变成 `OrderLine` 类的两个属性，方法签名收窄为 `CalculateLineAmount(OrderLine line)`。
2. `static` 局部函数属于「不需要对象状态」的纯计算；当计算依赖对象内部数据时，就改成**实例方法**（不带 `static`，通过 `line.Amount` 或 `line.CalculateAmount()` 访问）。这一步是 Day 5 接口、Day 22 Service 层的语法前提。
3. 校验位置不变：Day 2 定的「校验放边界、计算方法不 catch」继续有效；构造函数 / 卫语句负责「对象一出生就合法」，`try/catch` 仍留在顶层输入边界。

### 3.8 常见坑清单（今天大概率会遇到）

| 现象 | 根因 | 处理 |
|---|---|---|
| CS8618 警告，`-warnaserror` 下变成错误 | 非空 `string` 属性没初始化 | `= string.Empty` 或构造函数里赋值，或改 `string?` |
| CS8602 解引用可能为 null | 用了 `string?` / `Customer?` 没判空 | `?.`、`??`、或先 `if (x is null) return;` |
| `NullReferenceException` 崩溃 | 对 null 调用属性/方法 | 与 Day 2 的 `ArgumentOutOfRangeException` 区分开：这是「没判空」，不是「参数非法」 |
| 写了带参构造后 `new Customer()` 报错 | 无参构造不再自动提供 | 显式补一个 `public Customer() { }` |
| 属性忘了写 `public` | C# 类成员默认 private | 对照 §3.4，TS 习惯要反过来 |
| `new Customer { Id = 1 }` 编译错 | `Id` 是 `get;` 只读或 `private set` | 只读属性走构造函数，`init` 或 `set` 才能走初始化器 |
| 两个变量改一个另一个跟着变 | 引用类型赋值复制引用（§3.5） | 这是特性不是 bug；要独立对象就再 `new` 一个 |
| 金额又写成 `double` | 延续 Day 1 的坑 | 金额一律 `decimal`，字面量带 `m` |
| 顶层语句里声明类编译错 | 类型声明必须放在**所有顶层语句之后** | 把 `public class ...` 写在 `Program.cs` 末尾 |

---

## 4. 分步练习（只给提示，不倾倒完整答案）

### 4.1 拟修改文件与影响范围（实施前需确认）

| 操作 | 路径 | 影响 |
|---|---|---|
| 新建（推荐） | `practice/Day03Classes/`（`dotnet new console -n Day03Classes -f net10.0`） | 独立控制台项目，无 NuGet 依赖，不改 Day 1/2 产物与 `api/` |
| 编辑 | `practice/Day03Classes/Program.cs` | 唯一手写代码文件（顶层语句 + 文件末尾的类型声明） |
| 只读 | `practice/Day02OrderCalculator/Program.cs` | 迁移参照，不修改 |
| 新建 | `05-学习记录/Day03-学习记录.md` | 按 `每日学习记录模板.md` 填写 |
| 不改动 | `api/**`、任务清单（不打勾）、`*.csproj` 依赖、数据库 | 遵循最小改动 |

### 4.2 分步任务

**Step 0（5 min）** 跑基线：`dotnet run --project practice/Day02OrderCalculator/Day02OrderCalculator.csproj`，用 3 组输入（正常 / 负数 / `abc`）补上 Day 2 的手工验证证据；`dotnet build ... -warnaserror` 确认 0 警告 0 错误。

**Step 1（15 min）自己先写 `Customer`**：三个属性，想清楚哪个该 `string?`、哪个该 `= string.Empty`。提示：不写构造函数时编译器送你什么？`public` 漏了会怎样？

**Step 2（15 min）加构造函数**：写一个无参、一个带参构造，并试用对象初始化器创建第二个客户。自己回答：带参构造写完后，`new Customer()` 还能用吗？

**Step 3（15 min）写 `TaskItem`**：标题必填、描述/截止日/工时可空、持有一个 `Customer?`。加一个只读计算属性（如 `Display`），并给 `EstimateHours` 用 `decimal?` 而不是 `double?`。

**Step 4（15 min）做引用语义实验**：`var a = ...; var b = a;` 改 `b` 的一个属性再打印 `a`；再对 `Customer? c = null` 用 `?.` 与 `??` 安全打印。把两次实际输出抄进学习记录 —— 这是今天最值钱的证据。
（选做）把 Day 2 的 `CalculateLineAmount` 思路迁移成一个 `OrderLine` 类，体会「散参数 → 对象」的变化，不要求改 Day 2 项目文件。

**Step 5（验证，25 min）**
- 命令：`dotnet build practice/Day03Classes/Day03Classes.csproj -p:NuGetAudit=false -warnaserror` → 0 警告 0 错误（重点验证没有 CS8618 / CS8602）；
- 三组手工验证：正常对象（属性齐全）、可空成员全为空（不崩）、非法值（如负数工时被卫语句拒绝或明确标注为待校验）；
- 至少记录 1 个真实错误场景（现象 / 根因 / 修复 / 下次如何识别）。

**Step 6（15 min）** §5 独立验收题 + 脱离 AI 口述「类与对象、字段与属性、构造函数、引用语义」四组概念。

**Step 7** 按模板写 Day 3 学习记录，含验证证据、未掌握点、明日计划（Day 4：集合、`List<T>`、泛型；内存版任务列表）。

### 4.3 可验证验收标准

1. `dotnet build -warnaserror` 0 警告 0 错误（含可空性警告）；
2. `Customer` / `TaskItem` 两个类都存在，对外成员用属性而非 public 字段；
3. 至少各有一个构造函数与一次对象初始化器的实际使用；
4. 可空性表达正确：必填 `string` 已初始化，选填为 `string?` / `decimal?` / `DateTime?`；
5. 引用语义实验输出留存；空引用场景用 `?.` / `??` 处理，未出现崩溃堆栈；
6. 完成独立验收题并写出学习记录。

---

## 5. 独立验收题（先不看 AI，答案不写在本文件）

> 不看讲义与 AI，独立写出并跑通：
> 1. 定义 `Customer`（`Id`、`Name`、`Email?`）与 `Order`（`Id`、`Customer`、`Amount`、`CreatedAt`）两个类，`Order` 通过属性持有一个 `Customer` 对象；金额用 `decimal`；
> 2. 给 `Customer` 写带参构造（保证 `Name` 非空），给 `Order` 写只读计算属性 `Display`；
> 3. 在顶层创建 2 个客户、3 个订单，打印每个 `Display`，并求出 `Amount` 总和；
> 4. 至少让一个订单的 `Customer` 为 `null`，用 `?.` / `??` 安全打印，不许崩溃；
> 5. 用你自己的话回答：为什么 `public string Name { get; set; }` 比 `public string Name;` 更适合业务代码；以及 `var b = a; b.Name = "X";` 之后 `a.Name` 为什么也变了。

先自己写、自己跑，完成后再对照讲解复盘。**注意**：集训集合（一个客户多个订单）留到 Day 4 用 `List<T>` 重做，今天不要为了凑答案提前用没学过的语法。

---

## 6. 完成定义（对照 README §7）

1. 能用自己的话解释当天核心概念（类/对象、字段/属性、构造/初始化器、引用语义与可空性）；
2. 代码在本地运行成功（含 `dotnet build -warnaserror`）；
3. 至少一个相关测试通过，或有明确的人工验证记录（今天走 3 组手工验证 + 引用语义实验）；
4. 完成当天独立验收题；
5. 在 `05-学习记录/` 留下按模板填写的记录。

Day 3 达标贡献于 `07-验收标准/阶段验收清单.md` 阶段 1「能独立写类、方法、接口和集合操作」中的**类**一项，以及 C01 练习 1、独立验收题的语法部分。

---

## 7. 需要确认的事项（确认后才实施代码改动）

1. Day 1 / Day 2 的验收与学习记录是否已在课后补完？若没有，是先补记录再进 Day 3，还是按路线顺延？
2. 练习项目位置：新建 `practice/Day03Classes/`（推荐），还是继续在 `practice/Day02OrderCalculator/` 里追加？
3. 是否同意今天**只动 `practice/` 与 `05-学习记录/`**，不碰 `api/`、不打勾任务清单、不改依赖与数据库、不提前定义 PRD 的状态枚举与待确认业务规则？

---

## 8. 本轮交付物

| 交付物 | 路径 | 状态 |
|---|---|---|
| Day 3 知识点讲义 | `04-每日任务/Day03-知识点学习.md` | **已产出（本文件）** |
| Day 3 可运行练习 | `practice/Day03Classes/` | 待确认后实施 |
| Day 3 学习记录 | `05-学习记录/Day03-学习记录.md` | 实施后按模板生成 |
| 每日任务清单打勾 | `04-每日任务/每日任务清单.md` | 验收通过后由学习者确认 |
