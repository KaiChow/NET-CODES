# Day 21：状态、优先级、负责人筛选与列表组合

## 1. 今天让项目多出什么

今天给 Day 19 的列表接口加上 PRD 第 2 节要求的筛选能力：按状态、优先级、负责人过滤，外加标题关键字；并且筛选要与分页、排序、白名单**组合**起来仍然正确。

**看到什么算对**：`?status=1&priority=2` 只返回同时满足两个条件的行；`?assigneeId=1&sort=Priority&direction=desc&page=1&pageSize=2` 返回该负责人的第一页且总数只统计筛选后的行；`?status=99` 返回 `400` 而不是 500；`?keyword=讲义` 走参数化的 `LIKE`，不拼接 SQL。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server`，重点在 Controller 里「把可选参数收敛成 `IQueryable` 的 `Where` 节点」，以及这些节点最终翻译成什么 SQL、能不能用上 Day 17 建的索引。

**依赖前一天的哪个可运行结果**：Day 20 的 CRUD 能造数据、能删数据，Day 19 的 `GET /api/workitems` 能返回分页结果。今天不新建表、不改 Migration、不动 Service 层。

**全局地图（沿用 Day 16，只标今天变化）**：链路不变；数据模型不变（今天只消费 Day 17 的两个索引）；API 契约表第一行 `GET /api/workitems` 今天补齐「筛选」这一半，至此该行完整。

## 2. 先跑起来（知其然）

**把 Day 19 的 `List` 方法整体替换成下面这版**（不是零散加几行，避免漏掉 `total` 的统计口径；方法片段沿用 `WorkItemsController` 的 `namespace` 与 `using`）：

```csharp
[HttpGet]
public async Task<ActionResult<PagedResult<WorkItemListItemDto>>> List(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    [FromQuery] string? sort = null,
    [FromQuery] string? direction = null,
    [FromQuery] int? status = null,
    [FromQuery] int? priority = null,
    [FromQuery] int? assigneeId = null,
    [FromQuery] string? keyword = null)
{
    // PRD 5.7：分页参数限制范围
    page = page < 1 ? 1 : page;
    pageSize = pageSize is < 1 or > 100 ? 20 : pageSize;

    // PRD 5.2：枚举值必须过白名单，非法给明确 400
    if (status is not null && !Enum.IsDefined(typeof(WorkItemStatus), status.Value))
        return BadRequest("状态值非法");
    if (priority is not null && !Enum.IsDefined(typeof(WorkItemPriority), priority.Value))
        return BadRequest("优先级值非法");

    var sortKey = ResolveSort(sort);
    var desc = string.Equals(direction, "desc", StringComparison.OrdinalIgnoreCase);

    IQueryable<WorkItem> query = _db.WorkItems.AsNoTracking();

    // 每个可选参数只在有值时追加一个 Where，EF Core 会参数化，不拼字符串
    if (status is not null)
        query = query.Where(x => x.Status == (WorkItemStatus)status.Value);
    if (priority is not null)
        query = query.Where(x => x.Priority == (WorkItemPriority)priority.Value);
    if (assigneeId is not null)
        query = query.Where(x => x.AssigneeId == assigneeId.Value);
    if (!string.IsNullOrWhiteSpace(keyword))
    {
        var k = keyword.Trim();
        query = query.Where(x => x.Title.Contains(k));     // 翻译为参数化 LIKE '%k%'
    }

    IOrderedQueryable<WorkItem> ordered = sortKey switch
    {
        "DueDate"  => desc ? query.OrderByDescending(x => x.DueDate)   : query.OrderBy(x => x.DueDate),
        "Priority" => desc ? query.OrderByDescending(x => x.Priority)  : query.OrderBy(x => x.Priority),
        "Title"    => desc ? query.OrderByDescending(x => x.Title)     : query.OrderBy(x => x.Title),
        _          => desc ? query.OrderByDescending(x => x.CreatedAt) : query.OrderBy(x => x.CreatedAt)
    };
    ordered = ordered.ThenBy(x => x.Id);                    // 稳定排序，翻页不重不漏

    var total = await ordered.CountAsync();                // 注意：统计的是筛选后的行数
    var items = await ordered
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(x => new WorkItemListItemDto
        {
            Id = x.Id, Title = x.Title, Status = x.Status,
            Priority = x.Priority, AssigneeId = x.AssigneeId,
            DueDate = x.DueDate, CreatedAt = x.CreatedAt
        })
        .ToListAsync();

    return new PagedResult<WorkItemListItemDto>
    {
        Items = items, Total = total, Page = page, PageSize = pageSize
    };
}
```

`ResolveSort` 和 `SortFields` 白名单保持 Day 19 那版不动。

**构建并逐条验证**

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k "https://localhost:7029/api/workitems?status=1&priority=2"
curl -k "https://localhost:7029/api/workitems?assigneeId=1&sort=Priority&direction=desc&page=1&pageSize=2"
curl -k -i "https://localhost:7029/api/workitems?status=99"
curl -k "https://localhost:7029/api/workitems?keyword=%E8%AE%B2%E4%B9%89"
curl -k "https://localhost:7029/api/workitems?status=1&priority=2&assigneeId=1&keyword=%E8%AE%B2%E4%B9%89&sort=Title&direction=asc&page=1&pageSize=10"
```

看到什么算对（用 Day 19 的四条演示数据核对；Day 20 增删过数据的话，以当前库里实际数据为准，别死记数字）：

- 第一条 `total` 为 1，只有「写讲义」（`Status=1, Priority=2`）；
- 第二条 `total` 为 2（负责人 1 的两条），`items` 按 `Priority` 降序、`pageSize=2`；
- 第三条 `400` 且 body 是「状态值非法」；
- 第四条 `total` 为 1，命中「写讲义」（URL 里是「讲义」的 UTF-8 编码）；
- 第五条是四个筛选 + 排序 + 分页的组合，返回同样的 1 条且 `page=1, pageSize=10`。

想看清生成了什么 SQL，在 Development 环境看日志里的 `Microsoft.EntityFrameworkCore.Database.Command` 记录，能看到带 `@__status_0` 这类参数占位符的 `SELECT`，而不是把值拼进 SQL 文本。

## 3. 再看为什么（所以然）

**数据流**：拿 `List` 看，四个 `if` 不是「先查出来再在内存里过滤」，而是往同一个 `IQueryable` 上追加 `Where` 节点；`CountAsync()` 时 EF Core 把整棵树翻译成带 `WHERE` 与参数的 `SELECT COUNT(*)`，`ToListAsync()` 时再翻译成带 `WHERE ... ORDER BY ... OFFSET ... FETCH` 的 `SELECT`。所以 `total` 天然是**筛选后**的总数，前端分页控件才不会显示错误的页数。这也是 Day 19 讲过的「表达式树」真正发挥作用的地方。

索引方面，Day 17 建的 `IX_WorkItem_Status_CreatedAt` 是 `(Status, CreatedAt)` 复合索引，`IX_WorkItem_AssigneeId` 是单列索引。`?status=1` 走最左前缀 `Status`；`?status=1` 再按 `CreatedAt` 排序能顺带利用索引顺序；`?assigneeId=1` 走自己的索引。多个条件同时出现时优化器选一个最合适的索引，其余条件做剩余过滤——这不是「建了索引就一定快」，但至少不会全表扫描。

**为什么不写更简单的那种**：新手直觉的两个版本：

```csharp
// 版本 A：把可选参数写成 OR 兜底，图省事
query = query.Where(x => (status == null || x.Status == (WorkItemStatus)status.Value));

// 版本 B：拼 SQL 字符串
var sql = "SELECT * FROM WorkItem WHERE 1=1";
if (status is not null) sql += " AND Status = " + status;
```

具体崩在哪：

- 版本 A 的 `OR` 会让优化器难以精确使用索引（SARGable 被破坏），数据量大时退化成扫描；而且把「不传参数」这件事也塞进了 SQL，执行计划被一个参数值绑死（参数嗅探）。上面那版按「有值才追加 Where」能让不筛选时走干净的计划、筛选时走带参数的计划。
- 版本 B 直接违反 `AGENTS.md`「不允许拼接用户输入形成 SQL」和 PRD 5.7 白名单要求，是注入漏洞；`keyword` 尤其危险。EF Core 的 `Contains(k)` 会生成参数化 `LIKE`，输入里的 `%`、`'` 都被当普通字符处理。
- `Contains` 翻译成 `LIKE '%k%'` 前后都有通配符，**索引失效**——这是可接受的取舍（本期范围小、无全文检索需求），但要说清楚：公司里若真要做中间包含搜索，通常上全文索引或搜索引擎，不是硬扛 `LIKE '%...%'`；`AGENTS.md` 也要求不引入当前任务不需要的复杂度。

**失败路径与边界**：`status` / `priority` 非法 → 明确 `400`；`assigneeId` 不存在 → 返回空列表而不是 400（筛选条件查无结果属正常）；`keyword` 全空格 → `IsNullOrWhiteSpace` 后不追加条件；`page` 越界 → 兜底值；无匹配 → `items: []`、`total: 0`。注意 `assigneeId` 可空列与筛选的关系：`AssigneeId IS NULL` 的行不会被 `assigneeId=1` 命中，这是正确的；本期不提供「只看未分配」的筛选项，若以后要加，用显式的 `unassignedOnly` 参数，**别用 `assigneeId=0` 当哨兵**（0 是合法用户 id，语义会混）。

**按 Day 16 决策记录取用的分支写法**：

- 决策 1 软删除：Day 17 的 `HasQueryFilter` 已让 `_db.WorkItems` 自动排除已删行，今天所有筛选与 `total` 都自动生效，无需改代码；物理删除则本就不存在已删行。
- 决策 3「评论能否编辑/删除」、决策 4「负责人是否必须」：今天都不改代码，但要知道决策 4 若改成「必须」，`AssigneeId` 就不再是 `int?`，这里 `assigneeId` 参数与 `Where` 的类型要跟着调整。

## 4. 自己改一遍

不动 `List` 的骨架，做同结构的一件事：加一个 `?assigneeIds=` 多选参数（逗号分隔的 id 列表），用 `IN` 语义筛选。提示：先 `Split(',')` 并逐个 `int.TryParse` 收敛成 `List<int>`，解析不出就忽略非法项（给明确结果而非抛异常），再用 `ids.Contains(x.AssigneeId.Value)`；注意 `AssigneeId` 是 `int?`，`Contains` 里要处理可空。

**自我检查信号**：`?assigneeIds=1,2` 返回负责人 1 或 2 的行；`?assigneeIds=1,abc,999` 不报错、只按 `1` 和 `999` 过滤；`?assigneeIds=` 等价于不筛选；生成的 SQL 里能看到 `IN` 与参数占位符。能说出「为什么列表参数要先收敛再进查询」，就说明看懂了白名单与参数化。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`?status=1` 返回 `total` 正确但 `items` 是空，或翻到第二页出现重复行。
根因：`total` 用筛选后的 `ordered.CountAsync()`、`items` 却用了另一个未筛选的 query；或排序没有唯一 tie-breaker。
修复：确认 `CountAsync` 与 `ToListAsync` 用的是同一个 `ordered`；所有分页保留 `ThenBy(x => x.Id)`。
下次如何识别：`total` 与 `items` 不一致先查「是不是两个不同的 IQueryable」。

**坑 2**
现象：关键字搜索报错，或输入 `%` 后返回全部数据。
根因：把 `keyword` 当成 SQL 片段拼进去了，或用了 `EF.Functions.Like` 却没转义通配符。
修复：用 `x.Title.Contains(k)`（EF Core 会参数化并转义），不要拼字符串；`AGENTS.md` 禁止拼接用户输入形成 SQL。
下次如何识别：任何用户输入进查询，先确认生成的是参数占位符而不是字面量。

**坑 3**
现象：`?status=99` 返回 500 或静默返回空列表。
根因：`(WorkItemStatus)99` 强转不抛异常（Day 16 知识点讲过），EF Core 会拿这个值去查，查不到就空列表，看起来像「没数据」而不是「参数非法」。
修复：保留 `Enum.IsDefined` 前置校验并返回明确 `400`；PRD 5.2 与 5.8 都要求这个结果。
下次如何识别：枚举入参一律先过白名单，再进查询或强转。

**坑 4**
现象：加了筛选后接口变慢，日志里出现全表扫描。
根因：`keyword` 的 `LIKE '%...%'` 前后通配导致索引失效，或复合索引 `(Status, CreatedAt)` 被 `?assigneeId=1&sort=DueDate` 这类组合绕开。
修复：先用日志里的实际 SQL 与执行计划确认，再决定是调整索引还是限制搜索方式；不要一上来改实体或升级依赖。
下次如何识别：性能问题先看生成的 SQL 与索引最左前缀，不是先加缓存（`AGENTS.md` 禁止引入非当前任务所需复杂度）。

## 6. 这一遍留下了什么

现在能独立做的事：把多个可选筛选参数收敛成 `IQueryable` 的 `Where` 节点；让筛选与分页总数、稳定排序、排序白名单正确组合；用 `Enum.IsDefined` 挡非法枚举入参；用参数化 `Contains` 做关键字搜索；从日志里看懂生成的 SQL 与参数占位符。

现在能解释的事：为什么「有值才追加 Where」比 `OR` 兜底更利于索引；为什么 `total` 必须是筛选后的行数；`LIKE '%...%'` 为什么索引失效以及公司里的替代方案；复合索引最左前缀怎么影响查询；为什么不能用魔法值当「未分配」的哨兵。

**还不理解的点**（自己填）：
-
-
