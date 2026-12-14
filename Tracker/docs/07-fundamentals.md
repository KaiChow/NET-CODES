# 07 · 基础知识点与原理手册（新手踏板）

## 这篇怎么用

[05](05-backend-knowledge-map.md) 是「整个后端的地图」，[06](06-learning-path.md) 是「从新手到实战的路线」，这一篇是**踏板**：读代码时撞到不懂的语法、协议、机制，回这里查「是什么 + 为什么存在 + 在项目里哪看得到 + 有什么坑」。

五块内容按"离代码的远近"排列：C# 语言层 → HTTP 协议 → 数据库与 SQL → .NET 宿主机制 → 工程化。最后是**最小术语表**、**常见报错速查**，以及一节把四块串起来的「一条查询的完整翻译」。

原理总纲重复一遍：后端的难点不在语法，而在**状态跨请求持久化 + 多方并发访问 + 故障必须可恢复**。下面每个机制，几乎都能追到这三个根因之一。

> 本篇回答「是什么 + 为什么存在」；要**照着写出正确代码、看懂执行计划、排查问题**，继续看 [12](12-hands-on-knowledge.md) 的代码级实战知识点手册（含最小可用片段、诊断 SQL 与「加一个 X」配方）。

---

## A. C# 与 .NET 语言层

| 知识点 | 是什么 | 为什么存在（原理） | 项目落点 / 坑 |
|---|---|---|---|
| 值类型 / 引用类型 | `int`/`decimal`/`struct` 存值，`class` 存引用 | 决定赋值语义与 GC 行为；`string` 是引用类型但**不可变**，看似"改"其实是新建 | `Product.Price` 是 `decimal` 值类型 |
| 可空引用类型 `string?` | `Nullable enable` 下 `string` 表示必非空，`string?` 可空 | 把「可能为 null」写进类型系统，编译期就能提醒，是第一层校验 | `WorkItem.Description` 可空 ↔ 数据库 NULL |
| `required` vs `[Required]` | 前者让编译器强制初始化属性；后者是运行时校验特性 | 一个防**开发者**写错代码，一个防**调用方**传错数据，作用在不同层 | `Model/*.cs` 用 `required`，`Dtos/*.cs` 用 `[Required]` |
| 自动属性 / `init` / 主构造函数 | `public string Sku { get; set; }`；主构造函数把参数直接写在类名后 | 减少样板；主构造函数让依赖注入变成一行声明，且参数可在整个类里用 | 控制器与 Service 都用主构造函数注入 |
| `sealed` | 禁止被继承 | 明确"这个类型不是扩展点"，也利于 JIT 优化 | 控制器 / DTO 上的 `sealed record` |
| `record` 与按值相等 | 生成只读属性、构造函数、解构与**按值相等** | 适合不可变数据载体；实体需要**可变 + 按引用相等**配合变更跟踪，所以实体用 `class` | `Dtos/*.cs` 全用 record，`Model/*.cs` 用 class |
| 特性 Attribute 与反射 | `[HttpGet]`、`[Required]`、`[Route]` 这些方括号标记 | 特性是编译进元数据的"标签"，框架启动时**反射**读取它们来建路由表、校验规则、OpenAPI 文档；不是语法糖也不是注解处理器 | 三个控制器的 `[ApiController]` + HTTP 特性 |
| `var` / 隐式 using / 顶层语句 | 类型推断；SDK 按框架自动导入常用命名空间；`Program.cs` 无需 `class Program { Main }` | 减少样板；顶层语句的局部变量其实就是 `Main` 的局部变量 | `ImplicitUsings` 在 `Tracker.csproj`；`Program.cs` 为顶层语句 |
| 泛型 | `ActionResult<T>`、`Task<T>`、`List<T>`、`DbSet<T>` | 一份实现服务多种类型，且保留编译期类型检查 | `ActionResult<ProductResponse>` 同时驱动响应与 OpenAPI 文档 |
| LINQ / `IEnumerable` vs `IQueryable` | 前者对内存集合迭代；后者是**查询描述**（表达式树） | `IQueryable` 让 `Where` 能被翻译成 SQL 在数据库执行；`IEnumerable` 会把数据拉进内存再筛——这是性能分水岭 | `AppDbContext.DbSet` 是 `IQueryable` 根 |
| 延迟执行 / 表达式树 | `Where`/`OrderBy`/`Select` 不执行，只累加表达式；`ToListAsync` 才触发 | 条件可按需组合，最终只发一条 SQL；也意味着 `Contains` 的模糊匹配由数据库完成 | [02](02-concepts.md) 的 EF Core 一节 |
| `async` / `await` / `Task` | 异步操作的声明与等待点 | 数据库是 I/O 密集型，`await` 期间线程还给线程池去服务其他请求，不是空等——这是吞吐量的关键 | 全链路异步 |
| `CancellationToken` | 取消信号，框架用 `HttpContext.RequestAborted` 自动填入 | 客户端断开/超时时，数据库查询也能提前取消，避免"人都走了，SQL 还在跑" | 所有 Service 方法一路传到 EF |
| `nameof` | 编译期取标识符名字的字符串 | 重命名会让编译报错，而不是运行时悄悄失效 | `CreatedAtAction(nameof(Get), ...)` |
| 异常过滤器 `when` | `catch (DbUpdateException ex) when (...)` | 条件不成立时**根本不进入 catch**，异常继续上抛且原始堆栈完整；catch 内 `if` 再 `throw` 会重置堆栈 | `Services/ProductService.cs` |
| 属性模式匹配 | `is SqlException { Number: 2601 or 2627 }` | 一次完成类型判断 + 取值 + 多值比较，比 `as` + `if` 更紧凑且不会空引用 | `Data/SqlServerErrors.cs` |
| `ToUpperInvariant` | 与区域性无关的大写转换 | `ToUpper` 受当前线程 Culture 影响（土耳其语 i 问题），SKU 归一化必须与语言环境无关 | `Services/ProductService.cs` |
| `?? throw` | null 时立刻抛异常 | fail-fast：让缺配置在启动时暴露，而不是运行到某个接口才炸 | `Program.cs` 取连接串 |
| enum + record 表达业务结果 | `Success` / `SkuConflict` / `NotFound` 等结论 | 可预期分支不该用异常表达（绕过编译期检查、打断调用栈、日志噪声） | `Services/BusinessResults.cs` |
| 模型绑定名 `IModelNameProvider` | `[property: FromQuery(Name = "page")]` 覆盖属性名 | .NET 属性名是 PascalCase，OpenAPI 默认按属性名输出参数（`Page`），与实际小写 URL 约定不一致；显式指定绑定名让文档、绑定、URL 三者统一 | `Dtos/PagedResult.cs` |

**贯通理解**：`Nullable`、`required`、DataAnnotations、业务层复查其实是同一个思想——**同一件事分多层负责，每层拦不同来源的错误**。SKu 的唯一性也是：`ProductRequest` 正则限格式 → `ToUpperInvariant` 归一化 → `AnyAsync` 查重 → 数据库唯一索引兜底 → `DbUpdateException` 转 409。

---

## B. HTTP 与 Web 协议

| 知识点 | 是什么 | 为什么存在（原理） | 项目落点 / 坑 |
|---|---|---|---|
| 请求 / 响应结构 | 方法 + 路径 + 头 + 体；响应 = 状态码 + 头 + 体 | 无状态协议：服务端不记得上一次请求，所以身份、分页、幂等信息都得显式带在请求里 | 所有端点 |
| 方法语义：安全 / 幂等 | GET 安全且幂等；PUT、DELETE 幂等；POST 不幂等 | 决定「重试会不会产生副作用」，是幂等设计的起点 | [05](05-backend-knowledge-map.md) 病例 2 |
| 状态码分类 | 2xx 成功、3xx 重定向、4xx 调用方错、5xx 服务端错 | 让调用方能**正确分支**：4xx 改请求、5xx 可重试/告警 | 200/201/204/400/404/409/412/428，见 [03](03-api-and-data.md) |
| 428 / 412 与 409 的分界 | 428 = 缺前置条件（RFC 6585）；412 = 条件请求前提失效（RFC 7232）；409 = 资源当前状态冲突 | 三者都让调用方改请求，但**该改什么不同**：补头 / 刷新数据 / 换业务值 | 缺 `If-Match` → 428，版本过期 → 412，SKU 重复 → 409 |
| 常见头 | `Content-Type`、`Location`、`Authorization`、`Accept`、`ETag`、`If-Match`、`Access-Control-*` | 头承载元数据，体承载数据；协商、鉴权、缓存、并发、跨域都靠头 | `CreatedAtAction` 写 `Location`；`WriteETag` 写强 `ETag`；CORS 预检看 `Access-Control-*` |
| 强/弱 ETag 与条件请求 | 强标签 `"<opaque>"` 做字节级比较；`W/` 前缀是弱标签表示语义等价；`If-Match: *` 只要求资源存在 | `If-Match` 要求**强比较**，所以弱标签与 `*` 都要拒绝；版本放标准头而非自造 body 字段，前端/网关/SDK 生成器才认识 | `Dtos/ConcurrencyToken.cs`；`[FromHeader(Name="If-Match")]` 让 OpenAPI 自描述 |
| TLS / HTTPS 重定向 | 加密传输；`UseHttpsRedirection` 把 http 请求导向 https | 防窃听与篡改；重定向要在管道靠前，否则后续中间件已处理了明文请求 | `Program.cs` |
| 同源策略 / CORS | 浏览器限制跨源读取响应；服务端之间调用不受限 | 同源策略只约束**浏览器**，所以 Postman 正常而浏览器报错；带自定义头或非简单请求先发 `OPTIONS` 预检 | `AddCors("frontend")` + `UseCors`，实测预检 204 |
| JSON 序列化 / 内容协商 | `System.Text.Json` 处理对象 ↔ JSON；`Accept` 决定响应格式 | 契约的一部分：大小写策略、日期格式、null 处理都会影响前端 | `application/problem+json` 是错误响应的专用媒体类型 |
| RFC 9457 ProblemDetails | 统一错误结构：`type`/`title`/`status`/`detail`/`traceId`/`errors` | 让**所有失败**结构一致，前端可稳定解析，同时避免堆栈泄漏 | `Middleware/GlobalExceptionHandler.cs` |
| REST 资源与无状态 | URL 表示资源，方法表示动作，服务端不保存会话状态 | 无状态才能水平扩展；状态放数据库或令牌里 | `/api/products/{id}` |
| Kestrel / 宿主 / 端口 | .NET 内置跨平台 Web 服务器；`launchSettings.json` 决定本地端口 | 宿主负责监听、TLS、请求入管道；profile 只影响本机开发 | `https://localhost:7062`；`http` profile 的 `applicationUrl` 写成 `swagger`（已知工程项） |
| OpenAPI / Swagger | 机器可读的 API 契约文档 | 可生成前端 SDK/类型、做契约测试；比口头传接口可靠 | `AddOpenApi` 生成 `/openapi/v1.json`，SwaggerUI 只作界面 |

**贯通理解**：CORS 与 ProblemDetails 看似无关，其实都在解决「**跨边界的约定**」——前者约定浏览器与服务端怎么互相放行，后者约定所有失败长什么样。后端大量工作是"把隐式约定变成显式契约"。

---

## C. 数据库与 SQL

| 知识点 | 是什么 | 为什么存在（原理） | 项目落点 / 坑 |
|---|---|---|---|
| 关系模型 | 表 / 行 / 列；主键、外键、唯一约束、NULL | 用结构约束表达业务规则，是**数据完整性的最后防线** | 两张表见 [03](03-api-and-data.md) |
| 代理主键 vs 业务键 | `Id` 自增主键；`Sku` 是有业务含义的唯一键 | 代理主键稳定不受业务变更影响；业务键才需要唯一索引防重复 | `Product.Id` / `Product.Sku` |
| 参数化查询 | SQL 与参数分开传递 | 防 SQL 注入：用户输入永远不当作 SQL 文本拼接；ORM 天然参数化 | 全走 EF Core |
| `decimal(18,2)` 与精度 | 定点十进制，18 位总精度、2 位小数 | `double`/`float` 是二进制浮点，`19.99` 会变 `19.989999`；金额必须用十进制 | `HasPrecision(18,2)` + 入口两位小数复查 |
| 事务与 ACID | 原子性、一致性、隔离性、持久性 | 多步操作要么全成要么全滚，故障后数据仍可恢复 | 一个 `DbContext` 一次 `SaveChangesAsync` 是隐式事务 |
| 隔离级别与现象 | 读未提交 / 读已提交（SQL Server 默认）/ 可重复读 / 可串行化 | 在一致性与并发度之间取舍；对应脏读、不可重复读、幻读 | [05](05-backend-knowledge-map.md) 病例 3、11 |
| 锁与死锁 | 行锁/表锁、锁升级；两事务互等即死锁（1205） | 并发写必须有仲裁；固定访问顺序、缩短事务、合适索引可缓解 | **[规模触发]** |
| 索引：聚集 / 非聚集 / 覆盖 / 最左前缀 | 排好序的数据结构，避免全表扫描 | 加快读但**拖慢写**、占空间；覆盖索引避免回表；组合索引要按最左前缀匹配 | Sku 唯一索引；[05](05-backend-knowledge-map.md) 病例 1 |
| 执行计划 / 统计信息 | 优化器选出的访问路径 | 看懂"为什么加了索引没生效"（选择性、参数嗅探、隐式转换） | **[规模触发]** |
| `OFFSET / FETCH` 分页 | `Skip` / `Take` 翻译成的 SQL | 需要**稳定排序**否则翻页重复或漏行；深分页越翻越慢，量大改 keyset 游标 | **[已落地]** 两个 `ListAsync`（`CountAsync` + `Skip/Take` + `OrderBy(Id)`）；见 [03](03-api-and-data.md) 与 [04](04-roadmap-and-practice.md) L1 |
| 规范化 / 反规范化 | 拆表消除冗余 vs 适度冗余换查询性能 | 更新异常与 join 成本的取舍 | **[规模触发]** |
| `rowversion` / 并发令牌 | SQL Server 自动维护的 8 字节库级计数器，每次 `INSERT`/`UPDATE` 由引擎改写，应用不能赋值 | 版本由**数据库**生成，正确性不依赖应用代码；EF 把它加进 `UPDATE`/`DELETE` 的 `WHERE`，影响 0 行即冲突 | `WorkItem.RowVersion` + `IsRowVersion()`；DDL 为 `ADD [RowVersion] rowversion NULL` 但引擎永远自动赋值、无需回填 |
| `OriginalValue` / 变更跟踪快照 | EF Core 为跟踪实体保存的原始值；生成 `SET` 用 `CurrentValue`，生成并发令牌 `WHERE` 用 `OriginalValue` | 跟踪查询拍下的是"刚读到的当前值"，必须用客户端 `If-Match` 版本覆盖它，否则并发保护只覆盖 SELECT→UPDATE 的极短窗口 | `Services/WorkItemService.cs` 的 `db.Entry(item).Property(...).OriginalValue = expectedVersion` |
| 迁移 / `__EFMigrationsHistory` / 模型快照 | 增量 `Up`/`Down` 脚本；库里记录已执行版本；Snapshot 保存当前完整模型 | 让**表结构可版本化、可回滚**；EF 靠「快照 ↔ 当前模型」差异生成下一次迁移；代码 / 快照 / 库三者必须一起进退 | `Migrations/`（只读，5 次迁移），见 [02](02-concepts.md) 与 [08](08-optimistic-concurrency.md) |
| UTC 与 `DateTimeOffset` | 存绝对时间，展示层再转本地时区 | 用本地时间存库会差 8 小时、遇到夏令时重复一小时 | **[规模触发]** 项目暂无时间字段 |

**一条真实翻译**（本项目只读列表的 C# → SQL 链路）：

```text
Where(...) / OrderBy(Id) / Select(x => new ProductResponse(...))
   ↓ IQueryable 表达式树（还没执行）
ToListAsync(ct)
   ↓ EF Core 翻译 + 参数化
SELECT [p].[Id], [p].[Name], [p].[Sku], [p].[ReferencePrice]
FROM [Products] AS [p]
WHERE ... ORDER BY [p].[Id]
   ↓ 连接池取物理连接 → SQL Server 执行 → 返回行
   ↓ 物化为 DTO（AsNoTracking，不做快照）
   ↓ JSON 序列化 → 200 + application/json
```

这条链解释了为什么 `Select` 要在 `ToListAsync` 之前、`AsNoTracking` 为什么只读能加、以及 `CancellationToken` 传到哪里才有效。

---

## D. .NET 宿主与框架机制

| 知识点 | 是什么 | 为什么存在（原理） | 项目落点 / 坑 |
|---|---|---|---|
| 顶层语句 / builder 与 app 两阶段 | `WebApplication.CreateBuilder(args)` → 注册；`builder.Build()` → 组装管道 | **先登记"有哪些零件"，再决定"请求按什么顺序经过它们"**，两阶段职责不能混 | `Program.cs`，见 [01](01-architecture.md) |
| 组合根 Composition Root | 唯一负责装配对象图的地方 | 依赖集中才可替换、可测试；散落各处就是硬编码 `new` | 只有 `Program.cs` 调 `AddXxx` |
| DI 容器与三种生命周期 | Transient（每次）、Scoped（每请求）、Singleton（全程） | 决定对象活多久、能否共享状态；`DbContext` 必须 Scoped | `AddDbContext` + `AddScoped(Service)` |
| Captive Dependency | 长生命周期对象抓住短生命周期对象 | Singleton 抓 Scoped 会把 Scoped 隐式提升，跨请求串数据、并发崩溃 | 后台任务要用 `IServiceScopeFactory`，见 [01](01-architecture.md) |
| 配置源优先级 | json → 环境 json → 环境变量 → 命令行 | 后者覆盖前者，所以**换环境不必改文件** | `ConnectionStrings__Tracker` 覆盖已实测 |
| Options 模式 / 环境 | 强类型配置；`IsDevelopment()` 分支 | 配置集中校验；开发/生产行为应有差异（错误细节、Swagger） | 全局异常处理器按环境给不同 `detail` |
| 中间件管道 / 短路 | 一串 `RequestDelegate`，任一环可不调 `next` | 注册顺序 = 执行顺序，可插入横切逻辑；顺序错（如 `UseCors` 太晚）功能就失效 | `UseExceptionHandler → HTTPS → CORS → Authorization → 端点` |
| 端点路由 / `MapControllers` | 把请求匹配到控制器动作 | 路由约束在进方法前生效，`{id:int}` 让 `/abc` 变 404 | `Program.cs` |
| 过滤器 vs 中间件 / `[ApiController]` | 过滤器作用于 MVC 动作；中间件作用于整个管道 | `[ApiController]` 不是普通标记：它开启自动 400、绑定源推断、ProblemDetails | 三个控制器 |
| `ILogger` / 日志级别 / 提供程序 | 结构化日志抽象，可输出到控制台/文件/集中系统 | 级别区分噪声与故障；结构化字段可检索，是排障的前提 | `Middleware/GlobalExceptionHandler.cs` |
| `IExceptionHandler` / `IProblemDetailsService` / `IHealthCheck` | .NET 内置扩展点接口 | 框架定义契约、你实现策略；`UseExceptionHandler` 依次调用已注册的处理器 | `Middleware/`、`Diagnostics/` |
| `AddOpenApi` vs Swashbuckle | 内置文档生成器 vs 第三方 UI 包 | 本项目是混搭：`AddOpenApi` 生成 JSON，SwaggerUI 只读取它 | 两包版本不一致，见 README 已知工程项 |
| NuGet / `PackageReference` / `PrivateAssets=all` | 包依赖声明；`PrivateAssets` 限制依赖不向引用方传递 | 工具/设计时包不该泄漏给下游；版本要成套升级 | `Tracker.csproj` |

**贯通理解**：组合根、DI、配置、管道，本质都是**把"决定权"从业务代码里抽出来**。业务代码只声明"我需要 `AppDbContext`"，至于它活多久、连哪个库、请求要不要先过 CORS，全在 `Program.cs` 决定——这就是依赖倒置，也是为什么改配置不用改业务代码。

---

## E. 工程化与协作

| 知识点 | 是什么 | 为什么（原理） | 项目落点 |
|---|---|---|---|
| SDK 样式 csproj / TFM | `<Project Sdk="Microsoft.NET.Sdk.Web">`；`net10.0` | SDK 决定默认编译项与 MSBuild 目标；TFM 决定可用 API 与运行时 | `Tracker.csproj` |
| `Nullable` / `ImplicitUsings` | 编译期空安全；自动导入常用命名空间 | 把一类错误从运行时前移到编译期 | `Tracker.csproj` |
| 解决方案 `.slnx` 与 MSB1011 | 多项目容器；目录里多个候选文件时无参数 build 报"多个项目" | 工具需要唯一入口，所以约定**显式指定 `.csproj`** | README 约定第 1 条 |
| 本地工具清单 | `.config/dotnet-tools.json` 记录 `dotnet-ef` 等本地工具 | 缺清单时 `dotnet ef` 不可用，团队无法复现迁移命令 | README 已知工程项 |
| 版本成套升级 | TFM、EF Core provider、Design、Tools、dotnet-ef 一起评估 | 只升其中一个会运行时不兼容 | README 约定第 6 条 |
| 密钥不进仓库 | `.gitignore` 忽略开发配置；用环境变量 / 用户机密 / Key Vault | 连接串、令牌密钥进 git 等于泄漏；要支持轮换 | 连接串只在被忽略的 `appsettings.Development.json` |
| `.editorconfig` | 缩进、命名、格式的机器可读约定 | 把风格争议交给工具，评审聚焦设计 | 项目根目录 |
| Git 工作流 / 代码评审 | 分支、提交、评审关注点 | 回归网之外的第二道人工防线；评审看依赖方向、生命周期、错误语义 | 项目尚未纳入 git（仓库根在上一级目录） |
| `bin/` / `obj/` / `--no-restore` / `--no-build` | 编译产物与还原缓存；跳过重复步骤 | 理解"还原 → 编译 → 运行"三段，才能看懂 CI 与缓存策略 | 验证时常用 `dotnet build --no-restore` |

---

## 最小术语表：读代码最先撞到的 30 个词

| 术语 | 一句话 | 深挖 |
|---|---|---|
| 组合根 | 唯一装配对象图的地方 | D / [01](01-architecture.md) |
| DI / IoC | 框架帮你 new 好对象递进来 | D / [01](01-architecture.md) |
| Scoped | 每请求一个实例 | D / [01](01-architecture.md) |
| 中间件 | 管道上的一环，可短路 | D / [01](01-architecture.md) |
| 端点 / 路由约束 | URL 到方法的映射，`{id:int}` 提前挡非法值 | B / [01](01-architecture.md) |
| 特性 Attribute | 反射读取的元数据标签 | A |
| 模型绑定 | JSON → C# 对象 | B |
| DTO / record | 不可变契约，按值相等 | A / [02](02-concepts.md) |
| 实体 POCO | 与表一行对应，可变、按引用相等 | A / [02](02-concepts.md) |
| 三层校验 | 编译期 / HTTP 层 / 业务层 | [02](02-concepts.md) |
| DbContext | 工作单元 + 仓储入口 | C / [02](02-concepts.md) |
| DbSet | `IQueryable` 查询根，读属性不加载表 | [02](02-concepts.md) |
| 变更跟踪 / 快照 | 对比原始值，只 UPDATE 变化列 | [02](02-concepts.md) |
| `AsNoTracking` | 只读跳过快照开销 | [02](02-concepts.md) |
| 投影 `Select` | 只取需要的列并映射到 DTO | [02](02-concepts.md) |
| 延迟执行 | 到 `ToListAsync` 才发 SQL | A / C |
| 工作单元 / 事务 | 一次提交、要么全成 | C |
| 迁移 / 快照 / `__EFMigrationsHistory` | 表结构的版本控制 | C / [02](02-concepts.md) |
| 唯一索引 | 数据库层最后防重复防线 | C / [03](03-api-and-data.md) |
| 幂等 | 重试不产生副作用 | B / [05](05-backend-knowledge-map.md) 病例 2 |
| 乐观并发 / rowversion | 用版本条件防丢失更新 | C / [08](08-optimistic-concurrency.md) |
| 强 ETag / If-Match / 428 / 412 | 条件请求：写操作只能基于客户端看到的版本 | B / [03](03-api-and-data.md) |
| `OriginalValue` | 变更跟踪的原始值快照，决定并发令牌 `WHERE` | C / [08](08-optimistic-concurrency.md) |
| ProblemDetails | 统一错误结构 | B / [02](02-concepts.md) |
| traceId | 用户反馈 ↔ 服务端日志的关联键 | [02](02-concepts.md) |
| 业务结果 | enum + record，不含 HTTP 概念 | [02](02-concepts.md) |
| CORS / 预检 | 浏览器跨域放行与 `OPTIONS` | B / [02](02-concepts.md) |
| 健康检查 readiness | 依赖是否就绪，失败应摘流量 | [02](02-concepts.md) |
| OpenAPI | 机器可读契约 | B / [03](03-api-and-data.md) |
| `CancellationToken` | 断连即取消查询 | A / [02](02-concepts.md) |
| 异常过滤器 `when` | 只捕目标异常且保留堆栈 | A / [02](02-concepts.md) |
| Over-posting | 绑定实体导致调用方塞 `Id` | [02](02-concepts.md) |
| Captive Dependency | Singleton 抓 Scoped | D / [01](01-architecture.md) |

---

## 常见报错速查（本项目真实遇到过或近在眼前）

| 现象 | 根因 | 处理 |
|---|---|---|
| 启动抛「缺少连接字符串 Tracker」 | fail-fast 生效，开发配置被 gitignore，换机器没补 | 在 `appsettings.Development.json` 补连接串，或用 `ConnectionStrings__Tracker` 环境变量覆盖 |
| `MSB1011 指定了多个项目/解决方案文件` | 目录里同时有 `Tracker.slnx` 与残留的空 `Mall.EFCore.slnx` | 显式 `dotnet build Tracker.csproj` |
| `MSB4025 未能加载项目文件` | XML 注释里出现 `--`（XML 规范禁止注释内双连字符） | 分隔线改普通文字；本轮曾真实踩到并修复 |
| `MSB3021 / MSB3027 无法复制 apphost.exe` | 运行中的 `Tracker.exe` 锁住 `bin/Debug/net10.0/` 输出 | 先停服务再 `dotnet build`；改代码前先停服务是项目约定第 6 条 |
| `dotnet ef` 命令不可用 | 缺 `.config/dotnet-tools.json` 本地工具清单 | 本机靠全局 `dotnet-ef` 10.0.15 可用；换机器需安装全局工具或补清单并还原 |
| `The migration 'xxx' was not found`（`migrations script --no-build`） | `--no-build` 用的是旧编译产物，新生成的迁移还没进程序集 | 去掉 `--no-build` 让脚本命令重新编译，或用完整迁移 ID |
| 浏览器提示证书不受信任 | 开发用自签名 HTTPS 证书 | `dotnet dev-certs https --trust`，或命令行 `curl -k` |
| Postman 正常、浏览器报 CORS | 同源策略只约束浏览器；预检没被策略处理 | 指定来源 + `UseCors` 放在 `MapControllers` 之前 |
| 「A second operation was started on this context」 | `DbContext` 非线程安全，被并发使用或被 Singleton 长期持有 | 保持 Scoped；后台任务用 `IServiceScopeFactory` 开作用域 |
| `Invalid column name` / 新字段写不进 | 代码模型与库结构漂移，迁移没执行 | 生成并执行迁移，核对 `__EFMigrationsHistory` 与 Snapshot |
| 插入时 2601 / 2627 | 唯一索引或主键冲突 | 已由 `SqlServerErrors` 转 409；不要吞掉，也不该全靠应用层查重 |
| 分不清 400 / 404 / 409 / 412 / 428 | 400 输入不合法（自动校验/业务层，含 `If-Match` 格式非法）、404 资源不存在、409 状态冲突、412 前提失效（版本过期）、428 缺前提 | 看 [03](03-api-and-data.md) 与 [08](08-optimistic-concurrency.md) |
| `DbUpdateConcurrencyException` 变成 500 | 异常穿透到全局异常处理器，没在 Service 层翻成业务结论 | Service 捕获后返回 `ConcurrencyConflict`，控制器翻译成 412 |
| 500 返回 HTML 而不是 JSON | 全局异常兜底未生效或不在管道最外层 | 检查 `AddExceptionHandler<T>` + `UseExceptionHandler` 顺序 |
| Swagger 打不开 | 用了 `http` profile（其 `applicationUrl` 写成 `swagger`）或端口不对 | 用 `--launch-profile https`，访问 `https://localhost:7062/swagger` |
| 参数改了但响应没变 | 绑定源推断 / 缓存的编译产物 | 确认 `[FromQuery]` 与 `Accept`；必要时重新 build（别用旧 `--no-build`） |

---

## 最后一步：把四块串起来

读任何一个接口时，按这个顺序问自己，能全部答上就说明知识点和原理都连起来了：

1. **HTTP 层**：什么方法、什么路径、什么头、期望什么状态码？（B）
2. **宿主层**：这个请求先经过哪些中间件，谁可能短路它？（D）
3. **语言层**：参数怎么绑定的、DTO 为什么是 record、校验在哪一层触发？（A）
4. **业务层**：规则在 Service 的哪一段、结论怎么表达、为什么不用异常？（[02](02-concepts.md)）
5. **数据层**：`IQueryable` 攒了哪些条件、最终翻译成什么 SQL、走不走索引、有没有快照与事务？（C）
6. **返回层**：怎么序列化、`Location` / `traceId` 在哪加、失败时契约是否仍然一致？（B / D）

然后回到 [06](06-learning-path.md) 找到自己所在的阶，用「动手 + 验收」把纸面理解变成能负责的能力。
