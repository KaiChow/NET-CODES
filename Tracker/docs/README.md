# Tracker 文档导航

## 这个项目是什么

一个 **ASP.NET Core Web API**（C# / .NET 10 / EF Core 10 / SQL Server）实战项目，定位是**专业标准、小而全、可继续扩充**的全栈学习载体。

关键区分：**业务功能小，架构骨架不小**。

- **业务小**：只有两张表、11 个接口、CRUD 与少量业务规则，没有前端页面、没有登录、没有复杂领域逻辑；
- **架构全**：分层、契约层、业务层、横切中间件、健康检查、CORS、统一错误契约、依赖注入、迁移、OpenAPI、正确的 HTTP 语义、分页与乐观并发控制，一应俱全；
- **可扩充**：每层只保留一个能跑起来的最小样本，后续加功能是「照着现有写法加」，不是「从零设计架构」。

面向的读者是**前端转全栈的开发者**：文档大量使用前端概念做类比，并且始终回答两层问题——**是什么（知其然）** 和 **为什么这样设计（知其所以然）**。代码里的中文原理注释是第一手资料。

## 目录结构（架构骨架）

```text
Tracker/
├── Program.cs                  组合根：注册服务 + 组装中间件管道
├── Controllers/                接口层：URL、HTTP 方法、状态码翻译
│   ├── ProductsController.cs
│   ├── WorkItemsController.cs   ETag / If-Match / 428 / 412
│   └── DatabaseController.cs
├── Services/                   业务层：规则与数据访问编排（不引用 MVC）
│   ├── ProductService.cs
│   ├── WorkItemService.cs       含 OriginalValue 并发令牌处理
│   └── BusinessResults.cs      业务结论（enum + record），不含 HTTP 概念
├── Dtos/                       契约层：请求 / 响应 record + 校验注解
│   ├── ProductDtos.cs
│   ├── WorkItemDtos.cs          WorkItemResponse 带 version
│   ├── PagedResult.cs          分页契约：查询参数 + 响应信封 + 上限常量
│   └── ConcurrencyToken.cs     版本令牌编解码（byte[8] ↔ Base64 ↔ 强 ETag）
├── Data/
│   ├── AppDbContext.cs         Fluent API、IsRowVersion()、DbSet、模型元数据
│   └── SqlServerErrors.cs      错误号 → 语义判断
├── Model/                      实体 POCO（WorkItem 含 RowVersion）
├── Middleware/
│   └── GlobalExceptionHandler.cs   全局异常 → ProblemDetails
├── Diagnostics/
│   └── DatabaseHealthCheck.cs      /health 的探测器
├── Migrations/                 自动生成，只读（5 次迁移 + 模型快照）
├── Properties/                 本机启动配置
├── docs/                       项目自带教材（A 组项目原理 + B 组企业实战与上岗 + C 组知识版图 + 随手查手册）
├── .github/                    工程流程样例：PR 模板 + 最小 CI 工作流
├── .editorconfig               工程化格式约定
└── Tracker.csproj
```

依赖方向单向无环：`Controllers → Services → Data / Model`，`Dtos` 被接口层与业务层共同引用；`Middleware/` 与 `Diagnostics/` 是挂在管道上的横切关注点，不参与业务依赖。

## 阅读顺序

文档分三组，另有一份随手查手册，**目标不同，别混着看**：

### A 组 · 项目原理（回答"这个项目怎么跑、为什么这样设计"）

| 顺序 | 文档 | 解决什么问题 |
|---|---|---|
| 1 | [01-architecture.md](01-architecture.md) | 请求从浏览器到数据库再回来经过了什么；分层与依赖方向；管道顺序 |
| 2 | [02-concepts.md](02-concepts.md) | 前端概念映射到后端；DI、EF Core、校验、迁移、错误契约等核心原理 |
| 3 | [03-api-and-data.md](03-api-and-data.md) | 接口、DTO 校验、两张表、迁移演化、状态码与错误响应 |
| 4 | [04-roadmap-and-practice.md](04-roadmap-and-practice.md) | 后续扩充路线与可动手的练习清单 |
| 5 | [05-backend-knowledge-map.md](05-backend-knowledge-map.md) | 专业后端技术全景：名词速查、18 个真实开发病例、成熟度矩阵、反模式清单 |
| 6 | [06-learning-path.md](06-learning-path.md) | 从新手到实战的六阶训练路径：每阶的知识点、原理、项目落点、动手任务与验收 |
| 7 | [07-fundamentals.md](07-fundamentals.md) | 基础原理踏板：C# / HTTP / 数据库 / .NET 宿主 / 工程化，含最小术语表与常见报错速查 |
| 8 | [08-optimistic-concurrency.md](08-optimistic-concurrency.md) | 设计决策记录：乐观并发的代价 / 触发条件 / 回滚方式、`OriginalValue` 原理、迁移配套 |

> 分工：**05 是地图**（有哪些技术点、解决什么真实问题）、**06 是路线**（按什么顺序学、每阶怎么验收）、**07 是踏板**（读代码撞到不懂的名词回查是什么与为什么）。**08 是设计样本**：完整演示一次「先写设计说明再落码」，对应 06 的阶 3。

### B 组 · 企业实战与上岗（回答"真实公司里怎么干活、怎么从前端进得去后端岗"）

| 顺序 | 文档 | 解决什么问题 |
|---|---|---|
| 9 | [09-enterprise-workflow.md](09-enterprise-workflow.md) | **真实企业开发全流程**：练习项目与企业的差距、一个需求的一生（10 阶段）、Git/PR/Code Review 规范、环境与密钥、发布灰度回滚、监控 on-call、能力坐标 |
| 10 | [10-frontend-to-fullstack.md](10-frontend-to-fullstack.md) | **前端转全栈最短上岗路径**：能力账本、三条转岗路径、P0/P1/P2 优先级、12 周周计划、简历与面试题、入职第一个月、12 个常犯错误 |
| 11 | [11-on-the-job-playbook.md](11-on-the-job-playbook.md) | **真实问题处理手册**：排障 8 步、接需求 10 问、接口设计 checklist、18 类线上问题 SOP、变更与数据修复纪律、事故复盘模板 |
| 12 | [12-hands-on-knowledge.md](12-hands-on-knowledge.md) | **代码级实战知识点底座**：C#/.NET、宿主管道、EF Core、SQL Server 执行计划与诊断 SQL、HTTP 契约、可观测排障六大块，每条给最小可用代码/SQL + 原理 + 真实坑 + 验证；另含「加一个 X」标准动作配方与三档自检 |
| 13 | [13-backend-coverage-audit.md](13-backend-coverage-audit.md) | **覆盖审计**：以真实工作为准、不以本项目为准，14 个技术域的覆盖矩阵（讲透 / 提及未展开 / 缺失）、原理缺口专项、P0/P1/P2 优先级与引入触发条件 |
| 14 | [14-enterprise-tech-deep-dive.md](14-enterprise-tech-deep-dive.md) | **原理深潜**：把审计里的缺口按 §A~§J 十大块讲透机制（认证授权、可观测、安全、弹性算法、分布式基础、消息异步、数据并发、交付工程、API 进阶、架构模式），每条含「解决什么 → 机制原理 → 取舍 → 真实故障 → 何时引入」 |

> 这一组是**就业倒推**的：不继续打磨练习项目的架构，而是补齐「流程、协作、排障、上岗」这一层。流程的两件实物样例已落到 `.github/pull_request_template.md` 与 `.github/workflows/ci.yml`，可直接照着走一遍。
> 09 讲流程、10 讲怎么最快走到能上岗、11 讲出问题怎么办、**12 是三篇共用的代码级知识底座**；13 是审计（哪里没讲透）、14 是补齐（把机制讲透）。**审计结论：不是所有知识点都已完善**——单服务内写代码与排障已扎实，认证授权/可观测/安全等企业必备能力此前只提了名字，现已由 14 补齐；13 明确区分「项目未落地」与「文档必须讲」。
> 六者与 05 的病例本、07 的原理踏板、06 的分阶路径互相引用。

### C 组 · 完整知识版图（收口，完全不以本项目为前提）

| 顺序 | 文档 | 解决什么问题 |
|---|---|---|
| 15 | [15-backend-complete-map.md](15-backend-complete-map.md) | **后端工程师完整知识版图**：一个请求跨基础设施的一生 + 14 个技术域约 200 个技术点全集（解决什么 / 机制原理 / 关键参数·取舍 / 线上故障信号），三档概念层级、四问验收线与全集索引 |
| 16 | [16-infra-and-protocol-deep-dive.md](16-infra-and-protocol-deep-dive.md) | **通用基础设施与协议原理深潜**：TCP/TLS/DNS/CDN/HTTP2·3、负载均衡与网关、Redis 机制、Kafka/RabbitMQ、倒排索引与对象存储、Linux 排障与容器 K8s，每条含「机制 → 参数 → 真实故障 → 怎么验证」 |
| 17 | [17-engineering-fundamentals.md](17-engineering-fundamentals.md) | **工程基础与数据原理补齐**：编码/时间/精度/ID、密码学坐标系、序列化与契约演进、GC 与并发内存通用原理、静态分析/依赖/SBOM/混沌容灾多活、多租户/归档/仪表盘/API 版本/gRPC·GraphQL·Webhook，并把 13 的 C 档逐条清零 |

> **这一组是收口，不是又一轮扩充**：判断"该不该有这个知识点"的唯一标准是企业里是否天天用、面试是否追问、线上出问题是否需要它，**不是某个项目里有没有落地**。13 审计出的 B 档已由 14 补齐、C 档与跨栈通用基础设施已由 16/17 补齐，15 把它们收进一张全集——**知识点全集到此没有下一阶段**。
> 后续只可能是**工程决策**（某项能力是否因触发条件满足而写进代码），不再是**知识补全**；项目未落地 ≠ 文档不该讲，但提前引入组件只增加故障面。
> 唯一的例外是**索引维度**：[18](18-efcore-api-cookbook.md) 是按 API 反查的检索型手册，把已讲透的 EF Core 内容换个方向重排，并补进「项目没落地但企业天天用」的 API。它不新增知识点、不推翻收口——全集完整之后，缺的只是索引。

### 附 · 随手查（检索型手册，不参与阅读顺序）

| 文档 | 解决什么问题 | 什么时候翻 |
|---|---|---|
| [18-efcore-api-cookbook.md](18-efcore-api-cookbook.md) | **按「我要做什么」反查 EF Core 常用 API**：场景 → API → 最小代码 → 原理指针 → 企业常见坑；只收企业里每周会写 / 面试追问 / 排障会撞到的 API，并写明「明确不收清单」与引入版本 | 写代码时按 API 查用法，不从头读；原理仍回 02 / 07 / 08 / 12 / 15 |

> 这一篇不是「第 18 阶段」，13 的审计结论（EF Core 原理属 A 档已讲透）与 C 组收口均不变；它只是给完整版图补一个反向索引。

## 快速开始

前置条件：.NET 10 运行时（本机 SDK 可以是更高版本）、可访问的 SQL Server。

```bash
# 必须显式指定项目文件：目录里有多个 .slnx / .csproj，无参数 build 会报 MSB1011
dotnet build Tracker.csproj

# 启动（使用 launchSettings.json 的 https profile）
dotnet run --project Tracker.csproj --launch-profile https
```

浏览器打开 `https://localhost:7062/swagger`，即可点选全部接口。建议按顺序验证：

```text
GET /health          → Healthy（给监控系统看）
GET /api/db/test     → 连通性 + 库名 / 服务器名（给人排障看）
GET /openapi/v1.json → 机器可读的 API 契约
GET /api/products    → 业务列表（分页信封）
GET /api/WorkItems/1 → 响应头 ETag + 响应体 version；PUT/DELETE 需带 If-Match
```

**连接字符串**：键名为 `Tracker`，只放在 `appsettings.Development.json`（被仓库根 `.gitignore` 忽略，不进版本库）。克隆后需自行补齐，否则启动时抛「缺少连接字符串 Tracker」。这是刻意的 fail-fast，也是"密钥不进仓库"的落地方式。可用环境变量 `ConnectionStrings__Tracker` 覆盖（配置源优先级：环境变量高于 json 文件），无需改任何文件。

**迁移**：`dotnet ef migrations add <名字> --project Tracker.csproj` 生成，`dotnet ef database update --project Tracker.csproj` 应用，`dotnet ef migrations script <上一个> <目标> --project Tracker.csproj` 只读预览 SQL。改 `OnModelCreating` 必须配套生成迁移，否则出现模型漂移。

## 当前能力一览

| 层 | 已落地 |
|---|---|
| 接口层 | 3 个控制器、11 个端点，只做 HTTP 语义翻译；`ETag` / `If-Match` / 428 / 412 条件请求 |
| 业务层 | 2 个 Service + 业务结果类型，承载 SKU 归一化、价格复查、查重、数据清洗、分页编排（两条 SQL、稳定排序、上限钳制）与乐观并发（`OriginalValue` 覆盖、`DbUpdateConcurrencyException` → 业务结论） |
| 契约层 | 8 个 `record` DTO（含分页契约与带 `version` 的响应）、`ConcurrencyToken` 编解码、DataAnnotations 校验、`ActionResult<T>` 驱动 OpenAPI |
| 数据层 | `AppDbContext` Fluent API（`IsRowVersion()` 并发令牌）、5 次迁移、模型快照 |
| 横切层 | 全局异常处理 + ProblemDetails、结构化日志、CORS、健康检查、HTTPS 重定向 |
| 工程化 | `.editorconfig`、全量中文原理注释、`docs/` 自带教材（18 篇编号文档 + 导航，其中 18 为检索型查册）、`.github/` PR 模板与 CI 工作流样例 |

已验证：`dotnet build Tracker.csproj` 0 警告 0 错误；实跑 `/health`、`/api/db/test`、`/openapi/v1.json`、`/api/products`、`/api/WorkItems` 均 200；CORS 预检返回 204 与正确来源头；400/404 为 ProblemDetails；用不可达连接串触发异常时返回 `application/problem+json` 的 500 且日志含完整堆栈，`/health` 降级为 503。分页实测：`pageSize=1` 翻页无重复 `Id`、`page=999` 空数组、7 种非法参数均 400，OpenAPI 出现小写 `page` / `pageSize` 与 `PagedResultOf*` schema。乐观并发实测：`GET` 返回强 `ETag` 与 `version`；缺 `If-Match` 为 428、弱标签/无引号/非法 Base64/多值为 400、`*` 为 428；正常 `PUT` 返回 204 且 `ETag` 改变；用过期版本再 `PUT` 确定性复现 412 且内容未被覆盖；`DELETE` 同样语义；OpenAPI 声明 `If-Match` 头参数。设计与实测详见 [08](08-optimistic-concurrency.md)。

## 项目约定（扩充时请遵守）

1. **不改本机配置**：`appsettings*.json`、`Properties/launchSettings.json` 属于本机环境；新配置项优先用代码默认值 + 可选覆盖，避免"必须改配置才能跑"。
2. **改数据库结构必须配迁移**：`AppDbContext.OnModelCreating`、`Migrations/` 快照与真实库三者必须一致；不在自动生成文件里手写注释。
3. **保持依赖方向**：业务规则放 `Services/`，HTTP 语义留在 `Controllers/`，Service 不引用 MVC、不返回 `IActionResult`。
4. **沿用同规格注释**：除「是什么」外必须写「为什么」——生命周期选择、是否 `AsNoTracking`、状态码理由、异常过滤器等。
5. **每次改动做两级验证**：先编译，再实跑冒烟（`/health`、文档端点、主要列表接口）。验证时**尽量不写库**；确需写操作（如并发验证）时，只操作自己新建的临时记录并在结束前清理，不改动已有数据。
6. **改代码前先停服务**：运行中的 `Tracker.exe` 会锁住 `bin/` 输出，导致 `MSB3021/MSB3027` 复制失败。
7. **版本成套评估**：目标框架、EF Core provider、Design 包、Tools 包一起升级。

## 已知工程项

| 现象 | 原因 / 影响 |
|---|---|
| 无参数 `dotnet build` 报 MSB1011 | 目录里同时有 `Tracker.slnx` 与残留的空解决方案 `Mall.EFCore.slnx`，必须显式指定 `.csproj` |
| 缺 `.config/dotnet-tools.json` | 没有本地工具清单；本机靠全局安装的 `dotnet-ef` 10.0.15 可用，换机器需自行安装或补清单 |
| `UseAuthorization()` 空跑 | 未注册认证方案与授权策略，当前放行所有请求，不等于已做鉴权（阶段 3 扩充点） |
| Swagger 相关包版本不一致 | `Swashbuckle.AspNetCore` 10.3.1 与 `Swashbuckle.AspNetCore.SwaggerUI` 11.0.0；文档 JSON 由 .NET 内置 `AddOpenApi` 生成 |
| OpenAPI 把 `If-Match` 标为可选 | 故意不加 `[Required]`，让"缺前提"由 428 表达并在 detail 里给出修复方法；这是条件请求语义与参数元数据的取舍 |
| 项目未纳入 git | 仓库根在上一级 `D:/Work/NET-CODES`，Tracker 目录尚未跟踪 |
