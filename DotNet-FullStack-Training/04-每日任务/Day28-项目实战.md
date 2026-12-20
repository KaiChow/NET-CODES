# Day 28：API 集成测试与问题修复

## 1. 今天让项目多出什么

今天用 `WebApplicationFactory` 起一个**真实的测试主机**，跑完整的 `Program.cs` 管线（中间件、DI、统一错误响应、路由、DbContext 注册），把 Day 27 没覆盖的「数据不存在 / 重复请求 / 端点契约」补齐，并修掉测试暴露的问题。

**看到什么算对**：`dotnet test tests/WorkTrackerPro.IntegrationTests.csproj` 失败 0；测试里能断言 `GET /api/workitems/99999` 返回 404 且 body 含 `title`；`POST` 空标题返回 400 且含 `errors`；列表与统计返回 200 且字段形状正确；`dotnet build` 0 错误；Day 27 的 15 个单元测试仍全通过。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 全链路，但入口换成测试主机发的 `HttpClient` 请求——真实管线、真实配置、真实数据库，只是没有浏览器。

**依赖前一天的哪个可运行结果**：Day 27 的 `tests/WorkTrackerPro.Tests.csproj` 15 个用例通过、Day 26 的统计端点、Day 23 的统一错误形状、Day 16 重建的 `api/` 项目与已应用的 Migration。

**全局地图（沿用 Day 16，只标今天变化）**：链路不变；数据模型不变；API 契约表不变；今天新增第二个测试项目 `tests/WorkTrackerPro.IntegrationTests` 作为端到端验证支路。

## 2. 先跑起来（知其然）

**第一步：确认离线缓存里的集成测试包**

```text
ls ~/.nuget/packages/microsoft.aspnetcore.mvc.testing
```

看到什么算对：只有 `10.0.0`。它与训练基线的 `10.0.15` 不同，但本机缓存只有这一个版本、且 `AGENTS.md` 禁止擅自升级依赖，所以按「离线可用版本」使用，并在当日学习记录里写明这个版本差异——**不要去联网拉 10.0.15**。

**第二步：给 `api/Program.cs` 末尾加一行**（`WebApplicationFactory<Program>` 需要能引用到入口点类）：

```csharp
public partial class Program { }
```

顶级语句生成的 `Program` 类是 internal 的，加一个 public partial 声明让测试项目能引用；这一个 smoke 组合已在本机实跑通过（2 个用例、失败 0）。

**第三步：建集成测试项目**

```text
dotnet new xunit -n WorkTrackerPro.IntegrationTests -o tests/WorkTrackerPro.IntegrationTests -f net10.0 --no-restore
```

编辑 `tests/WorkTrackerPro.IntegrationTests/WorkTrackerPro.IntegrationTests.csproj`，加包与项目引用（相对路径以该 csproj 所在目录为基准是 `../../api/...`）：

```text
  <ItemGroup>
    <PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" Version="10.0.0" />
    <ProjectReference Include="../../api/WorkTrackerPro.Api.csproj" />
  </ItemGroup>
```

删掉模板自带的 `UnitTest1.cs`。

**第四步：写集成测试**（`tests/WorkTrackerPro.IntegrationTests/ApiContractTests.cs`；下面 smoke 版已实跑验证，完整用例按第 4 段自己补齐）：

```csharp
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

public class ApiContractTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public ApiContractTests(WebApplicationFactory<Program> factory) => _factory = factory;

    private HttpClient Client() => _factory.CreateClient();

    [Fact]
    public async Task 列表端点_返回200与分页形状()
    {
        var client = Client();
        var resp = await client.GetAsync("/api/workitems?page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var json = await resp.Content.ReadFromJsonAsync<System.Text.Json.JsonDocument>();
        Assert.True(json!.RootElement.TryGetProperty("items", out _));
        Assert.True(json.RootElement.TryGetProperty("total", out _));
        Assert.True(json.RootElement.TryGetProperty("page", out _));
        Assert.True(json.RootElement.TryGetProperty("pageSize", out _));
    }

    [Fact]
    public async Task 不存在的任务_返回404且是统一错误形状()
    {
        var client = Client();
        var resp = await client.GetAsync("/api/workitems/99999");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        var text = await resp.Content.ReadAsStringAsync();
        Assert.Contains("title", text);
        Assert.Contains("status", text);
    }

    [Fact]
    public async Task 非法输入_返回400且带errors()
    {
        var client = Client();
        var resp = await client.PostAsJsonAsync("/api/workitems",
            new { title = "", status = 1, priority = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var text = await resp.Content.ReadAsStringAsync();
        Assert.Contains("errors", text);
    }

    [Fact]
    public async Task 统计端点_返回200且分组数之和等于总数()
    {
        var client = Client();
        var resp = await client.GetAsync("/api/workitems/statistics");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var json = await resp.Content.ReadFromJsonAsync<System.Text.Json.JsonDocument>();
        var root = json!.RootElement;
        var total = root.GetProperty("total").GetInt32();
        var sum = root.GetProperty("byStatus").EnumerateArray()
            .Sum(x => x.GetProperty("count").GetInt32());
        Assert.Equal(total, sum);
    }
}
```

**第五步：运行两套测试**

```text
dotnet restore tests/WorkTrackerPro.IntegrationTests/WorkTrackerPro.IntegrationTests.csproj
dotnet test tests/WorkTrackerPro.IntegrationTests/WorkTrackerPro.IntegrationTests.csproj
dotnet test tests/WorkTrackerPro.Tests.csproj
```

看到什么算对：集成测试「失败: 0，通过: 4」（上面 4 个用例；smoke 版 2 个已实跑通过），单元测试仍是「失败: 0，通过: 15」。若集成测试报连接串/数据库错误，按第 5 段处理，不要跳过测试。

## 3. 再看为什么（所以然）

**数据流**：拿 `不存在的任务_返回404且是统一错误形状` 看，`CreateClient()` 启动的内存测试主机加载**真实的 `Program.cs`**：`UseExceptionHandler` → `UseHttpsRedirection` → `MapHealthChecks` → `MapControllers` → `WorkItemsController` → `IWorkItemService` → `AppDbContext` → SQL Server → `MapError` 生成 `ProblemDetails` → 序列化回响应。所以这一条断言同时验证了中间件顺序、DI 注册、路由约束、Service 分层、404 分支与统一错误契约；Day 27 的单元测试只验证规则本身，两者互补。

`IClassFixture<WebApplicationFactory<Program>>` 让同一测试类共用一个主机实例，避免每个用例都启动一次（启动测试主机是有成本的）；`CreateClient()` 每次给一个独立 `HttpClient`。测试项目的 `appsettings` 默认继承 `api` 项目的配置，连接串仍来自被忽略的 `appsettings.Development.json`，所以连的是训练库 `WorkTrackerPro_Training`——**按 `AGENTS.md`「不得为了通过测试修改真实业务数据」，今天的用例只读 + 只发非法请求，不创建、不删除、不清理业务数据**。

`AGENTS.md` 第 6 节要求的四类场景，两天合起来是：Day 27 覆盖正常 / 非法输入 / 边界；今天覆盖数据不存在（404）、非法输入（400 + errors）、正常路径（列表、统计）、边界（分页参数与分组之和）。「重复请求」放在第 4 段自己补，且要用创建后删除的方式明确清理，不许留脏数据。

**为什么不写更简单的那种**：新手直觉是「用 curl 手工点一遍就算集成测试」或「测试里直接 new Controller」：

```csharp
// 新手直觉版本：绕过管线直接调 Controller
var controller = new WorkItemsController(null!, null!);
var result = await controller.GetById(99999);
```

具体崩在哪：

- `new Controller` 绕过了 `[ApiController]` 的模型绑定、Day 23 的 `InvalidModelStateResponseFactory`、中间件顺序与 DI 生命周期，测出来的 404 不能证明真实请求也是 404；`AGENTS.md` 要求「API 核心路径有集成测试」（阶段 3 验收）。
- 手工 curl 没有断言、不会在 CI 里自动跑、改了代码不会回归；`README.md` 第 7 节要求「至少一个相关测试通过，或有明确的人工验证记录」，自动化是更可靠的那条。
- 测试里对训练库做写操作却不清理，会让 Day 26 统计、Day 29 联调的数据基线漂移，且违反 `AGENTS.md` 第 6 节「不得为了通过测试修改真实业务数据」。

`Microsoft.AspNetCore.Mvc.Testing` 用 `10.0.0` 而基线是 `10.0.15`，是离线约束下的显式取舍：包版本不影响它启动 `net10.0` 主机（已实跑验证），且 `AGENTS.md` 禁止擅自升级依赖，所以记录差异、保留可用版本，而不是去联网拉包或改框架。

**失败路径与修复**：测试暴露问题时按 `AGENTS.md` 第 6 节「新增业务规则必须新增或更新测试」处理——先复现、定位到具体端点或分支、修生产代码或补测试、重跑两套测试；**不得删除或跳过失败测试来伪造通过**。若某条断言因为演示数据变化而失败（比如 `total` 变了），改的是断言依据（如改成「分组之和等于 total」这类不依赖具体条数的关系），而不是硬编码新数字。

**按 Day 16 决策记录取用的分支写法**：

- 决策 2 **不允许完成后重开**：补一条集成测试——把一个任务改到 `Done` 后，再 PUT 成 `Open` 应返回 400 且 `title` 为「业务规则校验失败」；允许重开则不需要。
- 决策 1 **软删除**：补一条「DELETE 后列表与统计都不含该行」的测试，并注意 `HasQueryFilter` 让 `AnyAsync` 预检也返回 404；物理删除则级联会带走评论与日志，断言要相应调整。
- 决策 5 非 UTC：若加时间戳断言，期望值按记录里的口径构造，别在测试里写死 UTC 又在生产用本地时间。

## 4. 自己改一遍

不动测试主机骨架，做同结构的一件事：补一条「重复请求 / 写后清理」的集成测试——`POST` 创建一条任务、断言 201 与 `Location`、用返回的 id `GET` 详情、最后 `DELETE` 清理并断言 204，**用 `try/finally` 保证断言失败时也执行清理**。提示：`PostAsJsonAsync` 的响应可以 `ReadFromJsonAsync<JsonDocument>()` 取 `id`；`finally` 里 `DeleteAsync($"/api/workitems/{id}")`。

**自我检查信号**：测试跑完训练库里不留新增行（用只读 SQL `SELECT COUNT(*) FROM [WorkItem]` 前后对比）；把 `Assert` 故意改错一次，确认 `finally` 仍然清理；两套测试都失败 0。能说出「为什么写操作测试必须自带清理」，就说明看懂了 `AGENTS.md` 的数据纪律。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`WebApplicationFactory<Program>` 报「Program 不可访问」或 `CS0122`。
根因：`api/Program.cs` 是顶级语句，生成的 `Program` 类默认 internal；测试项目在另一个程序集里。
修复：在 `Program.cs` 末尾加 `public partial class Program { }`；不要为了这个把 `Program.cs` 改成传统 `Startup` 类。
下次如何识别：测试主机找不到入口点，先查 `Program` 的可见性。

**坑 2**
现象：`dotnet test` 报 `NU1101 找不到包 Microsoft.AspNetCore.Mvc.Testing 10.0.15` 或 `NU1301`。
根因：离线缓存只有 `10.0.0`，模板或手写引用写了 `10.0.15`；或自动 restore 走了代理 502。
修复：把版本对齐到缓存里实际有的 `10.0.0`，用 `--no-restore` + 单独 `dotnet restore`；记录版本差异，不联网升级。
下次如何识别：离线包问题先 `ls ~/.nuget/packages/<包名>`，别改框架版本。

**坑 3**
现象：测试报 `SqlException` / 连接串为空 / 连到了非预期实例。
根因：测试主机继承 `api` 项目配置，但 `appsettings.Development.json` 被 `.gitignore` 忽略，在测试运行环境里可能没被复制；或测试主机的环境不是 Development。
修复：按 `06-Codex规范/04-数据库变更安全提示词.md` 确认目标库与连接配置（脱敏），用只读 `SELECT DB_NAME()` 核对；不要为了通过测试改业务数据或写死连接串到代码里。
下次如何识别：集成测试的连接类错误先查配置来源与环境变量，不是先改 Controller。

**坑 4**
现象：某条测试失败后，直接加 `[Fact(Skip = "...")]` 让 `dotnet test` 变绿。
根因：把「通过」当成目标而不是「验证」。
修复：按 `AGENTS.md` 第 6 节禁止跳过失败测试；定位触发条件、修复生产代码或修正断言依据后重跑；无法运行的检查要明确标注「未验证」及剩余风险。
下次如何识别：看到 Skip 数量 > 0 就要问「为什么」。

## 6. 这一遍留下了什么

现在能独立做的事：用 `WebApplicationFactory` 启动真实管线做集成测试；断言状态码、响应形状与统计口径关系；在离线约束下选择可用包版本并记录差异；让写操作测试自带清理、不污染训练库；把测试暴露的问题定位并修复后重跑两套测试。

现在能解释的事：集成测试与单元测试各自验证什么；为什么 `public partial class Program` 是必要的一行；`IClassFixture` 为什么共用主机；四类测试场景两天怎么合起来覆盖；为什么不能用 `new Controller` 或手工 curl 代替；为什么跳过失败测试是禁止的。

**还不理解的点**（自己填）：
-
-
