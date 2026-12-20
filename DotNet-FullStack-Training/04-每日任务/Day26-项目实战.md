# Day 26：统计接口

## 1. 今天让项目多出什么

今天点亮 `GET /api/workitems/statistics`，按 PRD 第 7 节「统计：按状态、优先级聚合」返回总数、状态分布、优先级分布与未分配数，并且口径与 Day 19/21 的列表筛选保持一致。

**看到什么算对**：接口返回 200 且 `byStatus` 各分组的 `count` 之和等于 `total`；`byPriority` 同理；`unassigned` 等于 `AssigneeId` 为 NULL 的行数；用只读 SQL 的 `GROUP BY` 结果逐项对得上；Day 19–25 的所有端点回归通过；`dotnet build` 0 错误。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server`，重点是**聚合在 SQL Server 侧完成**、返回投影后的 DTO，而不是把行拉回内存再算。

**依赖前一天的哪个可运行结果**：Day 25 的日志端点、Day 21 的筛选列表、Day 19 的演示数据（以及后来 POST/DELETE 产生的真实数据）。今天的统计结果以当前库里的数据为准，别死记演示条数。

**全局地图（沿用 Day 16，只标今天变化）**：链路不变；数据模型不变（消费 `WorkItem` 与 Day 17 的 `IX_WorkItem_Status_CreatedAt`）；API 契约表今天点亮 `GET /api/workitems/statistics` 一行——至此 PRD 第 6 节建议的端点全部实现。

## 2. 先跑起来（知其然）

**第一步：加统计 DTO**（`api/DTOs/StatisticsDto.cs`）：

```csharp
using WorkTrackerPro.Api.Models;

namespace WorkTrackerPro.Api.DTOs;

public class WorkItemStatisticsDto
{
    public int Total { get; set; }
    public int Unassigned { get; set; }
    public IReadOnlyList<StatusCountDto> ByStatus { get; set; } = Array.Empty<StatusCountDto>();
    public IReadOnlyList<PriorityCountDto> ByPriority { get; set; } = Array.Empty<PriorityCountDto>();
}

public class StatusCountDto
{
    public WorkItemStatus Status { get; set; }
    public int Count { get; set; }
}

public class PriorityCountDto
{
    public WorkItemPriority Priority { get; set; }
    public int Count { get; set; }
}
```

`Status` / `Priority` 用枚举而不是 int，前端拿到的是与 Day 16 集中定义一致的口径（默认序列化为数字）；若 Day 29 联调希望拿到名字，在 `Program.cs` 统一配置 `JsonStringEnumConverter`，别只在这个 DTO 上特殊处理。

**第二步：在 `IWorkItemService` 加方法并到 Service 实现**（方法片段，沿用各自文件的 `using` 与 `namespace`）：

```csharp
Task<WorkItemStatisticsDto> GetStatisticsAsync();
```

```csharp
public async Task<WorkItemStatisticsDto> GetStatisticsAsync()
{
    // 与列表同一个入口：软删除决策下的 HasQueryFilter 会自动生效，口径天然一致
    IQueryable<WorkItem> query = _db.WorkItems.AsNoTracking();

    var total = await query.CountAsync();
    var unassigned = await query.CountAsync(x => x.AssigneeId == null);

    // GroupBy 会被翻译成 SQL 的 GROUP BY，不是把行拉回内存再分组
    var byStatus = await query
        .GroupBy(x => x.Status)
        .Select(g => new StatusCountDto { Status = g.Key, Count = g.Count() })
        .OrderBy(x => x.Status)
        .ToListAsync();

    var byPriority = await query
        .GroupBy(x => x.Priority)
        .Select(g => new PriorityCountDto { Priority = g.Key, Count = g.Count() })
        .OrderBy(x => x.Priority)
        .ToListAsync();

    return new WorkItemStatisticsDto
    {
        Total = total, Unassigned = unassigned,
        ByStatus = byStatus, ByPriority = byPriority
    };
}
```

**第三步：Controller 追加动作**（方法片段，沿用 `WorkItemsController` 的 `namespace` 与 `using`）：

```csharp
[HttpGet("statistics")]
public async Task<ActionResult<WorkItemStatisticsDto>> Statistics()
    => await _service.GetStatisticsAsync();
```

注意路由顺序：`"statistics"` 是常量段，`"{id:int}"` 有 `int` 约束，所以 `/api/workitems/statistics` 不会被详情动作抢走；这正是 Day 11 讲义里路由约束优先级的实际用途。

**第四步：构建并逐条验证**

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k https://localhost:7029/api/workitems/statistics
curl -k "https://localhost:7029/api/workitems?page=1&pageSize=100"
curl -k "https://localhost:7029/api/workitems?status=1"
```

看到什么算对（数值以当前库为准，形状如下）：

```json
{
  "total": 4,
  "unassigned": 1,
  "byStatus": [
    { "status": 0, "count": 1 },
    { "status": 1, "count": 1 },
    { "status": 2, "count": 1 },
    { "status": 3, "count": 1 }
  ],
  "byPriority": [
    { "priority": 0, "count": 1 },
    { "priority": 1, "count": 1 },
    { "priority": 2, "count": 1 },
    { "priority": 3, "count": 1 }
  ]
}
```

核对三条：`byStatus` 的 count 之和 = `total`；`byPriority` 的 count 之和 = `total`；`?status=1` 列表返回的 `total` 等于 `byStatus` 里 `status: 1` 的 `count`。第三条是**口径一致性**的关键验证。

用只读 SQL 独立核对（不依赖应用代码）：

```sql
SELECT [Status], COUNT(*) AS Cnt FROM [WorkItem] GROUP BY [Status] ORDER BY [Status];
SELECT [Priority], COUNT(*) AS Cnt FROM [WorkItem] GROUP BY [Priority] ORDER BY [Priority];
SELECT COUNT(*) AS Total, SUM(CASE WHEN [AssigneeId] IS NULL THEN 1 ELSE 0 END) AS Unassigned
FROM [WorkItem];
```

看 EF Core 生成的 SQL：在 Development 环境日志里找 `Microsoft.EntityFrameworkCore.Database.Command`，能看到 `SELECT [w].[Status], COUNT(*) AS [Count] FROM [WorkItem] AS [w] GROUP BY [w].[Status] ORDER BY [w].[Status]` 这类语句——分组发生在数据库侧。

## 3. 再看为什么（所以然）

**数据流**：拿 `GetStatisticsAsync` 看，`_db.WorkItems.AsNoTracking()` 得到 `IQueryable<WorkItem>`（若软删除决策生效，`HasQueryFilter` 已在这里附加了 `WHERE IsDeleted = 0`）→ `GroupBy` / `Select(g => ... Count())` 往表达式树追加节点 → `ToListAsync()` 触发翻译与执行 → SQL Server 返回每个分组一行 → 直接投影成 `StatusCountDto` / `PriorityCountDto` → Controller 序列化成 JSON。全程没有把任何 `WorkItem` 实体加载进内存，`AsNoTracking` 在这里更多是表达「只读意图」并避免跟踪器开销。

四次数据库往返（`total`、`unassigned`、两个分组）是清晰写法的代价；可以用条件聚合把前两个合并成一次 `SELECT COUNT(*), SUM(CASE ...)`，但 `AGENTS.md` 要求不引入非当前任务所需复杂度，先保持可读。数据量小时这点往返无所谓，真要优化时先看日志里的实际 SQL 与执行计划。

**为什么不写更简单的那种**：新手直觉是「查出来在内存里 GroupBy」：

```csharp
// 新手直觉版本：能算对，但项目里会崩
var all = await _db.WorkItems.ToListAsync();
var byStatus = all.GroupBy(x => x.Status)
    .Select(g => new StatusCountDto { Status = g.Key, Count = g.Count() }).ToList();
```

具体崩在哪：

- `ToListAsync()` 全表加载 + 内存分组，数据量上来后内存与网络传输成本都是全表；`GROUP BY` 下推到 SQL Server 只返回几行分组结果。
- 内存版本绕过了 `HasQueryFilter` 之外的其他查询条件难以统一：Day 21 的筛选、以后的权限过滤都要在两处各写一遍，统计口径很容易和列表不一致。
- 用 `Dictionary<WorkItemStatus,int>` 手动累加还要注意「某个状态一条都没有」时字典里没有该键，前端图表会缺一组；用 `GroupBy` 时也一样要在应用层补齐零值分组——今天先如实返回有数据的分组，Day 29 联调时按前端图表需要决定是否补零，不擅自加业务口径。
- 统计里**不要顺手加「逾期数」「完成率」这类 PRD 没定义的口径**：PRD 第 9 节要求待确认项先记录决策，业务规则以 `03-项目需求/*.md` 为准；今天只做 PRD 第 7 节明确的「按状态、优先级聚合」加上由字段语义直接推出的总数与未分配数。

**失败路径**：数据库无数据 → `total: 0`、`byStatus: []`、`byPriority: []`，不是 404；枚举列出现非法值（绕过 API 写入的脏数据）→ 分组里会多出一个数字键，正好暴露 Day 20/23 的校验缺口；连接失败 → Day 23 的全局 500；软删除决策下已删除行不进统计（因为与列表共用查询入口）。

**按 Day 16 决策记录取用的分支写法**：

- 决策 1 **软删除**：`HasQueryFilter` 自动生效，统计与列表口径天然一致，无需改代码；**物理删除**则本就没有已删行。
- 决策 4 负责人**必须**：`Unassigned` 永远为 0，可以考虑从 DTO 里去掉，但要先确认没有历史数据仍是 NULL；今天先保留字段，别擅自改语义。
- 决策 5 非 UTC：今天没有时间类统计（刻意不引入「逾期」口径），不受影响；若以后加按时间分组的统计，口径要与 `CreatedAt` 赋值方式一致。

## 4. 自己改一遍

不动统计骨架，做同结构的一件事：加一个 `?assigneeId=` 可选参数，让统计只覆盖某个负责人的任务（与 Day 21 的筛选语义一致）。提示：在 `IQueryable<WorkItem> query` 上按 `if (assigneeId is not null) query = query.Where(...)` 追加条件，**四个查询都要用同一个 `query`**，否则口径会不一致。

**自我检查信号**：`?assigneeId=1` 的 `byStatus` 之和等于 `?assigneeId=1` 列表接口的 `total`；不传参数时结果与第 2 段一致；`unassigned` 在带 `assigneeId` 过滤时应为 0。能说出「为什么四个查询必须共用同一个 IQueryable」，就说明看懂了口径一致性。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`byStatus` 的 count 之和与列表 `total` 对不上。
根因：统计用了 `_db.WorkItems`、列表用了另一个带筛选的 query；或软删除 `HasQueryFilter` 在一处被 `IgnoreQueryFilters()` 绕过；或两次请求之间数据被并发改了。
修复：统计与列表共用同一个查询入口；确认没有 `IgnoreQueryFilters()`；核对时尽量连续发两条请求或用上面只读 SQL 独立验证。
下次如何识别：口径不一致先查「是不是两个不同的 IQueryable」，再查数据是否中途变化。

**坑 2**
现象：`/api/workitems/statistics` 返回 404 或被 `GetById` 动作接走，报参数绑定失败。
根因：`{id:int}` 路由与常量段 `statistics` 的优先级/约束配置不对，或动作顺序写错。
修复：确认 `GetById` 的模板是 `"{id:int}"`（带 int 约束），`Statistics` 用 `[HttpGet("statistics")]`；用 `-i` 看实际命中的动作与状态码。
下次如何识别：路由冲突先看约束与常量段，不是先改方法名。

**坑 3**
现象：日志里看到 `SELECT [w].[Id], [w].[Title], ... FROM [WorkItem]`，全表列都被查出来了。
根因：`GroupBy` 之前调用了 `ToListAsync()` / `AsEnumerable()`，把查询物化成内存集合，LINQ to Objects 接管了后续分组。
修复：保持整个链条都是 `IQueryable`，终止方法只在最后调用一次；`AsNoTracking()` 不会物化，可以放心用。
下次如何识别：看日志里 SQL 的形状，出现全列 SELECT 就说明聚合没下推。

**坑 4**
现象：`byStatus` 里出现 `status: 99` 之类的分组。
根因：有绕过 API 的写入或早期演示数据带非法枚举值；EF Core 的 `HasConversion<int>()` 只管转换，不做合法性检查。
修复：用只读 SQL 找出这些行并按 `AGENTS.md` 处理（训练库里可修正演示数据，但不得删真实业务数据）；同时确认 Day 20/22/23 的 `Enum.IsDefined` 与 `[Range]` 都在。
下次如何识别：统计里出现意外分组，往往是校验缺口而不是统计代码错。

## 6. 这一遍留下了什么

现在能独立做的事：写出把 `GroupBy` 下推到 SQL Server 的统计接口；让统计与列表共用查询入口以保证口径一致；用只读 SQL 与列表接口双向核对结果；用路由约束避免常量段与 id 段冲突。

现在能解释的事：表达式树上的 `GroupBy` 与内存 `GroupBy` 的差别；为什么统计不该擅自新增业务口径；`HasQueryFilter` 怎么让软删除决策自动影响统计；四次往返换来了什么、什么时候才需要合并；枚举列出现脏数据时统计会怎么暴露校验缺口。

**还不理解的点**（自己填）：
-
-
