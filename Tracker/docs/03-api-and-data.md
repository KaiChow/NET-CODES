# 03 · 接口与数据：契约、表结构、演化

## 接口清单（11 个业务/诊断端点 + /health）

| 方法 | 路径 | 作用 | 响应 |
|---|---|---|---|
| GET | `/api/products` | 商品列表，`?keyword=` 按名称模糊筛选，`?page=&pageSize=` 分页 | 200 / 400 |
| GET | `/api/products/{id}` | 按主键查单个商品 | 200 / 404 |
| POST | `/api/products` | 新增，校验输入、SKU 转大写去重 | 201 / 400 / 409 |
| PUT | `/api/products/{id}` | 只改商品名称（Rename） | 204 / 404 |
| DELETE | `/api/products/{id}` | 删除商品 | 204 / 404 |
| GET | `/api/WorkItems` | 工作项列表，`?keyword=` 按标题模糊筛选，`?page=&pageSize=` 分页，按 Id 稳定排序 | 200 / 400 |
| GET | `/api/WorkItems/{id}` | 按主键查单个工作项，响应头带强 `ETag` | 200 / 404 |
| POST | `/api/WorkItems` | 新增工作项，201 响应带 `ETag` | 201 / 400 |
| PUT | `/api/WorkItems/{id}` | 整体更新标题与描述，**必须带 `If-Match`** | 204 / 400 / 404 / 412 / 428 |
| DELETE | `/api/WorkItems/{id}` | 删除工作项，**必须带 `If-Match`** | 204 / 400 / 404 / 412 / 428 |
| GET | `/api/db/test` | 数据库连通性探活，返回库名与服务器名 | 200 |
| GET | `/health` | 标准健康检查（给监控系统），`Healthy` / `Unhealthy` | 200 / 503 |

> 统计口径：`/api/products` 5 个、`/api/WorkItems` 5 个、`/api/db` 1 个，共 11 个业务/诊断端点（`WorkItemsController` 补齐 PUT/DELETE 后从 9 变 11）。`/health` 由 `MapHealthChecks` 映射，属于健康检查端点，不出现在 OpenAPI 文档中。乐观并发只加状态码与请求头，**没有新增端点**。

路径里的 `{id:int}` 是**路由约束**：末段必须能解析成整数才匹配，因此 `/api/products/abc` 根本不进入方法，直接 404，方法里无需再做类型判断。相同的路径形式靠 HTTP 方法区分动作，这是 REST 的核心：**路径表示资源，方法表示动作**。

## DTO 与校验规则

| DTO | 字段 | 校验 |
|---|---|---|
| `ProductRequest` | `Name`, `Sku`, `ReferencePrice?` | Name `[Required, StringLength(120)]`；Sku `[Required, RegularExpression(@"[A-Za-z0-9][A-Za-z0-9-]{0,31}")]`；价格 `[Range(typeof(decimal), "0", "9999999999999999.99")]` |
| `RenameProductRequest` | `Name` | `[Required, StringLength(120)]` |
| `ProductResponse` | `Id`, `Name`, `Sku`, `ReferencePrice?` | 仅输出 |
| `WorkItemRequest` | `Title`, `Description?` | Title `[Required, StringLength(200)]`；Description `[StringLength(2000)]` |
| `UpdateWorkItemRequest` | `Title`, `Description?` | 同上，与创建契约分开以便独立演化；**版本不在 body 里**，走 `If-Match` 头 |
| `WorkItemResponse` | `Id`, `Title`, `Description?`, `Version?` | 仅输出；`Version` 是 `RowVersion` 的 Base64 字符串 |
| `PaginationQuery` | `page`, `pageSize` | `[Range(1, int.MaxValue)]`、`[Range(1, 100)]`；缺省 1 / 20；`[property: FromQuery(Name=...)]` 统一 OpenAPI 参数名 |
| `PagedResult<T>` | `items`, `page`, `pageSize`, `totalCount`, `totalPages` | 仅输出；空结果 `totalPages = 0` |

`Dtos/ConcurrencyToken.cs` 不是 DTO，而是契约层的**编解码工具**：`Encode(byte[]?)`、`TryDecode(强 ETag)`、`FormatETag(string?)`，负责 `byte[8]` ↔ Base64 ↔ 带引号的强 ETag，并校验 8 字节长度、拒绝弱标签 `W/`、拒绝多值列表。Service 与 Controller 共用它，避免两处格式漂移。

补充的业务层规则：

- 价格最多两位小数，否则 `ValidationProblem` 返回 400（数据库 `decimal(18,2)` 会静默舍入，宁可入口明确拒绝）；
- SKU 用 `ToUpperInvariant()` 而非 `ToUpper()`：后者依赖当前线程区域文化，某些语言里 `i` 的大写规则不同，会让归一化结果不稳定；
- 标题 `Trim()` 后复查非空；描述空白统一成 `null`，让"没写描述"在库里只有一种表示；
- `[Range(typeof(decimal), ...)]` 用 `typeof` 指定类型，因为特性参数只能是常量，`decimal` 不能直接写进特性；
- `PUT` / `DELETE` 的 `If-Match` 缺失返回 **428**，格式非法返回 **400**，版本过期返回 **412**；三者都不是异常，因此不进全局异常处理器。

**分页的实现要点**（两个 `ListAsync` 同构）：

- 上限常量 `PaginationLimits.MaxPageSize = 100` 是**单一真相源**，同时供 `PaginationQuery` 的 `[Range]` 与 Service 的 `Math.Clamp` 使用，避免两处规则漂移；Service 只收纯 `int`，不引用 MVC，可被非 HTTP 入口复用。
- 一个列表接口发**两条 SQL**：`CountAsync` 求总数（用未加 `Skip/Take` 的 `IQueryable`），`ToListAsync` 取当前页；`OrderBy(Id)` 稳定排序必须在 `Skip` 之前，`Skip/Take` 翻译成 `OFFSET / FETCH`，`Select` 投影放在最后。
- 两条语句间不套事务，高并发写入时 `totalCount` 与 `items` 可能轻微不一致，对列表展示可接受；`skip` 与 `totalPages` 都用 `long` 计算防 int 溢出。
- HTTP 层 `[Range]` 自动 400 + Service 层 `Math.Max` / `Math.Clamp` 归一化，构成三层校验的第三层纵深防御。

**乐观并发契约**（完整设计见 [08-optimistic-concurrency.md](08-optimistic-concurrency.md)）：

| 环节 | 内容 |
| --- | --- |
| 取版本 | `GET` 单条 / 列表 / `POST` 的响应体 `version` 字段，以及 `GET` / `POST` / 成功 `PUT` 的响应头 `ETag: "<base64>"` |
| 回传版本 | `PUT` / `DELETE` 的请求头 `If-Match: "<base64>"`（强 ETag，引号是语法的一部分） |
| 缺失 / `*` | 428 Precondition Required，`detail` 里给出取版本与回传的具体方法 |
| 格式非法 | 400 ProblemDetails（弱标签、无引号、非法 Base64、多值列表、长度不是 8 字节） |
| 版本过期 | 412 Precondition Failed，`detail` 提示重新 GET、不要自动重试覆盖 |
| 成功 | `PUT` 204 并回写**新** `ETag`；`DELETE` 204 无 ETag |
| OpenAPI | `[FromHeader(Name="If-Match")]` 让文档列出该头参数；故意不加 `[Required]`，所以文档标为可选、实际必需由 428 表达 |

Service 用 `db.Entry(item).Property(x => x.RowVersion).OriginalValue = expectedVersion` 把客户端版本写进 EF Core 的原始值快照，`UPDATE`/`DELETE` 的 `WHERE` 才会带上它；影响 0 行抛 `DbUpdateConcurrencyException`，在业务层翻成 `ConcurrencyConflict`，不穿透成 500。列表里的 `version` 是查询那一刻的值，拿去 PUT 可能立刻 412 —— 这是条件请求的正确行为，不是 bug。

## 两张数据表

**Products（商品表）**

| 字段 | 类型 | 约束 | 来源 |
|---|---|---|---|
| Id | int | 主键，identity 自增 | 约定 |
| Name | nvarchar(max) | NOT NULL | 约定 + 非可空引用类型 |
| Sku | nvarchar(32) | NOT NULL，唯一索引 | Fluent API `HasMaxLength(32).IsRequired()` + `HasIndex().IsUnique()` |
| ReferencePrice | decimal(18,2) | 可空 | Fluent API `HasPrecision(18, 2)` |

**dbo.WorkItem（工作项表）**

| 字段 | 类型 | 约束 | 来源 |
|---|---|---|---|
| Id | int | 主键，identity 自增 | 约定 |
| Title | nvarchar(max) | NOT NULL | Fluent API `IsRequired()` |
| Description | nvarchar(max) | 可空 | 约定 + `string?` |
| RowVersion | rowversion | 数据库自动生成、并发令牌 | Fluent API `IsRowVersion()` |

`rowversion` 是 SQL Server 自动维护的 8 字节库级递增计数器，应用不能写；每次 `INSERT`/`UPDATE` 由引擎改写，EF Core 用 `OUTPUT` 子句取回并回填。迁移生成的 DDL 是 `ALTER TABLE [dbo].[WorkItem] ADD [RowVersion] rowversion NULL` —— 即使声明为可空，引擎也永远自动赋值、不允许显式 NULL，现有行会自动获得值，**无需回填**。

显式 `ToTable("WorkItem", "dbo")` 很关键：若只靠约定，EF Core 会按 `DbSet` 属性名生成 `WorkItems`，而初始迁移建的表叫 `WorkItem`，两者不一致就会查错表。

金额用 `decimal` 而不是 `double` / `float`：后者是二进制浮点，无法精确表示 0.1 这类十进制数，累加会产生分位误差。`decimal?` 的可空表示"尚未定价"。

两张表之间没有外键关系，因此 `SqlServerErrors.IsConstraintViolation`（错误号 547）目前只是预留。

## 迁移演化（5 次增量，均已应用）

| 顺序 | 迁移 | 做了什么 |
|---|---|---|
| 1 | `20261206074933_InitialCreate` | 建 `dbo.WorkItem` 表 |
| 2 | `20261212053907_InitialProducts` | 空迁移，`Up` / `Down` 无内容（练习痕迹） |
| 3 | `20261212055715_InitialProducts2` | 建 `Products` 表，仅 `Id` / `Name` |
| 4 | `20261212060754_InitialProductsAndSku` | 加 `Sku`、`ReferencePrice`，并建 `IX_Products_Sku` 唯一索引 |
| 5 | `20261212093242_WorkItemRowVersion` | 给 `dbo.WorkItem` 加 `RowVersion rowversion` 列；`Down()` 为 `DropColumn` |

`TrackerDbContextModelSnapshot.cs` 是**当前完整模型**的快照，与 `OnModelCreating` 的配置一致；第 5 次迁移后其中 `RowVersion` 对应 `.IsConcurrencyToken().ValueGeneratedOnAddOrUpdate().HasColumnType("rowversion")` 三行。EF 对比快照与模型生成下一次迁移，数据库用 `__EFMigrationsHistory` 记录已应用版本。

注意 `StringLength` 是**应用层约束**，数据库列仍是 `nvarchar(max)`。若要数据库层也一致，需要新增迁移修改列类型——这属于后续扩充，会动到数据库结构，当前刻意不做。

## 错误响应示例（实测）

框架自动校验与 `ValidationProblem` 都返回 RFC 7807 ProblemDetails：

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "Title": ["The Title field is required."] },
  "traceId": "00-..."
}
```

`404` 同样是 ProblemDetails（`section-15.5.5`）。前端可以稳定解析 `title` / `status` / `errors` / `traceId`，`traceId` 用于把用户反馈与服务端日志关联起来。分页的 `page=0` / `page=-1` / 非整数、`pageSize=0` / `101` / `999999` / 非整数共 7 种非法参数，实测均返回同一结构，`errors` 键为 `Page` / `PageSize`（.NET 属性名）。

条件请求的 428 与 412 也是同一格式（实测）：

```json
{
  "title": "前置条件失败",
  "status": 412,
  "detail": "资源已被其它请求修改或删除，你提交时使用的版本已过期。请重新 GET 获取最新内容与 ETag 后再决定如何提交（不要自动重试覆盖）。",
  "traceId": "00-..."
}
```

428 的 `title` 是「需要前置条件」，`detail` 说明如何先 GET 取 ETag 再用 `If-Match` 回传；`If-Match` 格式非法时是 400「If-Match 格式无效」并带具体原因。三者的区分让调用方从状态码就能判断该「补头」「修格式」还是「刷新数据」。

未捕获异常由 `Middleware/GlobalExceptionHandler` 统一成 500 `application/problem+json`（实测用环境变量把连接串指向不可达实例）：

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.6",
  "title": "服务器内部错误",
  "status": 500,
  "detail": "在与 SQL Server 建立连接时出现与网络相关的或特定于实例的错误……",
  "instance": "/api/products",
  "traceId": "00-...",
  "exceptionType": "Microsoft.Data.SqlClient.SqlException"
}
```

开发环境才带 `detail` 与 `exceptionType`；生产环境只给通用提示 + `traceId`。完整堆栈只写进服务端日志，响应体里没有。注意 `DbUpdateConcurrencyException` **不会**走到这里：它在 Service 层已被翻成业务结论，再由控制器变成 412。

一个实测发现：框架对非可空引用类型的**隐式 required 已能拦下纯空格标题**（返回默认英文提示），所以 `TryNormalizeTitle` 属于纵深防御，正常 HTTP 路径下不会触发。若要把提示改成中文，需要替换框架默认验证消息，那会动到 `Program.cs` 的配置。

## 探活端点

`GET /api/db/test` 用 `CanConnectAsync()` 只尝试建立连接，成功 `true`、失败 `false`，不抛异常也不执行业务 SQL。因此它检测的是"能不能连上"，不是"表结构对不对 / 迁移有没有执行"。它的价值是把"配置/网络故障"与"业务代码故障"迅速切开。服务器名与库名属于内部信息，生产环境应限制访问。

`GET /health` 是给机器看的：走框架内置的健康检查框架，由 `Diagnostics/DatabaseHealthCheck.cs` 实现 `IHealthCheck`，同样用 `CanConnectAsync` 探测，返回 `Healthy` / `Unhealthy`（数据库不可用时 HTTP 503）。探测器自身捕获所有异常，保证监控系统总能收到明确的健康状态。两者并存：一个给人排障，一个给容器编排、负载均衡和监控系统消费。
