# Day 19：任务列表 API（分页、排序、白名单）

## 1. 今天让项目多出什么

今天第一个真正的业务端点上线：`GET /api/workitems` 返回分页的任务列表，支持按白名单字段排序，返回体带 `items / total / page / pageSize`。

**看到什么算对**：`curl -k "https://localhost:7029/api/workitems?page=1&pageSize=2&sort=Priority&direction=desc"` 返回 200 与 2 条数据；`?page=-3&pageSize=999` 被规整成 `(1, 20)`；`?sort=Title;DROP%20TABLE` 被白名单兜底成按 `CreatedAt` 排序，不报错也不执行任何注入内容；数据库里能看到今天插入的演示数据。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 的前四格第一次连起来跑——Controller 接收查询参数、直接注入 `AppDbContext`、EF Core 翻译成 SQL、SQL Server 返回结果。Service 层今天还没建（Day 22 再抽），这是**有意为之的中间状态**，不是偷懒。

**依赖前一天的哪个可运行结果**：Day 18 的 `curl -k https://localhost:7029/health` 返回 `Healthy`、`dotnet build` 0 错误，以及 `dotnet ef migrations list` 里那条 `InitialCreate (Pending)`。今天的第一个动作就是把 Pending 变成已应用——**数据库目前仍是 0 张表**，列表 API 没有表可查。

**全局地图（沿用 Day 16，只标今天变化）**：链路点亮前四格；数据模型不变；API 契约表今天点亮第一行 `GET /api/workitems`（分页/筛选/排序中的「分页、排序」，筛选留到 Day 21）。

## 2. 先跑起来（知其然）

**第一步：把 Pending 的 Migration 应用到训练库**（这一步会改数据库，按 `AGENTS.md` 第 3 节与 `06-Codex规范/04-数据库变更安全提示词.md`，执行前先明确：目标库 `WorkTrackerPro_Training`，预期变更是**新建 4 张表 + 外键 + 索引**，不含 `DROP`、不含数据删除；确认后再跑）。

```text
dotnet ef database update --project api/WorkTrackerPro.Api.csproj --no-build
dotnet ef migrations list --project api/WorkTrackerPro.Api.csproj --no-build
```

看到什么算对：第二条里 `InitialCreate` 不再带 `(Pending)`。用只读查询确认表已建（不写业务数据）：

```sql
SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_CATALOG = 'WorkTrackerPro_Training' ORDER BY TABLE_NAME;
```

应返回 `Comment`、`User`、`WorkItem`、`WorkItemLog` 四行。

**第二步：插入演示数据**（没有数据就看不出分页与排序的效果）。这段脚本只往本地训练库插几行，按 `AGENTS.md`「不得为了通过测试修改真实业务数据」——这里训练库本就是空库、且是明确的自建演示数据，属于允许的种子数据；执行前仍确认目标是训练库。

```sql
SET NOCOUNT ON;
INSERT INTO [User] (DisplayName, IsActive) VALUES (N'张三', 1), (N'李四', 1), (N'王五', 0);

INSERT INTO [WorkItem]
    (Title, Description, Status, Priority, AssigneeId, DueDate, CreatedAt, UpdatedAt)
VALUES
    (N'写讲义',     N'Day16 课程',   1, 2, 1,    '2026-12-31T00:00:00', '2026-12-20T10:00:00', '2026-12-20T10:00:00'),
    (N'建表脚本',   N'ER 与 Migration', 2, 3, 2, '2026-12-25T00:00:00', '2026-12-20T11:00:00', '2026-12-20T11:00:00'),
    (N'联调准备',   NULL,             0, 1, NULL, NULL,                  '2026-12-20T12:00:00', '2026-12-20T12:00:00'),
    (N'代码审查',   N'阶段复盘',      3, 0, 1,    NULL,                  '2026-12-20T13:00:00', '2026-12-20T13:00:00');
```

**第三步：加 DTO 与 Controller**。在 `api/DTOs/` 与 `api/Controllers/` 下建文件（下面按文件注释分别复制，每个文件都带自己的 `namespace`）：

```csharp
// api/DTOs/PagedResult.cs
namespace WorkTrackerPro.Api.DTOs;

public class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; set; } = Array.Empty<T>();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

// api/DTOs/WorkItemListItemDto.cs
using WorkTrackerPro.Api.Models;

namespace WorkTrackerPro.Api.DTOs;

public class WorkItemListItemDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public WorkItemStatus Status { get; set; }
    public WorkItemPriority Priority { get; set; }
    public int? AssigneeId { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime CreatedAt { get; set; }
}
```

```csharp
// api/Controllers/WorkItemsController.cs
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WorkTrackerPro.Api.Data;
using WorkTrackerPro.Api.DTOs;
using WorkTrackerPro.Api.Models;

namespace WorkTrackerPro.Api.Controllers;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    private readonly AppDbContext _db;
    public WorkItemsController(AppDbContext db) => _db = db;

    // 排序白名单：外部字符串先映射成规范字段名，绝不直接参与 SQL
    private static readonly Dictionary<string, string> SortFields =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["createdat"] = "CreatedAt", ["duedate"] = "DueDate",
            ["priority"]  = "Priority",  ["title"]    = "Title"
        };

    private static string ResolveSort(string? requested) =>
        requested is not null && SortFields.TryGetValue(requested, out var canonical)
            ? canonical : "CreatedAt";

    [HttpGet]
    public async Task<ActionResult<PagedResult<WorkItemListItemDto>>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? sort = null,
        [FromQuery] string? direction = null)
    {
        // PRD 5.7：分页参数必须限制范围，越界给明确兜底值
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 100 ? 20 : pageSize;

        var sortKey = ResolveSort(sort);
        var desc = string.Equals(direction, "desc", StringComparison.OrdinalIgnoreCase);

        IQueryable<WorkItem> query = _db.WorkItems.AsNoTracking();     // 只读列表，不跟踪
        IOrderedQueryable<WorkItem> ordered = sortKey switch
        {
            "DueDate"  => desc ? query.OrderByDescending(x => x.DueDate)   : query.OrderBy(x => x.DueDate),
            "Priority" => desc ? query.OrderByDescending(x => x.Priority)  : query.OrderBy(x => x.Priority),
            "Title"    => desc ? query.OrderByDescending(x => x.Title)     : query.OrderBy(x => x.Title),
            _          => desc ? query.OrderByDescending(x => x.CreatedAt) : query.OrderBy(x => x.CreatedAt)
        };
        ordered = ordered.ThenBy(x => x.Id);                            // tie-breaker：分页稳定

        var total = await ordered.CountAsync();
        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new WorkItemListItemDto                        // 投影，只取列表需要的列
            {
                Id = x.Id, Title = x.Title, Status = x.Status,
                Priority = x.Priority, AssigneeId = x.AssigneeId,
                DueDate = x.DueDate, CreatedAt = x.CreatedAt
            })
            .ToListAsync();

        return new PagedResult<WorkItemListItemDto>
        {
            Items = items, Total = total, Page = page, PageSize = pageSize
        };
    }
}
```

`Program.cs` 不用改：Day 18 已有 `AddControllers()` 与 `MapControllers()`，`[ApiController]` 会被自动发现。

**第四步：构建并验证**

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k "https://localhost:7029/api/workitems?page=1&pageSize=2&sort=Priority&direction=desc"
curl -k "https://localhost:7029/api/workitems?page=-3&pageSize=999"
curl -k "https://localhost:7029/api/workitems?sort=Title;DROP%20TABLE"
```

看到什么算对（枚举默认序列化为数字，属性名 camelCase）：

```json
{
  "items": [
    { "id": 2, "title": "建表脚本", "status": 2, "priority": 3, "assigneeId": 2, "dueDate": "2026-12-25T00:00:00", "createdAt": "2026-12-20T11:00:00" },
    { "id": 1, "title": "写讲义", "status": 1, "priority": 2, "assigneeId": 1, "dueDate": "2026-12-31T00:00:00", "createdAt": "2026-12-20T10:00:00" }
  ],
  "total": 4,
  "page": 1,
  "pageSize": 2
}
```

第二条的响应里 `"page": 1, "pageSize": 20`，第三条返回按 `CreatedAt` 升序的第一页，注入串被兜底、没有 500。

## 3. 再看为什么（所以然）

**数据流**：拿 `List` 方法看，`[FromQuery]` 把 URL 参数绑到方法参数 → 白名单与边界把外部输入收敛成内部确定值 → `AsNoTracking()` 得到 `IQueryable<WorkItem>` → `OrderBy` / `ThenBy` / `Skip` / `Take` / `Select` 只是**往表达式树上追加节点，此刻还没有 SQL** → `CountAsync()` 触发第一次数据库往返，`ToListAsync()` 触发第二次并返回投影后的 DTO → `[ApiController]` 把返回对象序列化成 JSON。所以今天链路真的通了四格，而「什么时候发 SQL」由终止方法决定，不是由 `Where` 决定。

**为什么不写更简单的那种**：新手直觉版本是「先全查出来再在内存里处理」：

```csharp
// 新手直觉版本：能出结果，但项目里会崩
var all = await _db.WorkItems.ToListAsync();
var pageItems = all.OrderBy(x => x.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize);
return Ok(new { items = pageItems, total = all.Count });
```

具体崩在哪：

- `ToListAsync()` 把整张表拉进内存再分页，数据量上来后内存与网络传输都是全表成本；`AsNoTracking` + `Skip/Take` 是让 SQL Server 只返回这一页。
- 返回实体 `WorkItem` 而不是 DTO：`Description`、导航属性、以后加的 `IsDeleted` 都会跟着序列化出去，`AGENTS.md` 要求「使用 DTO 隔离外部输入与持久化实体」，Day 22 还要靠 DTO 挡 over-posting。
- 排序字段直接拼进 `OrderBy` 或原始 SQL：`AGENTS.md` 明确禁止拼接用户输入形成 SQL；PRD 5.7 要求排序字段使用白名单，上面 `SortFields` 字典就是那道防线，且顺手把大小写归一（`dueDate` 也能命中 `DueDate`）。
- 没有 `ThenBy(x => x.Id)`：同一 `CreatedAt` 的多行在两次请求里顺序可能不同，翻页时会出现重复或漏行——这就是「稳定排序」，不是可有可无的讲究。

`CountAsync()` 与 `ToListAsync()` 是两次往返，这是分页总数的正常代价；也可以后续用窗口函数合并成一次，但 `AGENTS.md` 要求不引入当前任务不需要的复杂度，先保持清晰。

**失败路径**：`page` / `pageSize` 越界 → 明确兜底值而非 400 或异常（PRD 5.7 / 5.8）；`sort` 非法 → 兜底 `CreatedAt`；`direction` 非 `desc` → 升序；表不存在或连接串错 → 500（Day 23 会做统一错误响应）；无数据 → `items: []`、`total: 0`，不是 404。今天对「非法输入」采取兜底而非报错，是列表接口的常见取舍，Day 23 会统一成一致的口径。

**按 Day 16 决策记录取用的分支写法**（不替你选）：

- 决策 1 软删除：Day 17 已在 `OnModelCreating` 加 `HasQueryFilter(x => !x.IsDeleted)`，这里的 `_db.WorkItems` 会自动过滤，无需改 Controller；物理删除则不用管。
- 决策 5 UTC：列表里 `CreatedAt` / `DueDate` 的序列化口径按记录走，Day 29 前端按同一口径格式化，否则会出现「差 8 小时」的联调问题。

## 4. 自己改一遍

不动 `List` 的骨架，做同结构的一件事：把 `direction` 从「只有 desc 才降序」改成「只允许 asc/desc 的枚举式白名单，其他值兜底为 asc」，并加一个 `?status=` 可选参数（提示：先用 `int? status`，用 `Enum.IsDefined` 校验后再 `Where`，注意可空参数不要写成 `status == null || ...` 之外的奇怪分支）。

**自我检查信号**：`?direction=DESC` 仍降序、`?direction=whatever` 升序；`?status=99` 返回空列表而不是 500；`?status=1` 只返回状态为 `InProgress` 的行。能说出「为什么白名单要返回规范字段名而不是直接用请求字符串」，就说明看懂了注入防线。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`dotnet ef database update` 报登录失败或「无法打开数据库」，或连到了非预期的实例。
根因：连接串里的具名实例与基线报告 A 节记录的本机实例不一致；`TrustServerCertificate` 缺失时开发证书校验也会挡住。
修复：先按 `04-数据库变更安全提示词.md` 写清目标库与预期变更，再用只读 `SELECT @@VERSION` / `SELECT DB_NAME()` 确认连的是 `WorkTrackerPro_Training`；确认后才重跑 update，不改业务代码。
下次如何识别：数据库命令报连接类错误先核对实例名与库名，不要急着改实体。

**坑 2**
现象：`curl` 返回 500，日志里是 `Invalid column name` 或 `The column name ... is not valid`。
根因：排序白名单里写了字段名但实体/表里没有，或 `HasConversion<int>()` 后仍按字符串比较；也可能是 Migration 没应用到库，表结构还是旧的。
修复：`dotnet ef migrations list` 确认无 Pending；把白名单字段与 `WorkItem` 属性逐一对照；不要靠 catch 掉异常让接口返回 200。
下次如何识别：先分清「模型与库不一致」还是「查询写错」，看异常里的列名和 `migrations list`。

**坑 3**
现象：`?sort=dueDate` 不生效，仍按 `CreatedAt` 排序。
根因：白名单字典用了大小写敏感比较，或 switch 里只匹配规范名却没把请求值归一化成规范名。
修复：保留 `StringComparer.OrdinalIgnoreCase` 且 `ResolveSort` 返回 `canonical`（上面代码已这么写）；别改成 `ToLower()` 拼字符串去碰 SQL。
下次如何识别：白名单要「映射成确定值」而不是「过滤一遍就放行」。

**坑 4**
现象：翻页时同一条数据出现在两页，或某些行始终翻不到。
根因：排序字段有相同值且没有 `ThenBy(x => x.Id)`，SQL Server 对并列行的顺序不保证稳定。
修复：所有分页查询都补唯一列作为 tie-breaker；这是 `AGENTS.md`「查询应考虑分页、排序白名单」的隐含要求。
下次如何识别：只要用了 `Skip/Take`，就检查 `OrderBy` 是否唯一确定顺序。

## 6. 这一遍留下了什么

现在能独立做的事：把 Pending 迁移安全地应用到训练库并验证表结构；写出带分页、排序白名单、稳定排序与投影的列表 API；用 curl 覆盖正常、越界、非法排序三类输入。

现在能解释的事：`IQueryable` 表达式树与「什么时候发 SQL」；`AsNoTracking` 与 `ToListAsync()` 全表加载的差别；为什么排序要白名单且映射成规范字段名；为什么分页必须 tie-breaker；为什么返回 DTO 而不是实体；两次数据库往返换来了什么。

**还不理解的点**（自己填）：
-
-
