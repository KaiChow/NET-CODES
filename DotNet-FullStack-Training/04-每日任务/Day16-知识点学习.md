# Day 16 知识点：从 PRD 到实体、枚举、可空类型与业务规则映射

## 1. 从 PRD 拆字段：类型选择不是随手写的

PRD 第 4 节给的是「字段名 + 语义」，没有给 C# 类型。把语义翻译成类型是后端开发每天在做的事，判断依据是三条：**这个字段能不能没有值**（可空性）、**取值范围是否封闭**（枚举/约束）、**以后要不要拿它做查询或排序**（索引与比较成本）。

`WorkItem` 的九个字段里，`Title`、`CreatedAt`、`UpdatedAt`、`Status`、`Priority`、`Id` 都有值；`Description`（可空）、`AssigneeId`（可空）、`DueDate`（可空）明确写了「可空」。前一组用非可空类型，后一组写 `T?`，编译器就会强制你在读取时处理「没有值」的分支——这是把 PRD 的语义变成编译期约束，而不是靠人记住。对照 Vue 经验：前端表单里「没填」经常是空字符串 `''` 或 `undefined`，后端用 `string?` 和 `int?` 表达的是数据库里的 `NULL`，两者不是一回事，接口联调时最容易在这里错位。

```csharp
public class WorkItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;   // 必填：给空串初值，避免 null 流进业务
    public string? Description { get; set; }            // 可空：没填描述
    public WorkItemStatus Status { get; set; }          // 取值封闭，用枚举
    public WorkItemPriority Priority { get; set; }
    public int? AssigneeId { get; set; }                // 可空：未分配负责人
    public DateTime? DueDate { get; set; }              // 可空：没有截止日期
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
```

`string` 属性给 `= string.Empty` 是实战写法：`Nullable=enable` 下不给初值会有警告，而空串至少让「没值」和「没赋值」不会混成 `NullReferenceException`。但要注意 `Title` 为空串本身违反业务规则 5.1，所以还需要校验（第 6 节），初值只是为了对象构造期的类型安全，不代表业务上合法。

## 2. 枚举的底层原理：为什么「状态值集中定义」能挡住非法值

PRD 第 4 节要求「状态值应集中定义」，第 5 节规则 5.2 要求「任务状态只能取约定枚举值」。C# 的 `enum` 底层就是**一个整型值 + 一组命名常量**：默认底层类型是 `int`，`Open = 0`、`InProgress = 1` 依次递增。所以给 `Status` 赋值时，编译器只允许 `WorkItemStatus` 类型的值；写 `Status = "OPEN"` 直接编译不过。这就是「用类型系统挡住非法输入」，比运行时再 `if` 判断更靠前、也更便宜。

代价是：`enum` 变量永远有个合法默认值 `0`——`new WorkItem()` 的 `Status` 是 `Open`，即使你从没赋过值。这在新增接口里很危险：如果 DTO 漏了状态字段，反序列化后是 `0`，看起来像「合法地新建了一个 Open 任务」，属于静默错误。公司里的常见做法是让 `0` 对应一个「未指定」值并显式校验，或在写入前用 `Enum.IsDefined` 确认值来自白名单（外部传入的 int 转枚举时尤其必要）。

```csharp
public enum WorkItemStatus { Open, InProgress, Done, Cancelled }
public enum WorkItemPriority { Low, Normal, High, Urgent }

// 集中定义后，「合法值有哪些」由代码自己回答，不用人翻文档
Console.WriteLine(string.Join(", ", Enum.GetNames<WorkItemStatus>()));
Console.WriteLine(string.Join(", ", Enum.GetNames<WorkItemPriority>()));

// 外部传入的整型必须显式校验，强转不会抛异常
static bool IsStatusDefined(int raw) => Enum.IsDefined(typeof(WorkItemStatus), raw);
static WorkItemStatus? ParseStatus(int raw) =>
    IsStatusDefined(raw) ? (WorkItemStatus)raw : null;   // 非法给明确结果 null

Console.WriteLine(ParseStatus(2));    // Done
Console.WriteLine(ParseStatus(99)?.ToString() ?? "非法状态");
```

`(WorkItemStatus)99` 这种强转**不会抛异常**，会得到一个没有名字的枚举值，之后写进库就是脏数据；`Enum.IsDefined` 是这里的必要防线。`Enum.GetNames<T>()` 返回按值排序的名字数组，适合直接喂给前端下拉框，避免前后端各维护一份状态列表。对照 TS 的字符串字面量联合类型（编译期约束、运行时是字符串），C# 枚举在运行时是整数，序列化默认输出数字或名字由配置决定——Day 29 联调时要先确认这个口径。

## 3. 可空引用 `T?` 与可空值类型 `int?` 的原理差异

这两个都写 `?`，底层机制完全不同，是新手最容易混的地方。`string?` 是**编译器的静态分析标注**：运行时还是一个普通的引用，可以是 `null`，编译期会提醒你做 null 检查；`int?` 是 `Nullable<int>` **结构体**，有 `HasValue` 和 `Value` 两个成员，是实打实包了一层的值类型。所以 `int?` 有 `.Value`（未赋值时访问会抛 `InvalidOperationException`）、`.GetValueOrDefault()`，而 `string?` 没有这些。

映射到数据库时两者都对应可空列（`NULL`），但含义由业务决定：`AssigneeId` 可空表示「没分配负责人」，`Comment.WorkItemId` 不可空表示「评论必须挂在某条任务上」。这不是类型偏好，是关系约束的体现。

```csharp
int? assigneeId = null;
Console.WriteLine(assigneeId.HasValue);              // False
Console.WriteLine(assigneeId.GetValueOrDefault());   // 0，明确兜底值
Console.WriteLine(assigneeId?.ToString() ?? "未分配");

string? description = null;
Console.WriteLine(description ?? "（无描述）");
Console.WriteLine(description?.Length ?? 0);         // ?. 短路，不抛异常

// 反例：直接取 .Value 会在没值时抛异常，不是明确失败结果
// Console.WriteLine(assigneeId.Value);

static string DescribeAssignee(int? id) =>
    id is int realId ? $"负责人 {realId}" : "未分配";   // 模式匹配取值，安全且明确
```

选型上，读取可空值优先用 `??` 给默认值、`?.` 短路、`is int x` 模式匹配，而不是 `.Value` 或先 `if (x != null)` 再强转。性能上 `Nullable<T>` 是结构体、不分配堆内存，成本只是多一个 bool 标记；相比用「魔法值」`-1` 表示未分配，可空类型让数据库约束、API 契约和编译检查三者口径一致。

## 4. 实体关系与外键：从表为什么不能跟着可空

PRD 第 4 节里 `Comment` 和 `WorkItemLog` 都有 `WorkItemId`，`User` 只有 `Id / DisplayName / IsActive`。`WorkItemId` 在从表里是**引用主表的外键列**，必须非可空：一条不属于任何任务的评论在业务上无意义，数据库外键约束也会挡住它。而主表 `WorkItem.AssigneeId` 指向 `User` 且可空，因为「暂不分配」是合法状态。判断标准就一句：**这一列是这条记录存在的理由，还是一条可选信息**。

关系是一对多（一条 WorkItem 对多条 Comment / 多条 WorkItemLog）。它决定了后面很多写法：Day 15 讲义里的导航属性与 `Include` 从这里长出来；Day 17 的 ER 图与外键约束照这个画；PRD 规则 5.5「删除任务时评论和日志的处理方式必须明确，遵循数据库关系约束」说的就是这条外键在删除主表时怎么办（级联删除还是限制删除），而这正是第 9 节待决策项之一，**今天不拍板**。

```csharp
public class Comment
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }              // 外键：不可空
    public string Content { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class WorkItemLog
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }              // 外键：不可空
    public string Action { get; set; } = string.Empty;
    public string? OldValue { get; set; }             // 变化时可能没有旧值，可空
    public string? NewValue { get; set; }
    public string Operator { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class TrainingUser
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}
```

`WorkItemLog.OldValue` / `NewValue` 用 `string?` 是另一种可空理由：字段本身允许「这一步没有旧值」。同一张表里同时出现「不可空外键」和「可空值列」是正常的，别为了整齐把它们统一成一种。

## 5. 业务规则到校验分支：明确结果优先于异常

PRD 第 5 节 8 条规则，本质都是「什么时候返回什么」的契约。规则 5.8 直接要求「所有写操作返回明确成功 / 失败结果」，所以校验函数应该返回 `bool`、可空值或结果对象，而不是抛异常让上层 `catch`。异常适合表达「程序没预料到的事」，输入不合法是**预期内的业务分支**，用返回值表达调用方才能自然组合多个条件。

映射关系可以这样记：5.1 标题 → 校验函数；5.2 状态取值 → `Enum.IsDefined`；5.3 负责人有效 → 查 `User` 且 `IsActive`；5.4 完成后保留历史 → 不物理清除历史行；5.5 删除处理 → 外键级联策略；5.6 更新记录关键字段变化 → 比较前后值写 `WorkItemLog`；5.7 分页范围与排序白名单 → 参数边界 + 允许字段集合；5.8 明确结果 → 每个写路径的返回契约。

```csharp
public static class PrdRules
{
    // 5.1 去除首尾空格后仍不能为空
    public static bool IsTitleValid(string? title) => !string.IsNullOrWhiteSpace(title);

    // 5.7 分页参数必须限制范围
    public static (int Page, int PageSize) NormalizePaging(int page, int pageSize) =>
        (page < 1 ? 1 : page,
         pageSize is < 1 or > 100 ? 20 : pageSize);   // 越界给明确兜底值，不抛异常

    // 5.7 排序字段使用白名单：外部字符串只能命中允许列
    private static readonly HashSet<string> AllowedSortFields =
        new(StringComparer.OrdinalIgnoreCase) { "CreatedAt", "DueDate", "Priority", "Title" };

    public static string ResolveSort(string? requested) =>
        requested is not null && AllowedSortFields.Contains(requested) ? requested : "CreatedAt";

    // 5.2 外部整型状态必须过白名单
    public static WorkItemStatus? ParseStatus(int raw) =>
        Enum.IsDefined(typeof(WorkItemStatus), raw) ? (WorkItemStatus)raw : null;
}
```

`HashSet<string>` 用 `OrdinalIgnoreCase` 比较器，是「白名单查找」这类场景的常用选型：O(1) 查找、不依赖调用方大小写；相比 `List<string>.Contains` 的 O(n) 或 `switch` 硬编码，新增允许字段只改一处。副作用是要记得白名单是**唯一真相来源**，别在别处又拼一次字符串参与 SQL——AGENTS.md 明确禁止拼接用户输入形成 SQL，排序字段必须经白名单映射成固定列名。

## 6. `IsNullOrWhiteSpace` 原理与「不替用户改数据」的边界

规则 5.1 的措辞是「去除首尾空格后仍不能为空」，不是「自动帮用户去掉空格」。这两者差别很大：`string.IsNullOrWhiteSpace` 按 Unicode 空白字符判断（空格、制表、换行、全角空格都在内），但它**不修改原字符串**；如果校验后直接 `Trim()` 存库，等于悄悄改了用户输入，前端回显与用户键入不一致，日志里也查不到是谁改的。公司里的惯例是：校验只判合法性，规范化（trim）要么在数据入口显式做并记录，要么根本不做。

```csharp
foreach (var t in new string?[] { "写讲义", "   ", null, "  写讲义  ", "\t", "　" })
    Console.WriteLine($"[{t ?? "null"}] -> {PrdRules.IsTitleValid(t)}");

// 反例：校验里偷偷改数据，调用方拿不到原值
// static bool Check(ref string? t) { t = t?.Trim(); return !string.IsNullOrWhiteSpace(t); }

// 正确：校验与规范化分开，且规范化是显式动作
static string? NormalizeTitle(string? raw) =>
    PrdRules.IsTitleValid(raw) ? raw!.Trim() : null;   // 不合法返回 null，明确失败结果
```

选型上 `IsNullOrWhiteSpace` 比 `IsNullOrEmpty` 更贴合这条规则；比 `Trim().Length == 0` 好在不会因 `null` 抛异常、也不会产生临时字符串。性能差异在这个量级可忽略，选它的理由是**语义正好对应规则**，且边界行为确定（`null`、空串、纯空白都返回 `true`）。

对照 Vue 经验：前端表单的 `required` 校验能挡住大部分空输入，但 PRD 第 7 节明确写了「不得把前端校验当成后端安全边界」——绕过页面直接调 API 时，只有服务端这道校验生效。

## 7. 时间字段原理：`DateTime` / `DateTimeOffset` 与决策的传导

`CreatedAt`、`UpdatedAt`、`DueDate` 是常见的三类时间字段。C# 里 `DateTime` 带 `Kind`（`Utc` / `Local` / `Unspecified`），`DateTimeOffset` 额外带偏移量。若 `Kind` 是 `Unspecified`，跨时区比较和序列化时会出现「同一个值被解释成不同时刻」的静默偏差；`DateTime.UtcNow` 生成的才是明确的 UTC 值。PRD 第 9 节把「时间统一采用 UTC 存储还是沿用团队既有时间策略」列为待确认项，正是因为它影响赋值方式、数据库列类型与 Day 29 前端展示，**不是可以随手选的实现细节**。

```csharp
var now = DateTime.UtcNow;                 // Kind = Utc，口径明确
Console.WriteLine(now.Kind);               // Utc
Console.WriteLine(now.ToString("O"));      // 往返格式，保留精度与 Kind 信息

var due = new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc);
Console.WriteLine(due.Kind);

// 反例：Unspecified 在比较与序列化时口径不明
var vague = new DateTime(2026, 12, 31, 0, 0, 0);
Console.WriteLine(vague.Kind);             // Unspecified
```

这里不给决策结论：UTC 还是本地时间，由学习者在 Day 16 的决策记录里定，之后所有时间戳赋值、Migration 列类型、前端格式化都按那一条走。讲原理的目的是让你知道每个选项会传导到哪些地方，而不是替你选。

## 8. 模型改动的传导原理：为什么拆字段要排在写代码前面

一个字段类型从 `int` 改成 `int?`，会同时影响：数据库列可空性与 Migration 的 `Up`/`Down`（Day 17）、实体属性与 Fluent API 配置（Day 18）、EF Core 模型快照（Day 14 讲义讲过 Migration 依据快照算差异）、DTO 的可空标注与模型绑定（Day 12/22）、校验分支（Day 23）、单元测试的边界用例（Day 27）、前端表单与联调（Day 29）。这就是「改模型比改代码贵得多」的具体含义：不是改动行数多，而是**影响面横跨六层且每层都有独立验证**。

EF Core 的 Migration 不是每次比对真实数据库，而是比对**模型快照**与当前模型生成差异，所以模型一旦定下来又被反复改，会产生一串来回翻转的迁移文件；`AGENTS.md` 要求 Migration 生成后必须检查 Up/Down，也是这个原因。同理，PRD 第 9 节的软删除决策若晚定，会导致「查询要不要统一过滤 `IsDeleted`」在十几个查询方法里返工。

```csharp
// 用一份「字段契约」把已确定部分集中表达，改动时只需核对这一处
static IReadOnlyList<string> WorkItemContract() => new[]
{
    "Id:int", "Title:string", "Description:string?", "Status:WorkItemStatus",
    "Priority:WorkItemPriority", "AssigneeId:int?", "DueDate:DateTime?",
    "CreatedAt:DateTime", "UpdatedAt:DateTime"
};

// 待决策项显式留空，不偷偷补默认值
static IReadOnlyList<string> PendingDecisions() => new[]
{
    "IsDeleted（取决于删除方式决策）",
    "UpdatedAt / Comment 可编辑性（取决于评论决策）",
    "时间口径（取决于 UTC 决策）"
};

foreach (var f in WorkItemContract()) Console.WriteLine("  " + f);
Console.WriteLine("待决策：" + string.Join("、", PendingDecisions()));
```

复杂度上，这份契约是 O(n) 的线性核对，几乎没有成本，但它把「需求 → 类型」的判断从隐性记忆变成可逐条比对的东西——这是数据建模阶段最值钱的一步，也是阶段 3 验收「能说明数据模型、API、业务规则」的落点。

## 9. 综合：把 PRD 第 4 / 5 节完整落到可运行代码

把前面各节的知识点组合成一次真实核对：类型清单、合法取值、规则分支、待决策占位，一次运行就能看出「哪些已确定、哪些还必须等人拍板」。这正是公司里做需求澄清时的产物形态——不是文档堆，是一份能跑、能对、能作为后续依据的东西。

**运行方式**：把第 2 节的枚举、第 5 节的 `PrdRules`、第 8 节的 `WorkItemContract` / `PendingDecisions` 与下面这段放进同一个 `Program.cs`，顺序是「顶级语句 → 局部函数 → 类型声明」，否则会报 `CS8803 顶级语句必须位于命名空间和类型声明之前`。下面代码的输出已在本机 `net10.0` 实跑验证，不是推测。

```csharp
Console.WriteLine("=== 实体字段（PRD 第 4 节）===");
foreach (var f in WorkItemContract()) Console.WriteLine("  " + f);

Console.WriteLine("=== 封闭取值（PRD 5.2）===");
Console.WriteLine("Status   : " + string.Join(", ", Enum.GetNames<WorkItemStatus>()));
Console.WriteLine("Priority : " + string.Join(", ", Enum.GetNames<WorkItemPriority>()));

Console.WriteLine("=== 规则分支（PRD 第 5 节）===");
foreach (var t in new string?[] { "写讲义", "   ", null })
    Console.WriteLine($"  标题 [{t ?? "null"}] 合法={PrdRules.IsTitleValid(t)}");
Console.WriteLine($"  状态 99 -> {PrdRules.ParseStatus(99)?.ToString() ?? "非法，拒绝"}");
Console.WriteLine($"  分页 (-3, 999) -> {PrdRules.NormalizePaging(-3, 999)}");
Console.WriteLine($"  排序 'Title;DROP' -> {PrdRules.ResolveSort("Title;DROP")}");
Console.WriteLine($"  排序 'dueDate' -> {PrdRules.ResolveSort("dueDate")}");
Console.WriteLine($"  负责人 null -> {DescribeAssignee(null)}");

Console.WriteLine("=== 仍待决策 ===");
foreach (var d in PendingDecisions()) Console.WriteLine("  " + d);

static string DescribeAssignee(int? id) =>
    id is int realId ? $"负责人 {realId}" : "未分配";
```

预期结果里最值得看的两行：排序注入串 `Title;DROP` 被白名单兜底成 `CreatedAt`（5.7 + 不拼接 SQL），分页 `(-3, 999)` 被规整成 `(1, 20)`（5.7 限制范围）。两处都是**明确结果而非异常**，对应 5.8。对照 Vue 经验：前端也会做参数兜底，但服务端这层是安全边界，必须独立存在。

## 10. 综合：从原理反推写法与边界

把原理倒过来用一次，检验是不是真懂了（这段接在第 9 节同一个 `Program.cs` 里继续运行）：

- 因为枚举底层是整型且默认值为 `0`，所以外部传入的状态整型必须走 `Enum.IsDefined`，不能强转（第 2 节）；
- 因为 `Nullable<T>` 是结构体、`.Value` 会抛异常，所以取值用 `??` / `?.` / `is int x`（第 3 节）；
- 因为外键是记录存在的理由，所以 `WorkItemId` 不可空，而 `AssigneeId` 是可选信息所以可空（第 4 节）；
- 因为校验与规范化是两件事，所以 `IsTitleValid` 只判断，不 `Trim` 存库（第 6 节）；
- 因为模型快照决定 Migration 差异、类型传导六层，所以待决策项宁可留空也不先填默认值（第 8 节）。

```csharp
// 一次把「原理结论」写成边界用例，逐个给明确结果
var cases = new (string Name, string Result)[]
{
    ("外部状态 99",       PrdRules.ParseStatus(99)?.ToString() ?? "拒绝"),
    ("未分配负责人",       DescribeAssignee(null)),
    ("全空格标题",         PrdRules.IsTitleValid("   ") ? "通过" : "拒绝"),
    ("越界分页",           PrdRules.NormalizePaging(-3, 999).ToString()),
    ("非法排序字段",       PrdRules.ResolveSort("Title;DROP"))
};

foreach (var (name, result) in cases)
    Console.WriteLine($"{name,-14} -> {result}");

// 边界：合法值也要能被接受，别把白名单写成「一律拒绝」
Console.WriteLine($"合法状态 2 -> {PrdRules.ParseStatus(2)}");
Console.WriteLine($"合法排序 'Priority' -> {PrdRules.ResolveSort("Priority")}");
Console.WriteLine($"合法标题带空格 -> {PrdRules.IsTitleValid("  写讲义  ")}");
```

最后三行是新手最容易漏的：加了白名单和校验之后，要验证**合法输入仍然通过**，否则就是把保护写成了拒服务。这也呼应 `AGENTS.md`「不得把编译成功等同于功能正确」——正常路径、非法输入、数据不存在、边界/重复请求都要有对应分支。
