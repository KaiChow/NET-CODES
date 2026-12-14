# 18 · EF Core 常用 API 查册：按「我要做什么」反查

> **这篇不是知识补全，是检索手册。** 15 已经把后端知识版图收口，13 的覆盖审计也把 EF Core 原理判为 A 档「已讲透」。这里不新增任何原理，只把散落在 [02](02-concepts.md)、[03](03-api-and-data.md)、[07](07-fundamentals.md)、[08](08-optimistic-concurrency.md)、[12 §3](12-hands-on-knowledge.md)、[15 域 6](15-backend-complete-map.md) 的 EF Core 内容，**换一个索引方向重新组织**：前面那些文档是「原理 → 代码」，这篇是「场景 → API」。真实企业里写代码时，脑子里的问题从来不是「变更跟踪的状态机是什么」，而是「这个场景该调哪个方法、参数怎么给、坑在哪」。

---

## 0. 怎么用这篇

### 收录判据（三条满足其一才收）

1. 企业里**每周都会写**（查询、写入、迁移、诊断）；
2. 面试**常追问**（`FindAsync` 与 `SingleOrDefaultAsync` 的区别、批量更新为什么不走跟踪）；
3. 线上排障**会撞到**（翻译失败、N+1、并发令牌失效、迁移漂移）。

### 明确不收清单（同样重要，避免写成 API 字典）

| 不收 | 理由（沿用 [14](14-enterprise-tech-deep-dive.md) 的触发条件判据） |
|---|---|
| `SaveChanges` 拦截器、`IModel` / `IEntityType` 元数据 API | 只有做审计框架、多租户自动注入、ORM 扩展时才需要，业务开发不碰 |
| 自定义 `ValueGenerator` / 类型映射 / 约定 | 框架级定制，规模触发 |
| `EF.CompileAsyncQuery`、二级缓存、原始 ADO.NET | 性能压测确认瓶颈后才引入，提前加只增故障面 |
| 空间数据、Cosmos / 非关系提供程序、EF 10 向量检索与 JSON 列 | 业务形态触发，不是通用后端日常 |
| `LeftJoin` / `RightJoin`（EF 10 新增）、复杂类型映射 JSON | 语法糖与新特性，用到再查官方文档 |

**判据本身就是知识点**：能说清「为什么这个 API 现在不该用」，比背下全部 API 更能体现工程判断力（见 [13](13-backend-coverage-audit.md) 的「项目未落地 ≠ 文档不该讲」边界）。

### 版本口径

本项目是 **.NET 10 / EF Core 10.0.15**（`Tracker.csproj`：`Microsoft.EntityFrameworkCore.SqlServer`、`Design`、`Tools` 全部 10.0.15，见 README 约定 7「版本成套评估」）。下面括号里的 `EF5+` / `EF7+` 表示该 API 的**引入版本**，便于在维护老项目时判断能不能用；`EF10 新增` 表示只有本项目这个版本可用，换成 EF 8/9 项目要改写法。

代码里的 `db` 一律指注入的 `AppDbContext`（`Data/AppDbContext.cs`，`Program.cs` 注册为 Scoped），`ct` 指 `CancellationToken`。**示例优先复用项目真实类型**（`Product` / `WorkItem` / `ProductResponse`）；项目里没有导航属性，涉及 `Include` 的地方会显式标注「假设扩充实体的示意代码，不能直接编译」，避免给出看起来能跑、实际编译不过的伪代码。

### 固定格式

每节：**场景 → API → 最小可用代码 → 原理指针（去哪篇看为什么）→ 企业常见坑**。原理一律不在这里重讲，只给指针。

---

## 1. 注册与生命周期

| 场景 | API | 落在项目哪里 |
|---|---|---|
| 常规 Web 请求 | `AddDbContext<T>(options => options.UseSqlServer(conn))` | `Program.cs:46` |
| 高并发、想减少 DbContext 分配 | `AddDbContextPool<T>`（EF2+） | 尚未用 |
| 后台服务 / 并行任务 / Blazor | `AddDbContextFactory<T>` + `IDbContextFactory<T>`（EF5+） | 尚未用 |

```csharp
// Program.cs 现状：注册为 Scoped，每请求一个实例，请求结束自动释放
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connection));

// 后台任务（Singleton 里不能注入 Scoped 的 DbContext，必须自己管理短生命周期）
await using var db = await factory.CreateDbContextAsync(ct);
```

**原理指针**：[12 §2.3](12-hands-on-knowledge.md) DI 生命周期与囚徒依赖、[12 §3.1](12-hands-on-knowledge.md) DbContext = 工作单元 + 映射。

**企业常见坑**

- 把 `AppDbContext` 注册成 Singleton，或在 Singleton 服务里注入它 → 变更跟踪器跨请求累积、同一个实例被并发使用，抛 `InvalidOperationException: 第二个操作已启动`（[12 §3.7](12-hands-on-knowledge.md)）。
- `AddDbContextPool` 复用的是**实例**而非状态：在 DbContext 里存自定义字段（当前用户、租户、审计上下文），下一个请求会读到上一次的残留。池化适合无状态 DbContext，需要 per-request 状态时改用普通注册或注入到 Service。
- 后台任务里 `await using` 漏了 → 连接不释放，连接池耗尽的表现是「偶发超时」而不是启动报错。

---

## 2. 取一条、判存在、拼条件

### 2.1 三个「取一条」不是同义词（面试高频）

| API | 生成的 SQL | 是否查跟踪缓存 | 找不到 | 多于一条 | 用在哪 |
|---|---|---|---|---|---|
| `FindAsync([id], ct)` | `SELECT ... WHERE Id = @id` | **先查 identity map，命中不发 SQL** | `null` | 不会（按主键） | 拿到实体准备改（[12 §3.4](12-hands-on-knowledge.md)） |
| `FirstOrDefaultAsync(pred, ct)` | `SELECT TOP(1) ...` | 否，每次发 SQL | `null` | 取第一条，**不报错** | 取最新一条、存在性不敏感 |
| `SingleOrDefaultAsync(pred, ct)` | `SELECT TOP(2) ...` | 否，每次发 SQL | `null` | **抛异常** | 按唯一键查、期望最多一条（`ProductService.GetAsync` / `RenameAsync` 用的就是它） |

```csharp
// 项目真实用法：按主键查、期望唯一、只读 → AsNoTracking + SingleOrDefaultAsync
var product = await db.Products.AsNoTracking()
    .Where(p => p.Id == id)
    .Select(p => new ProductResponse(p.Id, p.Name, p.Sku, p.ReferencePrice))
    .SingleOrDefaultAsync(ct);
```

**坑**：`FindAsync` 不能带 `Include`（它不构造查询），需要加载关联时必须写 `SingleOrDefaultAsync` + `Include`；用 `FirstOrDefaultAsync` 查唯一键，数据被写脏时不会报错而是静默取错行，等于把约束问题藏起来。

### 2.2 判存在与计数

```csharp
// 项目真实用法：ProductService.CreateAsync 的查重
if (await db.Products.AnyAsync(p => p.Sku == sku, ct)) { /* 409 */ }
var total = await query.CountAsync(ct);   // ListAsync 里与 ToListAsync 共用同一个 IQueryable
```

**坑**：`AnyAsync` 翻译为 `CASE WHEN EXISTS(...) THEN 1 ELSE 0`，数据库找到第一条就停；写成 `(await query.ToListAsync(ct)).Count != 0` 会把整张表拉回内存。`CountAsync` 必须在 `Skip/Take` **之前**的 query 上算，否则总数变成当前页条数（[12 §3.3](12-hands-on-knowledge.md)）。

### 2.3 可选条件拼装

```csharp
var query = db.Products.AsNoTracking();
if (!string.IsNullOrWhiteSpace(keyword))
    query = query.Where(p => p.Name.Contains(keyword.Trim()));
var total = await query.CountAsync(ct);
```

**原理指针**：[12 §1.6](12-hands-on-knowledge.md) `IQueryable` 延迟执行、`Where` 只改表达式树，终止操作才发 SQL。**坑**：在 `if` 里写 `await`、或先 `ToListAsync` 再拼条件，都会把过滤搬到内存（超大表的典型事故）。

---

## 3. 关联加载与跟踪控制

> 项目两张表没有导航属性，以下 `Include` 示例为**假设给 Product 加了导航集合后的示意**，不能直接编译；但 `AsNoTracking` / 投影部分是项目现状。

| 场景 | API | 引入版本 |
|---|---|---|
| 加载关联 | `Include(...).ThenInclude(...)` | EF Core 1.0 |
| 只加载部分关联 | 过滤 `Include(x => x.Items.Where(...))` | EF5+ |
| 避免多表 JOIN 的笛卡尔积 | `AsSplitQuery()` | EF5+ |
| 只读跳过快照 | `AsNoTracking()` | EF Core 1.0 |
| 无跟踪但要去重同一实体 | `AsNoTrackingWithIdentityResolution()` | EF5+ |
| 绕过全局过滤器 | `IgnoreQueryFilters()` / `IgnoreQueryFilters(["名字"])` | EF2+ / **EF10 新增命名版** |
| 软删除 / 多租户全局过滤 | `HasQueryFilter(...)` | EF2+ / **EF10 新增命名过滤器** |

```csharp
// 示意：假设 Product 有导航集合 Items
var list = await db.Products
    .Include(p => p.Items.Where(i => !i.IsDeleted))  // 过滤 Include（EF5+）
    .AsSplitQuery()                                  // 拆成多条 SQL，避免行膨胀（EF5+）
    .AsNoTracking()
    .ToListAsync(ct);
```

**原理指针**：[12 §3.3](12-hands-on-knowledge.md) 投影与跟踪、[14 §G](14-enterprise-tech-deep-dive.md) 软删除全局过滤与唯一索引的冲突、[15 域 6](15-backend-complete-map.md) N+1 与笛卡尔积。

**企业常见坑**

- **N+1**：循环里对每条记录再查一次关联 → 一次请求发几十条 SQL。判据是看 SQL 日志是否出现重复的 `SELECT ... WHERE Id = @id`；修法是 `Include` 或一次投影。
- `AsSplitQuery` 拆成多条 SQL，**多条之间没有事务快照**，并发写入时父子数据可能轻微不一致；EF 10 起子查询排序会补齐主键列以保证一致性（EF10 改进），但一致性语义仍要自己评估。
- **`HasQueryFilter` 的经典事故（EF 9 及以前）**：对同一实体连续调用两次未命名的 `HasQueryFilter`，后一次**静默覆盖**前一次，软删除过滤消失，已删除数据重新出现在列表里；而 `IgnoreQueryFilters()` 会把软删除和租户过滤**一起**关掉，管理后台一行代码就可能看到别的租户数据。EF 10 的命名过滤器解决这个：

```csharp
// 示意：IsDeleted / TenantId 需先给 WorkItem 扩充字段，项目现状没有这两列
// EF 10 新增：过滤器有名字，可以只关掉其中一个
modelBuilder.Entity<WorkItem>()
    .HasQueryFilter("SoftDelete", x => !x.IsDeleted)
    .HasQueryFilter("Tenant",    x => x.TenantId == tenantId);

var withDeleted = await db.WorkItems
    .IgnoreQueryFilters(["SoftDelete"])   // Tenant 过滤仍然生效
    .ToListAsync(ct);
```

- 软删除 + 唯一索引必须一起设计：过滤掉的行在数据库里仍然占着唯一键，重新插入相同 SKU 会撞 2601/2627。要么用「删除时把唯一键改名」，要么用过滤唯一索引，要么改物理删除（[14 §G](14-enterprise-tech-deep-dive.md)）。
- **全局过滤器会应用到 `ExecuteUpdateAsync` / `ExecuteDeleteAsync` 的 WHERE**，这是保护而不是 bug；但要意识到批量操作也看不到「已删除」的行。

---

## 4. LINQ → SQL 翻译边界与诊断

| 场景 | API / 现象 |
|---|---|
| 模糊匹配 | `p.Name.Contains(term)` → `LIKE` / `CHARINDEX`（项目 `ListAsync` 在用） |
| 需要显式 LIKE 模式 | `EF.Functions.Like(p.Name, "%abc%")`（EF2+） |
| 翻译不了 | `InvalidOperationException: could not be translated`（[12 §3.7](12-hands-on-knowledge.md)） |
| 看生成的 SQL（不发请求） | `query.ToQueryString()`（EF5+） |
| 给 SQL 打标记，方便日志检索 | `query.TagWith("ProductList")`（EF2.2+） |
| 看 EF 实际执行的 SQL | `LogTo` / `EnableSensitiveDataLogging` |

```csharp
var sql = db.Products.AsNoTracking()
    .Where(p => p.Name.Contains(term))
    .TagWith("ProductService.ListAsync")
    .ToQueryString();        // 只翻译、不执行；调试与单元测试里很好用

// LIKE 的 %、_、[ 都是通配符，用户输入必须先转义，否则搜索语义被用户改写
var escaped = userInput.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
var pattern = "%" + escaped + "%";
await db.Products.Where(p => EF.Functions.Like(p.Name, pattern)).ToListAsync(ct);
```

**原理指针**：[12 §1.6](12-hands-on-knowledge.md) LINQ → SQL 对照表、[07](07-fundamentals.md) 「一条查询从 C# 到 SQL 的完整翻译」、`WorkItemService` 顶部关于 `Convert.ToBase64String` 无法翻译成 SQL 所以读路径分两步的注释。

**企业常见坑**

- **客户端求值只在顶层投影允许**：`Where` 里调用了无法翻译的 C# 方法（自定义函数、`Convert.ToBase64String`、正则）会在运行时抛异常，不是编译期。项目里 `WorkItemService` 特意把「SQL 取 byte[]」和「内存转 Base64」拆成两步，就是把翻译边界写清楚。
- `EnableSensitiveDataLogging` 会把参数值打进日志（含手机号、金额），**只在本地开发开**，生产开启等于数据泄露。
- `Contains` 翻译成 `LIKE '%x%'` 时前置通配符用不上索引，大表必然全表扫；用户搜前缀用 `StartsWith`，全文检索交给搜索引擎（[16 §4](16-infra-and-protocol-deep-dive.md) 倒排索引）。
- 字符串比较的大小写行为由**数据库排序规则**决定，不是 C# 的 `StringComparison`；`ToUpperInvariant` 归一化（项目 SKU 用这个）是把语义从数据库搬回应用层的常见做法。

---

## 5. 写入与批量

### 5.1 常规写入（项目现状）

```csharp
db.Products.Add(product);                 // 只标记 Added
await db.SaveChangesAsync(ct);            // 事务内 INSERT + 回填自增 Id
// 更新：先查（跟踪）→ 改属性 → SaveChangesAsync，只生成变化列的 UPDATE
// 删除：db.Products.Remove(product) → SaveChangesAsync
```

`Attach` / `Update` / `Entry(x).State = EntityState.Modified` 用于「实体不是本 DbContext 查出来的」场景（离线提交、跨层传递）。

**坑（企业高频）**：`db.Update(dto映射出的实体)` 会把**所有属性**标成 Modified，生成全列 `UPDATE`。如果 DTO 少传了字段（或字段是默认值），会静默把库里的值覆盖掉，同时绕过并发令牌与业务校验。除非明确要「整行覆盖」，否则一律「先查再改」（`ProductService.RenameAsync` 的写法）。

### 5.2 批量更新 / 删除（EF7+，企业里非常常用）

```csharp
// 不加载实体、不走变更跟踪，直接生成一条 UPDATE
var affected = await db.Products
    .Where(p => p.ReferencePrice < 10m)
    .ExecuteUpdateAsync(s => s.SetProperty(p => p.ReferencePrice, p => p.ReferencePrice * 1.1m), ct);

await db.WorkItems.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
```

EF 10 起 `ExecuteUpdateAsync` 还支持普通 lambda 写法（`s => { s.SetProperty(...); if (...) s.SetProperty(...); }`），适合按条件动态拼 SET；老项目只能用上面的表达式树形式（EF10 破坏性变更之一，迁移代码时注意）。

**原理指针**：[12 §3.2](12-hands-on-knowledge.md) 变更跟踪状态机、[12 §3.8](12-hands-on-knowledge.md) 事务边界。

**企业常见坑（这一组最容易出线上事故）**

- `ExecuteUpdate/DeleteAsync` **绕过变更跟踪器**：不触发 `SaveChanges`、不回填自增 Id 与 `RowVersion`、不触发 `SaveChanges` 拦截器/审计、`DbUpdateConcurrencyException` **不会抛**。带乐观并发的表用它，等于把 [08](08-optimistic-concurrency.md) 的 ETag/If-Match 保护整条绕过——要么在 `Where` 里显式加版本条件并检查 `affected`，要么改回 `SaveChangesAsync`。
- 它不受「先查再改」保护，也不会跑业务层校验；批量脚本前的 `Where` 写错条件，一条 SQL 就能改全表。**先在事务里用 `ToQueryString()` 或 `SELECT COUNT(*)` 预演影响行数**，这是数据修复纪律（[11](11-on-the-job-playbook.md)）。
- 它是单条 SQL、原子执行，不需要 `SaveChangesAsync`；但跨多张表的批量操作仍需显式事务（[12 §3.8](12-hands-on-knowledge.md)）。

---

## 6. 原始 SQL、事务与重试

```csharp
// 插值形式：EF 会把插值参数化，不是字符串拼接（安全）
// 注意必须显式声明 FormattableString：写成 var sql = $"..." 会被推断成 string，
// 进而无法传给 FromSqlInterpolated(FormattableString) —— 这是编译期就能撞上的真实坑。
FormattableString sql = $"SELECT * FROM dbo.Products WHERE Sku = {sku}";
var rows = await db.Products.FromSqlInterpolated(sql).AsNoTracking().ToListAsync(ct);

// 显式参数（EF3+），等价安全；Product 未指定 ToTable，物理表名按 DbSet 属性名为 dbo.Products
await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.Products SET Name = {name} WHERE Id = {id}", ct);

// 标量/非实体结果（EF7+）
var names = await db.Database.SqlQueryRaw<string>(
    "SELECT Name AS Value FROM dbo.Products WHERE Id = {0}", id).ToListAsync(ct);
// 标量结果列名必须是 Value（EF 用它把单列读进 TResult），且只返回一列

using var tx = await db.Database.BeginTransactionAsync(ct);
try { /* 多个操作 */ await tx.CommitAsync(ct); }
catch { await tx.RollbackAsync(ct); throw; }
```

**原理指针**：[12 §3.8](12-hands-on-knowledge.md) 事务、[12 §4.2](12-hands-on-knowledge.md) 参数化防注入、[14 §H](14-enterprise-tech-deep-dive.md) 弹性与重试策略。

**企业常见坑**

- `FromSqlRaw("... " + userInput)` 是 SQL 注入；`FromSqlInterpolated($"... {userInput}")` 才是参数化。**EF 10 新增了分析器**，对 `FromSqlRaw` / `SqlQueryRaw` / `ExecuteSqlRaw` 拼接变量直接告警——看到告警不要SuppressWarnings，改成插值或显式参数。
- 原始 SQL 查出的实体默认仍被跟踪；混合原始 SQL 与 `SaveChangesAsync` 时，注意跟踪缓存里的实体可能不是最新值。
- 启用 `EnableRetryOnFailure` 后，**用户显式事务必须包进执行策略委托**，否则抛 `SqlServerRetryingExecutionStrategy does not support user-initiated transactions`：

```csharp
var strategy = db.Database.CreateExecutionStrategy();
await strategy.ExecuteAsync(async () =>
{
    await using var tx = await db.Database.BeginTransactionAsync(ct);
    // ... 重试时整段（含事务）会重新执行，所以委托里不能有非幂等副作用
    await tx.CommitAsync(ct);
});
```

- 长事务占连接并持锁；列表页的 `CountAsync` + `ToListAsync` **不需要**事务（[12 §3.8](12-hands-on-knowledge.md)）。

---

## 7. 模型配置常用面（Fluent API）

[12 §3.5](12-hands-on-knowledge.md) 已给项目用到的 7 行速查，这里补**企业里同样常用、项目暂未用到**的部分：

| 场景 | API | 引入版本 | 备注 |
|---|---|---|---|
| 默认值 | `HasDefaultValueSql("GETUTCDATE()")` / `HasDefaultValue(0)` | EF Core 1.0 | 值生成与迁移 DDL 一起生成 |
| 值转换（枚举存字符串、加密列） | `HasConversion<string>()` | EF2.1+ | 转换后**索引与查询翻译**要一起验 |
| 值对象 / 拥有类型 | `OwnsOne(x => x.Address)` | EF2+ | 与复杂类型（EF10）区别见官方文档 |
| 关系显式配置 | `HasOne(...).WithMany(...).HasForeignKey(...).OnDelete(...)` | EF Core 1.0 | 级联删除语义必须显式定 |
| 软删除 / 多租户全局过滤 | `HasQueryFilter` / 命名版 `HasQueryFilter("名", ...)` | EF2+ / **EF10** | 见 §3 |
| 并发令牌 | `IsRowVersion()` / `IsConcurrencyToken()` | EF Core 1.0 | 项目已用，原理见 [08](08-optimistic-concurrency.md) |
| 精度 / 长度 / 必填 / 索引 | `HasPrecision` / `HasMaxLength` / `IsRequired` / `HasIndex().IsUnique()` | EF Core 1.0 | 项目 `AppDbContext.cs` 在用 |
| 表 / 架构 / 主键 | `ToTable` / `HasKey` | EF Core 1.0 | 项目 `AppDbContext.cs` 在用 |

```csharp
// 示意：给 WorkItem 加软删除 + 创建时间默认值（EF10 命名过滤器写法）
modelBuilder.Entity<WorkItem>(e =>
{
    e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
    e.HasQueryFilter("SoftDelete", x => !x.IsDeleted);   // EF10 命名过滤器
});
```

**坑**：三类配置源优先级是「约定 < DataAnnotations < Fluent」（[12 §3.1](12-hands-on-knowledge.md)）；改 `OnModelCreating` **必须配迁移**，否则模型 / 快照 / 真实库漂移（[12 §3.6](12-hands-on-knowledge.md)、README 约定 2）。`HasConversion` 之后按原类型写的 `Where` 可能翻译不出预期的 SQL，务必用 `ToQueryString()` 验证。

---

## 8. 迁移与交付命令

```bash
dotnet ef migrations add <名字> --project Tracker.csproj        # 迁移 + Designer + 更新 Snapshot
dotnet ef migrations remove --project Tracker.csproj            # 删掉最后一个「未应用」的迁移
dotnet ef migrations list --project Tracker.csproj --no-build   # 看已应用 / 未应用
dotnet ef database update --project Tracker.csproj              # 应用到库，写 __EFMigrationsHistory
dotnet ef migrations script <上一个> <目标> --project Tracker.csproj            # 只读预览 SQL
dotnet ef migrations script --idempotent --project Tracker.csproj              # 生成可重复执行的脚本
dotnet ef migrations bundle --project Tracker.csproj                            # EF6+：自包含可执行迁移包
```

**原理指针**：[12 §3.6](12-hands-on-knowledge.md) 迁移三件套与快照、[03](03-api-and-data.md) 项目 5 次迁移的演化、[09](09-enterprise-workflow.md) 发布与回滚、[14 §H](14-enterprise-tech-deep-dive.md) 破坏性变更五步。

**企业常见坑**

- **生产不要在应用启动时 `Database.Migrate()`**：多实例同时启动会竞争，应用账号通常也不该有 DDL 权限，迁移失败时服务已经半启动。正确做法是发布流水线里执行 `script --idempotent` 或 `bundle`，先备份、先预览、可回滚。
- `--no-build` 配旧编译产物会报 `migration not found`（项目踩过，见 [12 §3.6](12-hands-on-knowledge.md)）；运行中服务锁 `Tracker.exe` 导致 `MSB3021/MSB3027`，**先停服务再编译**（README 约定 6）。
- `Migrations/` 是自动生成文件（带 `<auto-generated />`），手写注释会被下次生成覆盖。
- 版本成套：目标框架、provider、Design 包、`dotnet-ef` 工具必须一起评估（README 约定 7）；本机缺 `.config/dotnet-tools.json`，换机器需自行装工具（README 已知工程项）。
- 集成测试别用 `InMemory`：它不执行 SQL、不检查唯一索引 / 外键 / `rowversion`，`IsRowVersion()` 与 SQL Server 方言相关的行为测不出来；SQLite 内存库更接近但仍不等价（`OFFSET/FETCH`、LIKE 大小写、并发令牌）。企业里要么用 Testcontainers 起真实 SQL Server，要么至少把「与方言有关的断言」放到真实库的集成测试层（[09](09-enterprise-workflow.md) 的 CI 四层）。

---

## 9. 一页速查（想做什么 → 用哪个 → 去哪看原理）

| 我要… | 用 | 原理看 |
|---|---|---|
| 按主键取一条并准备修改 | `FindAsync` | [12 §3.4](12-hands-on-knowledge.md) |
| 按唯一键取一条、多一条要报错 | `SingleOrDefaultAsync` | §2.1 |
| 只读列表、要分页总数 | `AsNoTracking` + `CountAsync` + `Skip/Take` + `Select` | [12 §3.3](12-hands-on-knowledge.md) |
| 判重 / 判存在 | `AnyAsync` | §2.2 |
| 加载关联、避免 N+1 | `Include` / `AsSplitQuery` | §3、[15 域 6](15-backend-complete-map.md) |
| 看 EF 生成的 SQL | `ToQueryString` / `TagWith` | §4 |
| 模糊匹配 | `Contains` / `EF.Functions.Like` | §4 |
| 新增 / 改 / 删（要并发与审计） | 先查再改 + `SaveChangesAsync` | [12 §3.2](12-hands-on-knowledge.md)、[08](08-optimistic-concurrency.md) |
| 批量改全表某列、不需要跟踪 | `ExecuteUpdateAsync` / `ExecuteDeleteAsync` | §5.2 |
| 绕不过 ORM 的 SQL | `FromSqlInterpolated` / `ExecuteSqlInterpolatedAsync` | §6 |
| 跨表强一致 | `BeginTransactionAsync` + 执行策略 | §6、[12 §3.8](12-hands-on-knowledge.md) |
| 软删除 / 多租户 | `HasQueryFilter`（EF10 用命名版） | §3、[14 §G](14-enterprise-tech-deep-dive.md) |
| 发布时改库 | `script --idempotent` / `bundle`，不在启动时 `Migrate()` | §8、[09](09-enterprise-workflow.md) |

---

## 10. 与其他文档的关系（收口边界）

- **原理**在 [02](02-concepts.md) / [07](07-fundamentals.md) / [12 §3](12-hands-on-knowledge.md) / [15 域 6](15-backend-complete-map.md)；**一次完整设计决策**在 [08](08-optimistic-concurrency.md)；**按知识点排的全集**在 [15](15-backend-complete-map.md)；**按缺口排的审计**在 [13](13-backend-coverage-audit.md)。
- 本篇只补**检索维度**：把上述内容按 API 名和场景重排，并补进「项目里没有但企业里天天用」的那批 API（`Include`、批量更新、原始 SQL、全局过滤、迁移交付、测试库选型、EF10 新特性）。
- 因此 **13 的审计结论不变**：EF Core 原理仍是 A 档，C 组「知识版图到此收口」也不变——**全集完整之后，缺的只是索引**。
- 自检：随便挑一句项目里的 EF Core 代码（`ProductService.ListAsync`、`WorkItemService.UpdateAsync`），能说清「换了哪个 API 会怎样、为什么这里不用 `ExecuteUpdateAsync`、这个 API 从哪个版本起可用」，这篇就算读完了。
