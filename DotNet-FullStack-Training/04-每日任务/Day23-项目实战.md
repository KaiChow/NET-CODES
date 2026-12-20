# Day 23：字段校验与统一错误响应

## 1. 今天让项目多出什么

今天把散在各处的「失败」收敛成一条统一契约：DTO 上的模型校验、Service 里的业务校验、全局异常处理，全部返回同一种 `ProblemDetails` 形状的响应，前端只要写一套错误提示逻辑。

**看到什么算对**：`POST` 空标题 / 非法状态 / 超长标题分别返回 `400`，body 都是含 `title`、`status`、`detail` 或 `errors` 的 JSON；不存在的 id 返回 `404` 且形状一致；`curl` 的所有 Day 19–22 正常路径逐条回归通过；`dotnet build` 0 错误。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 的第一格与第二格之间——请求绑定、校验与异常进管线之前的位置。Service 内部规则不变，只把结果表达得一致。

**依赖前一天的哪个可运行结果**：Day 22 的 `AddScoped<IWorkItemService, WorkItemService>()` 已注册、Controller 变薄后的四个端点与列表都回归通过。若分层回归还没过，先修通再统一错误形状，否则分不清是新问题还是旧问题。

**全局地图（沿用 Day 16，只标今天变化）**：链路今天在入口处加「校验与异常」两道关；数据模型不变；API 契约表不变（无新端点，只统一错误响应）。

## 2. 先跑起来（知其然）

**第一步：给写 DTO 加模型校验特性**（`api/DTOs/WorkItemWriteDto.cs`，在 Day 20 的类上加特性，`namespace` 与 `using` 保持不变）：

```csharp
using System.ComponentModel.DataAnnotations;

namespace WorkTrackerPro.Api.DTOs;

public class WorkItemCreateDto
{
    [Required(ErrorMessage = "标题不能为空")]
    [StringLength(200, ErrorMessage = "标题最长 200 字符")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "描述最长 2000 字符")]
    public string? Description { get; set; }

    [Range(0, 3, ErrorMessage = "状态值非法")]
    public int Status { get; set; }

    [Range(0, 3, ErrorMessage = "优先级值非法")]
    public int Priority { get; set; }

    public int? AssigneeId { get; set; }
    public DateTime? DueDate { get; set; }
}

public class WorkItemUpdateDto
{
    [Required(ErrorMessage = "标题不能为空")]
    [StringLength(200, ErrorMessage = "标题最长 200 字符")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "描述最长 2000 字符")]
    public string? Description { get; set; }

    [Range(0, 3, ErrorMessage = "状态值非法")]
    public int Status { get; set; }

    [Range(0, 3, ErrorMessage = "优先级值非法")]
    public int Priority { get; set; }

    public int? AssigneeId { get; set; }
    public DateTime? DueDate { get; set; }
}
```

`[Range(0,3)]` 对应 `WorkItemStatus` / `WorkItemPriority` 各四个值（Day 16 定义）。**注意**：`[Required]` 挡不住 `"   "`（它只判 null/空串），所以 PRD 5.1「去首尾空格后仍不能为空」仍由 Day 22 Service 的 `Validate` 负责——这是有意的双层分工，下面第 3 段会讲清为什么。

**第二步：统一模型校验失败的响应形状**。编辑 `api/Program.cs`，把 `builder.Services.AddControllers();` 换成下面这段（其余不变）：

```csharp
using Microsoft.AspNetCore.Mvc;

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(kv => kv.Value is { Errors.Count: > 0 })
                .ToDictionary(
                    kv => kv.Key,
                    kv => kv.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

            var problem = new ProblemDetails
            {
                Title = "请求参数校验失败",
                Status = StatusCodes.Status400BadRequest,
                Detail = "请检查请求体字段"
            };
            problem.Extensions["errors"] = errors;
            return new BadRequestObjectResult(problem);
        };
    });
```

**第三步：全局异常处理放在管线最前面**（`api/Program.cs` 的 `var app = builder.Build();` 之后、`UseHttpsRedirection()` 之前）：

```csharp
app.UseExceptionHandler(errApp => errApp.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    context.Response.ContentType = "application/problem+json";
    await context.Response.WriteAsJsonAsync(new ProblemDetails
    {
        Title = "服务器内部错误",
        Status = StatusCodes.Status500InternalServerError,
        Detail = "请稍后重试或联系开发者"
    });
}));
```

**第四步：让 Service 的失败文案也走同一形状**。把 Day 22 `WorkItemsController` 里的 `MapError` 换成下面这版（方法片段，沿用该文件的 `namespace` 与 `using`；额外需要 `using Microsoft.AspNetCore.Mvc;`，Day 19 已有）：

```csharp
private ActionResult MapError(string? code, string? error) => code switch
{
    "NotFound" => NotFound(new ProblemDetails
    {
        Title = "资源不存在", Status = 404, Detail = error
    }),
    "BadRequest" => BadRequest(new ProblemDetails
    {
        Title = "业务规则校验失败", Status = 400, Detail = error
    }),
    _ => StatusCode(500, new ProblemDetails
    {
        Title = "服务器内部错误", Status = 500, Detail = "未知失败类别"
    })
};
```

四个调用点同步改成 `MapError(r.Code, r.Error)`（共四处：`GetById`、`Create`、`Update`、`Delete`），例如：

```csharp
var r = await _service.GetByIdAsync(id);
return r.IsSuccess ? r.Data! : MapError(r.Code, r.Error);
```

**第五步：构建并逐条验证**

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k -i -X POST https://localhost:7029/api/workitems -H "Content-Type: application/json" -d '{"title":"","status":1,"priority":1}'
curl -k -i -X POST https://localhost:7029/api/workitems -H "Content-Type: application/json" -d '{"title":"   ","status":1,"priority":1}'
curl -k -i -X POST https://localhost:7029/api/workitems -H "Content-Type: application/json" -d '{"title":"合法标题","status":99,"priority":1}'
curl -k -i https://localhost:7029/api/workitems/99999
curl -k "https://localhost:7029/api/workitems?status=1&priority=2"
```

看到什么算对（ProblemDetails 的 `type` 字段由框架按 RFC 给出，形状类似下面）：

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "请求参数校验失败",
  "status": 400,
  "detail": "请检查请求体字段",
  "errors": { "Title": ["标题不能为空"] }
}
```

第二条（`"   "`）通过模型校验、被 Service 的 `IsNullOrWhiteSpace` 拦下，返回 `title: "业务规则校验失败"`、`detail: "标题不能为空"`；第三条返回 `errors` 里的「状态值非法」；第四条 `404` 且 `title: "资源不存在"`；第五条仍是正常的列表 JSON。**两个 `400` 形状一致但来源不同**，这正是今天要验证的分层。

## 3. 再看为什么（所以然）

**数据流**：拿 `POST` 看，请求进来先过 `UseExceptionHandler`（包住整条管线）→ `UseHttpsRedirection` → `MapControllers` → `[ApiController]` 做模型绑定与 DataAnnotations 校验 → 校验失败时 `InvalidModelStateResponseFactory` 生成 `ProblemDetails` 并短路，**Service 根本没被调用** → 校验通过才进 Controller → Service 的 `Validate` 做业务层判断 → 失败由 `MapError` 生成同形状的 `ProblemDetails`。所以「字段格式」和「业务规则」是两道不同深度的关，用同一种响应形状表达，前端不必区分。

`UseExceptionHandler` 必须放在最前面：中间件是请求委托链，先注册的能把后面所有环节包在自己的 try 里；放到 `MapControllers` 之后，Controller 里抛的异常就绕过了它。`app.MapHealthChecks("/health")` 仍在 Day 18 的位置，健康检查不受异常包装影响——这是「管道顺序不是排版问题」的又一次体现。

**为什么不写更简单的那种**：新手直觉是「每个接口自己 `try/catch`，各返回各的字符串」：

```csharp
// 新手直觉版本：每个 Controller 自己拼错误
try { ... }
catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
```

具体崩在哪：

- 错误形状不统一，Day 29 前端要为每种写法单独解析；PRD 第 7 节要求「不得把前端校验当成后端安全边界」，后端错误提示必须稳定可依赖。
- 把 `ex.Message` 直接返回会泄漏内部信息（堆栈、连接串片段），与 `AGENTS.md` 禁止输出敏感信息冲突；全局异常处理返回固定文案、细节只进日志才是公司写法。
- 用异常当流程控制会让「输入非法」和「程序出错」混成一类，PRD 5.8 要求明确成功/失败结果；Day 22 已经用 `Result<T>` 把业务失败表达成值，今天不该再退回 `catch`。
- 只靠 `[Range(0,3)]` 也不够：外部传 `status=99` 被模型校验挡住，但如果以后加了新的枚举值忘了改 Range，或有人绕过 API 直接调 Service，Day 22 的 `Enum.IsDefined` 仍是必要的第二道防线。

**失败路径**：模型绑定失败（类型不对、缺必填）→ `InvalidModelStateResponseFactory` 的 400；业务规则失败（全空格标题、负责人停用、状态流转非法）→ `MapError` 的 400；不存在 → 404；未预料异常（数据库断连等）→ `UseExceptionHandler` 的 500 且不含内部细节；正常路径 → 原状态码不变。所有失败都有明确形状，没有「500 但 body 是 HTML」或「200 里塞 error 字段」这类前端难处理的情况。

**按 Day 16 决策记录取用的分支写法**：决策 2 若不允许完成后重开，Day 22 Service 返回的是 `BadRequest` + 文案「已完成任务不允许重新打开」，今天会自动变成 `title: "业务规则校验失败"` 的 400，无需改代码；决策 4 若负责人必须，`AssigneeId` 的 `[Required]` 要相应加上，但**可空性改变要同时改 Day 17 的 Migration 与 Day 20 的 DTO**，不是只加一个特性。

## 4. 自己改一遍

不动三层结构的骨架，做同结构的一件事：给 Day 19 的列表接口也补上统一校验——`page` / `pageSize` 越界目前是「兜底值」（PRD 5.7 允许），但 `pageSize=999` 若想改成明确的 400，就在 `List` 方法入口加一段判断并用 `BadRequest(new ProblemDetails { ... })` 返回，形状与今天一致。

**自我检查信号**：`?pageSize=999` 返回 400 且 `title` 与 `status` 字段和上面一致；`?pageSize=20` 仍正常；`?sort=Title;DROP` 仍被白名单兜底成 200（白名单兜底不是错误，不要改成 400）。能说出「为什么兜底和报错要分开选」，就说明看懂了 PRD 5.7 与 5.8 的差别。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`ConfigureApiBehaviorOptions` 不生效，校验失败仍返回框架默认的 `{"errors":{...}}` 形状。
根因：`[ApiController]` 的自动 400 只在 `AddControllers()` 之后配置才生效；或被后面别的代码覆盖了 `InvalidModelStateResponseFactory`；也可能是请求根本没命中带 `[ApiController]` 的 Controller。
修复：确认配置紧跟 `AddControllers()`、全局只有一处设置；用 `-i` 看 `Content-Type` 是否为 `application/problem+json`。
下次如何识别：框架默认形状与自己配置的形状不同，先查配置注册顺序与是否只有一处。

**坑 2**
现象：`"   "` 标题创建成功，或 `status` 缺字段时被当成 `0`（`Open`）通过。
根因：`[Required]` 不 trim；`int` 类型缺字段时绑定为默认值 0，而 0 是合法枚举值。
修复：保留 Service 的 `IsNullOrWhiteSpace` 与 `Enum.IsDefined` 作为业务层第二道关；若要求「缺字段必须报错」，把 DTO 里的 `int` 改成 `int?` 并在 Service 里显式判空，别靠默认值猜。
下次如何识别：凡是「0 也是合法值」的数字字段，都要问「没传和传了 0 怎么区分」。

**坑 3**
现象：Controller 里抛异常时返回的是 HTML 或默认 500 页，不是 `ProblemDetails`。
根因：`UseExceptionHandler` 放在了 `MapControllers` 之后，或 Development 环境下被开发者异常页抢先处理。
修复：把 `UseExceptionHandler` 移到 `var app = builder.Build();` 之后、所有其他中间件之前；确认没有同时启用 `UseDeveloperExceptionPage`。
下次如何识别：中间件包装范围由注册顺序决定，异常没被捕获先查顺序。

**坑 4**
现象：`ProblemDetails.Extensions["errors"] = errors` 编译报「无法将 string[] 赋给 object?」或序列化后字段丢失。
根因：`Extensions` 是 `IDictionary<string, object?>`，值类型推断问题；或用了不支持 dictionary 序列化的旧写法。
修复：像上面代码那样先构造 `problem` 再单独赋值；用 `-i` 确认响应里确实有 `errors` 字段。
下次如何识别：扩展字段要显式赋值并看实际响应，不要假设序列化器会保留。

## 6. 这一遍留下了什么

现在能独立做的事：用 DataAnnotations 做字段级校验；用 `InvalidModelStateResponseFactory` 统一 400 形状；用 `UseExceptionHandler` 兜住未预料异常且不泄漏内部信息；把 Service 的 `Result<T>` 失败文案映射成一致的 `ProblemDetails`。

现在能解释的事：模型校验与业务校验为什么是两层；`ProblemDetails` 为什么适合做统一错误契约；中间件顺序为什么决定异常能不能被包住；为什么 `ex.Message` 不能直接返回；为什么「0 也是合法值」的字段要额外处理；兜底值与 400 分别对应 PRD 哪一条。

**还不理解的点**（自己填）：
-
-
