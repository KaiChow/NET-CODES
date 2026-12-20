# Day 18：搭出分层骨架、实体与可启动的 DbContext

## 1. 今天让项目多出什么

今天把 Day 17 生成的模型和 Migration 收进一个**能启动、能自检的项目结构**：`Models / Data / Services / DTOs / Controllers` 分层落位，`AppDbContext` 在容器里注册成功，API 启动后能返回健康检查，并且 `dotnet build` 干净通过。

**看到什么算对**：`dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https` 启动无异常；`curl -k https://localhost:7029/health` 返回 `Healthy`；`curl -k https://localhost:7029/openapi/v1.json` 能拿到 OpenAPI 文档；`git status --short` 里 `appsettings.Development.json` 不出现（被忽略）。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 中间三格的**装配**——Controller 由容器激活、Service 层留出位置、DbContext 注册为 Scoped。今天仍然不发任何业务 SQL，数据库保持 Day 17 结束时的状态。

**依赖前一天的哪个可运行结果**：Day 17 的 `dotnet ef migrations list` 里那条 `InitialCreate (Pending)`，以及重建后的 `api/` 骨架。若 `api/` 还没按 Day 17 第 2 段重建，先回去走完那条命令链；若 `migrations list` 报错，先按 Day 17 第 5 段修工具与设计时配置，不要跳过。

**全局地图（沿用 Day 16，只标今天变化）**：链路今天点亮「容器装配」这一段；数据模型不变（Day 17 已定）；API 契约表今天仍不实现业务端点，只加一个非业务的 `/health` 用于自检。

## 2. 先跑起来（知其然）

**第一步：分层落位**。在 `api/` 下建目录并移动 Day 17 的文件，不改内容：

```text
api/
  Controllers/        （模板自带 WeatherForecastController，暂不删，按基线报告 F3 留到 Day 20 前列清单再处理）
  Models/             WorkItem.cs / Comment.cs / WorkItemLog.cs / TrainingUser.cs
  Data/               AppDbContext.cs
  Data/Migrations/    <时间戳>_InitialCreate.cs / .Designer.cs / AppDbContextModelSnapshot.cs
  Services/           （今天建空目录，Day 22 放 Service）
  DTOs/               （今天建空目录，Day 19 放列表 DTO）
```

```text
dotnet build api/WorkTrackerPro.Api.csproj
```

看到什么算对：0 警告 0 错误。移动文件后如果报 `CS0246 找不到类型`，是命名空间没跟上——在 `AppDbContext.cs` 补 `using WorkTrackerPro.Api.Models;`，别改类内容。

**第二步：把 DbContext 装进容器并加健康检查**。编辑 `api/Program.cs`（保留模板已有的 `AddControllers()`、`AddOpenApi()`、`UseHttpsRedirection()`、`MapControllers()`）：

```csharp
using Microsoft.EntityFrameworkCore;
using WorkTrackerPro.Api.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

// 连接串来自 appsettings.Development.json（被 .gitignore 忽略，不进版本库）
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Tracker")));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                       // /openapi/v1.json
}

app.UseHttpsRedirection();
app.MapHealthChecks("/health");             // 放在 MapControllers 之前，避免被控制器路由抢占
app.MapControllers();
app.Run();
```

`appsettings.Development.json` 里补连接串（按 `环境基线报告.md` G 节，Windows 集成认证，不出现密码 / Token）：

```json
{
  "ConnectionStrings": {
    "Tracker": "Server=<本机具名实例>;Database=WorkTrackerPro_Training;Integrated Security=true;TrustServerCertificate=true"
  }
}
```

**第三步：启动并自检**

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k https://localhost:7029/health
curl -k https://localhost:7029/openapi/v1.json
```

看到什么算对（端口依据 `Properties/launchSettings.json`，基线报告 D 节标注过是推断值，若本机分配不同以启动输出的地址为准）：

```text
Healthy
```

`/openapi/v1.json` 返回一段 JSON，含 `openapi`、`info`、`paths` 字段；此时 `paths` 里只有模板自带的 `/WeatherForecast`，**没有任何 `/api/workitems`**——这是今天该有的状态，不是失败。

```text
dotnet test api/WorkTrackerPro.Api.csproj
```

当前**没有测试项目**，`dotnet test` 会提示无测试可运行或无测试项目；按 `AGENTS.md`「不得把未运行的测试写成通过」，今天的验证手段是 `dotnet build` + 上面的三个手工检查，测试项目 Day 27 才建。

## 3. 再看为什么（所以然）

**数据流**：拿 `Program.cs` 看，请求进来先过 `UseHttpsRedirection`，再命中 `MapHealthChecks("/health")` 直接短路返回，压根没进 MVC 管线；只有其他路径才到 `MapControllers()` → Controller →（以后）Service → `AppDbContext` → SQL Server。中间件顺序不是排版问题：`MapHealthChecks` 放在 `MapControllers` 之前，健康检查才不会被控制器路由的匹配逻辑干扰；`UseHttpsRedirection` 在前，重定向才对所有后续端点生效。

`AddDbContext` 把 `AppDbContext` 注册为 **Scoped**（每个请求一个实例，请求结束释放）。这是 EF Core 的默认也是正确选择：DbContext 内部有变更跟踪器，跨请求复用会把上一个请求的实体状态带进下一个请求。对照 Vue 经验：这更像「每个请求开一个新 store 实例」，而不是全局单例 store。

**为什么不写更简单的那种**：新手直觉是「要用 DbContext 就 `new` 一个」：

```csharp
// 新手直觉版本：控制器里直接 new，连接串写死
public class WorkItemsController : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=...;Database=...;").Options;
        using var db = new AppDbContext(options);
        return Ok(db.WorkItems.ToList());
    }
}
```

具体崩在哪：

- 连接串硬编码在代码里，`AGENTS.md` 禁止输出或提交敏感信息，且 Development / 生产配置无法切换；`appsettings.Development.json` 被忽略正是为了这个。
- 每次请求 new 一个 DbContext，绕过了容器生命周期，Day 22 Service 层要用构造函数注入时就接不上，事务边界和 `SaveChanges` 的统一管理也无从谈起。
- `ToList()` 全表加载、无分页、无 `AsNoTracking`，违反 `AGENTS.md`「查询应考虑分页、排序白名单和只读查询」；数据量上来直接把内存打满。
- 反过来也别用 `AddDbContextPool`：池化会复用 DbContext 实例，虽然省一点构造成本，但变更跟踪器状态需要额外清理，在训练阶段引入的复杂度不划算（`AGENTS.md` 第 5 节要求不引入当前任务不需要的复杂度）。

**失败路径**：连接串缺失 → 启动不报错，但第一次用到 DbContext 时抛「ConnectionString 未初始化」；`AddHealthChecks` 没注册 → `/health` 404；启动端口与 `launchSettings` 不一致 → curl 连不上；`MapOpenApi` 只在 Development 生效 → 生产环境访问 `/openapi/v1.json` 得到 404 是预期行为。注意第一条：**健康检查通过不代表数据库连通**，因为 `/health` 今天没加数据库检查项——这正对应 `AGENTS.md`「不得把编译成功等同于功能正确」。

**按 Day 16 决策记录取用的分支写法**（不替你选）：

- 决策 1 软删除：`AppDbContext.OnModelCreating` 里保留 Day 17 分支给的 `HasQueryFilter(x => !x.IsDeleted)`；物理删除则不加，但之后每个查询都要显式处理「已删除行不再存在」的语义。
- 决策 5 UTC：今天不写时间戳赋值代码，但要在 `Program.cs` 旁记一句口径，Day 20 写入时用 `DateTime.UtcNow` 还是团队策略按记录走，避免两处不一致。

## 4. 自己改一遍

不动 `Program.cs` 的骨架，做一件同结构的事：给健康检查加上数据库连通性检查，让 `/health` 从「进程活着」变成「数据库也能连上」。提示：`AddDbContext` 之后可以用 `builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>()`（需要 `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` 包，**先确认离线缓存里有没有 `10.0.15`，没有就先不引包，改用一句只读 SQL 的自定义检查**，不要为这个升级依赖）。

**自我检查信号**：`curl /health` 仍返回 `Healthy`；把连接串里的数据库名临时改成一个不存在的库名后，`/health` 应变成 `Unhealthy`（改完记得改回来）——能解释「为什么启动不报错、健康检查却会失败」，就说明看懂了连接是懒建立的。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`curl -k https://localhost:7029/health` 报连接被拒绝，或证书告警。
根因：端口由 `Properties/launchSettings.json` 分配，基线报告 D 节明确标注「推测，未实跑」；HTTPS 开发证书在本机可能未信任，所以命令里带 `-k`。
修复：以 `dotnet run` 启动输出里的 `Now listening on: ...` 为准替换端口；证书问题用 `dotnet dev-certs https --trust`（本机操作，不涉及依赖升级）。
下次如何识别：连不上先看启动日志里的实际监听地址，别改代码。

**坑 2**
现象：`dotnet build` 报 `CS0246 找不到类型或命名空间` 或 `CS0234`。
根因：把文件移到 `Models/` / `Data/` 后，模板默认根命名空间是 `WorkTrackerPro.Api`，`AppDbContext.cs` 里没引用 `WorkTrackerPro.Api.Models`。
修复：在 `AppDbContext.cs` 顶部补 `using WorkTrackerPro.Api.Models;`，或在模型文件里用 `namespace WorkTrackerPro.Api.Models;`；不要靠「把所有类塞回根目录」绕过。
下次如何识别：移动文件后先看命名空间与 `using`，不是类型定义丢了。

**坑 3**
现象：`appsettings.Development.json` 出现在 `git status` 里，或提交时带上了连接串。
根因：上级 `.gitignore` 的忽略规则对子目录生效范围与预期不同，或文件被强跟踪。
修复：确认 `git check-ignore -v api/appsettings.Development.json` 有输出；已被跟踪的用 `git rm --cached`（只移出索引，不删文件）后再确认；`AGENTS.md` 禁止输出或提交敏感信息。
下次如何识别：任何配置文件写连接信息前先跑一次 `git check-ignore`。

**坑 4**
现象：`dotnet test` 报「未找到测试项目」，却想把它记成「测试通过」。
根因：训练项目到 Day 27 才建测试项目（基线报告 F4 也把测试项目列为待办）。
修复：今天的验证记录写 `dotnet build` 0 错误 + 三个手工检查，测试一项标「尚未建立」；`AGENTS.md` 第 6 节禁止把未运行的测试写成通过。
下次如何识别：验证手段要跟当前项目真实具备的能力对齐，不写超前结论。

## 6. 这一遍留下了什么

现在能独立做的事：按分层落位组织一个 Web API 项目；把 DbContext 装进容器并配好连接串来源；启动服务并用健康检查与 OpenAPI 文档自检；判断「进程活着」和「数据库可用」是不是一回事。

现在能解释的事：`Scoped` 生命周期为什么是 DbContext 的默认选择；为什么不在 Controller 里 `new` DbContext；中间件顺序为什么会影响端点；为什么健康检查通过不等于功能正确；为什么连接串要放在被忽略的 Development 配置里。

**还不理解的点**（自己填）：
-
-
