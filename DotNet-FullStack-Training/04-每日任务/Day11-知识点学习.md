# Day 11 知识点：HTTP、REST、Controller、路由、请求与响应

## 1. HTTP 方法与幂等性：为什么不是随便选一个

一个 HTTP 请求由方法、URI、请求头、可选 body 组成，响应由状态码、响应头、body 组成。对标前端 `fetch` / `axios`，C# 侧不再手动拼请求，但**方法语义必须理解**，因为它决定缓存、重试、幂等：

- `GET` 是**安全 + 幂等**的：只读，可被缓存、可被浏览器预取，重试无副作用，所以绝不能在 GET 里改数据；
- `POST` 非幂等：多次提交会产生多条资源，用于「新建」或「触发一个动作」；
- `PUT` 幂等：对同一 URI 重复提交结果相同，用于**整体替换**；
- `PATCH` 非强制幂等：局部更新；
- `DELETE` 幂等：删一次和删多次，最终状态一致（返回码可以不同）。

幂等性不是理论：网络超时后客户端/网关自动重试时，非幂等接口会重复下单。公司里对 POST 通常配幂等键或业务唯一约束（后续课程展开）。请求/响应 body 默认 JSON，ASP.NET Core 用 `System.Text.Json` 序列化，属性名按配置做 camelCase，对标前端直接拿到的对象。

```csharp
// 方法语义落到 Action 上：安全/幂等由方法决定，不由实现「注意一下」保证
[ApiController]
[Route("api/workitems")]
public sealed class MethodSemanticsController : ControllerBase
{
    // GET：安全 + 幂等。只读，可被缓存/预取；重试不会改数据
    [HttpGet("{id:int}")]
    public ActionResult<WorkItem> Get(int id)
        => DemoStore.Items.TryGetValue(id, out var x) ? x : NotFound();

    // PUT：幂等。对同一 URI 重复提交，最终状态一致（覆盖式整体替换）
    [HttpPut("{id:int}")]
    public IActionResult Put(int id, [FromBody] WorkItem incoming)
    {
        if (!DemoStore.Items.ContainsKey(id)) return NotFound();
        incoming.Id = id;                       // 路径参数决定资源，忽略 body 里的 Id
        DemoStore.Items[id] = incoming;
        return NoContent();                      // 204，重复 PUT 结果相同
    }

    // POST：非幂等。重试会再建一条，所以用幂等键先去重再创建
    [HttpPost]
    public IActionResult Post([FromBody] WorkItem incoming,
                             [FromHeader(Name = "Idempotency-Key")] string? key)
    {
        if (string.IsNullOrEmpty(key))
            return BadRequest(new ProblemDetails { Title = "缺少幂等键", Status = 400 });
        if (DemoStore.SeenKeys.Contains(key))
            return Ok(DemoStore.ByKey[key]);     // 重试：返回首次结果，不重复建单
        var entity = new WorkItem { Id = DemoStore.NextId(), Title = incoming.Title };
        DemoStore.SeenKeys.Add(key); DemoStore.ByKey[key] = entity;
        return CreatedAtAction(nameof(Get), new { id = entity.Id }, entity);  // 201 + Location
    }

    // DELETE：幂等。删一次与删多次最终状态一致，首次 204、后续 404
    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
        => DemoStore.Items.Remove(id) ? NoContent() : NotFound();
}
```

## 2. REST 资源设计与 URI 约定

REST 把业务对象当**资源**：URI 用复数名词、层级表达从属关系，动作用 HTTP 方法表达，不把动词写进路径（`/api/workitems/7` 而不是 `/api/getWorkItem?id=7`）。集合用 `/api/workitems`，单条用 `/api/workitems/{id}`，从属资源用 `/api/workitems/{id}/comments`。筛选、排序、分页属于集合的**查询参数**（`?status=Open&pageIndex=1`），而 `id` 属于**路径参数**：它标识资源本身。

状态码是响应语义的一部分，公司里常用的那几个必须对应准确：`200` 成功带 body；`201` 已创建（配 `Location` 头）；`204` 成功无 body；`400` 请求本身不合法；`401` 未认证；`403` 已认证但无权限；`404` 资源不存在；`409` 与当前资源状态冲突；`500` 服务端未处理异常。`401` 与 `403`、`400` 与 `409` 的区分尤其容易被前端误读，会直接影响它弹什么提示。

```csharp
// URI 约定示意（写在 Controller 特性上，见第 4 节）
// GET    /api/workitems?pageIndex=1&pageSize=20      → 集合
// GET    /api/workitems/7                            → 单条
// GET    /api/workitems/7/comments                   → 从属集合
// POST   /api/workitems                              → 新建
// PUT    /api/workitems/7                            → 整体替换
// DELETE /api/workitems/7                            → 删除
```

## 3. 请求管道与 Controller 激活原理

ASP.NET Core 收到请求后按 `Program.cs` 注册的**中间件管道**顺序处理：先经过各中间件，路由中间件把 URI 匹配到一个**终结点（Endpoint）**，再由 MVC 激活 Controller（按 DI 或 Activator 创建实例）、做模型绑定、执行 Action 方法、把返回值交给结果执行器写响应，然后沿管道**反向**返回。这就是教材里的 `Browser → Middleware → Routing → Controller → ...` 链路，后续 Day 13 讲 Service、Day 14/15 讲 DbContext 只是在这条链路上往深处加节点。

`[ApiController]` 不是装饰：它启用一组 Web API 专属约定（自动模型验证 400、绑定源推断、要求特性路由、错误时返回 `ProblemDetails`），省掉大量手写 `if (!ModelState.IsValid)`。加了这个特性却没有 `[Route]` 会直接启动报错，因为它强制 **attribute routing**，不用集中式路由表——公司里所有 API Controller 都这么写，路由与 Action 放在一起，读代码时不用跳到别处查映射。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]          // [controller] 占位符取类名去掉 Controller 后缀
public class WorkItemsController : ControllerBase
{
    // 返回 IActionResult 也能用，ActionResult<T> 更利于 OpenAPI 推断响应类型（见第 6 节）
    [HttpGet("ping")]
    public ActionResult<string> Ping() => Ok("pong");
}
```

## 4. 特性路由、约束与匹配优先级

路由模板写在类级 `[Route]` 和方法级 `[HttpGet]` 等特性上，两者**拼接**成最终模板（`api/[controller]` + `{id:int}` → `api/WorkItems/{id:int}`）。`[controller]` / `[action]` 是占位符；`{id:int}` 里的 `:int` 是**路由约束**，不匹配时这条路由直接不参与匹配（返回 404 而不是进 Action 再报绑定错误），常见的还有 `:guid`、`:min(1)`、`:maxlength(50)`、`?` 表示可选。

同一 HTTP 方法下多个模板可能都能匹配，MVC 按「**越具体越优先**」排序：字面量段 > 带约束的参数段 > 普通参数段 > 通配段。约束不只是校验，它还是路由消歧工具：`GET /api/workitems/7` 与 `GET /api/workitems/open` 能靠 `:int` 分开而不冲突。路由模板里不要放业务动作词，也不要让两个 Action 产生完全相同的模板——启动时或首次匹配会抛 `AmbiguousMatchException`。

```csharp
[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    [HttpGet]                       // GET /api/workitems
    public ActionResult<string> GetAll() => Ok("list");

    [HttpGet("{id:int:min(1)}")]    // GET /api/workitems/7；非整数或 <=0 不匹配
    public ActionResult<string> GetById(int id) => Ok($"id={id}");

    [HttpGet("open")]               // 字面量段优先于参数段，不会与 {id} 冲突
    public ActionResult<string> GetOpen() => Ok("open list");

    [HttpGet("{id:int}/comments")]  // 从属资源
    public ActionResult<string> GetComments(int id) => Ok($"comments of {id}");
}
```

## 5. 模型绑定：值从哪来、失败会怎样

模型绑定把 HTTP 请求里的字符串**转换**成 Action 参数：路由值、查询字符串、请求头、JSON body 由不同的「值提供程序」提供，绑定器按特性或 `[ApiController]` 的推断规则选来源。显式写法：`[FromRoute]`（路径参数）、`[FromQuery]`（查询串）、`[FromBody]`（JSON body，一个 Action 只能有一个，且流只能读一次）、`[FromHeader]`（请求头）。复杂类型默认从 body 推断，简单类型默认从路由/查询推断，这就是 `[ApiController]` 的绑定源推断。

**绑定失败不会抛异常**：参数变成默认值（`0` / `null` / `false`），自动验证下会转成 400；不去检查就拿着 `id = 0` 去查库，是典型事故。所以可空参数写 `int?` / `string?` 并在 Action 内显式判空给兜底，必填参数配验证特性（Day 12 展开）。查询串里同名多值可绑定到数组或集合（`?id=1&id=2`），日期、布尔、枚举的转换受当前文化影响，跨环境接口建议统一用 ISO 格式字符串。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    // GET /api/workitems/search?keyword=接口&pageIndex=1&pageSize=20
    [HttpGet("search")]
    public ActionResult<string> Search(
        [FromQuery] string? keyword,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 20,
        [FromHeader(Name = "X-Request-Id")] string? requestId = null)
    {
        if (pageIndex < 1) pageIndex = 1;                  // 边界兜底，不靠异常
        if (pageSize < 1 || pageSize > 100) pageSize = 20;
        return Ok($"keyword={keyword ?? "(全部)"}, page={pageIndex}/{pageSize}, rid={requestId ?? "-"}");
    }

    // 路径参数 + 查询参数混用：来源明确才不会绑定错
    [HttpGet("{id:int}/comments")]
    public ActionResult<string> GetComments([FromRoute] int id, [FromQuery] bool includeEmpty = false)
        => Ok($"id={id}, includeEmpty={includeEmpty}");
}
```

## 6. `ActionResult<T>` 与状态码辅助方法

`ControllerBase` 提供 `Ok()` / `NotFound()` / `BadRequest()` / `NoContent()` / `CreatedAtAction()` / `Problem()` / `StatusCode(int)`，它们返回 `IActionResult` 子类，由结果执行器写状态码、响应头与 JSON body。`ActionResult<T>` 是「`T` 或 `IActionResult`」的联合：直接 `return item;` 会被隐式转成 200 + JSON，`return NotFound();` 则返回 404，编译器帮你保持两条路径同属一个返回类型。相比直接返回 `T`，它还能让 OpenAPI 文档正确推断成功响应体类型。

失败分支要返回**明确结果**：查不到用 `NotFound()`，参数非法用 `BadRequest()`，无 body 的成功用 `NoContent()`（204），不要一律 200 配一个 `{ success = false }` 的 body——那样网关、缓存、前端拦截器都无法按标准识别。金额继续 `decimal`、可空引用写 `T?`，序列化时 `null` 会写成 JSON 的 `null`。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    [HttpGet("{id:int}/hours")]
    public ActionResult<decimal> GetHours(int id)
    {
        if (id <= 0) return BadRequest();                 // 400，参数非法
        if (id == 999) return NotFound();                 // 404，明确失败结果
        return 3.00m;                                     // 隐式转 ActionResult<decimal>，200 + JSON
    }

    [HttpGet("empty")]
    public ActionResult<string> GetEmpty() => NoContent();   // 204，无 body
}
```

## 7. `[ApiController]` 的自动 400 与 `ProblemDetails`

启用 `[ApiController]` 后，模型验证失败会**自动短路**返回 400，Action 方法根本不会执行，响应体是标准的 `ValidationProblemDetails`（含 `errors` 字段逐项列出哪个字段错在哪）。这比每个 Action 手写 `if (!ModelState.IsValid) return BadRequest(ModelState);` 更一致，前端能按统一结构展示字段错误。

要理解它的边界：自动 400 只处理**绑定与验证**错误（格式不对、缺必填、超出范围）；业务规则失败（资源不存在、状态冲突）仍要在 Action 里自己返回 `NotFound()` / `Conflict()`。若确实想自己处理，可在 `Program.cs` 里关闭 `SuppressModelStateInvalidFilter`，但公司里一般保留默认行为。返回 `Problem()` 则用于非验证类错误的 `ProblemDetails` 格式响应。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    // GET /api/workitems/by-range?min=abc  → 自动 400，Action 不执行
    [HttpGet("by-range")]
    public ActionResult<string> ByRange([FromQuery] int min, [FromQuery] int? max)
        => Ok($"min={min}, max={max?.ToString() ?? "(不限)"}");

    // 业务失败仍自己给状态码
    [HttpGet("conflict")]
    public ActionResult<string> ConflictDemo() =>
        Problem(title: "当前状态不允许该操作", statusCode: 409);
}
```

## 8. `Program.cs` 最小管道、中间件顺序与健康检查

`AddControllers()` 把 MVC 服务注册进容器，`MapControllers()` 把带特性路由的 Controller 映射为终结点；前者缺了 Action 无法激活，后者缺了路由永远 404。中间件**按注册顺序执行请求、逆序执行响应**，所以 `UseHttpsRedirection` 要在路由之前、`UseAuthorization` 要在路由之后（知道要访问哪个终结点才能判断授权）、`MapControllers` 放最后。顺序写错的典型症状是「授权不生效」或「静态文件被当成 API 处理」。

健康检查用 `AddHealthChecks()` + `MapHealthChecks("/health")` 注册一个独立终结点，供负载均衡/容器探活；它不走 Controller，也不查业务数据（Day 14 才接数据库，届时可加数据库检查项）。当前项目模板已带 `AddOpenApi()` 与 Development 下的 `MapOpenApi()`（内置 OpenAPI 文档，`/openapi/v1.json`），Day 13 再讲它与 Swagger UI 的区别。

```csharp
// Program.cs（api 项目现有骨架基础上）
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();        // 注册 MVC 服务
builder.Services.AddHealthChecks();       // 健康检查服务
builder.Services.AddOpenApi();            // 内置 OpenAPI 文档

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();                    // /openapi/v1.json

app.UseHttpsRedirection();               // 顺序：重定向要在路由之前
app.UseAuthorization();                  // 占位授权中间件，Day 13 展开
app.MapHealthChecks("/health");          // 探活终结点
app.MapControllers();                    // Controller 终结点，放最后

app.Run();
```

## 9. 综合：健康检查 + 简单 GET Controller

把路由、绑定、状态码、内存数据合成一个可运行的最小 API：`GET` 列表支持关键字与分页参数并处理边界，`GET` 详情给明确 404，健康检查由管道提供。此时还没有 DTO 分层（Day 12）、Service 与 DI（Day 13）、数据库（Day 14/15），数据先放内存集合；`async` 返回类型先按 `Task<ActionResult<T>>` 写出形状，异步数据访问在 Day 15 落地。

```csharp
using Microsoft.AspNetCore.Mvc;

public class WorkItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal EstimateHours { get; set; }
    public DateTime CreatedAt { get; set; }
}

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    // 教学用内存数据（Day 4 集合）：键为 Id，避免每次线性查找
    private static readonly Dictionary<int, WorkItem> Items = new()
    {
        [1] = new WorkItem { Id = 1, Title = "写讲义", EstimateHours = 3.00m, CreatedAt = new DateTime(2026, 12, 1) },
        [2] = new WorkItem { Id = 2, Title = "跑验证", EstimateHours = 10.00m, CreatedAt = new DateTime(2026, 12, 2) },
        [3] = new WorkItem { Id = 3, Title = "写报表", Description = null, EstimateHours = 5.50m, CreatedAt = new DateTime(2026, 12, 3) },
    };

    // GET /api/workitems?keyword=写&pageIndex=1&pageSize=20
    [HttpGet]
    public async Task<ActionResult<IEnumerable<WorkItem>>> GetAll(
        [FromQuery] string? keyword,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 20)
    {
        if (pageIndex < 1) pageIndex = 1;
        if (pageSize < 1 || pageSize > 100) pageSize = 20;

        IEnumerable<WorkItem> query = Items.Values;
        if (!string.IsNullOrWhiteSpace(keyword))
            query = query.Where(x => x.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase));

        var page = query.OrderByDescending(x => x.CreatedAt)
                        .ThenBy(x => x.Id)                  // 稳定排序，翻页不重复不漏
                        .Skip((pageIndex - 1) * pageSize)
                        .Take(pageSize)
                        .ToList();                           // 依赖 Day 6 的 LINQ

        await Task.CompletedTask;                            // 目前无 I/O，仅为保持异步形状
        return Ok(page);                                     // 空结果返回 []，不是 null
    }

    // GET /api/workitems/7
    [HttpGet("{id:int:min(1)}")]
    public ActionResult<WorkItem> GetById(int id)
    {
        if (!Items.TryGetValue(id, out WorkItem? item))      // 依赖 Day 4 的 TryGetValue
            return NotFound();                               // 明确 404，不抛异常
        return item;
    }
}
```

## 10. 最后. 综合：从原理反推写法 / 边界与失败结果

把前 9 节的机制反推成 API 写法：请求先进**中间件管道**再进路由 → 认证、异常处理等横切逻辑放中间件，`UseRouting` / `UseAuthorization` / `MapControllers` 顺序不能乱；**特性路由**按「字面量段 > 带约束参数 > 通配参数」匹配 → 冲突路由要用约束或更具体模板消歧，别靠注册顺序碰运气；`[ApiController]` 让模型绑定失败自动变 **400 + ProblemDetails** → Controller 里不必重复写 `ModelState` 检查，但要把 `ProblemDetails` 当成对外契约、不要在错误里泄漏堆栈；`ActionResult<T>` 把「值」和「状态码」合在一个返回类型 → 成功直接 `return item`，失败用 `NotFound()` / `BadRequest()` 等辅助方法，别自己 new `ObjectResult` 拼状态码。

HTTP 方法语义也来自原理：GET / HEAD 应**安全且幂等**，PUT 幂等、POST 不幂等 → 别用 GET 做状态流转；URI 是资源不是动作 → `/api/workitems/7` 而不是 `/api/getWorkItem?id=7`；状态码是机器可读的分支结果 → 200 带体、201 带 `Location`、204 无体、400 参数问题、404 资源不存在、405 方法不允许、415 不支持的媒体类型。对标前端 fetch，TS 侧只关心 `response.ok` 与 JSON，C# 侧必须把每个失败分支编码成明确的状态码与 `ProblemDetails`，这是后端与前端在错误处理上最大的分工差异。

```csharp
// 从原理反推的一屏速查：路由约束 + 自动 400 + 明确失败结果
[ApiController]
[Route("api/[controller]")]
public sealed class WorkItemsBoundaryController : ControllerBase
{
    // 约束不匹配 → 404，不进方法体；id 非 int 或 < 1 不会触发业务代码
    [HttpGet("{id:int:min(1)}")]
    public ActionResult<WorkItem> GetById(int id)
    {
        if (!DemoStore.Items.TryGetValue(id, out WorkItem? item))
            return NotFound(new ProblemDetails
            {
                Title = "任务不存在", Status = StatusCodes.Status404NotFound
            });
        return item;                                   // 200 + 实体
    }

    // [ApiController] 自动 400：绑定失败/类型错，进入方法前就被挡回
    // 本讲只用简单参数，DTO 是 Day 12 的主题
    [HttpPost]
    public ActionResult<WorkItem> Create([FromQuery] string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return BadRequest(new ProblemDetails { Title = "标题必填", Status = 400 });

        var entity = new WorkItem { Id = DemoStore.NextId(), Title = title };
        DemoStore.Items[entity.Id] = entity;
        return CreatedAtAction(nameof(GetById), new { id = entity.Id }, entity); // 201 + Location
    }

    // 分页越界返回空数组，不抛异常、不返回 null
    [HttpGet]
    public ActionResult<IEnumerable<WorkItem>> List([FromQuery] int page = 1,
                                                   [FromQuery] int size = 20)
    {
        if (page < 1 || size is < 1 or > 100)
            return BadRequest(new ProblemDetails { Title = "分页参数越界", Status = 400 });
        var pageItems = DemoStore.Items.Values
            .OrderBy(x => x.Id)                     // 依赖 Day 6 的 LINQ
            .Skip((page - 1) * size).Take(size).ToList();
        return Ok(pageItems);                       // 空结果 → []，不是 null
    }
}

public static class DemoStore
{
    public static readonly Dictionary<int, WorkItem> Items = new();
    private static int _lastId;
    public static int NextId() => ++_lastId;
}
```

边界与失败结果清单：Id 不存在 → 404 + `ProblemDetails`；body 解析失败 / 缺少必填 → 400（自动）；分页参数越界 → 400；路由约束不匹配 → 404；方法不被允许 → 405；`Content-Type` 不符 → 415；空列表 → `[]` 且 200；取消请求 → 客户端断开，服务端 `HttpContext.RequestAborted` 触发。每个分支都是调用方可判断的确定结果，不把异常当流程控制 —— 这与 Day 12 的 DTO 校验、Day 13 的异常中间件、Day 15 的 `DeleteOutcome` 是同一套判断在不同层的延续。
