# Day 16：把 PRD 拆成能开工的东西

## 1. 今天让项目多出什么

今天不写业务 API，但也不是「读一遍需求」。今天要在**真实的 Web API 项目里**产出能开工的东西：`api/Models/` 下四个实体类与两组枚举（PRD 第 4 节逐条落地）、PRD 第 5 节 8 条规则到代码位置的对应、5 个需要你自己拍板的决策，以及一张本阶段反复复用的全局地图。

**看到什么算对**：`dotnet build api/WorkTrackerPro.Api.csproj` 0 警告 0 错误；`dotnet run` 后 `curl -k https://localhost:7029/openapi/v1.json` 能拿到 OpenAPI 文档；`api/Models/` 下四个类文件里的字段与 `03-项目需求/WorkTracker-Pro-PRD.md` 第 4 节逐条对得上，状态和优先级取值与 PRD 一致。

**今天在链路的哪一段动刀**：

```text
Browser → Controller → Service → DbContext → SQL Server
   ↑
  今天只做最左端「需求 → 数据模型」，后面四段今天都不碰
```

**先说清一个真实状态**：`环境基线报告.md` Day 0 记录过 `api/WorkTrackerPro.Api.csproj`（`dotnet new webapi -n WorkTrackerPro.Api -o api -f net10.0 --use-controllers` 生成），但当前工作区里 `api/` 目录并不存在，全盘也找不到该 csproj。真实开发的第一步永远是「先看清手上有什么」，所以下面第 2 段第一步是只读盘点，确认后再按基线报告重建骨架。**本阶段不建控制台练习项目**：所有代码都落在真实的 `api/` 里，会被编译、被容器装载、最终被 HTTP 请求触达。

**全局地图（本阶段只画一次，之后每天只引用 + 标注当天变化）**：

- 请求链路：`Browser → Controller → Service → DbContext → SQL Server`。Day 15 的讲义讲的是这条链路每一段怎么工作；从今天起，我们要把它一段段真的建出来。
- 数据模型（PRD 第 4 节）：`WorkItem` 是主表；`Comment`、`WorkItemLog` 都通过 `WorkItemId` 挂在某条任务下；`User` 是训练数据，`WorkItem.AssigneeId` 指向它且可空（没分配负责人时是 NULL）。
- API 契约（PRD 第 6 节，今天一个都不实现）：`GET /api/workitems`（分页/筛选/排序）、`GET|PUT|DELETE /api/workitems/{id}`、`POST /api/workitems`、`GET|POST /api/workitems/{id}/comments`、`GET /api/workitems/{id}/logs`、`GET /api/workitems/statistics`。

## 2. 先跑起来（知其然）

**第一步：只读盘点**（不修改任何文件）

```text
dotnet --info
git status --short
ls api/WorkTrackerPro.Api.csproj
```

看到什么算对：`dotnet --info` 里 SDK 为 `11.0.101`、目标框架可用 `net10.0`；`git status --short` 目前只有文档改动；第三条会报「没有那个文件」——**这正是我们要确认的事实**，把它记下来。

**第二步：重建 API 骨架**。按 `环境基线报告.md` A 节的命令；按 `AGENTS.md`，执行前先看清影响清单：会创建 `api/` 目录、`WorkTrackerPro.Api.csproj`、`Program.cs`、`Controllers/WeatherForecastController.cs`、`WeatherForecast.cs`、`appsettings*.json`、`Properties/launchSettings.json`、`WorkTrackerPro.Api.http`，**不触碰**文档目录和数据库。确认后再跑：

```text
dotnet new webapi -n WorkTrackerPro.Api -o api -f net10.0 --use-controllers --no-restore
```

模板默认引用 `Microsoft.AspNetCore.OpenApi 10.0.16`（本机缓存里已有），但训练基线按 `环境基线报告.md` B / F2 确立的是 `10.0.15`，并加了 `<NuGetAudit>false</NuGetAudit>` 规避离线审计的 `NU1900`。按「以仓库真实版本为准、不追新」的原则对齐到基线版本；若要保留模板默认值，在学习记录里写明这个版本决策，**不要两处混用**。编辑 `api/WorkTrackerPro.Api.csproj`：

```text
<PackageReference Include="Microsoft.AspNetCore.OpenApi" Version="10.0.15" />
<NuGetAudit>false</NuGetAudit>
```

```text
dotnet restore api/WorkTrackerPro.Api.csproj
dotnet build api/WorkTrackerPro.Api.csproj
```

看到什么算对：`dotnet build` 输出「0 个警告 0 个错误」（命令链已在本机实测通过）。

**第三步：把 PRD 里已经写死的东西落成真实项目里的类型**。在 `api/` 下建 `Models/` 目录，写 `api/Models/WorkItem.cs`：

```csharp
namespace WorkTrackerPro.Api.Models;

// PRD 第 4 节：状态值、优先级值应集中定义（业务规则 5.2）
public enum WorkItemStatus { Open, InProgress, Done, Cancelled }
public enum WorkItemPriority { Low, Normal, High, Urgent }

public class WorkItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public WorkItemStatus Status { get; set; }
    public WorkItemPriority Priority { get; set; }
    public int? AssigneeId { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    // IsDeleted 取决于 PRD 第 9 节「删除方式」，未拍板前不写进实体
}
```

再写 `api/Models/Comment.cs`、`api/Models/WorkItemLog.cs`、`api/Models/TrainingUser.cs`（同一命名空间）：

```csharp
namespace WorkTrackerPro.Api.Models;

public class Comment
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }
    public string Content { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class WorkItemLog
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? OldValue { get; set; }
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

最后写 `api/Models/PrdRules.cs`，把业务规则 5.1 先落成一处可被调用的判断（今天还没有端点调用它，Day 20 会用上）：

```csharp
namespace WorkTrackerPro.Api.Models;

public static class PrdRules
{
    // PRD 5.1：标题去除首尾空格后仍不能为空
    public static bool IsTitleValid(string? title) => !string.IsNullOrWhiteSpace(title);
}
```

逐条核对：PRD 第 4 节 WorkItem 的 9 个字段都在；`Description`、`AssigneeId`、`DueDate` 用 `?` 对应「可空」；`Comment` / `WorkItemLog` 的 `WorkItemId` 是 `int` 不可空；状态与优先级各四个值。

**第四步：构建并启动自检**

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k https://localhost:7029/openapi/v1.json
curl -k https://localhost:7029/WeatherForecast
```

看到什么算对：build 0 警告 0 错误；`/openapi/v1.json` 返回含 `openapi`、`info`、`paths` 的 JSON，此时 `paths` 里只有模板自带的 `/WeatherForecast`；`/WeatherForecast` 返回 5 条内存示例数据。**`paths` 里没有 `/api/workitems` 是今天该有的状态，不是失败**——实体类还没有被任何端点或 DbContext 消费，它们今天的验证方式就是「被编译通过」；Day 17 的 Migration、Day 18 的 DbContext 会让它们真正被使用。端口以 `dotnet run` 输出的 `Now listening on:` 为准（基线报告 D 节标注过端口是推断值）。

## 3. 再看为什么（所以然）

**先回答「为什么今天不是写端点」**：拿刚才那段 `WorkItem.cs` 看，它已经决定了后面十几天几乎所有东西的形状。Day 17 的 ER 图和 Migration 要照着这些字段建表；Day 18 的 `AppDbContext` 是这段类的延续；Day 22 的 DTO 决定哪些字段能进、哪些只能出；Day 27 的单元测试要覆盖 `PrdRules.IsTitleValid` 这类规则。字段类型改一次，Migration、DTO、测试要跟着改一遍——公司里先澄清需求再动手，不是流程官僚，是**改模型比改代码贵得多**。

也回答「为什么不建控制台练习项目」：控制台里把字段清单打印一遍，看着像懂了，但那段代码没有后续消费者，不会进编译产物、不会被容器装载、不会被 HTTP 触达；而 `api/Models/` 里的类会被 `dotnet build` 检查、被 EF Core 模型快照消费、被 DTO 映射、最终出现在响应体里。实战项目里「懂没懂」的标准是**它有没有进入真实链路**，不是能不能打印出来。

**为什么不写更简单的那种**：新手最直觉的写法是把状态当字符串、把所有字段塞进一个字典：

```csharp
// 新手直觉版本：能编译，但会在真实项目里崩
namespace WorkTrackerPro.Api.Models;

public class WorkItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";     // 随便什么字符串都能赋值
}
```

具体崩在哪，对着 PRD 看：

- 业务规则 5.2「任务状态只能取约定枚举值」：`"OPEN"`、`"Done "`、拼错的 `"InProgres"` 都能编译通过并写进库，统计接口按状态分组时（Day 26）会多出莫名其妙的分组，前端筛选也对不上。用 `enum` 后，非法值在编译期就写不出来，合法值由代码自己回答，不用人翻文档。
- `enum` 底层是整型且默认值为 `0`（即 `Open`），所以外部传入的 int 仍要在 Day 20 用 `Enum.IsDefined` 校验，不能强转后用——类型系统挡住了字符串，挡不住数字。
- `Dictionary<string, object>` 那种写法更糟：Day 22 要用 DTO 隔离外部输入、Day 23 要做字段校验，字典没有字段名也没有类型，校验和映射全得靠字符串硬编码，编译器一点忙都帮不上。

**失败路径**：把 PRD 第 5 节 8 条规则逐条问「什么时候会走到它」，就是后面每天要处理的分支。今天只落地了 5.1（`PrdRules.IsTitleValid` 对全空格 / null 返回 `false`，是明确结果，不抛异常）。其余的：5.2 状态合法值（Day 20/22）、5.3 负责人必须存在且有效（Day 20/22）、5.4 完成后保留历史（Day 25 日志）、5.5 删除时评论和日志的处理（Day 17 外键 / Day 20）、5.6 更新时记录关键字段变化（Day 25）、5.7 分页参数限制范围与排序白名单（Day 19/21）、5.8 所有写操作返回明确成功/失败结果（Day 20 起每个接口）。

**5 个需要你拍板的决策**（PRD 第 9 节要求「训练实现前先记录决策，不要让 AI 擅自决定」，这里只列选项的后果，**不替你选**）：

1. 物理删除还是软删除 → 决定实体要不要 `IsDeleted`、每条查询要不要统一过滤、评论和日志的级联方式（5.5）、Migration 表结构；
2. 完成后能否再次打开 → 决定状态流转是否有合法性检查、Day 22 Service 要不要写状态机分支；
3. 评论能否编辑/删除 → 决定 `Comment` 要不要 `UpdatedAt`、API 契约要不要多两个端点；
4. 负责人是否必须 → 决定 `AssigneeId` 可空性与 5.3 的校验分支、列表筛选要不要「未分配」选项；
5. 时间用 UTC 还是团队既有策略 → 决定 `CreatedAt`/`UpdatedAt`/`DueDate` 的赋值方式与前端展示（Day 29 联调会暴露）。
请把决定写进 `05-学习记录/每日学习记录模板.md` 的当日记录，再进入 Day 17。上面 `WorkItem` 里那行注释「未拍板前不写进实体」就是这个约束的体现。

## 4. 自己改一遍

不动 `WorkItem.cs` 的骨架，只做一件同结构的事：给 `Comment`、`WorkItemLog` 补上「从表为什么不能跟着可空」的判断依据——在代码里给 `WorkItemId` 加一行注释说明它是外键、是记录存在的理由，并找出「哪两个类都有 `WorkItemId`、它们和 `WorkItem` 是什么关系」。

再顺手在 `PrdRules` 里加一个「检查状态值是不是合法枚举值」的小函数（提示：`Enum.IsDefined` 可以查，用法自己看文档或试出来），用 `dotnet build` 验证它编译通过。

**自我检查信号**：`dotnet build` 仍 0 警告 0 错误；`Comment` 和 `WorkItemLog` 的 `WorkItemId` 都是 `int` 不可空，而 `WorkItem.AssigneeId` 是 `int?` 可空——能说出这两处为什么不一样，就说明你真的看懂了关系。这里不给完整答案，卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`dotnet new webapi` 或 `dotnet restore` 报 `NU1301`，或 build 出现 `NU1900` 警告。
根因：`环境基线报告.md` F1 记录本机代理 502、`api.nuget.org` 不可达，自动 restore 会失败；F2 记录离线审计会产生 `NU1900`。
修复：用 `--no-restore` 建项目，再单独 `dotnet restore`（本机缓存可离线还原）；csproj 保留 `<NuGetAudit>false</NuGetAudit>`；不要去升级包或改框架版本。
下次如何识别：看到 `NU1301` / `NU1900` 先想「离线还原与审计」，不是「版本太旧要升级」。

**坑 2**
现象：照着 `环境基线报告.md` 写 `dotnet build api/...` 报项目不存在，或 `git status` 里冒出意外的 `api/` 文件。
根因：基线报告是 Day 0 的事实记录，当前工作区 `api/` 不在；重建后又会新增一批未跟踪文件。
修复：先按 `06-Codex规范/00-项目盘点提示词.md` 做只读盘点确认现状；重建前按 `AGENTS.md` 列出要创建的文件清单和影响范围，等确认后再动；重建后 `git status --short` 复核，别把生成文件误当成已有业务代码。
下次如何识别：任何「按文档命令跑不通」先分清是命令错、还是文档描述的状态已经变了。

**坑 3**
现象：`curl /openapi/v1.json` 返回 404，或 `paths` 里没有 `/api/workitems`。
根因：`MapOpenApi()` 只在 Development 环境生效（模板 `Program.cs` 里写在 `if (app.Environment.IsDevelopment())` 内）；且今天还没有任何业务 Controller。
修复：确认 `--launch-profile https` 用的是 Development 环境；`paths` 为空/只有模板端点是今天预期状态，Day 19 才会出现 `/api/workitems`。
下次如何识别：先分清「文档没生成」和「端点还没写」，别急着改 `Program.cs`。

**坑 4**
现象：忍不住把 `IsDeleted` 加进实体，或顺手替 5 个决策选了默认值。
根因：PRD 第 9 节明确要求训练实现前先记录决策，且第 4 节对 `IsDeleted` 写的是「如采用，必须统一查询过滤和恢复策略」。
修复：撤回到第 2 段那版代码，先填完决策记录再改实体。
下次如何识别：PRD 里出现「由实现确定」「如采用」「待确认」「建议」这类字眼，就是必须先有决策、不能自己拍板的地方。

## 6. 这一遍留下了什么

现在能独立做的事：拿到一份 PRD，能在真实 Web API 项目里拆出实体、字段、类型与可空性；能把业务规则逐条对应到「以后哪段代码负责」；能用 `dotnet build` 与 OpenAPI 文档自检骨架，而不是靠控制台打印。

现在能解释的事：为什么状态要集中定义而不是字符串；为什么 PRD 拆解要排在写端点前面；为什么 `AssigneeId` 可空而 `WorkItemId` 不可空；为什么「编译通过」不等于「规则正确」（`"OPEN"` 那个反例就是证据）；为什么实战项目里的类型要放进真实链路。

**还不理解的点**（自己填，不用抄我的话）：
-
-
