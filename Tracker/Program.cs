using Microsoft.EntityFrameworkCore;
using Tracker.Data;
using Tracker.Diagnostics;
using Tracker.Middleware;
using Tracker.Services;

// ============================================================================
// Program.cs：组合根（Composition Root）—— 整个架构的装配清单
// ----------------------------------------------------------------------------
// 【它解决什么问题】把"有哪些服务""请求按什么顺序被处理""监听哪个地址"
// 集中在一个地方装配好。项目里其它文件都只声明"我需要什么"，不负责创建依赖，
// 这就是依赖注入（DI）能成立的前提：只有组合根知道全部具体实现。
//
// 【架构分层与依赖方向】（单向，无环）
//   Controllers/  →  Services/  →  Data/ + Model/ + Migrations/
//        ↑              ↑
//      Dtos/  ←────────┘（契约层，被接口层与业务层共同引用）
//   Middleware/ 与 Diagnostics/ 是横切关注点，挂在管道上，不参与业务依赖
//
// 【语法：顶层语句（Top-level statements）】
// 没有 Main 方法和 class 声明，编译器会把本文件整体包进隐式的 Program.Main。
// 局部变量（builder、connection、app）就是 Main 的局部变量，作用域覆盖整个文件。
//
// 【两个阶段，务必分清】
//   builder 阶段：往 DI 容器里「登记」服务，此时还没开始处理请求；
//   app 阶段    ：Build() 后把已登记的服务取出，组装成 HTTP 请求处理管道。
// 顺序颠倒不了：先 Build() 再改 Services 是不允许的。
// ============================================================================

var builder = WebApplication.CreateBuilder(args);
// CreateBuilder(args) 一次性准备好运行所需的全部基础设施：
//   · 配置系统（IConfiguration），按优先级叠加：appsettings.json
//     → appsettings.{环境名}.json → 环境变量 → 命令行参数（后者覆盖前者）。
//     所以本机连接串放在 appsettings.Development.json 里，只在本机生效；
//   · 日志（ILoggerFactory）、Kestrel Web 服务器、宿主生命周期；
//   · 一个空的 IServiceCollection，供下面 AddXxx 注册服务。

var connection = builder.Configuration
    .GetConnectionString("Tracker")
    ?? throw new InvalidOperationException("缺少连接字符串 Tracker");
// GetConnectionString("Tracker") 等价于读配置节点 "ConnectionStrings:Tracker"。
// ?? 右边直接抛异常属于 fail-fast（快速失败）：宁可启动时立刻报错，
// 也不要等第一个请求打进来才暴露配置缺失。
// 这也是为什么克隆本仓库后必须自行补 appsettings.Development.json。

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connection));
// AddDbContext 做两件事：把 AppDbContext 注册为 Scoped（每请求一个实例，
// 请求结束自动释放），并用 options 指定 SQL Server 提供程序。
// UseSqlServer 决定 EF Core 把 LINQ 翻译成哪种 SQL 方言、如何生成迁移脚本。
// 框架与目标框架、provider、Design、Tools 包的版本必须一起评估升级。

// ---- 横切关注点：统一错误契约 -------------------------------------------
builder.Services.AddProblemDetails();
// 注册 IProblemDetailsService 与默认 ProblemDetailsWriter，
// 让 [ApiController] 的 400/404 与全局异常处理器的 500 使用同一套 RFC 7807 格式。
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
// 把 Middleware/GlobalExceptionHandler 注册进 IExceptionHandler 集合，
// 由 UseExceptionHandler() 启用的中间件依次调用，统一兜底未捕获异常。

builder.Services.AddControllers();
// 扫描程序集里带 [ApiController] / 继承 ControllerBase 的类型，
// 准备模型绑定、验证、JSON 格式化器。真正把 URL 映射到方法靠 MapControllers()。

// ---- 业务层：Scoped，与 AppDbContext 生命周期一致 ------------------------
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<WorkItemService>();
// 为什么必须是 Scoped：Service 依赖 Scoped 的 AppDbContext。
// 若注册成 Singleton，DbContext 会被长期持有（Captive Dependency），
// 变更跟踪器与连接跨请求累积，最终出现数据错乱与线程安全问题。

// ---- 健康检查：给监控系统看的 readiness ---------------------------------
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database");
// AddHealthChecks 使用框架内置的健康检查框架，无需额外 NuGet 包。
// DatabaseHealthCheck 用现有 AppDbContext.CanConnectAsync 探测数据库，
// 由 MapHealthChecks("/health") 暴露成机器可读的 Healthy / Unhealthy。

// ---- CORS：前端联调的必备设置 --------------------------------------------
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:5173", "http://localhost:3000", "http://localhost:8080" };
// 允许通过配置覆盖来源（Cors:AllowedOrigins 数组），缺省回退到常见前端开发端口，
// 因此「不改本机配置也能跑」，同时生产环境可以显式收紧。
builder.Services.AddCors(options =>
    options.AddPolicy("frontend", policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));
// 只放开指定来源，不用 AllowAnyOrigin()：后者配合凭证时既不安全也被规范禁止。
// 带自定义头或非简单请求会先发 OPTIONS 预检，UseCors 必须放在端点映射之前。

builder.Services.AddOpenApi();
// .NET 内置 OpenAPI 文档生成器，由 MapOpenApi() 暴露成 /openapi/v1.json。
builder.Services.AddEndpointsApiExplorer();
// 让端点元数据可被发现，供 Swagger 等工具生成文档。

var app = builder.Build();
// Build() 把上面登记的服务冻结成 WebApplication 实例；从这里开始配置请求管道。

// ---- 中间件管道：注册顺序 = 执行顺序，任一环可短路 -----------------------
app.UseExceptionHandler();
// 必须放在最外层，才能兜住它之后所有中间件与控制器抛出的异常。
// 不传参时使用已注册的 IExceptionHandler 集合（即上面的 GlobalExceptionHandler）。

if (app.Environment.IsDevelopment())
{
    // 环境名来自 ASPNETCORE_ENVIRONMENT（launchSettings.json 里设为 Development）。
    // 只在开发环境暴露文档，是常见的安全做法：生产环境不应公开接口清单。
    app.MapOpenApi();
    // 挂上 /openapi/v1.json 这个 JSON 文档端点。
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "v1");
    });
    // 这里是"混搭"：文档内容由 .NET 内置 AddOpenApi 生成，
    // Swashbuckle 只提供 /swagger 这个可视化界面去读取该 JSON。
}

app.UseHttpsRedirection();
app.UseCors("frontend");
// CORS 必须在 MapControllers 之前：预检 OPTIONS 请求要被策略处理，
// 否则会直接落到路由层而拿不到 Allow-Origin 响应头。

app.UseAuthorization();
// 授权中间件，按策略判断"能不能访问"。
// 注意：本项目没有调用 AddAuthentication()，也没有注册任何授权策略或处理器，
// 因此这一层当前是空跑（所有请求都放行）。它存在只是架构占位与扩展点，
// 不等于"已经做了登录鉴权"。将来接 JWT 时要补齐注册与策略（阶段 3）。

app.MapControllers();
// 把 HTTP 请求按特性路由（[Route] / [HttpGet] 等）分派到控制器方法。
app.MapHealthChecks("/health");
// 标准健康检查端点，供容器编排 / 负载均衡 / 监控系统消费。

app.Run();
// 启动 Kestrel 并开始监听，阻塞当前线程直到应用被停止。
