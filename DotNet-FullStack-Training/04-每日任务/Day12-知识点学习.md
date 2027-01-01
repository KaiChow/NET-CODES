# Day 12 知识点：POST / PUT / DELETE、模型绑定、DTO、状态码

## 1. DTO：为什么不能把实体直接接进来又直接吐出去

DTO（Data Transfer Object）是**专给 HTTP 边界用的数据形状**，与内部实体分离。原理上，ASP.NET Core 的模型绑定 + `System.Text.Json` 反序列化会按属性名把 JSON 字段填进对象：如果参数类型就是实体，客户端多传一个 `Id` / `CreatedAt` / `IsDeleted` 也能被写进去，这叫**过度提交（over-posting）**；反过来把实体直接返回，内部字段、导航属性、循环引用会一并序列化出去，还可能因为实体以后加字段而悄悄改变接口契约。

公司里的做法是**入参一个请求 DTO、出参一个响应 DTO**：请求 DTO 只放允许客户端写的字段，响应 DTO 只放允许客户端看的字段，实体在中间做转换。这样数据库模型重构不会直接破坏接口，接口也能独立演进版本。映射优先手写（`new WorkItemDto { ... }`）：一眼能看出字段来源、编译期检查、便于加业务转换；自动映射库在字段多且一一对应时才划算，且隐式同名映射容易把不该暴露的字段带出去。`Nullable=enable` 下必填字符串给 `= string.Empty;` 初始化，可空字段显式写 `T?`。

```csharp
// 请求 DTO：只放允许客户端写的字段（没有 Id、CreatedAt）
public class CreateWorkItemRequest
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal EstimateHours { get; set; }
}

// 更新 DTO：PUT 语义下客户端提交完整可写字段
public class UpdateWorkItemRequest
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal EstimateHours { get; set; }
}

// 响应 DTO：只放允许客户端看的字段
public class WorkItemResponse
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal EstimateHours { get; set; }
    public DateTime CreatedAt { get; set; }
}
```

## 2. 模型绑定与验证：自动 400 背后的机制

`[ApiController]` 下，复杂类型参数默认从 `[FromBody]` 绑定（JSON 流只读一次，所以一个 Action 只能有一个 body 参数），绑定完成后模型验证器按**数据注解**逐属性检查，把错误写进 `ModelState`；只要有错误，过滤器就短路 Action 直接返回 `400 + ValidationProblemDetails`（`errors` 按字段名分组）。`[Required]` 对引用类型同时拒绝 `null` 与空字符串（可配 `AllowEmptyStrings`）、`[StringLength]` 限制长度并应与数据库 `nvarchar(n)` 对齐、`[Range]` 限制数值区间、`[RegularExpression]` 校验格式。

公司里把「格式/长度/范围」这类**输入形状**交给注解，把「资源是否存在、状态是否允许」这类**业务状态**留在 Action 里返回 404/409，两者分工清晰。金额继续 `decimal`（注解可用 `[Range(0, 999999)]` 但注意 `decimal` 与 `double` 的注解参数类型差异，必要时用字符串区间或自定义验证）。`ModelState.IsValid` 在关闭自动过滤器或需要合并自定义错误时才会手写检查。

```csharp
using System.ComponentModel.DataAnnotations;

public class CreateWorkItemRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; set; }

    [Range(0, 10000)]
    public decimal EstimateHours { get; set; }
}

// POST /api/workitems  body: {"title":"","estimateHours":-1}
// → 自动 400，Action 不执行，errors 里含 Title 与 EstimateHours 两项
```

## 3. `POST` 与 201：为什么必须带 `Location`

`POST` 成功后返回 `201 Created`，并在 `Location` 响应头给出新资源的 URI；`CreatedAtAction(nameof(GetById), new { id = xxx }, response)` 会按路由模板自动生成这个头，并把响应 DTO 放进 body。客户端拿到后可直接 `GET` 该地址，不需要猜 Id 从哪来；缓存与网关也依赖 201 的语义。用 200 返回新建结果，REST 语义和客户端重试逻辑都会变得含糊。

`POST` **非幂等**：超时重试会创建两条记录。公司里对新建接口要么在业务上加唯一约束（如单号唯一，数据库层兜底，Day 10 的唯一索引）、要么让客户端带幂等键；重复命中唯一约束时返回 `409 Conflict` 而不是 500。入参 Id 由服务端生成，绝不接受客户端传 Id（第 1 节的过度提交）。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    [HttpPost]
    public ActionResult<WorkItemResponse> Create([FromBody] CreateWorkItemRequest request)
    {
        // 真实项目里这一步由 Service + 数据库生成 Id；此处为内存演示
        var item = new WorkItemResponse
        {
            Id = 7,
            Title = request.Title,
            Description = request.Description,
            EstimateHours = request.EstimateHours,
            CreatedAt = DateTime.UtcNow,
        };

        return CreatedAtAction(nameof(GetById), new { id = item.Id }, item);  // 201 + Location
    }

    [HttpGet("{id:int}")]
    public ActionResult<WorkItemResponse> GetById(int id) => NotFound();
}
```

## 4. `PUT` 全量更新与 `PATCH` 局部更新

`PUT` 是**整体替换且幂等**：同一 URI 用同样 body 提交多次，资源状态相同；因此 PUT 的 DTO 应包含全部可写字段，缺失字段按默认值/空处理（不是「保持不变」）。`PATCH` 是局部更新、不保证幂等，公司里常用可空字段表示「这个字段要不要改」：`string? Title` 为 null 表示不改，非 null 才覆盖；金额这类值类型要用 `decimal?` 才能区分「没传」与「传了 0」。

分支上：目标不存在返回 404（PUT 一般不自动创建，除非明确设计为 upsert）；并发下状态已变化返回 409；成功无 body 用 204，需要返回最新资源用 200 + 响应 DTO。手写更新时先定位再赋值，别用请求 DTO 直接替换整个实体对象（会把 `CreatedAt`、内部状态一起清掉）。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    // PUT /api/workitems/7：全量替换，幂等
    [HttpPut("{id:int}")]
    public ActionResult<WorkItemResponse> Update(int id, [FromBody] UpdateWorkItemRequest request)
    {
        if (!Store.TryGetValue(id, out var item)) return NotFound();      // 404
        if (item.Status == "Archived") return Conflict();                  // 409，状态冲突（取值规则由需求定）

        item.Title = request.Title;              // 只覆盖允许写的字段
        item.Description = request.Description;
        item.EstimateHours = request.EstimateHours;
        item.UpdatedAt = DateTime.UtcNow;        // 服务端维护，不接受客户端传
        return Ok(ToResponse(item));             // 200 + 最新资源
    }

    // PATCH /api/workitems/7：局部字段，null 表示不改
    [HttpPatch("{id:int}")]
    public IActionResult Patch(int id, [FromBody] PatchWorkItemRequest request)
    {
        if (!Store.TryGetValue(id, out var item)) return NotFound();
        if (request.Title is not null) item.Title = request.Title;
        if (request.EstimateHours is not null) item.EstimateHours = request.EstimateHours.Value;
        return NoContent();                      // 204，无 body
    }
}

public class PatchWorkItemRequest
{
    public string? Title { get; set; }
    public decimal? EstimateHours { get; set; }
}
```

## 5. `DELETE` 与 204 / 404 的选型

`DELETE` 成功通常返回 `204 No Content`（无 body，因为资源已经没了）；目标不存在返回 `404`。「重复删除返回 204 还是 404」是团队约定问题：按**幂等语义**，重复删最终状态一致，很多 API 选择也返回 204（对客户端重试最友好）；按「资源必须存在」的严格语义则返回 404。关键是全项目统一并在文档里写清楚，不要这个接口 204、那个接口 404。

删除被其他资源引用时（外键 `NO ACTION`，Day 7）返回 `409 Conflict` 并说明原因，不要抛 500；业务上是否软删除属于需求规则，不在本讲定义。删除同样不接受 body 传复杂条件，用路径参数定位资源即可。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
    {
        if (!Store.TryRemove(id, out _))
            return NotFound();                       // 不存在：明确 404（本讲采用严格语义）
        return NoContent();                          // 204，无 body
    }
}
```

## 6. 状态码分工与统一错误响应

把当天涉及的码放到一张语义图里记：`200` 带 body 的成功、`201` 新建（带 Location）、`204` 成功无 body、`400` 输入形状不合法（自动验证）、`401` 未认证、`403` 无权限、`404` 资源不存在、`409` 与当前资源状态冲突（重复单号、状态不允许、被引用）、`500` 未处理异常。前端拦截器、网关重试、监控告警都按码区分，所以**不能用 200 包装业务失败**。

错误体统一用 `ProblemDetails`（`Problem(title:, statusCode:, detail:)` 或 `ValidationProblem(ModelState)`），字段固定为 `type/title/status/detail/errors`，前端一处解析即可。业务失败用 `Problem(...)` 给可读文案，别把异常消息原样吐给客户端（可能泄露内部信息，Day 49 讲统一异常处理）。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    [HttpPost("check")]
    public IActionResult Check([FromBody] CreateWorkItemRequest request)
    {
        if (request.Title.Contains("重复", StringComparison.Ordinal))
            return Problem(title: "标题已存在", statusCode: 409, detail: "请换一个标题后重试");
        return Ok();
    }
}
```

## 7. 内存集合的线程安全与 Id 生成原理

Web API 是**多线程**的：每个请求可能落在不同线程上，多个 POST 同时执行时 `Items.Count + 1` 这种「读-改-写」会拿到同一个 Id，`Dictionary` 并发读写还可能损坏内部结构。所以内存版 CRUD 也不能只写单线程逻辑：Id 用 `Interlocked.Increment` 做原子自增，集合用 `lock` 包住临界区（读-改-写必须在同一把锁内），或直接用 `ConcurrentDictionary<int, T>` 的 `TryAdd` / `TryRemove` / `TryUpdate`。

`lock` 是 C# 内置的互斥语法（进入时获取对象锁、退出时释放，编译成 `Monitor` 调用），只用于保护**内存状态的短临界区**，绝不能在锁里做 I/O 或 `await`。真实项目里 Id 由数据库 `IDENTITY` 生成（Day 7），并发由数据库事务与唯一约束保证（Day 10），这一节只是把内存演示做对。

```csharp
using System.Collections.Concurrent;

public static class Store
{
    private static int _nextId = 0;
    private static readonly ConcurrentDictionary<int, WorkItemEntity> _items = new();

    public static int NextId() => Interlocked.Increment(ref _nextId);   // 原子自增

    public static bool TryAdd(WorkItemEntity item) => _items.TryAdd(item.Id, item);
    public static bool TryGetValue(int id, out WorkItemEntity? item) => _items.TryGetValue(id, out item);
    public static bool TryRemove(int id, out WorkItemEntity? item) => _items.TryRemove(id, out item);
    public static IEnumerable<WorkItemEntity> All() => _items.Values.OrderBy(x => x.Id);
}

public class WorkItemEntity
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal EstimateHours { get; set; }
    public string Status { get; set; } = "Open";     // 取值规则由需求另行确定
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
```

## 8. 综合：完整内存 CRUD Controller

把请求/响应 DTO、自动验证、201/204/404/409 分支、线程安全的内存存储、稳定排序与边界处理合成一个完整 Controller。所有失败都给明确结果，不把异常当流程控制；金额 `decimal` 字面量带 `m`，可空字段 `T?`，异步形状先保留（`Task.FromResult` / 无 I/O 时直接返回），数据库 I/O 在 Day 15 落地。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    // GET /api/workitems?keyword=写&pageIndex=1&pageSize=20
    [HttpGet]
    public ActionResult<IEnumerable<WorkItemResponse>> GetAll(
        [FromQuery] string? keyword,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 20)
    {
        if (pageIndex < 1) pageIndex = 1;
        if (pageSize < 1 || pageSize > 100) pageSize = 20;

        var query = Store.All();
        if (!string.IsNullOrWhiteSpace(keyword))
            query = query.Where(x => x.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase));

        var page = query.OrderByDescending(x => x.CreatedAt)
                        .ThenBy(x => x.Id)
                        .Skip((pageIndex - 1) * pageSize)
                        .Take(pageSize)
                        .Select(ToResponse)
                        .ToList();                       // 空结果返回 []，不是 null
        return Ok(page);
    }

    // GET /api/workitems/7
    [HttpGet("{id:int:min(1)}")]
    public ActionResult<WorkItemResponse> GetById(int id)
    {
        if (!Store.TryGetValue(id, out var item) || item is null) return NotFound();
        return ToResponse(item);
    }

    // POST /api/workitems
    [HttpPost]
    public ActionResult<WorkItemResponse> Create([FromBody] CreateWorkItemRequest request)
    {
        var entity = new WorkItemEntity
        {
            Id = Store.NextId(),
            Title = request.Title.Trim(),            // 服务端做规范化
            Description = request.Description,
            EstimateHours = request.EstimateHours,
            CreatedAt = DateTime.UtcNow,
        };

        if (!Store.TryAdd(entity)) return Problem(title: "Id 冲突", statusCode: 409);
        return CreatedAtAction(nameof(GetById), new { id = entity.Id }, ToResponse(entity));
    }

    // PUT /api/workitems/7
    [HttpPut("{id:int}")]
    public ActionResult<WorkItemResponse> Update(int id, [FromBody] UpdateWorkItemRequest request)
    {
        if (!Store.TryGetValue(id, out var item) || item is null) return NotFound();

        item.Title = request.Title.Trim();
        item.Description = request.Description;
        item.EstimateHours = request.EstimateHours;
        item.UpdatedAt = DateTime.UtcNow;
        return Ok(ToResponse(item));
    }

    // DELETE /api/workitems/7
    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
    {
        if (!Store.TryRemove(id, out _)) return NotFound();
        return NoContent();
    }

    private static WorkItemResponse ToResponse(WorkItemEntity x) => new WorkItemResponse
    {
        Id = x.Id,
        Title = x.Title,
        Description = x.Description,
        EstimateHours = x.EstimateHours,
        CreatedAt = x.CreatedAt,
    };
}
```

## 9. 最后. 综合：从原理反推写法 / 边界与失败结果

把前 8 节的机制反推成 Controller 写法：**DTO 与实体分离** → 请求用 `CreateXxxRequest` / `UpdateXxxRequest`、响应用 `XxxResponse`，实体只留在存储层，避免把自增 Id、内部状态、导航属性暴露出去或被外部直接写入（over-posting）；`[ApiController]` 自动 400 来自模型绑定 + 数据注解 → 校验规则写在请求 DTO 上，Controller 不再手写 `ModelState`；**POST 非幂等** → 创建返回 201 且带 `Location`，重复提交会产生两条数据，业务上要靠唯一键或幂等键挡住；**PUT 幂等、PATCH 非幂等** → PUT 要全量字段、PATCH 只改给出字段；**204 不能有响应体** → DELETE 成功用 `NoContent()`，别 `return Ok(null)`。

内存集合的线程安全也能从原理推出：ASP.NET Core 每个请求在不同线程上并发执行，`Dictionary` 不是线程安全结构，`++_lastId` 不是原子操作 → 演示用 `lock` 或 `ConcurrentDictionary` + `Interlocked`，生产环境交给数据库 IDENTITY；`decimal` 金额与「明确的失败结果」贯穿所有分支，不把 `KeyNotFoundException` 当流程控制。对标前端 axios/fetch，TS 侧靠 `status` 手动判断，C# 侧由 `ActionResult<T>` + 状态码辅助方法把每件失败编码成机器可读结果，前端不用解析错误文案。

```csharp
// 从原理反推的一屏速查：DTO 边界 + 幂等语义 + 每条失败给确定状态码
public static class MemoryWorkItemStore
{
    private static readonly Dictionary<int, WorkItemEntity> Items = new();
    private static int _lastId;
    private static readonly object Gate = new();

    public static (bool Ok, WorkItemEntity? Entity) TryAdd(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return (false, null);   // 校验失败：明确结果
        lock (Gate)
        {
            int id = ++_lastId;
            var entity = new WorkItemEntity { Id = id, Title = title };
            Items[id] = entity;
            return (true, entity);
        }
    }

    public static bool TryGet(int id, out WorkItemEntity? entity)
    {
        lock (Gate) return Items.TryGetValue(id, out entity);
    }

    public static bool TryRemove(int id)
    {
        lock (Gate) return Items.Remove(id);
    }
}

[ApiController]
[Route("api/[controller]")]
public sealed class WorkItemsBoundaryController : ControllerBase
{
    [HttpPost]
    public ActionResult<WorkItemResponse> Create([FromBody] CreateWorkItemRequest request)
    {
        var (ok, entity) = MemoryWorkItemStore.TryAdd(request.Title);
        if (!ok || entity is null)
            return BadRequest(new ProblemDetails { Title = "标题必填", Status = 400 });

        // 201 + Location：POST 非幂等，客户端据此能取回新资源
        return CreatedAtAction(nameof(GetById), new { id = entity.Id },
                                ToResponse(entity));
    }

    [HttpGet("{id:int}")]
    public ActionResult<WorkItemResponse> GetById(int id)
        => MemoryWorkItemStore.TryGet(id, out var e)
            ? ToResponse(e!)
            : NotFound(new ProblemDetails { Title = "任务不存在", Status = 404 });

    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
        => MemoryWorkItemStore.TryRemove(id)
            ? NoContent()                              // 204 无响应体
            : NotFound();                                // 404，DELETE 幂等：再删仍 404

    private static WorkItemResponse ToResponse(WorkItemEntity x) => new WorkItemResponse
    {
        Id = x.Id, Title = x.Title, Description = x.Description,
        EstimateHours = x.EstimateHours, CreatedAt = x.CreatedAt,
    };
}
```

边界与失败结果清单：body 缺失或类型不匹配 → 400 `[ApiController]` 自动；标题为空 → 400 + `ProblemDetails`；Id 不存在 → 404（GET/PUT/DELETE 一致）；重复 POST 相同标题 → 两张资源（非幂等），需要幂等就加唯一约束；PUT 缺字段 → 400 或按全量覆盖语义处理，不要静默保留旧值；DELETE 成功 → 204 且无体，重复 DELETE → 404；`TryGetValue` 失败 → `false` + `null`，转成 404；并发 Id 生成 → `lock` 保证不重复。每条分支都是可测试的确定结果，与 Day 10 的事务失败分支、Day 15 的 `DeleteOutcome` 共用同一套判断标准。
