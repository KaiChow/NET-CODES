# Day 13 知识点：依赖注入、Service 层、配置、中间件、Swagger

## 1. 依赖注入原理：谁来创建对象

DI（依赖注入）把「对象自己 `new` 依赖」改成「由容器创建并**注入**依赖」，控制反转（IoC）就发生在这里。ASP.NET Core 内置一个轻量容器：启动时用 `builder.Services.AddXxx` 登记「服务类型 → 实现类型 + 生命周期」的**服务描述符**；请求到来时 MVC 激活 Controller，容器看构造函数参数类型，递归解析出整条依赖链并缓存，最后 `new` 出 Controller。所以构造函数注入不是语法糖，它依赖容器完整参与了对象创建；自己 `new` 出来的对象不会得到任何注入。

对标前端：Vue 的 `provide/inject` 是按 key 取实例，容器更像 Angular 的 injector，但 .NET 里是按**类型**解析、编译期检查、生命周期由容器管理。注册时写接口类型（`AddScoped<IWorkItemService, WorkItemService>()`），替换实现只改一行注册（Day 5 的面向接口编程在这里由容器自动落地）。

```csharp
// Program.cs
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddScoped<IWorkItemService, WorkItemService>();   // 登记契约 → 实现

var app = builder.Build();
app.MapControllers();
app.Run();
```

## 2. 三种生命周期与「 captive dependency 」陷阱

- **Transient**：每次解析都新建，轻量无状态服务用；
- **Scoped**：**每个请求（作用域）一个实例**，同一次请求内多次解析拿到同一个，请求结束释放。Web 应用里绝大多数业务服务与 DbContext 都是 Scoped；
- **Singleton**：整个应用一个实例，进程级共享，适合无状态工具、配置缓存、内存版仓储。

关键原理：容器按**请求创建作用域**，Scoped 实例挂在该作用域上，请求结束由容器 Dispose。因此**Singleton 不能依赖 Scoped**——它被创建时还没有请求作用域，只能拿到一个「被囚禁」的 Scoped 实例（captive dependency），DbContext 会长期不释放、跟踪状态跨请求串味。Development 下 `ValidateScopes` 默认开启，这类注册在解析时会直接抛异常；生产环境要自己守住规则：Singleton 只能依赖 Singleton，Scoped 可依赖 Singleton/Scoped/Transient，Transient 可依赖任意但要注意它会被长期实例间接吊住。

内存版仓储是**全局状态**，必须 Singleton 且内部线程安全（Day 12 的 `ConcurrentDictionary`）；换成数据库实现后服务与 DbContext 都是 Scoped，注册处一行改动即可，业务层不用动。

```csharp
builder.Services.AddSingleton<IMemoryWorkItemStore, MemoryWorkItemStore>();  // 全局内存状态
builder.Services.AddScoped<IWorkItemService, WorkItemService>();             // 每请求一个
builder.Services.AddTransient<IRequestIdGenerator, RequestIdGenerator>();    // 每次解析新建

// 反例（Development 下会抛）：Singleton 注入 Scoped
// builder.Services.AddSingleton<ReportService>();   // ReportService 构造函数要 IWorkItemService
```

## 3. Service 层职责：把业务规则从 Controller 里搬出去

Controller 只做 **HTTP 转译**：绑定与验证、调用 Service、把结果映射成状态码与响应 DTO。业务规则（能不能改、状态是否允许、字段怎么算、失败给什么结果）属于 Service。这样同一段业务可以被多个 Action、后台任务、测试复用，Controller 也不会随需求膨胀成几百行。

Service 的返回契约要**明确表达失败**：`T?`（找不到）、`bool`（成败）、或者一个自定的结果类型（含是否成功、错误码、数据），不要用抛异常表达「不存在 / 状态不允许」这类可预期结果，更不要让 Service 直接返回 `IActionResult` / 引用 `Microsoft.AspNetCore.Mvc`——那会把 HTTP 概念漏进业务层，Service 就无法在非 Web 场景复用了。金额 `decimal`、可空 `T?` 在整条链路上保持一致。

```csharp
public enum WorkItemError { None, NotFound, Conflict, Invalid }   // 仅示意结果分类，不定义 PRD 业务枚举

public class ServiceResult<T>
{
    public bool IsSuccess { get; init; }
    public WorkItemError Error { get; init; }
    public T? Data { get; init; }

    public static ServiceResult<T> Ok(T data) => new() { IsSuccess = true, Data = data };
    public static ServiceResult<T> Fail(WorkItemError error) => new() { Error = error };
}

public interface IWorkItemService
{
    ServiceResult<WorkItemResponse> GetById(int id);
    ServiceResult<WorkItemResponse> Create(CreateWorkItemRequest request);
    bool Delete(int id);
}
```

## 4. 注册与解析的常用形态

`AddScoped<TInterface, TImpl>()` 登记映射；`AddScoped<TImpl>()` 登记自身；`TryAddScoped` 在已注册时不覆盖（类库里避免抢注册）；同一接口注册多个实现时，容器按**最后注册的那个**解析单个 `TInterface`，而解析 `IEnumerable<TInterface>` 会拿到全部实现（策略分发模式的常用手法，对标 Day 5 专题里的字典策略表）。构造函数的参数就是要解析的服务，容器也会自动注入 `ILogger<T>`、`IConfiguration`、`IOptions<T>` 等框架服务。

不要在业务代码里直接调 `BuildServiceProvider()` 或 `GetService<T>()`（服务定位器反模式）：依赖关系从构造函数签名上消失，测试与替换都变难。Controller 里注入多个 Service 是可以的，但如果超过三四个，通常说明该拆一个用例层了。

```csharp
public class WorkItemService : IWorkItemService
{
    private readonly IMemoryWorkItemStore _store;
    private readonly ILogger<WorkItemService> _logger;   // 框架服务，容器自动注入

    public WorkItemService(IMemoryWorkItemStore store, ILogger<WorkItemService> logger)
    {
        _store = store;
        _logger = logger;
    }

    public ServiceResult<WorkItemResponse> GetById(int id)
    {
        if (!_store.TryGetValue(id, out var item) || item is null)
            return ServiceResult<WorkItemResponse>.Fail(WorkItemError.NotFound);
        return ServiceResult<WorkItemResponse>.Ok(ToResponse(item));
    }

    public ServiceResult<WorkItemResponse> Create(CreateWorkItemRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
            return ServiceResult<WorkItemResponse>.Fail(WorkItemError.Invalid);

        var entity = new WorkItemEntity
        {
            Id = _store.NextId(), Title = request.Title.Trim(),
            Description = request.Description, EstimateHours = request.EstimateHours,
            CreatedAt = DateTime.UtcNow,
        };
        if (!_store.TryAdd(entity))
        {
            _logger.LogWarning("写入冲突，Id={Id}", entity.Id);
            return ServiceResult<WorkItemResponse>.Fail(WorkItemError.Conflict);
        }
        return ServiceResult<WorkItemResponse>.Ok(ToResponse(entity));
    }

    public bool Delete(int id) => _store.TryRemove(id, out _);

    private static WorkItemResponse ToResponse(WorkItemEntity x) => new()
    {
        Id = x.Id, Title = x.Title, Description = x.Description,
        EstimateHours = x.EstimateHours, CreatedAt = x.CreatedAt,
    };
}
```

## 5. Controller 变薄：结果到状态码的映射

分层后 Controller 只剩「调用 + 映射」：把 `ServiceResult<T>` 的 `Error` 转成对应状态码，`IsSuccess` 时返回 DTO。映射逻辑集中在一处，前端拿到的错误语义全项目一致；`Problem(...)` 给标准 `ProblemDetails` 错误体。注意 Controller 里不再出现业务判断，也不再直接碰 `Store`。

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    private readonly IWorkItemService _service;

    public WorkItemsController(IWorkItemService service) => _service = service;

    [HttpGet("{id:int}")]
    public ActionResult<WorkItemResponse> GetById(int id)
    {
        var result = _service.GetById(id);
        if (!result.IsSuccess) return MapError(result.Error);
        return result.Data!;
    }

    [HttpPost]
    public ActionResult<WorkItemResponse> Create([FromBody] CreateWorkItemRequest request)
    {
        var result = _service.Create(request);
        if (!result.IsSuccess) return MapError(result.Error);
        return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, result.Data);
    }

    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id) =>
        _service.Delete(id) ? NoContent() : NotFound();

    private ActionResult MapError(WorkItemError error) => error switch
    {
        WorkItemError.NotFound => NotFound(),
        WorkItemError.Conflict => Problem(title: "资源状态冲突", statusCode: 409),
        WorkItemError.Invalid  => BadRequest(),
        _ => Problem(title: "未知错误", statusCode: 500),
    };
}
```

## 6. 配置系统原理：提供程序优先级与强类型选项

配置不是只读一个 json：主机构建时按**固定顺序叠加多个提供程序**，`appsettings.json` → `appsettings.{Environment}.json` → User Secrets（Development）→ 环境变量 → 命令行参数，**后加的覆盖先加的**，同名键用 `:` 表示层级（`ConnectionStrings:Tracker`）。所以本地开发把连接串写在 `appsettings.Development.json`（被 `.gitignore` 忽略），生产用环境变量覆盖，不需要改代码、也不会把密钥提交进仓库（仓库规范明确禁止输出或提交敏感信息）。

`IConfiguration` 是最原始的键值读取；公司里更推荐 `IOptions<T>` / `IOptionsSnapshot<T>`：把一节配置**绑定**成强类型对象，属性名与键对应，编译期有类型、可配数据注解验证、可整体替换测试。`IOptions<T>` 是 Singleton 且启动后不刷新，`IOptionsSnapshot<T>` 是 Scoped、每请求重算（支持配置热更新），需要改配置即时生效时用它。

```csharp
public class PagingOptions
{
    public int DefaultPageSize { get; set; } = 20;
    public int MaxPageSize { get; set; } = 100;
}

// Program.cs
builder.Services.Configure<PagingOptions>(builder.Configuration.GetSection("Paging"));

// 使用：容器自动注入（片段示意，避免与第 4 节的完整实现重名）
public class PagingAwareService
{
    private readonly PagingOptions _paging;
    public PagingAwareService(IOptionsSnapshot<PagingOptions> paging) => _paging = paging.Value;

    public int Normalize(int pageSize) =>
        pageSize < 1 ? _paging.DefaultPageSize :
        pageSize > _paging.MaxPageSize ? _paging.MaxPageSize : pageSize;
}

// appsettings.Development.json（该文件不进版本库）
// {
//   "Paging": { "DefaultPageSize": 20, "MaxPageSize": 100 },
//   "ConnectionStrings": { "Tracker": "Server=...;Database=WorkTrackerPro_Training;Integrated Security=True" }
// }
// 环境变量覆盖：ConnectionStrings__Tracker=...
```

## 7. 中间件原理：请求委托链、短路与顺序

中间件是一个 `RequestDelegate`（`HttpContext → Task`），`Use` 把下一个委托包起来形成**链式管道**：请求按注册顺序逐层进入，响应按**逆序**逐层返回，每层都可以在调用 `next` 前后各做一次处理（前：改请求/记开始时间，后：改响应/记耗时）。`Run` 是终结型中间件，不再调用 next，直接短路；`UseWhen` / `MapWhen` 按条件分支；`Map` 按路径前缀开辟子管道。

顺序错乱是线上常见故障源：`UseExceptionHandler` 要在最前面才能包住后面所有异常；`UseHttpsRedirection` 在路由之前；`UseRouting` 之后才有「当前终结点」的概念，`UseAuthorization` 必须在它之后；`MapControllers` 把终结点挂到管道末尾。自定义中间件不要在 `await next()` 之后还试图写响应体（响应可能已经发出），也不要在中间件里 `await` 长时间 I/O 却不做超时/取消。

```csharp
// 自定义中间件：关联请求 ID + 记录耗时，next 前后各做一半
public class RequestTimingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestTimingMiddleware> _logger;

    public RequestTimingMiddleware(RequestDelegate next, ILogger<RequestTimingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var requestId = context.Request.Headers["X-Request-Id"].FirstOrDefault()
                        ?? Guid.NewGuid().ToString("N");
        context.Response.Headers["X-Request-Id"] = requestId;   // next 之前：改响应头
        var start = DateTime.UtcNow;

        await _next(context);                                    // 交给后续中间件

        _logger.LogInformation("rid={Rid} {Method} {Path} -> {Status} in {Ms}ms",
            requestId, context.Request.Method, context.Request.Path,
            context.Response.StatusCode, (DateTime.UtcNow - start).TotalMilliseconds);
    }
}

// Program.cs 中的完整顺序
app.UseExceptionHandler();          // 最外层，包住后面所有异常
app.UseHttpsRedirection();
app.UseMiddleware<RequestTimingMiddleware>();
app.UseRouting();
app.UseAuthorization();             // 必须在 UseRouting 之后
app.MapControllers();
```

## 8. Swagger 与内置 OpenAPI 的区别

`Swagger` 是规范与工具族的名字，`OpenAPI` 是规范本身。当前项目（`Microsoft.AspNetCore.OpenApi 10.0.15`）用的是 **.NET 内置 OpenAPI 文档生成**：`AddOpenApi()` + Development 下 `MapOpenApi()` 暴露 `/openapi/v1.json`，只有机器可读的 JSON，**没有可视化 UI**。Swashbuckle 的 Swagger UI 是另一个包，会提供可交互页面；本机离线 NuGet 源只有 10.0.15 一套包（环境基线报告已记录），按「不擅自升级/新增依赖」原则，Day 13 只把内置 OpenAPI 用起来，需要 UI 时再单独确认包是否可用。

要让文档真正可用，得给 Action 标注响应类型：`[ProducesResponseType(typeof(WorkItemResponse), StatusCodes.Status200OK)]`、404/409 等分支也标上；`ActionResult<T>` 已经能让文档推断 200 的 body 类型，其余分支靠特性补全。开启 XML 注释生成（csproj 里 `GenerateDocumentationFile`）后，注释会进文档描述。OpenAPI 文档同时是前端生成 TS 客户端、契约测试的输入，不是可有可无的装饰。

```csharp
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    /// <summary>按 Id 获取任务详情</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(WorkItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<WorkItemResponse> GetById(int id) => NotFound();
}

// Program.cs
builder.Services.AddOpenApi();
// ...
if (app.Environment.IsDevelopment())
    app.MapOpenApi();      // /openapi/v1.json
```

## 9. 综合：分层后的完整链路

把 DI 注册、Service、变薄的 Controller、配置、中间件、OpenAPI 串成教材要求的 `Browser → Middleware → Routing → Controller → Service → (Day 14 起 DbContext → SQL Server)` 链路。此时数据仍在内存（Day 14/15 换成 EF Core），但分层已经定型：换实现只改注册处一行，Controller 与 Service 都不动。

```csharp
// Program.cs（Day 13 结束时的形态）
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.Configure<PagingOptions>(builder.Configuration.GetSection("Paging"));
builder.Services.TryAddSingleton<IMemoryWorkItemStore, MemoryWorkItemStore>();
builder.Services.AddScoped<IWorkItemService, WorkItemService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseMiddleware<RequestTimingMiddleware>();
app.UseRouting();
app.UseAuthorization();
app.MapHealthChecks("/health");
app.MapControllers();

app.Run();
```

## 10. 最后. 综合：从原理反推写法 / 边界与失败结果

把前 9 节的机制反推成分层写法：DI 容器负责**创建对象并注入依赖** → Controller 只声明构造函数参数，不 `new` Service；三种生命周期里 `Singleton` 全应用一份、`Scoped` 每请求一份、`Transient` 每次解析一份 → DbContext 必须 `Scoped`，把 Scoped 注入 Singleton 会造成 **captive dependency**（作用域被意外延长、数据串请求），开发环境下容器会直接校验并报错；**配置提供程序有优先级**（命令行 > 环境变量 > 用户机密 > `appsettings.{Environment}.json` > `appsettings.json`）→ 连接串、开关走 `IConfiguration` / `IOptions<T>`，不硬编码；中间件是**请求委托链**，注册顺序即执行顺序 → `UseExceptionHandler` 靠前、`UseRouting` 在 `UseAuthorization` 前、`MapControllers` 收尾，任何短路（如健康检查、静态文件）之后的中间件都收不到请求。

Swagger 与内置 OpenAPI 的差别也来自原理：`MapOpenApi()` 只暴露 OpenAPI 文档端点，UI 与交互调试由 Swagger 提供，所以生产环境通常只在 Development 开放；`AddSwaggerGen` 与 `AddOpenApi` 是两条不同注册路径，别混着配。对标前端的模块化与依赖注入（如 Vue 的 provide/inject），C# 的 DI 是**容器在运行时按生命周期解析**，注册错误在启动时就暴露，比前端运行时 undefined 更早失败。

```csharp
// 从原理反推的一屏速查：注册 → 解析 → 管道顺序 → 明确失败结果
var builder = WebApplication.CreateBuilder(args);

// 生命周期：Scoped 的 DbContext/Service，Singleton 的无状态缓存
builder.Services.AddSingleton<IMemoryWorkItemStore, MemoryWorkItemStore>();
builder.Services.AddScoped<IWorkItemService, WorkItemService>();
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();

// 异常处理器靠前，才能包住后面所有中间件的异常
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async ctx =>
    {
        ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await ctx.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Title = "服务内部错误", Status = 500
        });
    });
});

if (app.Environment.IsDevelopment()) app.MapOpenApi();   // 仅开发环境暴露文档
app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthorization();
app.MapHealthChecks("/health");                          // 短路：命中后不再进 Controller
app.MapControllers();
app.Run();

// Service 层：业务规则在这里，Controller 只做「结果 → 状态码」映射
public interface IWorkItemService
{
    Task<WorkItemResponse?> GetByIdAsync(int id, CancellationToken ct);
}

public sealed class WorkItemService : IWorkItemService
{
    private readonly IMemoryWorkItemStore _store;        // 构造函数注入，容器解析
    public WorkItemService(IMemoryWorkItemStore store) => _store = store;

    public async Task<WorkItemResponse?> GetByIdAsync(int id, CancellationToken ct)
    {
        await Task.CompletedTask;
        // 找不到返回 null，由 Controller 映射成 404，不在 Service 里写状态码
        return _store.TryGet(id, out var e) ? Map(e!) : null;
    }

    private static WorkItemResponse Map(WorkItemEntity x) => new()
    { Id = x.Id, Title = x.Title, EstimateHours = x.EstimateHours };
}
```

边界与失败结果清单：服务未注册 → 启动时 `InvalidOperationException`（早失败，不是运行时 500）；Singleton 吃 Scoped → 开发环境作用域校验失败；配置键缺失 → `IOptions<T>` 取到默认值或启动时校验报错，业务上给明确兜底；中间件短路 → 后续中间件不执行，别把日志/鉴权放在短路之后；异常未处理 → `UseExceptionHandler` 统一成 500 + `ProblemDetails`，不泄漏堆栈；取消请求 → `CancellationToken` 沿 Service 传到数据层。每条分支都有确定结果，且**分层边界清晰**：Controller 管状态码、Service 管业务规则、容器管对象生命周期、中间件管横切逻辑 —— 这正是 Day 14/15 把 EF Core 塞进 Scoped Service 后仍然成立的骨架。
