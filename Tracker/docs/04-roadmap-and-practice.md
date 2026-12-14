# 04 · 演进路线与动手练习

> 本篇讲「**项目本身**下一步加什么功能」。如果目标是「真实企业怎么干活、怎么从前端转全栈上岗」，看 B 组：[09](09-enterprise-workflow.md) 流程、[10](10-frontend-to-fullstack.md) 路径、[11](11-on-the-job-playbook.md) 问题处理。

## 什么叫"小而全"

关键区分：**业务功能小，架构骨架不小**。

- **业务小**：两张表、11 个端点、CRUD 与少量业务规则；
- **架构全**：分层（Controllers / Services / Dtos / Data / Model）、横切层（Middleware / Diagnostics）、统一错误契约、CORS、健康检查、依赖注入、迁移、OpenAPI、分页与乐观并发，每层都有真实代码而非空目录；
- **可扩充**：每层只保留一个能跑起来的最小样本，后续加功能是「照着现有写法加」。

判断何时引入新抽象的标准是**复用需求是否被触发**：同一业务规则被多个入口复用、或出现跨多表事务时，才继续加层。不因为"专业项目应该有"而堆砌 Repository、AutoMapper、MediatR、CQRS。

## 四阶段蓝图（当前进度）

| 阶段 | 补什么 | 状态 | 要理解的原理 |
|---|---|---|---|
| 0 · 最小全栈闭环 | 控制器 / DTO / 三层校验 / DbContext / 迁移 / OpenAPI / 全量原理注释 | **已完成** | 见 [01](01-architecture.md)、[02](02-concepts.md) |
| 1 · 工程化底座 | 全局异常处理 + ProblemDetails、健康检查、CORS、结构化日志、`.editorconfig`、Service 层与独立契约层 | **已完成** | 统一错误契约、中间件顺序、跨域预检、Captive Dependency、层次不倒挂 |
| 2 · 业务能力 | 分页、乐观并发（rowVersion）、软删除、显式事务、可能的领域服务拆分 | **分页 + 乐观并发已完成**，其余待做 | Skip/Take 需稳定排序、并发令牌解决丢失更新、`OriginalValue`、事务边界 |
| 3 · 安全与交付 | JWT 认证授权、集成测试、CI、容器化、API 版本 | 待做 | 认证要补注册与策略（不只是加中间件）、测试用隔离数据库 |

阶段 1 已经把"架构骨架"立起来了，所以接下来的扩充是**在既有层次里加功能**，而不是再搭架构。推荐顺序 **2 → 3**；乐观并发是阶段 2 的最后一块，也是 [06](06-learning-path.md) 阶 3「能设计」的落地样本，完整设计决策见 [08-optimistic-concurrency.md](08-optimistic-concurrency.md)。

想系统看清「每个技术名词解决什么真实问题、什么时候该引入」，见 [05-backend-knowledge-map.md](05-backend-knowledge-map.md)：名词速查表 + 18 个实战病例 + 成熟度矩阵，可当检索手册用。

## 已落地的架构决策（回顾原理）

| 决策 | 落在哪里 | 为什么 |
|---|---|---|
| 独立契约层 | `Dtos/` | 契约被前端、OpenAPI、接口层、业务层共同引用，不该藏实现文件里 |
| 业务层不引用 MVC | `Services/` + `BusinessResults.cs` | 业务结论用 enum + record 表达，控制器翻译成状态码，层次不倒挂 |
| Service 注册为 Scoped | `Program.cs` | 与 Scoped 的 `DbContext` 对齐，避免 Captive Dependency |
| 全局异常兜底 | `Middleware/GlobalExceptionHandler.cs` | `IExceptionHandler` + `ProblemDetails`，开发环境带细节、生产只给 traceId |
| 健康检查双视角 | `Diagnostics/DatabaseHealthCheck.cs` + `/api/db/test` | 一个给机器（readiness），一个给人排障 |
| CORS 指定来源 | `Program.cs` 的 `frontend` 策略 | 预检 OPTIONS 要被策略处理；不用 `AllowAnyOrigin()` |
| 管道顺序 | `Program.cs` app 阶段 | `UseExceptionHandler` 最外层，`UseCors` 在端点映射之前 |
| 并发令牌由数据库生成 | `AppDbContext` 的 `IsRowVersion()` | 正确性不依赖应用代码；漏写一行 `++` 不会让保护失效 |
| 版本走 HTTP 头而非 body | `Controllers/WorkItemsController.cs` | ETag/If-Match 是标准条件请求语义，前端与网关原生认识 |
| 编解码收在契约层 | `Dtos/ConcurrencyToken.cs` | Service 与 Controller 共用一套 Base64 / 强 ETag 规则，避免格式漂移 |
| 代码 / 快照 / 库一起进退 | `Migrations/*_WorkItemRowVersion.cs` | 改 `OnModelCreating` 不配迁移会模型漂移；回滚必须三层同步 |

## 动手练习清单（按难度递进）

每项按「目标 → 改哪里 → 原理 → 验收」组织，一次只做一项，做完按 [README](README.md) 的约定做两级验证。若还不清楚自己在整体学习路径的哪一阶、或需要补基础原理，先读 [06-learning-path.md](06-learning-path.md) 与 [07-fundamentals.md](07-fundamentals.md)。

### L1 · 给列表加分页（**已完成**，最贴前端经验）

- **目标**：`GET /api/products?page=1&pageSize=20` 返回当前页并让调用方知道总数；`WorkItems` 同样处理。
- **改哪里**：`Dtos/` 新增 `PagedResult.cs`（`PaginationLimits` / `PaginationQuery` / `PagedResult<T>`），`Services/` 两个 `ListAsync` 加参数，`Controllers/` 两个 `List` 传入参数。三层各改一点，正好练"依赖方向"。
- **原理**：`Skip` / `Take` 翻译成 `OFFSET` / `FETCH`；**必须先稳定排序**（`OrderBy(Id)`）否则翻页可能重复或漏行；总数要单独 `CountAsync`，一个列表接口会发两条 SQL；`page` / `pageSize` 需要边界校验与上限，防止一次拉全表。
- **验收**：`pageSize=1` 翻两页不出现重复 `Id`；`page=999` 返回空数组；OpenAPI 文档出现新参数与新响应结构。
- **常见坑**：把 `ToListAsync` 写在 `Skip` 之前（变成内存分页）；忘记校验负数；让 OpenAPI 参数名与 URL 约定大小写不一致。

**实现与实测**：上限常量 `PaginationLimits.MaxPageSize = 100` 是单一真相源，同时供 `[Range]` 注解与 Service 的 `Math.Clamp` 使用；Service 收纯 `int` 不引用 MVC；`[property: FromQuery(Name=...)]` 把 OpenAPI 参数名统一成小写 `page` / `pageSize`。实测翻页 Id 为 `[1]` / `[2]` / `[]` 无重复，`page=999` 空数组但 `totalCount` 仍为真实总数，`keyword` 叠加时 `WHERE` 下推到 SQL，7 种非法参数（`page=0` / `-1` / 非整数、`pageSize=0` / `101` / `999999` / 非整数）全部 400 ProblemDetails，OpenAPI 出现 `PagedResultOfProductResponse` / `PagedResultOfWorkItemResponse` schema。改动仅限 5 个源文件，未改本机配置与数据库结构、未执行写操作。

### L1.5 · 乐观并发 + 配套迁移（**已完成**，阶 3 设计级练习）

- **目标**：让 `PUT` / `DELETE` 只能基于客户端看到的最新版本提交，杜绝静默覆盖（丢失更新）。
- **改哪里**：`Model/` 加 `RowVersion` → `Data/AppDbContext.cs` 用 `IsRowVersion()` → `Dtos/` 加 `version` 与 `ConcurrencyToken` → `Services/` 覆盖 `OriginalValue` 并把 `DbUpdateConcurrencyException` 翻成业务结论 → `Controllers/` 实现 `ETag` / `If-Match` / 428 / 412 → `dotnet ef migrations add` + `database update`。**五层各改一点，再加一个迁移**，是练依赖方向与迁移配套最完整的一次。
- **原理**：`rowversion` 由数据库自动维护，EF Core 把它作为并发令牌追加进 `UPDATE`/`DELETE` 的 `WHERE`；**必须用 `If-Match` 的版本覆盖 `OriginalValue`**，否则 `WHERE` 用的是"刚从库里读到的值"，跨请求覆盖一点没挡住。428 = 缺前提、412 = 前提失效、400 = 前提格式非法。
- **验收**：GET 有强 `ETag` 与 `version`；正常 PUT 返回 204 且 `ETag` 改变；用过期版本再 PUT 确定性复现 412 且内容未被覆盖；DELETE 同样语义；OpenAPI 声明 `If-Match` 头参数；迁移与快照一致、数据库已应用。
- **常见坑**：忘了覆盖 `OriginalValue`（保护形同虚设）；把版本塞进 body 自造字段；只改代码不生成迁移（模型漂移、启动报 `Invalid column name`）；冲突返回 500（异常该在 Service 层翻成业务结论）；改代码时服务还在跑（`MSB3021` 文件锁）。
- **先写设计说明**：本练习要求先产出「代价 / 触发条件 / 回滚方式」，见 [08-optimistic-concurrency.md](08-optimistic-concurrency.md)，再动手落码。

**实现与实测**：生成 `20261212093242_WorkItemRowVersion`（SQL 为 `ALTER TABLE [dbo].[WorkItem] ADD [RowVersion] rowversion NULL`，无数据回填），已 `database update`，5 个迁移全部应用。实测 `v1=AAAAAAABIRg=` → PUT 204 且新 `ETag: "AAAAAAABIRk="` → 用 `v1` 再 PUT 返回 412 且标题未被覆盖；DELETE 用过期版 412、用当前版 204。缺失 `If-Match` / `*` 为 428，弱标签 / 无引号 / 非法 Base64 / 多值为 400，428/412 均为带 `traceId` 的 ProblemDetails。用 `[FromHeader(Name="If-Match")]` 让 OpenAPI 自描述该头参数（标为可选，实际必需由 428 表达）。验证只操作自建的临时记录并在结束前删除，原有数据未改动。

### L2 · 前端联调页面

- **目标**：从本地前端页面用 `fetch` 调通 `GET /api/products`，并验证预检请求。
- **改哪里**：新建前端页面（Vite 或单个 html），后端 CORS 策略已在 `Program.cs`，来源可用 `Cors:AllowedOrigins` 覆盖。
- **原理**：同源策略只约束浏览器；带自定义头或非简单请求会先发 `OPTIONS` 预检；策略要指明来源、方法、头。
- **验收**：浏览器 Network 面板能看到 `OPTIONS` 与实际请求，控制台无 CORS 报错；进一步在编辑页保存 `version` 并在 412 时提示"数据已被他人修改"。
- **常见坑**：只加 `AddCors` 忘了 `UseCors`；中间件顺序不对导致预检被重定向或授权层挡掉；前端把 `ETag` 当成 JSON 字段用。

### L3 · 集成测试

- **目标**：测试 `GET /api/products` 与 `POST /api/products` 的状态码和响应结构；把「旧 ETag 再 PUT → 412」写成确定性回归用例。
- **改哪里**：新建 `Tests/` 项目、加入 `Tracker.slnx`。
- **原理**：集成测试从 `Program.cs` 启动真实管道，覆盖路由、模型绑定、校验、序列化，比单元测试更接近真实调用；测试数据库必须隔离（内存库、独立库或事务回滚），否则会污染开发数据。
- **验收**：`dotnet test` 通过，且运行后开发库数据不变。
- **常见坑**：测试直接连开发库；把连接串写死导致测试宿主无法替换；用多线程"碰运气"复现并发，应改用串行过期版本的确定性手法（见 [08](08-optimistic-concurrency.md) 第 9 节）。

### L4 · JWT 认证授权（阶段 3）

- **目标**：给写操作加 `[Authorize]`，未带令牌返回 401。
- **改哪里**：`Program.cs` 注册 `AddAuthentication` 与策略、`Controllers/` 加特性；密钥用配置或环境变量，不要写进代码库。
- **原理**：`UseAuthorization()` 目前空跑，认证要补**注册 + 方案 + 策略**，不只是加中间件；`AddAuthentication` 决定如何解析令牌，`UseAuthentication` 必须放在 `UseAuthorization` 之前。
- **验收**：无令牌 401、有效令牌 200/201；OpenAPI 文档体现安全要求。
- **常见坑**：只加 `[Authorize]` 不注册方案（会启动时报错）；令牌密钥硬编码。

## 扩充时的工程约定

1. **不改本机配置**：`appsettings*.json`、`launchSettings.json` 保持原样；新配置项优先用代码默认值 + 可选覆盖，避免"必须改配置才能跑"。
2. **改数据库结构必须配迁移**：`OnModelCreating`、`Migrations/` 快照与真实库保持一致；不在自动生成文件里手写注释。
3. **保持依赖方向**：业务规则放 `Services/`，HTTP 语义留在 `Controllers/`，Service 不引用 MVC、不返回 `IActionResult`。
4. **沿用同规格注释**：新代码除说明「是什么」，必须写「为什么」——生命周期选择、是否 `AsNoTracking`、状态码理由、异常过滤器等。
5. **两级验证**：`dotnet build Tracker.csproj` → 实跑冒烟（`/health`、`/api/db/test`、`/openapi/v1.json`、两个列表接口）。尽量不写库；确需写操作时只操作自建临时记录并清理。异常路径可用环境变量 `ConnectionStrings__Tracker` 指向不可达实例来触发，无需改文件。
6. **改代码前先停服务**：运行中的 `Tracker.exe` 锁住 `bin/` 输出会触发 `MSB3021/MSB3027`。
7. **保持业务小**：每次扩充后回头检查是否还能一句话说清每个目录的职责。
