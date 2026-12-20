# Day 20：任务详情、新增、编辑、删除

## 1. 今天让项目多出什么

今天把列表页背后的四个写/读动作补齐：`GET /api/workitems/{id}`、`POST /api/workitems`、`PUT /api/workitems/{id}`、`DELETE /api/workitems/{id}`，并且每个写操作都返回**明确的成功或失败结果**（PRD 5.8）。

**看到什么算对**：POST 返回 `201` 且带 `Location` 响应头；GET 不存在的 id 返回 `404`；PUT 成功返回 `204`，更新后 `UpdatedAt` 变化；DELETE 返回 `204`，再查该 id 得到 `404`；列表接口随后能看到新增的行、看不到删除的行。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 全链路，但重点是 `DbContext` 的**变更跟踪与 SaveChanges 事务边界**。Service 层仍未抽（Day 22）。

**依赖前一天的哪个可运行结果**：Day 19 的列表接口能返回 4 条演示数据、`dotnet ef migrations list` 无 Pending、`dotnet build` 0 错误。若列表还是 500，先按 Day 19 第 5 段修表结构或连接问题，不要往上叠写操作。

**全局地图（沿用 Day 16，只标今天变化）**：链路今天全通；数据模型不变；API 契约表今天点亮 `GET /api/workitems/{id}`、`POST /api/workitems`、`PUT /api/workitems/{id}`、`DELETE /api/workitems/{id}` 四行；评论、日志、统计仍未实现。

## 2. 先跑起来（知其然）

**第一步：加三组 DTO**（`api/DTOs/` 下，按文件注释分别复制，每个文件都带自己的 `namespace`）。写操作专用 DTO 是 `AGENTS.md`「使用 DTO 隔离外部输入与持久化实体」的落点：`Id`、`CreatedAt`、`UpdatedAt`、`IsDeleted` 都不允许外部传进来。

```csharp
// api/DTOs/WorkItemWriteDto.cs
using WorkTrackerPro.Api.Models;

namespace WorkTrackerPro.Api.DTOs;

public class WorkItemCreateDto
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int Status { get; set; }
    public int Priority { get; set; }
    public int? AssigneeId { get; set; }
    public DateTime? DueDate { get; set; }
}

public class WorkItemUpdateDto
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int Status { get; set; }
    public int Priority { get; set; }
    public int? AssigneeId { get; set; }
    public DateTime? DueDate { get; set; }
}

// api/DTOs/WorkItemDetailDto.cs
namespace WorkTrackerPro.Api.DTOs;

public class WorkItemDetailDto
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
}
```

**第二步：在 `WorkItemsController` 里追加四个动作**（`List` 方法保持不动；下面是方法片段，沿用 Day 19 该文件的 `namespace` 与 `using`）：

```csharp
[HttpGet("{id:int}")]
public async Task<ActionResult<WorkItemDetailDto>> GetById(int id)
{
    var item = await _db.WorkItems.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
    if (item is null) return NotFound();                    // 明确失败结果，不是异常

    return new WorkItemDetailDto
    {
        Id = item.Id, Title = item.Title, Description = item.Description,
        Status = item.Status, Priority = item.Priority,
        AssigneeId = item.AssigneeId, DueDate = item.DueDate,
        CreatedAt = item.CreatedAt, UpdatedAt = item.UpdatedAt
    };
}

[HttpPost]
public async Task<ActionResult<WorkItemDetailDto>> Create(WorkItemCreateDto dto)
{
    // PRD 5.1：去首尾空格后仍不能为空；5.2：状态取约定枚举值
    if (string.IsNullOrWhiteSpace(dto.Title)) return BadRequest("标题不能为空");
    if (!Enum.IsDefined(typeof(WorkItemStatus), dto.Status)) return BadRequest("状态值非法");
    if (!Enum.IsDefined(typeof(WorkItemPriority), dto.Priority)) return BadRequest("优先级值非法");

    var now = DateTime.UtcNow;                             // 口径按 Day 16 决策 5 的记录
    var item = new WorkItem
    {
        Title = dto.Title, Description = dto.Description,
        Status = (WorkItemStatus)dto.Status, Priority = (WorkItemPriority)dto.Priority,
        AssigneeId = dto.AssigneeId, DueDate = dto.DueDate,
        CreatedAt = now, UpdatedAt = now
    };

    _db.WorkItems.Add(item);
    await _db.SaveChangesAsync();                          // 单表写入，SaveChanges 自身即事务边界
    return CreatedAtAction(nameof(GetById), new { id = item.Id }, ToDetail(item));
}

[HttpPut("{id:int}")]
public async Task<IActionResult> Update(int id, WorkItemUpdateDto dto)
{
    if (string.IsNullOrWhiteSpace(dto.Title)) return BadRequest("标题不能为空");
    if (!Enum.IsDefined(typeof(WorkItemStatus), dto.Status)) return BadRequest("状态值非法");
    if (!Enum.IsDefined(typeof(WorkItemPriority), dto.Priority)) return BadRequest("优先级值非法");

    var item = await _db.WorkItems.FindAsync(id);          // 跟踪查询，SaveChanges 才会写回
    if (item is null) return NotFound();

    item.Title = dto.Title;
    item.Description = dto.Description;
    item.Status = (WorkItemStatus)dto.Status;
    item.Priority = (WorkItemPriority)dto.Priority;
    item.AssigneeId = dto.AssigneeId;
    item.DueDate = dto.DueDate;
    item.UpdatedAt = DateTime.UtcNow;

    var affected = await _db.SaveChangesAsync();           // 影响行数，可作明确结果
    return affected > 0 ? NoContent() : NotFound();
}

[HttpDelete("{id:int}")]
public async Task<IActionResult> Delete(int id)
{
    var item = await _db.WorkItems.FindAsync(id);
    if (item is null) return NotFound();
    _db.WorkItems.Remove(item);
    await _db.SaveChangesAsync();
    return NoContent();                                    // 204，无 body
}

private static WorkItemDetailDto ToDetail(WorkItem x) => new()
{
    Id = x.Id, Title = x.Title, Description = x.Description,
    Status = x.Status, Priority = x.Priority, AssigneeId = x.AssigneeId,
    DueDate = x.DueDate, CreatedAt = x.CreatedAt, UpdatedAt = x.UpdatedAt
};
```

**第三步：构建并逐条验证**

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k -i -X POST https://localhost:7029/api/workitems -H "Content-Type: application/json" -d '{"title":"联调验证","description":"Day20","status":1,"priority":2,"assigneeId":1,"dueDate":"2026-12-28T00:00:00"}'
curl -k https://localhost:7029/api/workitems/5
curl -k -i -X PUT https://localhost:7029/api/workitems/5 -H "Content-Type: application/json" -d '{"title":"联调验证（改）","description":"Day20","status":2,"priority":3,"assigneeId":2,"dueDate":null}'
curl -k -i -X DELETE https://localhost:7029/api/workitems/5
curl -k -i https://localhost:7029/api/workitems/5
```

看到什么算对：第一条 `HTTP/1.1 201 Created`，响应头 `Location: https://localhost:7029/api/workitems/5`，body 是带 `id` 与两个时间戳的 JSON；第二条 200 且字段与提交一致；第三条 `204 No Content` 无 body；第四条 `204`；第五条 `404`。若自增 id 不是 5，以 POST 返回的 `id` 为准替换后面四条命令里的数字——**别硬记 5**。

再覆盖两个失败分支（PRD 5.8）：

```text
curl -k -i -X POST https://localhost:7029/api/workitems -H "Content-Type: application/json" -d '{"title":"   ","status":99,"priority":0}'
curl -k -i https://localhost:7029/api/workitems/99999
```

看到什么算对：两条分别返回 `400` 带明确提示、`404`，都不是 500。

## 3. 再看为什么（所以然）

**数据流**：拿 `Update` 看，`[ApiController]` 先把 JSON 绑定并校验到 `WorkItemUpdateDto`（**不是** `WorkItem` 实体）→ `FindAsync(id)` 走的是跟踪查询，返回的实体被变更跟踪器记下原始快照 → 改属性后 `SaveChangesAsync()` 比对快照生成 `UPDATE`，并把返回值作为影响行数 → `204` 或 `404`。`Create` 里 `Add` 把实体标成 `Added`，`SaveChangesAsync` 生成 `INSERT` 并回填自增 `Id`，所以 `CreatedAtAction` 能拿到真实 id 生成 `Location`。`GetById` 用 `AsNoTracking()` 是为了只读详情不进跟踪器，省掉快照开销。

**为什么不写更简单的那种**：新手直觉版本是直接把实体当入参、或者「先删再插」：

```csharp
// 新手直觉版本：直接绑实体，或更新时先删再插
[HttpPost]
public async Task<IActionResult> Create(WorkItem item)
{
    _db.WorkItems.Add(item);
    await _db.SaveChangesAsync();
    return Ok(item);
}
```

具体崩在哪：

- **over-posting**：请求里带 `"id": 999`、`"createdAt": "..."`、`"isDeleted": true` 会被直接绑到实体，攻击者能改本不该由客户端决定的字段；`AGENTS.md` 要求 DTO 隔离外部输入与持久化实体。
- 返回 `Ok(item)` 而不是 `201 + Location`：REST 语义里创建成功应带新资源地址，Day 29 前端联调要靠 `Location` 或响应里的 id 跳转详情页。
- 更新用「先删再插」会换掉主键、触发外键级联把评论和日志一起带走（PRD 5.4「完成任务后仍保留历史记录」、5.5 关系约束），历史直接断掉。
- 不校验 `Status` 就 `(WorkItemStatus)dto.Status`：`99` 这种值强转不抛异常（Day 16 知识点讲过），会静默写进库，Day 26 统计出现幽灵分组。

**失败路径与事务边界**：今天 `Create` / `Update` / `Delete` 都是**单表写入**，`SaveChangesAsync()` 自身就是一个事务，不需要显式 `BeginTransaction`（`AGENTS.md` 要求事务边界必须解释，这里解释清楚即可）。Day 24 评论、Day 25 日志会涉及主从表一起写，那时才需要显式事务。失败结果全部是明确值：`400`（标题/枚举非法）、`404`（不存在）、`204`（成功无 body）、`201`（创建成功），没有靠异常当流程控制，符合 PRD 5.8。重复 POST 目前会产生两条数据——本期 PRD 不含幂等要求，先不引入额外复杂度，Day 30 代码审查时列为已知风险。

**按 Day 16 决策记录取用的分支写法**（照自己那条记录取一条，别两条都留）：

- 决策 1 **物理删除**（上面代码）：保持 `_db.WorkItems.Remove(item)`；Day 17 的 `Cascade` 会带走评论，日志的删除行为按你在 Day 17 补的配置走，两类从表行为要一致。
- 决策 1 **软删除**：把 `Delete` 改成 `item.IsDeleted = true; item.UpdatedAt = DateTime.UtcNow; await _db.SaveChangesAsync(); return NoContent();`；Day 17 的 `HasQueryFilter` 会让列表、详情、后续统计自动过滤，`Remove` 不能再用。
- 决策 5 非 UTC：把两处 `DateTime.UtcNow` 换成团队既有策略的统一赋值函数，别一处 UTC 一处本地时间；`DueDate` 由客户端传入，口径也要在同一处说明。
- 决策 2「完成后能否再次打开」：`Update` 里若不允许，需在改 `Status` 前比较 `item.Status == WorkItemStatus.Done && (WorkItemStatus)dto.Status != Done` 并返回明确 `400`；允许则不加这段。今天先不写，等 Day 22 Service 层统一放状态合法性判断。

## 4. 自己改一遍

不动四个动作的骨架，做同结构的一件事：给 `Create` / `Update` 补上 PRD 5.3「负责人必须存在且有效（如果指定负责人）」的分支——`AssigneeId` 非 null 时查 `User` 且 `IsActive` 为 true，不满足返回明确 `400`。提示：`await _db.Users.AsNoTracking().AnyAsync(u => u.Id == dto.AssigneeId && u.IsActive)`，注意 `int?` 的判断要先确认有值。

**自我检查信号**：`assigneeId: 3`（王五 `IsActive = 0`）返回 400；`assigneeId: 999` 返回 400；`assigneeId: null` 能正常创建；`assigneeId: 1` 正常。能说出「为什么这条校验要在写库之前、且不能只靠外键」，就说明看懂了业务规则与数据库约束的分工。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：POST 返回 400 且 body 是 `{"errors":{"...":["The field ..."]}}` 之类的自动校验错误，或 `status`/`priority` 被绑成 0。
根因：`[ApiController]` 会自动做模型绑定校验并返回 400；JSON 里字段名大小写、日期格式不符时绑定失败。状态用 `int` 接收，缺字段时是默认值 `0`（`Open`），看起来「合法」但其实漏传。
修复：用 `-i` 看完整响应；按 DTO 的 camelCase 字段名提交；对 `Status` / `Priority` 这类「0 也是合法值」的字段，在 Day 23 统一校验里显式检查是否缺失，不要依赖默认值。
下次如何识别：`[ApiController]` 的 400 是框架给的，业务 400 是自己代码给的，两者 body 形状不同。

**坑 2**
现象：PUT 之后数据库里 `UpdatedAt` 没变，或压根没更新。
根因：把查询写成了 `AsNoTracking()`，变更跟踪器没有快照，`SaveChangesAsync()` 生成不了 `UPDATE`；或忘了给 `UpdatedAt` 赋值。
修复：更新路径用 `FindAsync` / 跟踪查询；用 `SaveChangesAsync()` 的返回值确认影响行数（`affected > 0`）。
下次如何识别：写操作前先问「这个实体在跟踪器里吗」，读操作才用 `AsNoTracking`。

**坑 3**
现象：DELETE 返回 500，日志里是外键约束冲突 `The DELETE statement conflicted with the REFERENCE constraint`。
根因：Day 17 给 `WorkItemLog` 配的删除行为与 `Comment` 不一致（比如日志用了 `Restrict`），或演示数据里已有挂在该任务下的日志/评论。
修复：按 `AGENTS.md` 不要删数据绕过去；核对 `OnModelCreating` 里两类从表的 `OnDelete` 是否一致、是否符合 PRD 5.5 与你的决策记录；需要改级联就走一条新 Migration 并审查 Up/Down。
下次如何识别：删除类 500 先看外键与级联配置，不是先加重试。

**坑 4**
现象：POST 成功后 `curl /api/workitems/5` 返回 404，但列表里能看到新行。
根因：把 POST 响应里的 `id` 看错了或硬记了 `5`；自增主键受之前插入/删除影响，不一定是 5。
修复：以后每条命令都用 POST 实际返回的 `id`；也可以先用 `curl -k "https://localhost:7029/api/workitems?page=1&pageSize=100"` 查出 id 再用。
下次如何识别：任何 `{id}` 路由的验证都先拿到真实 id，不靠猜。

## 6. 这一遍留下了什么

现在能独立做的事：写出带明确状态码的详情/新增/编辑/删除四个端点；用写专用 DTO 挡住 over-posting；区分跟踪查询与只读查询；用 `SaveChangesAsync()` 的影响行数做结果判断；用 curl 覆盖 201/204/400/404。

现在能解释的事：变更跟踪快照怎么生成 `UPDATE`；为什么 `SaveChangesAsync` 单表写入本身就是事务；为什么 `201 + Location` 而不是 `200`；为什么枚举强转前必须 `Enum.IsDefined`；软删除与物理删除分别会改动哪些代码；为什么外键级联要在建表时定清楚。

**还不理解的点**（自己填）：
-
-
