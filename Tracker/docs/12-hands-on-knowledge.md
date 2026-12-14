# 12 · 实战知识点手册：能上手、能排障的最小知识集

> [05](05-backend-knowledge-map.md) 是**地图**（有哪些名词、解决什么真实问题），[07](07-fundamentals.md) 是**踏板**（是什么、为什么存在），[11](11-on-the-job-playbook.md) 是**值班 SOP**（出事按什么顺序做）。
> 本篇补的是缺的那一层：**具体怎么写、怎么看出来、怎么验证**。每条知识点按「原理 → 最小可用代码/SQL → 真实坑 → 本项目落点」组织，代码全部能对上项目里的真实文件。
> [09](09-enterprise-workflow.md)、[10](10-frontend-to-fullstack.md)、[11](11-on-the-job-playbook.md) 三篇共用这本手册：12 周计划里每周的"知识点"回查这里，排障时判断"该看哪个技术点"也回查这里。
> 本篇覆盖「**单服务内**写代码与排障」。以真实工作为准的审计见 [13](13-backend-coverage-audit.md)：企业里必备但超出单服务范围的技术点（认证授权、可观测、安全、韧性算法、分布式基础等）此前只提了名字，机制已在 [14](14-enterprise-tech-deep-dive.md) §A~§J 补齐。

---

## 0. 怎么用

| 你的状态 | 翻到 |
|---|---|
| 要写第一个接口，不知道从哪几个文件下手 | 第 7 节配方 |
| 代码能跑但说不出 `SaveChangesAsync` 干嘛 | 3.2、3.3、3.4 |
| 列表变慢，不知道看什么 | 4.4、4.5、6.3 |
| 接口报错但不知道该返回什么码 | 5.2、5.4 |
| 面试被问"为什么"，答不到机制层 | 每节的「原理」段 |
| 想自检是否真能上手 | 第 8 节三档清单 |

一条贯穿全篇的判据：**能不能说出"这行代码最终变成什么 SQL / 什么 HTTP 响应 / 什么日志"**。说不出来，就还是停留在"会用框架"而不是"能实战"。

---

## 1. C# 与 .NET：写业务代码真正会用到的语法

### 1.1 可空引用类型与 `required`

```csharp
public sealed record WorkItemResponse(int Id, string Title, string? Description, string? Version);
//                                              ↑ 非可空：编译期保证不为 null   ↑ 可空：对应数据库 NULL

public sealed class WorkItem
{
    public int Id { get; set; }
    public required string Title { get; set; }   // 编译期强制调用方赋值
    public string? Description { get; set; }
    public byte[]? RowVersion { get; set; }
}
```

**原理**：`Nullable` 开启后 `string` 和 `string?` 是两种类型，编译器做静态流分析；`required` 由编译器强制 `new` 时必须初始化。`[Required]` 是**运行时** DataAnnotations 校验，由 `[ApiController]` 在模型绑定后触发 400。两者不是一回事：`required` 管"代码里别漏"，`[Required]` 管"HTTP 传进来的 JSON 别漏"。

**坑**：`string` 非可空只挡 `null`，**不挡 `""` 和纯空格**——所以项目里还要 `string.IsNullOrWhiteSpace` 复查。`null!`（null 包容运算符）会关掉编译期检查，别拿来"消警告"。

**落点**：`Model/WorkItem.cs`、`Dtos/WorkItemDtos.cs`；三层校验见 [02](02-concepts.md)。

### 1.2 `record` vs `class`

```csharp
public sealed record ProductResponse(int Id, string Name, string Sku, decimal ReferencePrice);
var a = new ProductResponse(1, "茶", "SKU-1", 9.90m);
var b = a with { Name = "新茶" };   // 非破坏性拷贝，a 不变
```

**原理**：`record` 默认**按值相等**（逐字段比较）、不可变（`init`/位置参数）；`class` 默认**按引用相等**、可变。EF Core 的变更跟踪依赖"同一个对象引用 + 属性可变 + 原始值快照"，所以**实体必须是 class**；DTO 只是数据载体，用 `record` 能避免意外修改、方便比较与测试。

**坑**：把实体改成 `record` 会破坏变更跟踪；DTO 用 `class` 则容易在返回前被某处顺手改掉。

**落点**：`Dtos/*.cs` 全是 `sealed record`；`Model/*.cs` 是 `class`。

### 1.3 主构造函数注入

```csharp
public sealed class ProductService(AppDbContext db)   // 主构造函数参数 = 私有字段
{
    public Task<PagedResult<ProductResponse>> ListAsync(...) => ... db.Products ...;
}
```

**原理**：C# 12 主构造函数把参数捕获为类的私有字段，等价于传统构造函数 `public ProductService(AppDbContext db) { this.db = db; }`。框架 DI 在构造控制器时递归解析 `AppDbContext` 并注入。

**坑**：捕获参数若被闭包/异步长期持有，要留意 Scoped 生命周期（见 2.5）。`DatabaseController.cs` 保留传统构造注入，两种写法等价，可对照阅读。

**落点**：`Services/*.cs`（主构造）、`Controllers/DatabaseController.cs`（传统）。

### 1.4 特性、路由与模型绑定

```csharp
[ApiController]                       // 开启自动 400、绑定源推断、ProblemDetails
[Route("api/[controller]")]           // [controller] = 类名去掉 Controller
public sealed class WorkItemsController(...) : ControllerBase
{
    [HttpGet("{id:int}")]             // 路由约束：abc 直接不匹配 → 404
    public async Task<ActionResult<WorkItemResponse>> Get(int id, CancellationToken ct) { ... }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateWorkItemRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken ct) { ... }

    [HttpGet]
    public async Task<ActionResult<PagedResult<WorkItemResponse>>> List(
        [FromQuery] PaginationQuery paging, string? keyword, CancellationToken ct) { ... }
}
```

**原理**：特性是元数据，框架启动时用**反射**读取并构建路由表与模型绑定规则。`[ApiController]` 推断绑定源（复杂类型默认从 body、`[FromQuery]`/`[FromHeader]` 显式指定），并在 `ModelState` 无效时**自动短路返回 400**，方法体根本不执行——这就是三层校验的第二层。

**坑**：`[FromHeader]`/`[FromQuery]` 同时也是 `IModelNameProvider`，决定 **OpenAPI 里参数叫什么名字**。项目里曾出现文档写 `Page`/`PageSize` 而 URL 用 `page`/`pageSize`、以及 `If-Match` 在文档里完全看不到的问题，都是靠显式绑定名修掉的。绑定不区分大小写能跑 ≠ 契约正确（前端按文档生成 SDK 就会不一致）。

**落点**：`Controllers/`、`Dtos/PagedResult.cs` 的 `[property: FromQuery(Name = ...)]`。

### 1.5 异步与取消令牌

```csharp
public async Task<PagedResult<ProductResponse>> ListAsync(PaginationQuery p, CancellationToken ct)
{
    var total = await query.CountAsync(ct);              // 第 1 条 SQL
    var items = await query.Skip(skip).Take(p.PageSize)
                           .Select(...).ToListAsync(ct); // 第 2 条 SQL
    return new PagedResult<ProductResponse>(items, p.Page, p.PageSize, total);
}
```

**原理**：`await` 在 I/O 等待时**释放线程回线程池**，不占线程阻塞；`CancellationToken` 由框架绑定 `HttpContext.RequestAborted`，客户端断开/超时会一路传到 ADO.NET 取消 SQL，省下数据库资源。

**坑**：`.Result` / `.Wait()` 会阻塞线程，在 ASP.NET Core 上造成线程池饥饿（高并发下表现为整体变慢而非报错）；`async void` 无法捕获异常；吞掉 `ct` 等于放弃超时与断连感知。`ConfigureAwait(false)` 在 ASP.NET Core 里通常不需要（没有同步上下文），库代码才考虑。

**落点**：全链路 `CancellationToken`，见 `Services/`、`Controllers/`。

### 1.6 延迟执行与 LINQ → SQL 对照

```csharp
IQueryable<Product> query = db.Products.AsNoTracking();  // 只是表达式树，没查库
if (!string.IsNullOrWhiteSpace(keyword))
    query = query.Where(p => p.Name.Contains(keyword.Trim()));
var list = await query.OrderBy(p => p.Id)
                      .Select(p => new ProductResponse(p.Id, p.Name, p.Sku, p.ReferencePrice))
                      .ToListAsync(ct);                 // 到这里才翻译成一条 SQL 并执行
```

| C# | SQL | 说明 |
|---|---|---|
| `Where(x => x.Name.Contains(t))` | `WHERE [Name] LIKE @t` / `CHARINDEX` | 在**数据库侧**过滤 |
| `OrderBy(x => x.Id)` | `ORDER BY [Id]` | 分页前必须稳定排序 |
| `Select(x => new Dto(...))` | `SELECT [Id],[Name],...` | 投影，只取需要的列 |
| `Skip(n).Take(m)` | `OFFSET n ROWS FETCH NEXT m ROWS ONLY` | 内存分页与数据库分页的分界 |
| `CountAsync(ct)` | `SELECT COUNT(*)` | 与数据查询是**两条 SQL** |
| `FirstOrDefaultAsync(ct)` | `SELECT TOP(1)` | 找不到返回 `null`，不是抛异常 |
| `AnyAsync(ct)` | `SELECT CASE WHEN EXISTS(...)` | 判断存在比 `Count() > 0` 便宜 |

**原理**：`IQueryable` 存的是**表达式树**，`Where` 等只往树上加节点；provider 在枚举时把整棵树翻译成 SQL。`IEnumerable` 存的是委托，一旦 `ToList()`/`AsEnumerable()` 落地，后续 `Where` 就是**内存过滤**。

**坑**：`ToListAsync()` 写在 `Skip` 之前 → 全表拉进内存再分页；`Select` 里调用自定义 C# 方法 → 无法翻译，EF 抛"could not be translated"（或客户端求值悄悄变慢）；`Count` + 数据两条 SQL 之间不套事务，列表展示可接受轻微不一致（见 `Services/*Service.cs` 注释）。

**落点**：`Dtos/PagedResult.cs`、`Services/ProductService.cs`、`Services/WorkItemService.cs`。

### 1.7 异常过滤器、模式匹配与字符串比较

```csharp
catch (DbUpdateException ex) when (SqlServerErrors.IsUniqueViolation(ex))
{
    return ProductCreateResult.SkuConflict;   // 只捕获"唯一约束冲突"，其它 DbUpdateException 继续往上抛
}

// 属性模式匹配：读异常对象里的错误号
private static bool IsUniqueViolation(DbUpdateException ex) =>
    ex.InnerException is SqlException { Number: 2601 or 2627 };

var sku = request.Sku.Trim().ToUpperInvariant();  // 不用 ToUpper()：避免当前区域文化影响（土耳其 i 问题）
```

**原理**：`when` 过滤器在**栈展开之前**判断，不满足时不进入 catch，异常堆栈保持完整；在 catch 里 `throw` 会丢原始堆栈。`ToUpperInvariant` 与区域无关，保证 SKU 归一化在任何服务器上结果一致。

**坑**：`ToUpper()` 依赖 `CurrentCulture`；用异常做正常业务分支（`try/catch` 控制流程）绕开编译期检查且日志噪声大——项目里可预期的分支用 `BusinessResults.cs` 的 enum + record 表达。

**落点**：`Data/SqlServerErrors.cs`、`Services/BusinessResults.cs`、`Services/ProductService.cs`。

### 1.8 精度、时间与集合

```csharp
public decimal ReferencePrice { get; set; }        // 金额：不能用 double
entity.Property(x => x.ReferencePrice).HasPrecision(18, 2);
// 入口再查一次：最多两位小数
if (decimal.Round(request.ReferencePrice, 2) != request.ReferencePrice) return InvalidPrice;
```

**原理**：`double` 是二进制浮点，`0.1 + 0.2 != 0.3`；`decimal` 是十进制，SQL Server 侧对应 `decimal(18,2)`。时间统一用 UTC 存储（`DateTimeOffset`），展示层再转本地时区，避免"差 8 小时"和夏令时。

**坑**：只在应用层限制两位小数、数据库列却是 `float`/无精度，别人绕过 API 直接写库仍会污染数据 → **应用层校验 + 列精度双保险**，与 SKU 唯一约束同思路。

**落点**：`Model/Product.cs`、`Data/AppDbContext.cs`、`Dtos/ProductDtos.cs`。

---

## 2. 宿主与管道：能自己改 `Program.cs`

### 2.1 两阶段最小骨架

```csharp
var builder = WebApplication.CreateBuilder(args);           // 阶段一：注册（DI 容器 / 配置 / 日志）
var cs = builder.Configuration.GetConnectionString("Tracker")
         ?? throw new InvalidOperationException("缺少连接字符串 Tracker");  // fail-fast
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(cs));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
builder.Services.AddCors(...);
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();                                  // 阶段二：组装管道
app.UseExceptionHandler();        // 必须在最前，才能包住后面所有中间件
app.UseHttpsRedirection();
app.UseCors("frontend");
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health");
app.Run();
```

**原理**：顶层语句编译成 `Program.Main`；`builder` 阶段往 `IServiceCollection` 登记"怎么做"，`Build()` 冻结容器，`app` 阶段按**注册顺序**串成请求管道。中间件顺序即执行顺序——`UseExceptionHandler` 放后面就抓不到前面抛的异常，`UseCors` 放错位置预检就失败。

**坑**：`UseAuthorization()` 没有配套 `AddAuthentication`/策略注册时是**空跑**，不等于已鉴权；`MapControllers()` 之后注册中间件对该请求无效（已短路）。

**落点**：`Program.cs`（含逐行中文原理注释）。

### 2.2 注册方法速查

| 方法 | 作用 | 生命周期 / 产物 |
|---|---|---|
| `AddDbContext<T>` | 登记上下文 + 选项 | **Scoped**（每请求一个） |
| `AddScoped<T>` | 业务服务 | Scoped |
| `AddProblemDetails` | 提供 `IProblemDetailsService` | Singleton |
| `AddExceptionHandler<T>` | 注册 `IExceptionHandler` | 配合 `UseExceptionHandler()` |
| `AddHealthChecks().AddCheck<T>()` | 健康探测器 | 配合 `MapHealthChecks` |
| `AddCors("name")` | 命名策略 | 配合 `UseCors("name")` |
| `AddOpenApi` | 生成 `/openapi/v1.json` | 配合 `MapOpenApi()` |
| `AddControllers` | MVC 控制器与模型绑定 | 配合 `MapControllers()` |

### 2.3 DI 三种生命周期与囚徒依赖

```csharp
builder.Services.AddSingleton<IMyCache, MyCache>();   // 整个进程一个
builder.Services.AddScoped<ProductService>();         // 每个 HTTP 请求一个
builder.Services.AddTransient<SomeFormatter>();       // 每次解析都新建
```

**原理**：`AddDbContext` 是 Scoped，因为一个请求内的多次数据库操作要共享同一个变更跟踪器与事务。**囚徒依赖（Captive Dependency）**：Singleton 反过来引用 Scoped 服务，会把请求级 DbContext 提升成进程级单例，导致**跨请求数据串味**、"第二个操作已启动"并发异常。

**坑**：后台任务（`IHostedService`/定时器）里直接注入 Scoped 服务会踩上面这条；正确做法是注入 `IServiceScopeFactory`，在任务内部 `CreateScope()` 再解析。

**落点**：`Program.cs`、[05](05-backend-knowledge-map.md) 病例 8。

### 2.4 配置与密钥

```csharp
// 优先级：命令行 > 环境变量（ConnectionStrings__Tracker）> appsettings.{Env}.json > appsettings.json
var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
              ?? ["http://localhost:5173", "http://localhost:3000"];  // 代码缺省回退
```

**原理**：配置源叠加，后者覆盖前者；`__` 是环境变量里表示嵌套节的约定（`ConnectionStrings:Tracker` → `ConnectionStrings__Tracker`）。**同一份产物走所有环境，只换配置**。

**坑**：连接串、密钥绝不进仓库（本项目只在被 `.gitignore` 忽略的 `appsettings.Development.json`）；缺连接串要 fail-fast 而不是悄悄连默认库；新配置项要有缺省回退，否则"不改配置就跑不起来"。

**落点**：`Program.cs`、`appsettings.Development.json`（本机，不进版本库）、`.github/workflows/ci.yml` 的 secret 示例。

---

## 3. EF Core：最容易写错的一层

> **配套查册**：本节按「原理 → 代码」组织；写代码时想按「我要做什么」反查 API（`Include` / `ExecuteUpdateAsync` / 原始 SQL / 全局过滤 / 迁移交付 / EF 10 新特性），看 [18 · EF Core 常用 API 查册](18-efcore-api-cookbook.md)。18 不重复这里的原理，只补索引方向，以及项目里没落地、但企业里天天用的那批 API。

### 3.1 DbContext = 工作单元 + 实体映射

```csharp
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();   // 读属性不加载表，只是 IQueryable 根
    public DbSet<Product> Products => Set<Product>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) { /* Fluent 规则 */ }
}
```

**原理**：`OnModelCreating` 只在**模型首次构建**时执行一次，结果被缓存；`DbSet` 是查询入口不是数据集合。约定优先 + DataAnnotations + Fluent API 三层配置源，Fluent 优先级最高。

**坑**：改了 `OnModelCreating` 不生成迁移 → 代码模型与真实库**漂移**（[05](05-backend-knowledge-map.md) 病例 4）。

### 3.2 变更跟踪状态机（写操作的核心）

```text
Detached ──Add()──> Added ──SaveChangesAsync()──> Unchanged
Unchanged ──改属性──> Modified ──SaveChangesAsync()──> Unchanged
Unchanged ──Remove()──> Deleted ──SaveChangesAsync()──> Detached
```

**原理**：跟踪查询会拍下**原始值快照**；`SaveChangesAsync` 对比快照与当前值，只为变化的列生成 `UPDATE`，并在一个事务里执行、回填自增 Id。`Add`/`Remove`/改属性只改内存状态，**`SaveChangesAsync` 才是提交点**——所以 `CreatedAtAction` 必须写在它之后（那时才有 Id）。

**坑**：`async` 方法里 `SaveChangesAsync` 漏 `await`，连接串正确也不会写库；一个请求里在两个 DbContext 实例上操作，事务与跟踪都断。

### 3.3 读查询标准模板

```csharp
var query = db.Products.AsNoTracking();          // 只读：跳过快照，省内存与对比开销
if (!string.IsNullOrWhiteSpace(keyword))
    query = query.Where(p => p.Name.Contains(keyword.Trim()));
var total = await query.CountAsync(ct);
var items = await query.OrderBy(p => p.Id)       // 稳定排序必须在 Skip 前
                       .Skip(skip).Take(pageSize)
                       .Select(p => new ProductResponse(...))  // 投影放最后
                       .ToListAsync(ct);
```

**原理**：只读不需要变更跟踪；投影让 SQL 只 `SELECT` 需要的列；`OrderBy` 保证翻页不重复/漏行；`Skip/Take` 翻译成 `OFFSET/FETCH`。

**坑**：`ToListAsync` 后再 `Skip` = 内存分页；`pageSize` 无上限 = 一次拉全表；`skip` 用 `int` 计算在大页码溢出（项目里用 `long`）。

### 3.4 写操作标准模板（含并发）

```csharp
var item = await db.WorkItems.FindAsync([id], ct);        // 跟踪查询（不加 AsNoTracking！）
if (item is null) return WorkItemWriteStatus.NotFound;
db.Entry(item).Property(x => x.RowVersion).OriginalValue = expectedVersion; // 客户端版本覆盖原始值
item.Title = request.Title;
try { await db.SaveChangesAsync(ct); }
catch (DbUpdateConcurrencyException) { return WorkItemWriteStatus.ConcurrencyConflict; }
```

**原理**：`FindAsync` 会先查跟踪缓存再查库，返回**被跟踪**的实体，快照差异检测才能生成只更新变化列的 SQL。**最关键的知识点**：跟踪查询拍下的 `OriginalValue` 是"刚从库里读到的当前值"，直接 `SaveChangesAsync` 生成的 `WHERE RowVersion = 刚读到的值` 必然命中，并发保护形同虚设；必须用 `If-Match` 的客户端版本覆盖 `OriginalValue`，`WHERE` 才表达"仅当这行还停在我看到的版本时才能写"。影响 0 行 → `DbUpdateConcurrencyException` → 412。

**坑**：更新查询加 `AsNoTracking` 就没有快照；不覆盖 `OriginalValue` 等于没锁；并发删除同样要带条件，避免用户基于陈旧信息删除。

**落点**：`Services/WorkItemService.cs`、[08](08-optimistic-concurrency.md)。

### 3.5 Fluent API 速查

| 方法 | 生成的数据库语义 | 项目落点 |
|---|---|---|
| `HasKey(x => x.Id)` | 主键（约定也会推断 `Id`） | 两个实体 |
| `ToTable("WorkItem", "dbo")` | 显式表名/架构，因为实体类名与表名不一致 | `WorkItem` |
| `HasIndex(x => x.Sku).IsUnique()` | 唯一索引（数据库层防重） | `Product` |
| `Property(x => x.Sku).HasMaxLength(32).IsRequired()` | `nvarchar(32) NOT NULL` | `Product` |
| `HasPrecision(18, 2)` | `decimal(18,2)` | `ReferencePrice` |
| `IsRowVersion()` | `rowversion` + 并发令牌 + 自动生成 | `WorkItem.RowVersion` |
| `ValueGeneratedOnAddOrUpdate()` | 由数据库生成，EF 不写该列 | 快照里的 RowVersion |
| `Property(x => x.Description)` | 不调 `IsRequired()` → 允许 NULL | `WorkItem` |

**原理**：Fluent 配置进入**模型元数据**，EF 用它同时做（1）生成 DDL 迁移、（2）翻译查询、（3）决定 `INSERT/UPDATE` 包含哪些列与 `WHERE` 条件。所以同一行配置会同时影响建表与运行时 SQL。

### 3.6 迁移三件套与命令

```bash
dotnet ef migrations add WorkItemRowVersion --project Tracker.csproj   # 生成迁移 + Designer + 更新 Snapshot
dotnet ef migrations script <上一个> <目标> --project Tracker.csproj     # 只读预览 SQL，不执行
dotnet ef database update --project Tracker.csproj                      # 应用，写 __EFMigrationsHistory
dotnet ef migrations list --project Tracker.csproj --no-build           # 看已应用版本
```

**原理**：每个迁移有 `Up()`/`Down()`；`TrackerDbContextModelSnapshot.cs` 保存**当前完整模型**，EF 把「快照 ↔ 当前模型」的差异生成下一次迁移；数据库用 `__EFMigrationsHistory` 记录已执行版本。

**坑**：`--no-build` 配旧编译产物会报 `migration not found`；运行中服务锁 `Tracker.exe` 导致 `MSB3021/MSB3027`，**先停服务再编译**；`Migrations/` 是自动生成文件（带 `<auto-generated />`），手写注释会被下次生成覆盖。

### 3.7 常见 EF 异常与含义

| 异常 / 错误号 | 意味着 | 处置 |
|---|---|---|
| `DbUpdateException` + 2601 / 2627 | 唯一索引/主键冲突 | 转 409（SKU 重复） |
| `DbUpdateException` + 547 | 外键约束 | 检查关联数据 / 删除顺序 |
| `DbUpdateConcurrencyException` | `UPDATE`/`DELETE` 影响 0 行 | 转 404（被删）或 412（版本过期） |
| `InvalidOperationException: 第二个操作已启动` | 同一 DbContext 被并发使用 | 检查生命周期/后台任务共享 |
| "could not be translated" | LINQ 里有无法翻译的 C# 方法 | 改投影或先落地再内存处理 |
| 模型漂移类异常 | 实体/快照与真实库不一致 | 补迁移并应用 |

**落点**：`Data/SqlServerErrors.cs`、`Services/BusinessResults.cs`、`Middleware/GlobalExceptionHandler.cs`。

### 3.8 事务

```csharp
// 单个 SaveChangesAsync 本身就是一个事务（工作单元），跨多个提交才需要显式事务
using var tx = await db.Database.BeginTransactionAsync(ct);
try { /* 多次 SaveChangesAsync */ await tx.CommitAsync(ct); }
catch { await tx.RollbackAsync(ct); throw; }
```

**原理**：ACID 由数据库保证；事务边界决定"要么全成要么全回滚"。跨表操作要么收进一个 `SaveChangesAsync`，要么包显式事务。

**坑**：长事务占连接并持有锁；列表展示的 `COUNT` + 数据查询**不需要**事务（可接受轻微不一致），只有强一致读才需快照隔离。

---

## 4. SQL Server：能看懂慢在哪

### 4.1 索引知识点

| 名词 | 解决什么 | 判断方式 |
|---|---|---|
| 聚集索引 | 决定行的物理顺序（通常主键） | 一张表只有一个 |
| 非聚集索引 | 避免全表扫描 | 看执行计划是 `Seek` 还是 `Scan` |
| 唯一索引 | 数据库层防重复 | 项目里 `Sku` |
| 覆盖索引 | 索引里就有所需列，不用回表 | 消除 `Key Lookup` |
| 最左前缀 | 复合索引按列顺序生效 | `WHERE` 条件顺序要匹配 |

**原理**：索引是额外的有序结构，用空间与写入代价换读取速度。`WHERE`/`ORDER BY`/`JOIN` 的列决定该建什么索引；**加索引要让 `Skip` 前的 `OrderBy` 也能走索引**，否则分页越翻越慢。

### 4.2 参数化查询与注入

```csharp
query.Where(p => p.Name.Contains(term));   // EF 生成参数化 SQL：LIKE @__term_0
```

**原理**：值以参数传递而非字符串拼接，SQL 结构在编译期就固定，用户输入无法改变语义。**坑**：`FromSqlRaw($"...{userInput}")` 拼接即注入；要用 `FromSqlInterpolated` 或传参。

### 4.3 事务与隔离级别（快速版）

| 级别 | 脏读 | 不可重复读 | 幻读 |
|---|---|---|---|
| Read Uncommitted | 允许 | 允许 | 允许 |
| Read Committed（SQL Server 默认） | 禁止 | 允许 | 允许 |
| Repeatable Read | 禁止 | 禁止 | 允许 |
| Serializable | 禁止 | 禁止 | 禁止 |

**坑**：默认 Read Committed 下，"读出来再判断再写"仍可能被别人插队 → 这正是需要唯一索引/并发令牌/事务的原因（[05](05-backend-knowledge-map.md) 病例 2、3、11）。

### 4.4 执行计划关键算子

| 看到 | 含义 | 通常怎么修 |
|---|---|---|
| `Clustered Index Scan` / `Table Scan` | 全表扫描 | 给 `WHERE` 列加索引、检查是否函数包裹列导致索引失效 |
| `Index Seek` | 走索引定位 | 理想状态 |
| `Key Lookup` | 回表取其它列 | 用包含列做覆盖索引，或精减投影列 |
| `Sort` | 内存/临时表排序 | 让 `ORDER BY` 走索引 |
| `Hash Match` / `Nested Loops` | 连接方式 | 数据量大时关注驱动表与统计信息 |

**原理**：优化器基于统计信息估算代价选计划；参数嗅探、过期统计、隐式类型转换都会让计划变差。

### 4.5 诊断 SQL（真能用）

```sql
-- 表的索引与列
SELECT i.name AS index_name, i.is_unique, c.name AS column_name
FROM sys.indexes i
JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id
JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
WHERE i.object_id = OBJECT_ID('dbo.WorkItem');

-- 当前阻塞与等待
SELECT session_id, blocking_session_id, wait_type, wait_time, status, command
FROM sys.dm_exec_requests WHERE blocking_session_id <> 0;

-- 已应用的迁移版本
SELECT MigrationId, ProductVersion FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;

-- 连接数（连接池耗尽的排查入口）
SELECT COUNT(*) AS connections FROM sys.dm_exec_sessions WHERE is_user_process = 1;
```

**坑**：诊断语句本身也可能很重，生产上避开高峰；`__EFMigrationsHistory` 是判断"代码与库是否一致"的第一个查点。

### 4.6 分页与 NULL

```sql
SELECT [Id],[Title],[Description],[RowVersion]
FROM [dbo].[WorkItem]
ORDER BY [Id]
OFFSET @p0 ROWS FETCH NEXT @p1 ROWS ONLY;   -- Skip/Take 的产物
```

**原理**：`OFFSET` 越大越慢（要跳过前面所有行），深分页改 keyset 游标（`WHERE Id > lastId ORDER BY Id`）。`NULL` 用三值逻辑（TRUE/FALSE/UNKNOWN），`WHERE Col <> 'x'` **不会**返回 `Col IS NULL` 的行。

**落点**：`Migrations/`、`Services/`、`Dtos/PagedResult.cs`。

---

## 5. HTTP 契约与错误语义：能设计出对的接口

### 5.1 方法的安全性与幂等性

| 方法 | 安全（不改数据） | 幂等（重复调用结果相同） | 项目用法 |
|---|---|---|---|
| GET | 是 | 是 | 列表 / 单个 / 探活 / 健康检查 |
| POST | 否 | 否 | 新增（重复会生成两条，故需唯一约束 + 幂等键） |
| PUT | 否 | 是 | 全量更新（带 If-Match） |
| DELETE | 否 | 是 | 删除（带 If-Match） |
| PATCH | 否 | 否（通常） | 项目未用 |

**原理**：幂等性决定网关/客户端**能不能安全重试**。POST 不幂等 → 超时重发会重复数据，所以要唯一索引 + 错误号转 409，或引入幂等键。

### 5.2 状态码选择决策表

| 场景 | 码 | 项目实现 |
|---|---|---|
| 读取成功 | 200 | `Ok(...)` |
| 创建成功 | **201 + `Location`** | `CreatedAtAction(nameof(Get), ...)`；`nameof` 让重命名方法变成编译错误 |
| 更新/删除成功无体 | 204 | `NoContent()`（更新同时回写新 `ETag`） |
| 输入不合法 | 400 | `[ApiController]` 自动 / `ValidationProblem` |
| 资源不存在 | 404 | `NotFound()`，含并发导致影响 0 行 |
| 状态冲突（SKU 重复） | 409 | `Conflict` |
| 前置条件失败（版本过期） | **412** | `If-Match` 不匹配 |
| 需要前置条件（缺 If-Match） | **428** | 明确告诉调用方"请先带版本" |
| 未捕获异常 | 500 | `GlobalExceptionHandler` → ProblemDetails |

**原理**：状态码让**网关、监控、重试逻辑、前端**无需解析响应体就能正确分支；全返回 200 + `{ok:false}` 会让这些基础设施全部失效。

### 5.3 条件请求（代码级）

```csharp
// 响应：写强 ETag
Response.Headers.ETag = ConcurrencyToken.FormatETag(version);  // "AAAAAAABIRg="（带引号、无 W/）
// 请求：解析 If-Match（拒绝弱标签 W/、无引号、多值逗号、非 8 字节 Base64、*）
if (!ConcurrencyToken.TryDecode(header, out var expectedVersion)) return BadRequest(...);
```

**原理**：`ETag` 是资源版本的 HTTP 表达；强标签可用于 `If-Match` 做条件写。`*` 表示"任意当前版本存在即可"，本项目**明确拒绝**（因为仍需要具体版本做并发控制），缺失则 428。

**坑**：弱标签 `W/` 不保证字节级一致，不能用于条件写；OpenAPI 必须用 `[FromHeader(Name="If-Match")]` 显式声明，否则文档看不到必填头。

**落点**：`Dtos/ConcurrencyToken.cs`、`Controllers/WorkItemsController.cs`、[08](08-optimistic-concurrency.md)。

### 5.4 ProblemDetails 与 traceId

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.13",
  "title": "Precondition Required",
  "status": 428,
  "detail": "请在 If-Match 头中提供从 GET 响应获得的 ETag。",
  "traceId": "00-..."
}
```

**原理**：RFC 9457（原 7807）统一错误契约，`content-type: application/problem+json`；`traceId` 把用户反馈与服务端日志关联。`IExceptionHandler` 在**开发环境**回 `exceptionType` 但**不回堆栈**，堆栈只进日志（信息泄露边界）。

**落点**：`Middleware/GlobalExceptionHandler.cs`、`docs/03-api-and-data.md` 的实测响应示例。

### 5.5 CORS 与预检

```text
OPTIONS /api/products
Origin: http://localhost:5173
Access-Control-Request-Method: GET
→ 204 + Access-Control-Allow-Origin: http://localhost:5173 + Allow-Methods / Allow-Headers
```

**原理**：非简单请求先发 `OPTIONS` 预检；服务端 `UseCors` 必须在管道中能拦到它的位置。前端转全栈对联调痛点有体感，这正是优势（[05](05-backend-knowledge-map.md) 病例 9）。

### 5.6 契约自描述

```csharp
public sealed record PaginationQuery(
    [property: FromQuery(Name = "page")] [Range(1, int.MaxValue)] int Page = 1,
    [property: FromQuery(Name = "pageSize")] [Range(1, PaginationLimits.MaxPageSize)] int PageSize = 20);
```

**原理**：`ActionResult<T>` + 绑定特性 + DataAnnotations 共同驱动 OpenAPI 生成；`[Range]` 既做运行时 400，也写进文档的 `minimum`/`maximum`。**校验规则的单一真相源**：`PaginationLimits.MaxPageSize` 同时被注解与 Service 的 `Math.Clamp` 使用，避免两处漂移。

**坑**：注解与 Service 各写一个数字 → 规则漂移；文档参数名与 URL 大小写不一致 → SDK 生成偏差。

---

## 6. 可观测与排障：能把问题查出来

### 6.1 结构化日志与 traceId

```csharp
logger.LogError(ex, "未处理异常 traceId={TraceId} path={Path}",
    httpContext.TraceIdentifier, httpContext.Request.Path);
// 用模板占位符而非字符串拼接：字段可被日志平台检索与聚合
```

**原理**：结构化字段让"按 traceId 捞一次完整请求"成为可能；`ILogger` 由 DI 注入，类别名（如 `Tracker.Middleware.GlobalExceptionHandler`）自动成为检索维度。

**坑**：`LogError($"...{ex}")` 丢掉异常对象与堆栈；日志里打连接串/身份证等敏感信息；关键失败分支没有日志（[05](05-backend-knowledge-map.md) 病例 15）。

### 6.2 两个扩展点的最小骨架

```csharp
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        logger.LogError(ex, "...");
        await ctx.Response.WriteAsJsonAsync(new ProblemDetails { Status = 500, ... }, cancellationToken: ct);
        return true;   // true = 已处理，不再往后传
    }
}

public sealed class DatabaseHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken ct)
        => await db.Database.CanConnectAsync(ct)
            ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("数据库不可达");
}
```

**原理**：`IExceptionHandler` 挂在 `UseExceptionHandler()` 管道上统一异常出口；`IHealthCheck` 由 `MapHealthChecks` 暴露给发布系统与监控系统，依赖挂了返回 503，发布探针会阻止接流量。

### 6.3 从 500 到根因的判断树

```text
响应 content-type 是 text/html？→ 没走全局异常处理，查 UseExceptionHandler 顺序
响应是 application/problem+json？→ 取 traceId 去日志检索完整堆栈
/health 也 503？→ 配置 / 网络 / 依赖，不是业务代码（用 /api/db/test 二次确认）
只有某接口慢？→ 执行计划、索引、N+1、分页上限、入参边界
刚发版才出现？→ 发布单 + 变更时间线 + 灰度比例，优先回滚
错误率突增但延迟正常？→ 校验规则变化 / 上游参数变化 / 数据边界
写错数据？→ 单独走数据修复流程，先 SELECT 出影响行数
```

**落点**：[11](11-on-the-job-playbook.md) 第 1、4、5 节；本项目可用不可达连接串直接演练。

### 6.4 报错 → 处置速查

| 报错 | 根因 | 动作 |
|---|---|---|
| `MSB1011` 未指定项目 | 目录里多个 `.slnx`/`.csproj` | 显式 `dotnet build Tracker.csproj` |
| `MSB3021/MSB3027` 复制失败 | 运行中 `Tracker.exe` 锁 `bin/` | 先停服务再编译 |
| `MSB4025 未能加载项目文件` | XML 注释里出现 `--` | 分隔线改普通文字 |
| 启动即抛「缺少连接字符串 Tracker」 | 本机 `appsettings.Development.json` 缺失 | 补连接串或用环境变量覆盖（fail-fast 是刻意的） |
| `dotnet ef` 命令不可用 | 缺 `.config/dotnet-tools.json` | 补本地工具清单或全局安装 |
| 证书不信任 / curl 报 SSL | 自签开发证书 | 本机 `dotnet dev-certs https --trust`（演练时用 `curl -k` 绕过验证） |
| `DbUpdateConcurrencyException` | 影响 0 行 | 404 或 412，不是 500 |
| OpenAPI 参数名不一致 | 绑定名未显式声明 | `[FromQuery(Name=...)]` / `[FromHeader]` |

---

## 7. 「加一个 X」标准动作序列（配方）

每次动手前先查这节，避免"知道知识点但不知道从哪下手"。

| 要加什么 | 动哪些文件（顺序） | 原理要点 | 验收 |
|---|---|---|---|
| **查询接口** | `Dtos/` 加响应 record → `Services/` 加 `ListAsync`（AsNoTracking + Where + OrderBy + Select + ToListAsync）→ `Controllers/` 加 `[HttpGet]` 一行调用 | 延迟执行、投影、依赖方向 | 编译 + 冒烟 + OpenAPI 出现新 schema |
| **写接口** | `Dtos/` 加请求 record + 校验注解 → `Services/` 加业务结论与方法（查重、SaveChangesAsync、异常翻译）→ `Controllers/` 加状态码 | 三层校验、工作单元、不用异常做流程控制 | 正常/边界/异常/并发四类用例；错误码正确 |
| **一个字段** | `Model/` 加属性 → `AppDbContext` Fluent 配置 → `dotnet ef migrations add` → 核对快照与 script → `database update` → `Dtos/` 决定是否暴露 | 模型元数据同时影响 DDL 与运行时 SQL | `__EFMigrationsHistory` 新增、快照同步、`Down()` 可回滚 |
| **一条校验规则** | `Dtos/` 加注解 → `Services/` 加业务层复查 → 必要时改 `[Range]` 常量单一真相源 | 编译期 / HTTP 层 / 业务层三层互补 | 非法输入 400 ProblemDetails，规则调整后两处不漂移 |
| **并发控制** | 加 `byte[] RowVersion` → `IsRowVersion()` → 迁移 → DTO 带 `Version` → Service 覆盖 `OriginalValue` → Controller 处理 ETag/If-Match | `WHERE` 条件更新 | 旧版本确定性复现 412，正常 204 且 ETag 变化 |
| **横切能力** | `Middleware/` 或 `Diagnostics/` 新建实现 → `Program.cs` 注册 + 管道正确位置 | 管道顺序即执行顺序 | 全局生效、其它端点回归 200 |

**通用纪律**（README 约定）：不改本机配置、改库结构必配迁移、Service 不引用 MVC、沿用「是什么 + 为什么」注释、每次两级验证、改代码前先停服务。

---

## 8. 自检：知识点是否真能上手

**能改**（照着现有写法加功能）
- [ ] 说出 `Add`/`SaveChangesAsync`/`AsNoTracking` 分别在状态机哪一步
- [ ] 说出一个列表接口发几条 SQL、每条长什么样
- [ ] 说出 `[ApiController]` 为什么能在方法体执行前返回 400
- [ ] 说出 `IQueryable` 和 `IEnumerable` 在哪一步分叉、会造成什么后果
- [ ] 说出改 `OnModelCreating` 后必须做哪三件事

**能设计**（自己选方案并说清代价）
- [ ] 说出为什么 `OriginalValue` 不覆盖等于没有乐观锁
- [ ] 说出唯一索引与应用层查重为什么必须同时存在
- [ ] 说出 412 与 409 的语义差别、428 为什么要单独存在
- [ ] 说出分页上限常量为什么要单一真相源
- [ ] 说出一条破坏性数据库变更的灰度与回滚顺序

**能兜底**（出事能查能修）
- [ ] 从 ProblemDetails 的 `traceId` 走到日志里的完整堆栈
- [ ] 看到执行计划里的 `Scan`/`Key Lookup`/`Sort` 能说出修法
- [ ] 判断"配置问题"还是"业务代码问题"并说出用哪两个端点切分
- [ ] 说出线上止血、根因、验证、复盘的先后顺序
- [ ] 说出一个数据修复脚本必须满足的 5 个条件

答不上来的条目，回查对应小节 + [07](07-fundamentals.md) 的原理踏板 + [05](05-backend-knowledge-map.md) 的病例本；想按顺序练，用 [10](10-frontend-to-fullstack.md) 的 12 周周计划；想按能力分阶验收，用 [06](06-learning-path.md)。
