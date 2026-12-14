# 08 · 乐观并发设计说明（rowVersion + ETag/If-Match + 迁移）

> 这是一份**设计决策记录**（ADR 风格），不是操作手册。
> 它回答「为什么这样设计、代价是什么、什么时候才该引入、出问题怎么退回去」，
> 对应 [06-learning-path.md](06-learning-path.md) 阶 3「能设计」的要求。
> 实现细节与逐行原理见源码注释；接口与错误格式见 [03-api-and-data.md](03-api-and-data.md)。

---

## 1. 问题：丢失更新（Lost Update）

两个请求同时处理同一行：

```text
A: GET  /api/WorkItems/1  → 读到 Title="旧"
B: GET  /api/WorkItems/1  → 读到 Title="旧"
A: PUT  ... Title="A 的修改"  → 成功
B: PUT  ... Title="B 的修改"  → 成功，A 的修改被静默覆盖，没有任何报错
```

原实现里 `UPDATE` 的 `WHERE` 只有主键 `Id = @id`。只要行还在，后写的就无条件生效，
`DbUpdateConcurrencyException` **只在行被别人删掉**时才会抛（影响 0 行），
所以它只挡住了「并发删除」，完全挡不住「并发覆盖」。

这是后端特有的问题：前端状态刷新即消失，不会有两个标签页共享同一份可变状态还要落盘；
后端的状态跨请求持久化、多方并发访问，必须显式选择一种并发策略。

---

## 2. 触发条件

**只有在这些条件同时成立时才需要乐观并发**：

1. 同一资源会被**多个主体**（多人、多端、多标签页、客户端 + 后台任务）修改；
2. 修改是「读 → 用户思考/编辑 → 写」这种**跨请求的长事务**，无法用数据库事务包住；
3. 静默覆盖会造成实际损失（订单状态、审批流、库存、协作文档）。

反之，单用户单端、只追加日志、每次都全量覆盖且无所谓历史的场景，加版本令牌只是负担。
本项目是练习项目，业务上并不会真的多人协作 —— **引入它的理由是教学**：
用最小代价把一个真实的后端核心问题、HTTP 条件请求语义、EF Core 并发令牌、迁移配套
四件事串成一条可动手验证的闭环。规模上它属于 [04](04-roadmap-and-practice.md) 阶段 2 的最后一块。

---

## 3. 方案选型（为什么不选另外两个）

| 方案 | 原理 | 不采用的理由 |
| --- | --- | --- |
| **悲观锁** | `BEGIN TRAN` + `SELECT ... WITH (UPDLOCK)`，读取时占住行直到提交 | 用户编辑可能持续几分钟，长事务会占连接与锁、拖死其它请求；Web 请求跨往返根本无法持有同一个事务；还要处理连接断开后的锁释放 |
| **应用维护版本号** | 自己加 `int Version`，每次写 `SET Version = Version + 1 WHERE Version = @old` | 可行，但要在每个写路径上记得 `+1` 并写进 `WHERE`，漏一处就失效；`DateTime`/`Guid` 版本还有时钟回拨、精度、主机时钟不一致问题 |
| **SQL Server `rowversion`** ✅ | 数据库自动维护的 8 字节库级递增计数器，每次 `INSERT`/`UPDATE` 由引擎改写，应用不能赋值 | 见下方代价 |

选 `rowversion` 的决定性理由：**版本由数据库生成，不依赖应用代码正确性**。
漏写一行应用代码不会让并发保护失效，因为值根本不经过应用。
EF Core 用 `IsRowVersion()` 声明后，会把该列当作**并发令牌（concurrency token）**，
自动在 `UPDATE` / `DELETE` 的 `WHERE` 里追加 `RowVersion = @original`；
影响 0 行即抛 `DbUpdateConcurrencyException`。这是「无锁、跨请求、由存储层保证」的组合。

> 它不是银弹：`rowversion` 只能告诉你「这行被改过」，不能告诉你是哪个字段被改、
> 也不能自动合并。要按字段合并或做冲突展示，得读取当前值后由业务层决定（本项目只返回 412）。

---

## 4. 决策：HTTP 语义用 ETag / If-Match，而不是把版本塞进 JSON body

| 决策 | 内容 |
| --- | --- |
| 版本表示 | `byte[8]` → Base64 字符串。响应 DTO 带 `version` 字段，同时给强 `ETag` 响应头 `"<base64>"` |
| 写入前提 | `PUT` / `DELETE` 必须带 `If-Match: "<base64>"` |
| 缺失 | **428 Precondition Required**（RFC 6585）——服务器要求条件请求 |
| 不匹配 | **412 Precondition Failed**（RFC 7232 §3.1）——前提不满足，属于「条件请求失败」而非「资源状态冲突」 |
| 成功 | `204 No Content`，并回写新的 `ETag`，让调用方不必再 GET 一次就能继续编辑 |
| 弱标签 / `*` | `W/"..."` 不能用于 `If-Match`（规范只做强比较），`*` 表示「只要存在就执行」，都拒绝 |

**为什么用标准头**：ETag/If-Match 是 HTTP 已有的条件请求机制，前端 `fetch`/`axios`、
浏览器缓存、网关都认识它，也便于以后做缓存与 `If-None-Match`；把版本放进 body
就得自造字段名、自造错误码，OpenAPI 也描述不出前提关系。对前端转全栈的人来说，
这条正好把「浏览器缓存里的 ETag」迁移成「写操作的前置条件」。

**为什么响应 DTO 里还留 `version` 字段**：读取响应头在部分前端封装里不方便，
给一个同值的字段是双通道，降低接入成本；**判定只以 `If-Match` 头为准**，避免两处真相。

**为什么 412 而不是 409**：`409 Conflict` 表示资源当前状态与请求冲突（例如 SKU 重复），
重试可能解决；`If-Match` 失败是「你基于的版本已过期」，规范明确要求 412。
若行已被别人删除，同样返回 412（前提失效），调用方重新 GET 会得到 404 —— 注释里写明了这个取舍：
不做额外的 `AnyAsync` 探测，少一条 SQL，也避免「412 与 404 随并发窗口漂移」。

---

## 5. 最核心的原理：为什么必须覆盖 `OriginalValue`

这是整个实现里最容易被抄错、也最能体现「知其所以然」的一点。

```csharp
var item = await db.WorkItems.SingleOrDefaultAsync(x => x.Id == id, ct); // 跟踪查询
db.Entry(item).Property(x => x.RowVersion).OriginalValue = expectedVersion; // ← 关键
item.Title = title;
await db.SaveChangesAsync(ct);
```

`SingleOrDefaultAsync` 是**跟踪查询**，EF Core 的变更跟踪器会给读出的实体拍一份原始值快照，
此时 `RowVersion` 的 `OriginalValue` = **刚从数据库读到的当前值**。
如果直接 `SaveChangesAsync`，EF 生成的 `UPDATE ... WHERE Id=@id AND RowVersion=@刚读到的值`
必然命中 —— 因为那就是库里的值。**等于把并发窗口缩小到 SELECT 与 UPDATE 之间，跨请求的丢失更新一点没挡住。**

真正要比较的是**客户端当初看到的版本**，它只存在于 `If-Match` 里。
把它写进 `OriginalValue`，`WHERE` 才表达「仅当这行还停在我看到的版本时才允许写」。
EF Core 用 `OriginalValue` 生成并发令牌的 `WHERE`，用 `CurrentValue` 生成 `SET`，两者分工不同；
设置 `OriginalValue` 不会把属性标成 `Modified`，也不会改动 `CurrentValue`。

> 另一种常见写法是不先查、直接 `Attach` 一个只有主键 + 客户端版本的 stub，
> 把要改的属性标 `Modified` 后直接 `UPDATE`。它省一条 `SELECT`，但要求手工维护
> 「哪些列该被修改」，且拿不到旧值做业务判断。本项目沿用「先查后改」，
> 读链路与之前完全一致，只用一行 `OriginalValue` 加上保护，改动面最小。

`DELETE` 同样带 `If-Match` 并覆盖 `OriginalValue`：
否则 A 读到、B 改了、A 仍能把已经被别人更新过的行删掉 —— 用户是在陈旧信息上做的决定。

Service 的方法签名收 `byte[] expectedVersion`（非可空），由 HTTP 层保证缺失已被 428 挡下。
非 HTTP 入口若没有版本概念只能传空数组，此时 `WHERE RowVersion = 0x` 必然 0 行 → 返回冲突，
属于 **fail-closed**：宁可拒绝，也不会静默覆盖。

---

## 6. 迁移配套（为什么改代码必须同时生成迁移）

`IsRowVersion()` 写在 `AppDbContext.OnModelCreating` 里，而 **ModelSnapshot 是「当前完整模型」的快照**。
EF 生成迁移时做的是「快照 ↔ 当前模型」的差异比对。所以只改代码不生成迁移，会出现：

- `Migrations/TrackerDbContextModelSnapshot.cs` 仍描述旧模型，下次 `migrations add` 会重复加列；
- 数据库里没有 `RowVersion` 列，而所有查询都会 `SELECT` 它 → 启动时直接 `Invalid column name 'RowVersion'`。

这就是「模型漂移」。本次配套：

```bash
dotnet ef migrations add WorkItemRowVersion --project Tracker.csproj
dotnet ef migrations script 20261212060754_InitialProductsAndSku WorkItemRowVersion --project Tracker.csproj  # 只读预览
dotnet ef database update --project Tracker.csproj                          # 应用
```

实际生成的 SQL 是：

```sql
ALTER TABLE [dbo].[WorkItem] ADD [RowVersion] rowversion NULL;
INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'2026..._WorkItemRowVersion', N'10.0.15');
```

**一个值得较真的细节**：DDL 里写的是 `rowversion NULL`（迁移代码里 `nullable: true`），
但 SQL Server 的 `rowversion` 列即使声明为可空，也**永远由数据库引擎自动赋值、
不允许应用显式写入 NULL**，现有行在 `ALTER TABLE` 时自动获得值。
所以「可空」在这里只是 EF Core 迁移 DSL 的默认值表述，不改变实际语义。
**加列无需回填历史数据**，因此这是一次无损、可回滚的结构变更。

`Down()` 是 `DropColumn(name: "RowVersion", schema: "dbo", table: "WorkItem")`，用于回滚。
快照里对应 `.IsConcurrencyToken().ValueGeneratedOnAddOrUpdate().HasColumnType("rowversion")`，
三行分别对应「并发令牌 / 数据库生成 / 列类型」，正好与第 5 节的 `OriginalValue` 原理对上。

---

## 7. 代价

明确写出来，避免「看起来专业」：

1. **契约破坏性变更**：`PUT`/`DELETE` 从不带 `If-Match` 的调用方会得到 428，
   老客户端必须跟着改。真实项目里这属于需要版本化（`/v2` 或灰度）的 breaking change；
   本项目因为是练习项目直接切换，并在 428 的 `detail` 里给出修复方法。
2. **前端要维护状态**：编辑页必须保存 GET 时的 `version`，提交时原样回传，
   412 后要提示「数据已被他人修改，请刷新」而不是无限重试。
3. **每条读多 8 字节、每次写多一个 `WHERE` 条件**，可忽略但客观存在。
4. **列表页的 `version` 会过期**：分页返回的版本是查询那一刻的，
   拿它去 PUT 可能立刻 412；这是条件请求的正确行为，不是 bug。
5. **并发冲突后不自动合并**：只返回 412，业务层不做字段级 merge。
6. **与 `AsNoTracking` 的边界更严格**：读用 `AsNoTracking` + 投影拿版本，
   写用跟踪查询 + 覆盖 `OriginalValue`，两种路径不能混。

---

## 8. 回滚方式

三层分别可退，且顺序不能乱：

| 层 | 回滚动作 |
| --- | --- |
| 数据库 | `dotnet ef database update 20261212060754_InitialProductsAndSku --project Tracker.csproj`，执行新迁移的 `Down()` → `DROP COLUMN [RowVersion]` |
| 迁移代码 | 删除 `Migrations/*_WorkItemRowVersion.cs` 与 `.Designer.cs`，并让 `TrackerDbContextModelSnapshot.cs` 回到无 `RowVersion` 的版本（用 git 或重新生成迁移） |
| 应用代码 | 回退实体属性、`IsRowVersion()`、DTO 的 `Version`、Service 签名与 `OriginalValue`、控制器的 `ETag`/`If-Match` 逻辑 |

**注意**：只 `DROP COLUMN` 而不同步回退代码，服务会立刻因模型漂移报错；
反过来只回退代码不动库，多出来一列不会报错（EF 不 SELECT 它），但快照与实际库不一致，
下次迁移会算错差异 —— 所以「代码 / 快照 / 库」三者必须一起进退，这正是迁移配套的意义。

---

## 9. 怎么确定性复现并发冲突（不需要真的并发）

串行三次请求即可稳定复现「丢失更新被拦下」，比开两个线程可靠得多：

```text
1) GET  /api/WorkItems/{id}            → 200，记下 ETag = "v1"
2) PUT  /api/WorkItems/{id}  If-Match: "v1"  → 204，ETag 变为 "v2"
3) PUT  /api/WorkItems/{id}  If-Match: "v1"  → 412（v1 已过期，等价于「B 基于旧版本提交」）
```

第 3 步就是丢失更新：没有并发令牌时它会成功并覆盖，现在被 `WHERE RowVersion = v1` 挡成 0 行。
这个手法把「概率性并发 bug」变成「确定性回归用例」，也是集成测试该写的形式。

---

## 10. 实测记录（本次落地验证）

| 验证项 | 结果 |
| --- | --- |
| 编译 | `dotnet build Tracker.csproj --no-restore` 0 警告 0 错误 |
| 迁移 | `20261212093242_WorkItemRowVersion` 已生成并 `database update`；`__EFMigrationsHistory` 共 5 条；快照含 `.IsConcurrencyToken().ValueGeneratedOnAddOrUpdate()` |
| GET 契约 | 单条响应头 `ETag: "AAAAAAABIRU="`，响应体 `version` 同值；列表每项带 `version` |
| 428 | 缺 `If-Match`、`If-Match: *` → 428 ProblemDetails（含 `traceId` 与修复方法） |
| 400 | 弱标签 `W/`、无引号、非法 Base64、逗号多值、长度非 8 字节 → 400 且 `detail` 给出具体原因 |
| 正常更新 | `v1=AAAAAAABIRg=` PUT → 204，响应头新 `ETag: "AAAAAAABIRk="`，`v2` 与 `v1` 不同（数据库改写） |
| 确定性 412 | 用 `v1` 再 PUT → 412；回读确认标题仍是「已修改」，**未被覆盖** |
| DELETE | 用 `v1` → 412；用 `v2` → 204；随后 GET 该 id → 404 |
| OpenAPI | `WorkItemResponse` 含 `version`；PUT/DELETE 出现 `If-Match` header 参数 |
| 回归 | `/health`、`/api/db/test`、`/openapi/v1.json`、`/api/products`、`/api/WorkItems` 全 200；POST 空标题 400、不存在 id 404 未变 |
| 数据安全 | 只操作自建的临时记录（id 2、3）并在结束前删除；原有数据（id 1「测试1」）未改动，`totalCount` 回到 1 |

**过程中真实踩到的两个坑**：

1. `dotnet ef migrations script ... --no-build` 报 `The migration '...' was not found` —— `--no-build` 用的是旧编译产物，新迁移还没进程序集；去掉 `--no-build` 即可。
2. 加 `[FromHeader]` 后直接编译报 `MSB3021/MSB3027`「文件被 Tracker (PID) 锁定」——运行中的服务锁住 `bin/Debug/net10.0/Tracker.exe`；先停服务再编译。已写进 README 项目约定第 6 条。

**发现并修复的契约缺口**：最初 `If-Match` 只从 `Request.Headers` 手工读取，OpenAPI 里完全看不到这个必填头，前端按文档生成 SDK 会漏掉它（与 L1 分页参数名大小写是同一类问题）。改用 `[FromHeader(Name = "If-Match")] string? ifMatch` 后，文档列出该参数；故意不加 `[Required]`，让「缺前提」由 428 表达并给出修复方法。

---

## 11. 与其它文档的关系

- 名词与真实病例：[05-backend-knowledge-map.md](05-backend-knowledge-map.md)（丢失更新、并发令牌、ETag）
- 基础原理：[07-fundamentals.md](07-fundamentals.md)（`IsRowVersion`、条件请求、428/412、`OriginalValue`）
- 训练路径：[06-learning-path.md](06-learning-path.md) 阶 3 / 毕业课题
- 路线状态：[04-roadmap-and-practice.md](04-roadmap-and-practice.md) 阶段 2
- 接口与错误格式：[03-api-and-data.md](03-api-and-data.md)
- 架构与分层：[01-architecture.md](01-architecture.md)
