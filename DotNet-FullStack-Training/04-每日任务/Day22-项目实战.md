# Day 22：Service 层、DTO 与业务规则归位

## 1. 今天让项目多出什么

今天把散落在 Controller 里的业务规则搬到 `IWorkItemService` / `WorkItemService`，Controller 只做「HTTP ↔ 结果」的翻译，并用一个明确的 `Result<T>` 承载成功与失败（PRD 5.8）。**外部行为不变**：Day 19–21 的所有 curl 今天应该原样通过，这是一次重构而不是加功能。

**看到什么算对**：`dotnet build` 0 错误；Day 20 的 POST/PUT/DELETE 与 Day 19/21 的列表筛选逐条回归通过；`Program.cs` 里能看到 `AddScoped<IWorkItemService, WorkItemService>()`；Controller 里不再出现 `Enum.IsDefined`、`IsNullOrWhiteSpace`、`FindAsync` 这类业务判断。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 的第三格**第一次真正存在**。前两格与后两格今天只做接线，不改行为。

**依赖前一天的哪个可运行结果**：Day 21 的筛选组合 curl 能返回正确 `total`，Day 20 的四个端点能正常 201/204/400/404。若这些还没跑通，先修通再重构——带着坏行为做分层，出了问题分不清是重构还是原来就坏。

**全局地图（沿用 Day 16，只标今天变化）**：链路点亮 Service 层；数据模型不变；API 契约表不变（无新端点）。

## 2. 先跑起来（知其然）

**第一步：加结果类型与接口**（`api/Services/` 下，按文件注释分别复制，每个文件都带自己的 `namespace`）：

```csharp
// api/Services/Result.cs
namespace WorkTrackerPro.Api.Services;

public class Result<T>
{
    public bool IsSuccess { get; }
    public T? Data { get; }
    public string? Error { get; }
    public string? Code { get; }              // 供 Controller 映射到状态码

    private Result(bool ok, T? data, string? error, string? code)
        => (IsSuccess, Data, Error, Code) = (ok, data, error, code);

    public static Result<T> Ok(T data) => new(true, data, null, null);
    public static Result<T> Fail(string error, string code) => new(false, default, error, code);
}

// api/Services/IWorkItemService.cs
using WorkTrackerPro.Api.DTOs;

namespace WorkTrackerPro.Api.Services;

public interface IWorkItemService
{
    Task<Result<WorkItemDetailDto>> GetByIdAsync(int id);
    Task<Result<WorkItemDetailDto>> CreateAsync(WorkItemCreateDto dto);
    Task<Result<WorkItemDetailDto>> UpdateAsync(int id, WorkItemUpdateDto dto);
    Task<Result<bool>> DeleteAsync(int id);
}
```

`Code` 用字符串常量表达失败类别（`BadRequest` / `NotFound`），Service 不引用 `Microsoft.AspNetCore.Mvc`，这样它不依赖 HTTP 层——这正是分层的意义。

**第二步：实现 Service**（把 Day 20 的规则原样搬过来，只加一处状态合法性判断）：

```csharp
// api/Services/WorkItemService.cs
using Microsoft.EntityFrameworkCore;
using WorkTrackerPro.Api.Data;
using WorkTrackerPro.Api.DTOs;
using WorkTrackerPro.Api.Models;

namespace WorkTrackerPro.Api.Services;

public class WorkItemService : IWorkItemService
{
    private readonly AppDbContext _db;
    public WorkItemService(AppDbContext db) => _db = db;

    public async Task<Result<WorkItemDetailDto>> GetByIdAsync(int id)
    {
        var x = await _db.WorkItems.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id);
        return x is null
            ? Result<WorkItemDetailDto>.Fail("任务不存在", "NotFound")
            : Result<WorkItemDetailDto>.Ok(ToDetail(x));
    }

    public async Task<Result<WorkItemDetailDto>> CreateAsync(WorkItemCreateDto dto)
    {
        var invalid = Validate(dto.Title, dto.Status, dto.Priority);
        if (invalid is not null) return Result<WorkItemDetailDto>.Fail(invalid, "BadRequest");

        if (dto.AssigneeId is int uid &&
            !await _db.Users.AsNoTracking().AnyAsync(u => u.Id == uid && u.IsActive))
            return Result<WorkItemDetailDto>.Fail("负责人不存在或已停用", "BadRequest");   // PRD 5.3

        var now = DateTime.UtcNow;
        var item = new WorkItem
        {
            Title = dto.Title, Description = dto.Description,
            Status = (WorkItemStatus)dto.Status, Priority = (WorkItemPriority)dto.Priority,
            AssigneeId = dto.AssigneeId, DueDate = dto.DueDate,
            CreatedAt = now, UpdatedAt = now
        };
        _db.WorkItems.Add(item);
        await _db.SaveChangesAsync();
        return Result<WorkItemDetailDto>.Ok(ToDetail(item));
    }

    public async Task<Result<WorkItemDetailDto>> UpdateAsync(int id, WorkItemUpdateDto dto)
    {
        var invalid = Validate(dto.Title, dto.Status, dto.Priority);
        if (invalid is not null) return Result<WorkItemDetailDto>.Fail(invalid, "BadRequest");

        var item = await _db.WorkItems.FindAsync(id);       // 跟踪查询
        if (item is null) return Result<WorkItemDetailDto>.Fail("任务不存在", "NotFound");

        var target = (WorkItemStatus)dto.Status;
        // 决策 2「完成后能否再次打开」的分支写法见第 3 段，按你的记录取一条
        if (item.Status == WorkItemStatus.Done && target != WorkItemStatus.Done)
            return Result<WorkItemDetailDto>.Fail("已完成任务不允许重新打开", "BadRequest");

        item.Title = dto.Title;
        item.Description = dto.Description;
        item.Status = target;
        item.Priority = (WorkItemPriority)dto.Priority;
        item.AssigneeId = dto.AssigneeId;
        item.DueDate = dto.DueDate;
        item.UpdatedAt = DateTime.UtcNow;

        var affected = await _db.SaveChangesAsync();
        return affected > 0
            ? Result<WorkItemDetailDto>.Ok(ToDetail(item))
            : Result<WorkItemDetailDto>.Fail("任务不存在", "NotFound");
    }

    public async Task<Result<bool>> DeleteAsync(int id)
    {
        var item = await _db.WorkItems.FindAsync(id);
        if (item is null) return Result<bool>.Fail("任务不存在", "NotFound");
        _db.WorkItems.Remove(item);
        await _db.SaveChangesAsync();
        return Result<bool>.Ok(true);
    }

    private static string? Validate(string? title, int status, int priority)
    {
        if (string.IsNullOrWhiteSpace(title)) return "标题不能为空";                    // PRD 5.1
        if (!Enum.IsDefined(typeof(WorkItemStatus), status)) return "状态值非法";      // PRD 5.2
        if (!Enum.IsDefined(typeof(WorkItemPriority), priority)) return "优先级值非法";
        return null;                                                                  // 合法返回 null：明确结果
    }

    private static WorkItemDetailDto ToDetail(WorkItem x) => new()
    {
        Id = x.Id, Title = x.Title, Description = x.Description,
        Status = x.Status, Priority = x.Priority, AssigneeId = x.AssigneeId,
        DueDate = x.DueDate, CreatedAt = x.CreatedAt, UpdatedAt = x.UpdatedAt
    };
}
```

**第三步：Controller 变薄**（`WorkItemsController` 保留 `List` 方法不动，把 Day 20 的四个动作替换掉，构造函数改为注入 Service；下面按文件注释替换，沿用 `WorkTrackerPro.Api.Controllers` 命名空间）：

```csharp
// api/Controllers/WorkItemsController.cs（保留 using 组，追加 namespace 行）
using WorkTrackerPro.Api.Services;

namespace WorkTrackerPro.Api.Controllers;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    private readonly AppDbContext _db;                 // List 仍直连 DbContext，Day 27 前保持
    private readonly IWorkItemService _service;

    public WorkItemsController(AppDbContext db, IWorkItemService service)
        => (_db, _service) = (db, service);

    private ActionResult MapError(string? code) => code switch
    {
        "NotFound"   => NotFound(),
        "BadRequest" => BadRequest(),
        _            => StatusCode(500)
    };

    [HttpGet("{id:int}")]
    public async Task<ActionResult<WorkItemDetailDto>> GetById(int id)
    {
        var r = await _service.GetByIdAsync(id);
        return r.IsSuccess ? r.Data! : MapError(r.Code);
    }

    [HttpPost]
    public async Task<ActionResult<WorkItemDetailDto>> Create(WorkItemCreateDto dto)
    {
        var r = await _service.CreateAsync(dto);
        return r.IsSuccess
            ? CreatedAtAction(nameof(GetById), new { id = r.Data!.Id }, r.Data)
            : MapError(r.Code);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, WorkItemUpdateDto dto)
    {
        var r = await _service.UpdateAsync(id, dto);
        return r.IsSuccess ? NoContent() : MapError(r.Code);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await _service.DeleteAsync(id);
        return r.IsSuccess ? NoContent() : MapError(r.Code);
    }
}
```

`MapError` 只做一件事：把 Service 的 `Code` 映射成 HTTP 状态码，Controller 里没有任何业务判断。Service 的错误文案今天还没带出去（只用了 `NotFound()` / `BadRequest()` 无 body 形式），Day 23 会用统一的错误响应把文案与 `ProblemDetails` 补齐——这里正是留好的接口。

**第四步：注册并回归**

在 `api/Program.cs` 的 `AddDbContext` 之后加一行：

```csharp
builder.Services.AddScoped<IWorkItemService, WorkItemService>();
```

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k "https://localhost:7029/api/workitems?status=1&priority=2"
curl -k -i -X POST https://localhost:7029/api/workitems -H "Content-Type: application/json" -d '{"title":"分层验证","status":1,"priority":1,"assigneeId":1}'
curl -k -i -X PUT https://localhost:7029/api/workitems/1 -H "Content-Type: application/json" -d '{"title":"写讲义","description":"Day16 课程","status":1,"priority":2,"assigneeId":1,"dueDate":"2026-12-31T00:00:00"}'
curl -k -i -X DELETE https://localhost:7029/api/workitems/99999
curl -k -i -X POST https://localhost:7029/api/workitems -H "Content-Type: application/json" -d '{"title":"   ","status":99,"priority":0}'
```

看到什么算对：与 Day 19–21 完全一致——列表 `total` 正确、POST `201` 带 `Location`、PUT `204`、DELETE 不存在返回 `404`、非法标题返回 `400`。**行为没变**就是今天成功的标志；若某条变了，说明搬运时漏了规则。

## 3. 再看为什么（所以然）

**数据流**：拿 `Create` 看，现在请求经过 `Controller.Create` → `IWorkItemService.CreateAsync` → 校验与 `Users.AnyAsync` 预检 → `Add` + `SaveChangesAsync` → `Result<T>` 回到 Controller → `MapError` 或 `CreatedAtAction`。Controller 里没有任何业务判断，只有「结果转成 HTTP」；Service 里没有任何 `ActionResult`、状态码或 HTTP 概念。这就是 `AGENTS.md`「Controller 不堆积复杂业务规则」与「使用 DTO 隔离外部输入与持久化实体」同时落地的位置。

生命周期上，`AddScoped` 的 `WorkItemService` 注入 `AddDbContext` 注册的 Scoped `AppDbContext`，两者一致；如果误注册成 `AddSingleton`，单例 Service 会长期持有一个 Scoped DbContext（captive dependency），变更跟踪器跨请求复用、连接也不按请求释放，属于典型事故。对照 Vue 经验：Scoped 更像「每个请求新建一次的依赖作用域」，不是全局单例。

**为什么不写更简单的那种**：新手直觉是「Service 里直接抛异常，Controller 用 try/catch」或「Service 返回 `ActionResult`」：

```csharp
// 新手直觉版本：Service 抛异常当流程控制
if (!Enum.IsDefined(typeof(WorkItemStatus), dto.Status)) throw new Exception("状态值非法");
```

具体崩在哪：

- PRD 5.8 要求「所有写操作返回明确成功 / 失败结果」，异常是「程序没预料到的事」，输入非法是预期分支；用异常表达会让每个调用点都要 `catch`，Day 27 单元测试也得改成断言抛异常，且容易漏 catch 变成 500。
- Service 返回 `ActionResult` 会把 HTTP 概念灌进业务层，Service 就没法脱离 Web 项目被测试或复用，也违背 `AGENTS.md` 的分层要求。
- 不用 `Result<T>` 而用「返回 null 表示失败」又会丢掉失败原因，`MapError` 只能一律 404，分不出「标题非法」和「任务不存在」。

`List` 今天仍直连 `AppDbContext` 是**有意的中间状态**：它只有读、没有业务规则，先不为了「整齐」硬抽一层（`AGENTS.md` 要求不引入非当前任务所需复杂度），Day 27 写 Service 单元测试时再决定要不要收进去。

**失败路径与事务边界**：`Validate` 合法返回 `null`、非法返回具体文案；`Code` 只有 `BadRequest` / `NotFound` 两类，`MapError` 兜底 500 是防御性分支而非正常路径。今天仍是单表写入，`SaveChangesAsync` 自身即事务；Day 24/25 主从表一起写时，Service 层正好是放显式事务的地方——这也是今天先把规则搬进来的理由。

**按 Day 16 决策记录取用的分支写法**（照自己那条记录取一条）：

- 决策 2 **不允许完成后重开**：保留上面 `UpdateAsync` 里 `item.Status == Done && target != Done` 那段，返回明确 `400`。
- 决策 2 **允许重开**：删掉那三行，不做状态限制；但 Day 25 操作日志仍要记录这次状态变化。
- 决策 1 **软删除**：把 `DeleteAsync` 的 `_db.WorkItems.Remove(item)` 改成 `item.IsDeleted = true; item.UpdatedAt = DateTime.UtcNow;`，其余不变；`HasQueryFilter` 会让所有查询自动排除。
- 决策 5 非 UTC：把 Service 里两处 `DateTime.UtcNow` 换成统一的时间提供函数，别只改一处。

## 4. 自己改一遍

不动分层骨架，做同结构的一件事：把 Day 19/21 的 `List` 方法也搬进 `IWorkItemService`（加 `Task<PagedResult<WorkItemListItemDto>> ListAsync(...)`），Controller 的 `List` 变成一行 `return await _service.ListAsync(...)`。注意把排序白名单 `SortFields`、`ResolveSort` 一起搬走——它们属于查询规则，不是 HTTP 层的事。

**自我检查信号**：搬完后 Day 19/21 的所有列表 curl 逐条通过；Controller 里不再出现 `IQueryable`、`OrderBy`、`Skip/Take`；`Program.cs` 不用改；`dotnet build` 0 错误。能说出「为什么白名单要跟着走而不是留在 Controller」，就说明看懂了分层边界。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：启动时报 `Cannot resolve scoped service 'AppDbContext' from root provider` 或 `AggregateException` 里含 `Captive dependency`。
根因：`IWorkItemService` 注册成了 `AddSingleton`，却注入 Scoped 的 `AppDbContext`。
修复：改回 `AddScoped<IWorkItemService, WorkItemService>()`；不要为了消错把 DbContext 也改成 Singleton。
下次如何识别：依赖注入报错先看生命周期链，「长生命期的服务持有短生命期的依赖」就是 captive dependency。

**坑 2**
现象：编译报 `CS0266 无法隐式转换` 或 `ActionResult<T>` 与 `Result<T>` 混用报错。
根因：`r.Data!` 是 `WorkItemDetailDto`，而 `MapError` 返回 `ActionResult`，三元表达式两侧类型不一致。
修复：按上面代码让 `MapError` 返回 `ActionResult`，`ActionResult<T>` 有隐式转换能承接；若仍报错，把分支改回 `if/else` 显式 `return`。
下次如何识别：`ActionResult<T>` 的隐式转换只覆盖 `T` 与 `ActionResult`，不覆盖自定义结果类型。

**坑 3**
现象：回归时 POST 变成 400，但请求体和 Day 20 完全一样。
根因：搬运 `Validate` 时把 `Priority` 校验漏了或顺序调了，或 dto 里 `Status` 用 `int` 接收、缺字段时是 0 被当成合法值。
修复：逐条对照 Day 20 的校验分支；按 `AGENTS.md`「不得删除现有功能来让任务通过」，不要用去掉校验的方式让 400 消失。
下次如何识别：重构后行为变化先做逐条回归，别急着改新代码。

**坑 4**
现象：`MapError` 的 `_ => StatusCode(500)` 分支被频繁命中，日志里却没有异常。
根因：Service 里 `Result.Fail` 传了 `Code` 常量之外的字符串（拼写不一致），Controller 只能兜底 500。
修复：把 `Code` 收敛成常量或枚举，Service 与 Controller 共用；Day 23 统一错误响应时会正式定型。
下次如何识别：跨层传递的字符串契约要集中定义，别两边各写一份字面量。

## 6. 这一遍留下了什么

现在能独立做的事：把业务规则从 Controller 抽到 Service 并用接口注册；用 `Result<T>` 表达明确成功/失败；让 Controller 只做结果到状态码的映射；在重构后做逐条回归验证行为不变。

现在能解释的事：Scoped 生命周期与 captive dependency；为什么异常不适合当业务分支；为什么 Service 不能返回 `ActionResult`；为什么 `SaveChangesAsync` 单表写入就是事务；为什么 `List` 今天可以暂时不抽进 Service；决策 2/1/5 分别会改动 Service 的哪几行。

**还不理解的点**（自己填）：
-
-
