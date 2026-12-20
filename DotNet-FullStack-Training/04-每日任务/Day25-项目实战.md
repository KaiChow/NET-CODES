# Day 25：操作日志与显式事务

## 1. 今天让项目多出什么

今天点亮 `GET /api/workitems/{id}/logs`，并实现 PRD 5.6「更新任务时记录关键字段变化」：更新任务与写日志在**同一个显式事务**里，要么都成功、要么都回滚。

**看到什么算对**：PUT 改标题与状态后，`GET /api/workitems/{id}/logs` 返回两条日志（`Title`、`Status`），各带 `OldValue` / `NewValue`；只改一个字段就只有一条；故意制造一次失败时任务与日志都没有落库；`dotnet build` 0 错误；Day 19–24 的所有端点回归通过。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server`，重点是 Service 里的**事务边界**与 `SaveChangesAsync` 一次提交多张表。

**依赖前一天的哪个可运行结果**：Day 24 的评论端点能 201/404、Day 22 的 `UpdateAsync` 能 204/400/404、Day 17 已应用的 Migration（`WorkItemLog` 表与 `IX_WorkItemLog_WorkItemId` 都在库里）、Day 23 的统一错误形状。

**全局地图（沿用 Day 16，只标今天变化）**：链路不变；数据模型不变（消费 `WorkItemLog` 表）；API 契约表今天点亮 `GET /api/workitems/{id}/logs` 一行。

## 2. 先跑起来（知其然）

**第一步：给更新 DTO 加操作人**（`api/DTOs/WorkItemWriteDto.cs` 的 `WorkItemUpdateDto` 里追加一个属性，其余特性不变）：

```csharp
[StringLength(100, ErrorMessage = "操作人最长 100 字符")]
public string Operator { get; set; } = "system";
```

本期 PRD 第 3 节说明训练阶段使用模拟用户、不含正式登录，所以 `Operator` 由请求传入并给默认值 `system`；Day 30 代码审查会把它列为已知简化，不要今天自己造认证。

**第二步：加日志 DTO**（`api/DTOs/WorkItemLogDto.cs`）：

```csharp
namespace WorkTrackerPro.Api.DTOs;

public class WorkItemLogDto
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string Operator { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
```

**第三步：把 `UpdateAsync` 整体替换成带事务与字段 diff 的版本**（方法片段，沿用 `WorkItemService.cs` 的 `using` 与 `namespace`；额外需要 `using Microsoft.EntityFrameworkCore.Storage;` 可省略，`await using var` 的类型由 `BeginTransactionAsync` 推断）：

```csharp
public async Task<Result<WorkItemDetailDto>> UpdateAsync(int id, WorkItemUpdateDto dto)
{
    var invalid = Validate(dto.Title, dto.Status, dto.Priority);
    if (invalid is not null) return Result<WorkItemDetailDto>.Fail(invalid, "BadRequest");

    var target = (WorkItemStatus)dto.Status;
    var now = DateTime.UtcNow;

    // 更新主表 + 写日志：两个表的写入必须在同一事务里
    await using var tx = await _db.Database.BeginTransactionAsync();
    try
    {
        var item = await _db.WorkItems.FindAsync(id);       // 跟踪查询，事务内
        if (item is null)
        {
            await tx.RollbackAsync();
            return Result<WorkItemDetailDto>.Fail("任务不存在", "NotFound");
        }

        if (item.Status == WorkItemStatus.Done && target != WorkItemStatus.Done)
        {
            await tx.RollbackAsync();
            return Result<WorkItemDetailDto>.Fail("已完成任务不允许重新打开", "BadRequest");
        }

        var logs = new List<WorkItemLog>();
        void Log(string action, string? oldValue, string? newValue) => logs.Add(new WorkItemLog
        {
            WorkItemId = item.Id, Action = action,
            OldValue = oldValue, NewValue = newValue,
            Operator = dto.Operator, CreatedAt = now
        });

        // 只记录真正变化的字段，避免日志表被无变化更新刷爆（PRD 5.6）
        if (item.Title != dto.Title) Log("Title", item.Title, dto.Title);
        if (item.Status != target) Log("Status", item.Status.ToString(), target.ToString());
        if (item.Priority != (WorkItemPriority)dto.Priority)
            Log("Priority", item.Priority.ToString(), ((WorkItemPriority)dto.Priority).ToString());
        if (item.Description != dto.Description) Log("Description", item.Description, dto.Description);
        if (item.AssigneeId != dto.AssigneeId)
            Log("AssigneeId", item.AssigneeId?.ToString(), dto.AssigneeId?.ToString());
        if (item.DueDate != dto.DueDate)
            Log("DueDate", item.DueDate?.ToString("O"), dto.DueDate?.ToString("O"));

        item.Title = dto.Title;
        item.Description = dto.Description;
        item.Status = target;
        item.Priority = (WorkItemPriority)dto.Priority;
        item.AssigneeId = dto.AssigneeId;
        item.DueDate = dto.DueDate;
        item.UpdatedAt = now;

        if (logs.Count > 0) _db.Logs.AddRange(logs);
        var affected = await _db.SaveChangesAsync();       // 一次提交：UPDATE + 若干 INSERT
        await tx.CommitAsync();

        return affected > 0
            ? Result<WorkItemDetailDto>.Ok(ToDetail(item))
            : Result<WorkItemDetailDto>.Fail("任务不存在", "NotFound");
    }
    catch
    {
        await tx.RollbackAsync();
        throw;                                             // 交给 Day 23 的全局异常处理
    }
}
```

**第四步：在 `IWorkItemService` 加查询方法并到 Service 里实现**（方法片段）：

```csharp
Task<Result<PagedResult<WorkItemLogDto>>> GetLogsAsync(int workItemId, int page, int pageSize);
```

```csharp
public async Task<Result<PagedResult<WorkItemLogDto>>> GetLogsAsync(
    int workItemId, int page, int pageSize)
{
    page = page < 1 ? 1 : page;
    pageSize = pageSize is < 1 or > 100 ? 20 : pageSize;

    if (!await _db.WorkItems.AsNoTracking().AnyAsync(w => w.Id == workItemId))
        return Result<PagedResult<WorkItemLogDto>>.Fail("任务不存在", "NotFound");

    IOrderedQueryable<WorkItemLog> ordered = _db.Logs.AsNoTracking()
        .Where(l => l.WorkItemId == workItemId)
        .OrderByDescending(l => l.CreatedAt)
        .ThenByDescending(l => l.Id);                 // 稳定排序，最新在前

    var total = await ordered.CountAsync();
    var items = await ordered
        .Skip((page - 1) * pageSize).Take(pageSize)
        .Select(l => new WorkItemLogDto
        {
            Id = l.Id, WorkItemId = l.WorkItemId, Action = l.Action,
            OldValue = l.OldValue, NewValue = l.NewValue,
            Operator = l.Operator, CreatedAt = l.CreatedAt
        })
        .ToListAsync();

    return Result<PagedResult<WorkItemLogDto>>.Ok(new PagedResult<WorkItemLogDto>
    {
        Items = items, Total = total, Page = page, PageSize = pageSize
    });
}
```

**第五步：Controller 追加动作**（方法片段，沿用 `WorkItemsController` 的 `namespace` 与 `using`）：

```csharp
[HttpGet("{id:int}/logs")]
public async Task<ActionResult<PagedResult<WorkItemLogDto>>> GetLogs(
    int id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
{
    var r = await _service.GetLogsAsync(id, page, pageSize);
    return r.IsSuccess ? r.Data! : MapError(r.Code, r.Error);
}
```

**第六步：构建并逐条验证**（`1` 换成当前库里真实存在的任务 id）

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k -i -X PUT https://localhost:7029/api/workitems/1 -H "Content-Type: application/json" -d '{"title":"写讲义（修订）","description":"Day16 课程","status":2,"priority":3,"assigneeId":2,"dueDate":"2026-12-30T00:00:00","operator":"张三"}'
curl -k "https://localhost:7029/api/workitems/1/logs?page=1&pageSize=20"
curl -k -i -X PUT https://localhost:7029/api/workitems/1 -H "Content-Type: application/json" -d '{"title":"写讲义（修订）","description":"Day16 课程","status":2,"priority":3,"assigneeId":2,"dueDate":"2026-12-30T00:00:00","operator":"张三"}'
curl -k "https://localhost:7029/api/workitems/1/logs?page=1&pageSize=20"
curl -k -i -X PUT https://localhost:7029/api/workitems/99999 -H "Content-Type: application/json" -d '{"title":"x","status":1,"priority":1,"operator":"张三"}'
```

看到什么算对：第一条 `204`；第二条 `items` 里有 `Title` 与 `Status`（以及 Priority/AssigneeId/DueDate 等实际变化的字段）多条日志，`OldValue` / `NewValue` 能对应上前后值；第三条再提交**完全相同**的更新返回 `204`；第四条 `total` 与第二条相同——**无变化不写日志**；第五条 `404` 且为 Day 23 的 `ProblemDetails` 形状。

用只读 SQL 核对事务原子性（应看到同一批日志的 `CreatedAt` 一致、且没有「只有日志没有任务更新」的孤儿记录）：

```sql
SELECT l.Id, l.Action, l.OldValue, l.NewValue, l.Operator, l.CreatedAt
FROM [WorkItemLog] AS l
WHERE l.WorkItemId = 1
ORDER BY l.CreatedAt DESC, l.Id DESC;
```

## 3. 再看为什么（所以然）

**数据流**：拿 `UpdateAsync` 看，`BeginTransactionAsync` 开启事务 → `FindAsync` 跟踪查询（在事务内）→ 逐字段比较生成 `List<WorkItemLog>` → 改实体属性 → `AddRange(logs)` → **一次** `SaveChangesAsync` 把 `UPDATE WorkItem` 与多个 `INSERT WorkItemLog` 放在同一事务里提交 → `CommitAsync`。如果中间任何一步抛异常，`catch` 里 `RollbackAsync` 把两表一起回滚，再 `throw` 交给 Day 23 的 `UseExceptionHandler` 变成统一 500。这正是 `AGENTS.md` 第 3 节「对主从表写入、状态变更等事务边界必须解释」要的东西。

为什么 Day 24 不需要、今天需要：Day 24 只写 `Comment` 一张表，`SaveChangesAsync` 自身就是事务；今天要写 `WorkItem` 和 `WorkItemLog` 两张表，且要求「任务改了但日志没记」绝不能发生，所以必须显式事务。对照 Day 10 讲义里的 WAL、锁与 `XACT_STATE`：显式事务持锁时间更长，所以事务里别做远程调用或耗时计算——上面只做了内存里的字段比较，是正确形状。

**为什么不写更简单的那种**：新手直觉是「更新完再单独插一条日志」或「每个字段不管变没变都记」：

```csharp
// 新手直觉版本：两次 SaveChanges，没有事务
item.Title = dto.Title;
await _db.SaveChangesAsync();
_db.Logs.Add(new WorkItemLog { Action = "Update", ... });
await _db.SaveChangesAsync();
```

具体崩在哪：

- 两次 `SaveChangesAsync` 是两个事务：第一条成功、第二条失败时，任务已改但日志丢了，PRD 5.6 的「记录关键字段变化」出现缺口，审计时查不到是谁改的。
- 日志只有 `Action = "Update"` 没有 `OldValue` / `NewValue`，违背 PRD 第 4 节 `WorkItemLog` 的字段定义与 5.6 的「关键字段变化」；今天按字段 diff，才能回答「哪个字段从什么改成什么」。
- 不管变没变都记：前端表单整包提交时，每次 PUT 都会产生 6 条日志，日志表迅速膨胀，Day 26 统计与 Day 30 审查都会被噪声淹没；所以 `if (item.Title != dto.Title)` 这类判断不是优化，是正确性。
- 把 `Operator` 从实体或数据库上下文里猜，而不是显式传入：本期没有认证（PRD 第 3 节），猜出来的值不可靠；显式传 + 默认值 `system` 是可追溯的简化。

**失败路径**：任务不存在 / 状态流转非法 → `RollbackAsync` 后返回明确 404/400（注意回滚要在 return 前，否则事务悬挂）；无字段变化 → 不写日志但仍更新 `UpdatedAt`（因为赋值了 `now`），返回 204；数据库异常 → 回滚 + 全局 500；并发两个 PUT 同时改同一条 → 本期没有乐观并发令牌，后写覆盖先写（`AGENTS.md` 第 5 节要求「对状态变更、重复提交、并发写入考虑保护措施」，今天先明确列为已知风险，Day 30 代码审查再给方案，不引入超出当前任务的复杂度）。

**按 Day 16 决策记录取用的分支写法**：

- 决策 2 **允许完成后重开**：删掉 `item.Status == Done && target != Done` 那段；但 `Status` 的 diff 日志仍会记录这次流转，历史不断。
- 决策 2 **不允许**：保留那段，注意它已在事务内且回滚后才返回 400。
- 决策 1 **软删除**：`DeleteAsync` 应改成 `item.IsDeleted = true` 并同样写一条 `Action = "Delete"` 的日志（在显式事务里），让「谁删的」可追溯；物理删除则评论/日志按 Day 17 的级联行为处理。
- 决策 5 非 UTC：把 `now` 换成统一时间提供函数，日志的 `CreatedAt` 与任务的 `UpdatedAt` 必须是同一个 `now`，否则时间线对不上。

## 4. 自己改一遍

不动事务骨架，做同结构的一件事：给 `CreateAsync` 和 `DeleteAsync` 也补上日志——新建时记一条 `Action = "Create"`，删除时记一条 `Action = "Delete"`，都放在显式事务里与实体写入一起提交。提示：新建时 `item.Id` 要等 `SaveChangesAsync` 之后才有值，所以日志的 `WorkItemId` 要在 `Add(item)` 并保存后赋值，或者把两次写入合并成一次 `SaveChangesAsync`（先 `Add` 日志再一起保存，EF Core 会先插主表拿 Id 再插从表）。

**自我检查信号**：新建后 `GET /logs` 能看到 `Create` 日志且 `WorkItemId` 正确；删除后日志按你的决策分支存在或随级联消失；故意让删除失败时任务与日志都没变。能说出「为什么新建的日志不能先拿 Id」，就说明看懂了自增主键与事务内写入顺序。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`BeginTransactionAsync` 报「The configured execution strategy does not support user-initiated transactions」或事务内 `SaveChangesAsync` 报错。
根因：连接串启用了重试执行策略（如 `EnableRetryOnFailure`）时，EF Core 不允许用户直接开事务，要用执行策略包装；训练库默认未启用，但若之前配置过就会撞上。
修复：先检查 `UseSqlServer` 的配置有没有 `EnableRetryOnFailure`；本训练阶段按 `AGENTS.md` 不引入额外复杂度，移除该配置或改成 `CreateExecutionStrategy().ExecuteAsync(...)` 包装，不要删掉事务。
下次如何识别：事务相关报错先看连接串的执行策略配置。

**坑 2**
现象：`GET /logs` 返回 200 但 `items` 为空，而 SQL 里明明有日志。
根因：日志查询里 `WorkItemId` 用了错误的 id（比如把路由 id 写成了别的值），或软删除决策下 `HasQueryFilter` 把主表预检过滤掉后返回了 404 却被前端当成空列表。
修复：用 `-i` 看状态码；用上面只读 SQL 按 `WorkItemId` 核对；确认 `AnyAsync` 预检与 `Where(l => l.WorkItemId == workItemId)` 用的是同一个参数。
下次如何识别：先分清「404」和「200 空列表」，再看过滤条件。

**坑 3**
现象：无变化的 PUT 仍不断产生日志。
根因：字段比较写成了 `if (dto.Title is not null)` 而不是与 `item.Title` 比较；或把 `UpdatedAt = now` 也算进了 diff。
修复：按上面代码逐字段与实体旧值比较；`UpdatedAt` 是系统字段，不作为业务变化记录。
下次如何识别：diff 的判断依据必须是「旧值 vs 新值」，不是「新值有没有传」。

**坑 4**
现象：某次 PUT 返回 500 后，任务字段变了但日志没有，或反过来。
根因：回滚放在了 `catch` 之外、或 return 分支没回滚导致事务悬挂后被后续请求复用；也可能是误用了两次 `SaveChangesAsync`。
修复：所有 return 分支在事务内先 `RollbackAsync`；catch 里回滚后再 throw；保持一次 `SaveChangesAsync`。用只读 SQL 核对两表是否一致。
下次如何识别：原子性问题先数 `SaveChangesAsync` 的次数与每个 return 分支有没有回滚。

## 6. 这一遍留下了什么

现在能独立做的事：用 `BeginTransactionAsync` / `CommitAsync` / `RollbackAsync` 包住主从表写入；按字段 diff 生成只追加的操作日志；把事务边界与失败分支一一对应；用只读 SQL 验证原子性。

现在能解释的事：为什么单表 `SaveChangesAsync` 是事务、两表写入要显式事务；为什么日志要有 `OldValue` / `NewValue` 且只记变化字段；为什么回滚要在 return 前；为什么事务里不做耗时操作；软删除决策怎么影响删除日志；并发覆盖为什么是本期已知风险。

**还不理解的点**（自己填）：
-
-
