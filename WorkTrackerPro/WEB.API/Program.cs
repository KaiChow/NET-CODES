using Microsoft.EntityFrameworkCore;   // UseSqlServer、CountAsync、ToListAsync 等 EF 扩展方法所在的命名空间
using WEB.API.Data;                     // AppDbContext

// ─────────────────────────────────────────────────────────────────────────────
// 启动链路总览（对应 Day17 的 Browser → Controller → Service → DbContext → SQL Server）
//
// 本文件是「最小宿主模型（Minimal Hosting Model）」的入口：顶级语句会被编译成 Program.Main，
// 依次完成四件事：注册服务(builder) → 构建宿主(app) → 编排中间件管道 → 运行(Run)。
//
// 两条最重要的原理：
// 1) builder.Services.AddXxx 只是往 DI 容器「登记能力」，注册先后不影响解析结果；
// 2) app.UseXxx / app.MapXxx 的调用顺序就是 HTTP 请求真实流经管道的顺序，
//    顺序错了会出现 404、鉴权失效、重定向不生效等问题。
// ─────────────────────────────────────────────────────────────────────────────

var builder = WebApplication.CreateBuilder(args);
// CreateBuilder 一次性装配：Kestrel 服务器、默认日志、DI 容器、配置系统。
// 配置按「后加载者覆盖先加载者」叠加：appsettings.json
//   → appsettings.{ASPNETCORE_ENVIRONMENT}.json → 用户机密(Development)
//   → 环境变量 → 命令行 args。
// 所以连接串放在 appsettings.Development.json，只有开发环境才会生效，符合训练基线要求。

// AddControllers：注册 MVC 的 Controller 相关服务（模型绑定、[ApiController] 的各项行为、
// 输入/输出格式化器、路由与终结点数据源），但不注册视图与 Razor —— 这是 Web API 与 MVC 的区别。
// 它只登记能力，真正把请求映射到 Controller 要靠下面的 MapControllers()。
builder.Services.AddControllers();

// AddOpenApi：.NET 9 起内置的 OpenAPI 文档生成服务（包 Microsoft.AspNetCore.OpenApi）。
// 它读取终结点元数据，生成 OpenAPI 3.x 文档；与 Swashbuckle 是两套不同实现，本项目只用前者。
// 仅调用 AddOpenApi 不会暴露任何 HTTP 端点，还要 MapOpenApi() 才注册文档 URL。
builder.Services.AddOpenApi();

// AddHealthChecks：注册健康检查服务，配合 MapHealthChecks 提供存活探针。
// 容器编排 / 负载均衡靠它判断实例能否接流量；不查业务数据，开销极小。
builder.Services.AddHealthChecks();

// AddDbContext<AppDbContext>：把 DbContext 注册进 DI，默认生命周期为 Scoped（每个 HTTP 请求一个实例）。
// 为什么是 Scoped：DbContext 内部持有 ChangeTracker（变更跟踪 + 身份映射），
// 既不是线程安全的，也不该长期存活；由容器在请求结束时自动 Dispose，
// 可避免连接泄漏、跨请求串数据、跟踪实体无限增长。
// UseSqlServer 选择 SQL Server provider：负责把 LINQ 表达式树翻译成 T-SQL、生成与应用迁移。
// GetConnectionString("Tracker") 只从配置读取连接串，绝不在源码里写服务器地址/账号/密码——
// 本仓库上级 .gitignore 已忽略 appsettings.Development.json，就是为了让连接信息不进版本库。
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Tracker")));

var app = builder.Build();
// Build 之后服务集合被冻结（不能再 AddXxx），得到 WebApplication：
// 它同时实现 IHost（生命周期）、IApplicationBuilder（中间件管道）、IEndpointRouteBuilder（终结点）。

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    // 环境名来自 ASPNETCORE_ENVIRONMENT（launchSettings.json 的 http / https 两个 profile 都设为 Development）。
    // 只在开发环境暴露 API 结构文档：生产环境公开 /openapi/v1.json 会泄露全部端点与参数形状。
    app.MapOpenApi();   // 把文档注册为终结点，默认路径 /openapi/v1.json
}

app.UseHttpsRedirection();
// 中间件：若请求是 http，则 307 重定向到 https 端口。
// 原理是读取服务器地址特性 / HTTPS_PORT 配置推断 https 端口；若没配 https 端口，
// 中间件只写一条 Warning 日志并直接放行 —— 所以 http profile 下接口仍可访问，不会 400 或死循环。

app.MapHealthChecks("/healthz");
// 注册终结点 /healthz，返回 200 Healthy / 503 Unhealthy（纯文本）。
// 刻意放在 UseAuthorization 之前：健康检查不该被授权策略拦住，探活必须稳定可靠。

app.UseAuthorization();
// 授权中间件：依据终结点上的 [Authorize] 等元数据与已解析的用户身份做判定。
// 本项目 PRD 明确「本期不包含正式用户注册 / 登录」，所以没有 UseAuthentication()
// （没有认证方案可解析身份），也没有任何 [Authorize]，该中间件当前等价于空转；
// 将来引入认证时，必须在它之前插入 UseAuthentication()，否则授权拿不到身份。

app.MapControllers();
// 扫描 [Route] / [HttpGet] 等特性路由，生成终结点并接入路由匹配。
// 请求从这里才真正进入 Controller →（后续 Service）→ DbContext → SQL Server。
// 必须写在 app.Run() 之前：Run 会阻塞线程启动 Kestrel，其后的代码不再执行。

app.Run();
