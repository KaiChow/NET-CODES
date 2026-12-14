# 01 · 架构：一次请求走过的完整路径

## 一句话架构

`Tracker` 是一个**分层单体 Web API**：HTTP 请求穿过中间件管道进入控制器，控制器用 DTO 接收并校验输入、把工作交给业务层，Service 借 EF Core 把 LINQ 翻译成 SQL 交给 SQL Server，结果沿原路映射回 C# 对象并序列化成 JSON。任何未捕获异常在最外层的异常处理器被统一成 ProblemDetails。

```mermaid
flowchart LR
    A[浏览器 / Swagger] --> B[中间件管道]
    B --> C[Controllers 接口层]
    C --> D[Dtos 契约校验]
    C --> E[Services 业务层]
    E --> F[Data / EF Core]
    F --> G[(SQL Server)]
    G --> F --> E --> C --> A
    B -.异常.-> H[GlobalExceptionHandler]
    H -.ProblemDetails.-> A
```

依赖方向**单向无环**：

```text
Controllers/  →  Services/  →  Data/ + Model/ + Migrations/
     ↑              ↑
   Dtos/  ←─────────┘
Middleware/ 与 Diagnostics/ 挂在管道上，不参与业务依赖
```

没有人依赖 `Controllers/`：这是判断分层是否成立最实用的一条检查。

## 请求链路拆解

1. **客户端发请求**：HTTP 方法 + 路径 + 查询串/请求体，例如 `GET /api/products/1`。
2. **中间件管道**：`UseExceptionHandler` 在最外层兜异常 → HTTPS 重定向 → CORS 处理预检 → 授权（当前空跑）。注册顺序 = 执行顺序，任一环可短路返回。
3. **接口层选方法并完成校验**：`MapControllers()` 按特性路由匹配；`{id:int}` 先挡掉无法解析的段；`[ApiController]` 完成模型绑定与 DataAnnotations 校验，失败直接 400，不进入方法。控制器把请求交给 Service，并把**业务结论**翻译成状态码。
4. **业务层编排**：`ProductService` / `WorkItemService` 承载业务规则（SKU 归一化、价格复查、查重、并发、数据清洗），用 `AsNoTracking` + `Select` 描述查询，`SaveChangesAsync` 作为唯一写库提交点。
5. **数据层与返回**：LINQ 表达式树被 SQL Server provider 翻译成 T-SQL；数据行投影成 DTO，序列化成 JSON，附上状态码返回。

## 为什么要有 Service 层（而不是控制器直连 DbContext）

| 关注点 | 放在哪里 | 原因 |
|---|---|---|
| URL、HTTP 方法、状态码、Location 头 | `Controllers/` | 属于 HTTP 语义，换了传输方式就不适用 |
| SKU 归一化、查重、价格复查、并发处理、数据清洗 | `Services/` | 业务规则，可能被定时任务、消息队列或另一个接口复用 |
| 表结构、SQL 翻译、变更跟踪 | `Data/` + `Migrations/` | 存储细节，对上层透明 |
| 请求/响应字段形状与注解 | `Dtos/` | 对外契约，前端与 OpenAPI 都依赖它 |
| 异常兜底、日志、CORS、健康检查 | `Middleware/` + `Diagnostics/` | 横切关注点，不属于任何业务层 |

关键设计：`Services/` **不引用 MVC**，也不返回 `IActionResult`。它用 `BusinessResults.cs` 里的 enum + record 表达"业务上发生了什么"（`Success` / `InvalidPrice` / `SkuConflict` / `NotFound`），由控制器翻译成 201 / 400 / 409 / 404。若 Service 直接返回 `ActionResult`，层次就倒挂了：复用这段业务规则时得把 HTTP 状态码一起搬走。

为什么用 enum + record 而不是引入 `Result<T>` 第三方库：业务小，两个类型足以表达全部结论，不为"看起来专业"增加依赖。

## Program.cs：两个阶段

```text
builder 阶段  →  往 IServiceCollection 登记服务（还没开始处理请求）
app 阶段      →  Build() 后组装请求管道，顺序即执行顺序
```

**builder 阶段**由 `WebApplication.CreateBuilder(args)` 准备配置、日志、Kestrel 与空 DI 容器。配置源按优先级叠加：`appsettings.json` → `appsettings.{环境名}.json` → 环境变量 → 命令行参数，后者覆盖前者。所以连接串放 `appsettings.Development.json` 只在本机生效，也可用 `ConnectionStrings__Tracker` 环境变量覆盖而无需改文件。

`?? throw new InvalidOperationException(...)` 是 **fail-fast**：宁可启动立刻报错，也不要等第一个请求才暴露配置缺失。

注册清单（按职责分组）：

| 注册 | 作用 | 生命周期 |
|---|---|---|
| `AddDbContext<AppDbContext>` | 数据会话 + SQL Server 方言 | Scoped |
| `AddProblemDetails` | RFC 7807 写出服务 | Singleton |
| `AddExceptionHandler<GlobalExceptionHandler>` | 全局异常兜底 | Singleton |
| `AddControllers` | 控制器基础设施 | — |
| `AddScoped<ProductService>` / `AddScoped<WorkItemService>` | 业务层 | Scoped |
| `AddHealthChecks().AddCheck<DatabaseHealthCheck>` | readiness 探测 | — |
| `AddCors("frontend")` | 指定来源的跨域策略 | — |
| `AddOpenApi` / `AddEndpointsApiExplorer` | `/openapi/v1.json` 契约 | — |

**app 阶段**的管道顺序（实测有效）：

```text
UseExceptionHandler → [开发: MapOpenApi / UseSwaggerUI]
→ UseHttpsRedirection → UseCors → UseAuthorization
→ MapControllers → MapHealthChecks("/health")
```

要点：

- `UseExceptionHandler()` 必须最靠前，才能兜住之后所有中间件与控制器抛出的异常；不传参时使用已注册的 `IExceptionHandler` 集合。
- `UseCors` 必须在 `MapControllers` 之前，预检 `OPTIONS` 才能拿到 `Access-Control-Allow-Origin`。
- `UseAuthorization()` 当前**空跑**：没有 `AddAuthentication()`、没有策略，所有请求放行。它是阶段 3 的扩展点，不等于已做鉴权。

## 依赖注入与生命周期

框架创建控制器时按构造函数参数类型从容器取实例递进来（构造函数注入与主构造函数注入等价，项目中两种写法都有：`DatabaseController` 用传统写法，另两个用主构造函数）。

`AppDbContext` 与两个 Service 都注册为 **Scoped**：

- 同一请求内它们共享同一个 `DbContext` 实例，因此共享同一份变更跟踪器与事务边界；
- 不同请求之间隔离，不存在线程安全问题；
- 请求结束自动释放连接。

**Captive Dependency（ captive 依赖）**是必须避免的坑：若把 Service 注册成 Singleton，它持有的 Scoped `DbContext` 会被长期保留，变更跟踪器与连接跨请求累积，最终导致数据错乱。生命周期要与依赖中最短的那个对齐。

前端类比：像"每次渲染创建一个作用域内的 store"，而不是全局单例 store。

## 文件地图

| 分类 | 文件 | 职责 |
|---|---|---|
| 组合根 | `Program.cs` | 装配、依赖、管道 |
| 接口层 | `Controllers/*.cs` | 网址、HTTP 方法、状态码翻译；`ETag` / `If-Match` 条件请求 |
| 业务层 | `Services/*.cs` | 规则、编排、业务结论；`OriginalValue` 并发令牌处理 |
| 契约层 | `Dtos/*.cs` | 请求/响应 record、校验注解、分页与并发令牌编解码契约 |
| 数据层 | `Data/AppDbContext.cs`、`Data/SqlServerErrors.cs` | Fluent 规则（含 `IsRowVersion()`）、错误号语义 |
| 实体 | `Model/*.cs` | 一行数据的 C# 形状 |
| 横切 | `Middleware/`、`Diagnostics/` | 异常、健康检查 |
| 迁移 | `Migrations/*.cs` | 表结构变更历史（自动生成，只读） |
| 工程化 | `.editorconfig`、`Tracker.csproj` | 格式约定、依赖与编译 |
| 文档 | `docs/` | 自带教材 |

## "业务小、架构不小"的边界

架构骨架已经完整：分层、契约、业务、横切、诊断、工程化都在，且每层都有真实代码而非空目录。业务功能仍刻意保持小（两张表、CRUD）。

**不再引入**的部分属于后续按需扩充，不是当前缺陷：Repository / UnitOfWork 包装（EF Core 的 `DbContext` 已同时是这两者）、AutoMapper（投影手写且清晰）、MediatR / CQRS、API 版本控制、JWT 认证、集成测试项目。它们的触发条件是**复用需求**，不是"专业项目应该有"。判据与步骤见 [04-roadmap-and-practice.md](04-roadmap-and-practice.md)。
