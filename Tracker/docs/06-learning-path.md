# 06 · 从新手到实战：六阶训练路径

## 这篇解决什么

[01](01-architecture.md)~[03](03-api-and-data.md) 讲「**这个项目**怎么跑」，[05](05-backend-knowledge-map.md) 讲「**整个后端**有哪些技术点」，都是地图；这一篇是**路线**：把知识点和原理按认知顺序排成六级，每级固定给出「要掌握什么 → 为什么（原理）→ 在项目哪看 → 动手做什么 → 怎么算过关」。

配套查阅：[07-fundamentals.md](07-fundamentals.md) 是基础知识点与原理手册（遇到不懂的名词回查），[05](05-backend-knowledge-map.md) 的病例本与成熟度矩阵解释「什么时候该引入」，[04](04-roadmap-and-practice.md) 的 L1~L4 是本路径里的具体练习题。

> 本篇是「能力正推」的分阶路径；若目标是**尽快进得去工作**，用 [10](10-frontend-to-fullstack.md) 的「就业倒推」12 周周计划配合本篇的验收标准，流程看 [09](09-enterprise-workflow.md)，排障 SOP 看 [11](11-on-the-job-playbook.md)。

一条总纲贯穿六阶：**后端复杂度来自状态跨请求持久化 + 多方并发访问 + 故障必须可恢复**。每一阶其实都在多回答一层「状态、并发、故障」带来的问题。

## 六级能力标志

| 阶 | 能力标志 | 主要知识点 | 核心原理 | 毕业标准 |
|---|---|---|---|---|
| 0 | **能跑** | SDK / csproj / CLI / 配置源 / OpenAPI / 健康检查 | 编译与运行分离、组合根、配置优先级、fail-fast | 能启动、能复现异常路径、能说清每个端点用途 |
| 1 | **能读** | HTTP 语义、路由、模型绑定、中间件管道、DI 生命周期、分层 | 管道顺序即执行顺序、Scoped 与囚徒依赖、契约与存储解耦 | 能对着一个请求逐层说出「这行代码属于哪层、为什么」 |
| 2 | **能改** | DTO、校验注解、延迟执行、投影、变更跟踪、取消令牌、业务结果、状态码 | 三层校验、工作单元、延迟执行、不用异常做流程控制 | 能独立加一个接口/参数，并写出边界用例 |
| 3 | **能设计** | 事务边界、乐观并发、软删除、索引、分页策略、幂等、API 版本 | ACID 与隔离级别、丢失更新、expand-contract、幂等三层防线 | 能给出方案取舍说明：为什么选它、代价是什么 |
| 4 | **能兜底** | ProblemDetails、traceId、日志、健康检查、超时重试熔断、限流、密钥 | 故障可恢复、环境差异脱敏、观测三支柱、雪崩效应 | 能独立定位并解释一个被注入的故障 |
| 5 | **能交付** | 集成测试、CI/CD、容器化、配置外置、迁移入流水线、JWT、优雅停机 | 测试金字塔、不可变基础设施、回归网、发布与回滚兼容 | 一条命令完成 build + test + run，改代码有回归网 |

难度不在「记住多少名词」，而在**能回答到第几层为什么**：0~1 阶回答「是什么」，2~3 阶回答「为什么这样设计」，4~5 阶回答「出事时会怎样、怎么恢复」。

---

## 阶 0 · 能跑（环境、启动与验证）

**目标**：把项目从源码变成可访问的服务，并知道「启动失败常见在哪」。

**知识点与原理**
- **SDK / 目标框架 TFM / csproj**：SDK 决定默认编译项与 MSBuild 目标，`net10.0` 决定可用的 API 与运行时；`dotnet build` 产 IL 到 `bin/`，`dotnet run` 才启动宿主——**编译与运行是两件事**。
- **dotnet CLI 与 MSB1011**：目录里有多个 `.slnx` / `.csproj` 时无参数 build 不知道选哪个，必须显式 `dotnet build Tracker.csproj`。
- **配置源叠加**：`appsettings.json` → `appsettings.{环境}.json` → 环境变量 → 命令行，后者覆盖前者。所以**换环境不必改文件**（`ConnectionStrings__Tracker` 用双下划线表示层级）。
- **组合根与 fail-fast**：只有 `Program.cs` 负责装配；连接串用 `?? throw` 让缺配置在**启动时**就炸，而不是半夜某个接口才炸。
- **OpenAPI / Swagger / 健康检查**：机器可读契约与运维探针，先验证它们能避免"业务接口报错却以为是代码问题"。

**在项目里看**：`Program.cs`（builder / app 两阶段）、`Tracker.csproj`、`Properties/launchSettings.json`（按用户要求不改，只读）、[README](README.md) 的「快速开始」。

**动手**
1. `dotnet build Tracker.csproj` → 观察 0 警告 0 错误；再故意不带项目名执行一次，理解 MSB1011。
2. `dotnet run --project Tracker.csproj --launch-profile https`，依次访问 `/health`、`/api/db/test`、`/openapi/v1.json`、`/api/products`。
3. 用环境变量把连接串指向不可达实例（不改任何文件），再访问 `/api/products` 与 `/health`，观察 500 `application/problem+json` 与 503。
4. 在 `/openapi/v1.json` 里数出端点数量与每个路径支持的方法，和 [03](03-api-and-data.md) 的清单对上。

**验收**：能不看文档说出 5 个探活/文档端点的用途；能解释「为什么环境变量能覆盖 json 配置」；能复现异常路径且知道去哪看日志。

**常见坑**：本机能连库但换机器不行（连接串在被 gitignore 的开发配置里）；`dotnet ef` 不识别（缺 `.config/dotnet-tools.json`）；浏览器提示证书不受信任（开发证书未 trust，命令行用 `curl -k`）；`http` profile 的 `applicationUrl` 写成了 `swagger`，所以只用 `https` profile。

---

## 阶 1 · 能读（一次请求的完整链路）

**目标**：拿到任意一个接口，能在代码里从头走到尾，并说出每一层的职责边界。

**知识点与原理**
- **HTTP 方法语义**：GET 安全且幂等、PUT/DELETE 幂等、POST 不幂等——这决定了「重复提交会不会出事」（[05](05-backend-knowledge-map.md) 病例 2）。
- **路由与路由约束**：`[Route]` + `{id:int}` 在**进入方法前**挡掉非法参数，所以 `/api/WorkItems/abc` 是 404 而不是 500。
- **模型绑定与序列化**：`[ApiController]` 把 JSON 绑定成 DTO，并处理大小写、日期、内容协商。
- **中间件管道**：注册顺序 = 执行顺序，任一环可短路。`UseExceptionHandler` 在最外层才能兜住后面所有异常；`UseCors` 必须在端点映射之前才能处理预检。
- **DI 生命周期**：`AddDbContext` 与 Service 都是 Scoped（每请求一个实例）；Singleton 抓 Scoped 就是 **Captive Dependency**，隐式提升生命周期导致串数据。
- **分层与依赖方向**：`Controllers → Services → Data/Model`，`Dtos` 被共同引用；Service 不引用 MVC。

**在项目里看**：[01](01-architecture.md) 的请求链路与 DI 生命周期、`Program.cs` 的 app 阶段、`Controllers/*.cs`、`Services/BusinessResults.cs`。

**动手**
1. 选 `GET /api/products`，在纸上画出「浏览器 → 管道 → 控制器 → Service → DbContext → SQL Server → 原路返回」，标出每层对应的具体文件。
2. 找出链路里每一处「可以短路」的位置（异常处理器、HTTPS 重定向、CORS 预检、自动 400、授权），说明各自返回什么。
3. 临时把 `UseCors` 挪到 `MapControllers` 之后（改完要还原），观察预检失败，理解顺序的语义。
4. 回答：`DbContext` 为什么不能是 Singleton？如果 Service 改成 Singleton 会怎样？

**验收**：能不看资料复述请求链路并指出 3 个以上「为什么这层不能干那层的事」（例如 Service 不返回 `IActionResult`）。

**常见坑**：把中间件当"拦截器数组"以为可以随意换序；以为 `[ApiController]` 只是标记（它还负责自动 400、绑定源推断、ProblemDetails）；以为 `UseAuthorization()` 写了就等于有鉴权（当前**空跑**，见 README 已知工程项）。

---

## 阶 2 · 能改（照着现有写法加功能）

**目标**：独立新增一个接口或参数，改动落在正确的层，并自带边界用例。

**知识点与原理**
- **三层校验**：编译期 `Nullable` / `required` → HTTP 层 `[ApiController]` + DataAnnotations（进方法前 400）→ 业务层 `Trim` / 价格位数 / 查重。分层是为了**每层拦不同来源的错误**。
- **DTO 用 `record`、实体用 `class`**：record 只读 + 按值相等，适合不可变契约；实体需要可变 + 按引用相等才能配合变更跟踪。
- **`IQueryable` 延迟执行**：`Where` / `OrderBy` / `Select` 只构造表达式树，到 `ToListAsync` 才翻译成一条 SQL。所以条件能按需组合，且筛选发生在**数据库**而非内存。
- **投影与 `AsNoTracking`**：只读查询跳过快照开销并只取需要的列；更新查询故意不加，才能靠原始值快照只 `UPDATE` 变化的列。
- **变更跟踪与工作单元**：`Add` / 改属性 / `Remove` 只改内存状态，`SaveChangesAsync` 是唯一提交点（事务内生成 SQL、回填自增 Id），所以 `CreatedAtAction` 必须在它之后。
- **`CancellationToken`**：框架用 `RequestAborted` 自动填，客户端断开时数据库查询也取消。
- **业务结果而非异常**：可预期结论用 enum + record，控制器翻译成 201/400/409/404；异常只留给真正的故障。

**在项目里看**：[02](02-concepts.md) 的三层校验 / 变更跟踪 / DTO 与 record / async、`Dtos/*.cs`、`Services/ProductService.cs`、`Controllers/ProductsController.cs`、`Data/SqlServerErrors.cs`。

**动手**（对应 [04](04-roadmap-and-practice.md) 的 L1）
1. 给两个列表加分页（**已落地**）：新建 `Dtos/PagedResult.cs`（含 `PagedResult<T>` / `PaginationQuery` / `PaginationLimits`）→ `Services/` 两个 `ListAsync` 加参数与 `CountAsync` → `Controllers/` 传入参数。**三层各改一点，正好练依赖方向**。
2. 加 `pageSize` 上限与 `page` 边界校验，放在哪一层？说明理由。
3. 给 `ProductRequest` 加一条 `[RegularExpression]` 或 `[Range]`，用非法输入验证 400 的响应结构。
4. 加一个 `GET /api/products/{id}` 之外的筛选参数（如 `minPrice`），确保 `Where` 下推到 SQL 而不是 `ToListAsync` 之后。

**验收**：`pageSize=1` 翻两页不出现重复 `Id`（稳定排序）；`page=999` 返回空数组；`pageSize=999999` 被挡；OpenAPI 文档出现新参数与新响应结构；编译 0 警告 0 错误 + 实跑冒烟。

**已落地实测**：三层各改一点——`Dtos/PagedResult.cs`（`PaginationLimits` 上限常量、`PaginationQuery`、`PagedResult<T>`）、两个 `Service.ListAsync`（`CountAsync` + `OrderBy(Id)` + `Skip/Take` + `Select` 投影 + 防御性归一化）、两个 `Controller.List`（`[FromQuery]` 绑定 + `ActionResult<PagedResult<T>>`）。实测 `pageSize=1` 翻页得到 Id `[1]` / `[2]` / `[]` 无重复，`page=999` 空数组但 `totalCount` 仍为真实总数，`keyword` 与分页叠加时 `WHERE` 下推到 SQL，7 种非法参数全部 400 ProblemDetails，OpenAPI 出现 `page`/`pageSize` 与 `PagedResultOf*` schema。另发现并修复一个真实契约瑕疵：OpenAPI 默认按 .NET 属性名输出 `Page`/`PageSize`，用 `[property: FromQuery(Name=...)]` 统一为小写，使文档与实际 URL 一致。

**常见坑**：`ToListAsync` 写在 `Skip` 之前（内存分页）；忘记稳定排序导致翻页重复/漏行；一个列表接口发两条 SQL 却没意识到；把分页校验写进控制器（业务规则应下沉）；用异常表达「SKU 已存在」。

---

## 阶 3 · 能设计（自己选方案并说清代价）

**目标**：拿到一个模糊需求，先产出**设计说明**再写代码，说明里必须写「为什么选它、代价是什么、什么时候该换」。

**知识点与原理**
- **事务边界与 ACID / 隔离级别**：一个 `DbContext` 一次 `SaveChangesAsync` 是隐式事务；跨库跨服务没有本地事务，才需要 Outbox / Saga / 补偿与最终一致。隔离级别决定脏读、不可重复读、幻读是否可能出现。
- **乐观并发与丢失更新**：`rowversion` 进 `WHERE`，影响 0 行即 `DbUpdateConcurrencyException`；必须用 `If-Match` 版本覆盖 `OriginalValue` 才挡得住跨请求覆盖；冲突返回 412（条件请求前提失效），冲突频繁才考虑悲观锁。取舍：乐观锁不阻塞但要处理提示与合并，悲观锁简单但降并发。
- **幂等的三层防线**：HTTP 方法语义 → 业务唯一键 / Idempotency-Key 去重表 → **数据库唯一约束**（最后且必须的防线，因为应用层"先查再插"有竞态）。
- **索引与执行计划**：按 `WHERE` / `ORDER BY` 建索引；覆盖索引避免回表；索引加快读但拖慢写、占空间。
- **分页策略**：offset 简单但深分页慢，keyset（游标）稳定但不支持随机跳页。
- **expand-contract**：数据库破坏性变更先加兼容列双写 → 灰度 → 再删旧列，保证新旧版本实例共存、可回滚。
- **软删除 / 审计字段**：用全局查询过滤器统一附加条件，避免每个查询都手写 `!IsDeleted`。

**在项目里看**：`Data/AppDbContext.cs`（唯一索引、`HasPrecision`、`IsRowVersion()`）、`Services/ProductService.cs`（查重 + 错误号转 409）、`Services/WorkItemService.cs`（`OriginalValue` 覆盖）、`Controllers/WorkItemsController.cs`（ETag / If-Match）、[08](08-optimistic-concurrency.md)（完整设计决策记录）、[05](05-backend-knowledge-map.md) 病例 2/3/4/11/12/17。

**动手**
1. ~~为 `Product` 设计乐观并发~~ **已完成（本阶落地样本）**：改为给 `WorkItem` 做，产出 [08](08-optimistic-concurrency.md) 设计说明（加什么列、EF 怎么配、抛什么异常、返回什么码、前端怎么处理）后再落码并配迁移；下一步可把同一套做法迁移到 `Product` 作为独立练习。
2. 设计「批量导入商品」：列出你的方案（分批 `SaveChanges` vs 批量 API、事务边界、失败时留多少数据、重复 SKU 怎么处理、如何幂等），并写出至少两个备选项与不选的理由。
3. 给列表加 `status` 字段，用 expand-contract 步骤写清「发布顺序」（先加可空列 → 双写 → 回填 → 收紧 → 删旧），说明每一步为什么不能跳过。

**验收**：设计说明里出现「代价」「触发条件」「回滚方式」三个词；能用 [05](05-backend-knowledge-map.md) 成熟度矩阵判断这个技术是不是 `[规模触发]`（现在加是否属于过度设计）。

**已落地实测（本阶完成）**：先产出 [08-optimistic-concurrency.md](08-optimistic-concurrency.md)，明确写出代价（破坏性契约变更、前端要维护版本、不自动合并）、触发条件（多主体编辑跨请求长事务）、回滚方式（库 `database update <上一版>` → 迁移代码与快照 → 应用代码三层同步），再落码：实体 `RowVersion` + `IsRowVersion()` + 第 5 次迁移 + `ConcurrencyToken` + Service 覆盖 `OriginalValue` + 控制器 ETag/If-Match/428/412。实测 `v1` PUT 得 204 与新 `v2` ETag，再用 `v1` PUT 确定性复现 412 且内容未被覆盖；缺 `If-Match` 428、弱标签 400、`*` 428；OpenAPI 出现 `If-Match` 头参数。改代码时还踩到 `MSB3021`（运行中服务锁住 `Tracker.exe`），先停服务再编译即解 —— 这本身就是「能设计」也要懂工程约束的一课。

**常见坑**：一上来就加缓存/消息队列/分布式锁（没有触发条件）；以为"先查再插"能防重复；删列不做双写灰度；方案里只写优点不写代价；**只配 `IsRowVersion()` 却忘了用客户端版本覆盖 `OriginalValue`**（`WHERE` 用的是刚读到的值，跨请求覆盖一点没挡住）；只改代码不生成迁移导致模型漂移。

---

## 阶 4 · 能兜底（排障、观测与弹性）

**目标**：系统出事时，能靠日志与契约定位，而不是靠猜；并知道怎么让故障不扩散。

**知识点与原理**
- **统一错误契约**：`IExceptionHandler` + `IProblemDetailsService` 让所有失败都是 `application/problem+json`；开发环境带 `detail` / `exceptionType`，生产只给 `traceId` 以免泄漏 SQL、连接串、类名。
- **traceId 与结构化日志**：`HttpContext.TraceIdentifier` 把用户反馈与服务端日志关联；异常被 catch 后吞掉、级别滥用、无结构，是"查不到日志"的三大根因。
- **观测三支柱**：日志（发生了什么）、指标（多严重）、追踪（卡在哪）；健康检查要区分 liveness（进程活着）与 readiness（依赖就绪）——数据库挂了重启应用毫无帮助，应摘流量。
- **弹性顺序不能反**：超时预算 → 指数退避 + 抖动重试 → 熔断 → 舱壁隔离 → 降级。没有超时的重试等于加倍等待，立即同步重试会放大洪峰。
- **限流与密钥管理**：限流挡在应用之外更省资源；密钥用环境变量/密钥保管库并支持轮换，本机开发配置被 gitignore。

**在项目里看**：`Middleware/GlobalExceptionHandler.cs`、`Diagnostics/DatabaseHealthCheck.cs`、`Program.cs`（`AddProblemDetails` / `AddExceptionHandler` / `AddHealthChecks` / `AddCors`）、[02](02-concepts.md) 的 ProblemDetails 实测、[05](05-backend-knowledge-map.md) 病例 7/10/13/14/15。

**动手**
1. 用环境变量指向不可达实例复现 500，从控制台日志里找出 `traceId` 与完整堆栈，再确认**响应体里没有堆栈**。
2. 写一份「故障排查 runbook」：用户报 500 → 拿 traceId → 查日志级别与异常类型 → 判断是配置/网络、数据库约束还是业务代码 → 对应处理。
3. 给某个端点加限流（.NET 内置 `AddRateLimiter`），验证超阈值返回 429，并说明为什么限流要放在管道靠前位置。
4. 讨论：如果给 `Program.cs` 的下游调用加重试，超时、重试、熔断三者顺序应该怎样？为什么？

**验收**：能独立定位一个被注入的故障并写出根因；能解释「为什么 `/health` 在数据库不可用时是 503 而不是让进程重启」。

**常见坑**：生产环境返回堆栈；把可预期 400 打成 Error 级日志造成告警疲劳；探测器自己抛异常导致健康检查也变 500；`AllowAnyOrigin()` 配合凭证（规范禁止）。

---

## 阶 5 · 能交付（测试、发布与回归网）

**目标**：把「我本机是好的」变成「任何人克隆下来都能重复验证」。

**知识点与原理**
- **测试金字塔**：单元测试测规则（快、隔离），集成测试从 `Program.cs` 启动**真实管道**，覆盖路由、模型绑定、校验、序列化——比单元测试更接近真实调用。
- **`WebApplicationFactory` / Testcontainers**：测试宿主可替换配置与依赖；测试数据库必须**隔离**（独立库 / 容器 / 事务回滚），否则会污染开发数据。
- **CI/CD 与不可变基础设施**：构建 → 测试 → 迁移 → 部署；配置外置（环境变量注入），镜像不随环境变化。
- **迁移入流水线 + 优雅停机**：发布顺序要保证代码与库结构兼容；停机前停止接新、等在途请求完成再退出。
- **认证授权三件套**：`AddAuthentication` 注册方案 → 策略 → `UseAuthentication` 在 `UseAuthorization` 之前；只加 `[Authorize]` 不注册方案会启动报错。
- **契约测试 / 金丝雀 / 特性开关**：以 OpenAPI 为契约卡住破坏性变更，小流量验证并保留回滚能力。

**在项目里看**：[04](04-roadmap-and-practice.md) 的 L3/L4、[05](05-backend-knowledge-map.md) 病例 17、README 的「项目约定」。

**动手**
1. 新建 `Tests/` 项目，用 `WebApplicationFactory` 写 2 个集成测试（GET 列表 200、POST 非法输入 400），确保运行后开发库数据不变。
2. 写一份 CI 配置（build → test → 可选迁移），一条命令跑通。
3. 写 `Dockerfile` 并确认连接串由环境变量注入、不写进镜像。
4. 给写操作加 `[Authorize]`：补齐 `AddAuthentication` + 策略，验证无令牌 401、有效令牌 200/201。

**验收**：一条命令完成 build + test + run；改动任意一层后测试能给出明确失败信号；能说清「发布到一半发现新代码不兼容旧表结构」的回滚步骤。

**常见坑**：测试直接连开发库；连接串写死导致测试宿主无法替换；只加 `[Authorize]` 不注册方案；把迁移步骤忘在流水线之外；令牌密钥硬编码。

---

## 毕业课题：独立走完一个需求

给自己出一个真实需求，例如：**「给 WorkItem 增加状态（待办/进行中/完成），支持按状态筛选 + 分页 + 状态流转校验，且不允许回退到待办」**。

按七步产出，每一步都写「为什么」：

1. **契约设计**：请求/响应 DTO 长什么样、状态码怎么选、会不会破坏现有客户端 → 原理：契约与存储解耦、向后兼容；
2. **分层落码**：`Dtos/` / `Services/` / `Controllers/` 各改什么，依赖方向是否保持 → 原理：层次不倒挂、业务结果不含 HTTP；
3. **校验**：三层分别拦什么，注解表达不了的规则放哪 → 原理：纵深防御；
4. **迁移**：`OnModelCreating` 与快照一致性、是否需要双写灰度 → 原理：代码模型与库结构不能漂移；
5. **测试**：单元测规则、集成测真实管道、数据库隔离 → 原理：回归网；
6. **两级验证**：编译 0 警告 0 错误 + 实跑冒烟，且不往开发库写测试数据 → 项目约定；
7. **排障预案**：可能出什么错、靠什么日志与 traceId 定位、怎么回滚 → 原理：故障可恢复。

**毕业标准**：不靠照抄现有文件，能独立完成，并能向别人解释每个决策的理由与代价。这时你已经从"看得懂"走到"能负责"。

## 能力矩阵与文档索引

| 阶 | 主读 | 配套章节 | 项目文件 | 05 病例 |
|---|---|---|---|---|
| 0 | [README](README.md) | [01](01-architecture.md) 两阶段 | `Program.cs`、`Tracker.csproj` | 14 |
| 1 | [01](01-architecture.md) | [07](07-fundamentals.md) B / D | `Program.cs`、`Controllers/` | 8、9 |
| 2 | [02](02-concepts.md) | [03](03-api-and-data.md)、[07](07-fundamentals.md) A | `Dtos/`、`Services/`、`Data/` | 1、2、16 |
| 3 | [08](08-optimistic-concurrency.md) + [05](05-backend-knowledge-map.md) 二、三 | [04](04-roadmap-and-practice.md) L1.5 | `Data/AppDbContext.cs`、`Model/WorkItem.cs`、`Migrations/`、`Services/WorkItemService.cs` | 3、4、11、12、17 |
| 4 | [02](02-concepts.md) 后半 | [05](05-backend-knowledge-map.md) 四、六 | `Middleware/`、`Diagnostics/` | 7、10、13、14、15 |
| 5 | [04](04-roadmap-and-practice.md) L3/L4 | [05](05-backend-knowledge-map.md) K / L | 全项目 | 17、18 |

## 训练节奏建议

- **一次只推进一阶**，每阶以「动手 + 验收」结束，不要跳阶；跳阶的典型症状是能看懂代码但一改就报错、或能改但说不出为什么。
- 每做完一阶，回到 [05](05-backend-knowledge-map.md) 的**三档自检**（能改 / 能设计 / 能兜底）给自己定位。
- 阶 3 的样板是 [08](08-optimistic-concurrency.md)：先有设计说明（代价 / 触发条件 / 回滚方式）再有代码与迁移，想练「能设计」就照这个格式写自己的方案。
- 每次改动遵守 [README](README.md) 的七条项目约定，尤其：不改本机配置、改库结构必配迁移、保持依赖方向、沿用「是什么 + 为什么」注释、两级验证、改代码前先停服务。
- 遇到不懂的名词查 [05](05-backend-knowledge-map.md)（解决什么问题），遇到不懂的语法/协议/机制查 [07](07-fundamentals.md)（是什么 + 为什么存在）。
