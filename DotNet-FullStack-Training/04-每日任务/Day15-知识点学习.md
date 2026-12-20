# Day 15 知识点：关系映射、异步查询、AsNoTracking、分页

## 1. 关系映射原理：导航属性、外键与 `Include`

一对多关系里有**主体（Principal，一的一方）**和**依赖（Dependent，多的一方）**：依赖实体持有外键（`Comment.WorkItemId`），主体持有集合导航属性（`WorkItem.Comments`），依赖也可持有引用导航属性（`Comment.WorkItem`）。EF Core 靠约定（`<导航名>Id` 作外键）或 Fluent API 的 `HasOne(...).WithMany(...).HasForeignKey(...)` 建立映射；集合导航要初始化为空集合（`= new List<Comment>();`），否则新增从表时容易 NullReference，也避免把 `null` 与「空集合」混为一谈。

`Include(x => x.Comments)` 让 EF Core 在查询主体时**一并加载**从表，通常翻译成 `LEFT JOIN`（集合导航也可能拆成第二条查询，取决于提供程序的拆分策略）。EF Core 默认**不启用延迟加载**（需要额外包与 `virtual` 导航），所以「没 Include 就是 null/空」是常态；这其实是好事，避免前端一次序列化触发几十条隐藏 SQL（N+1）。关系加载的三种方式里，公司里最推荐**投影（第 5 节）**：直接 `Select` 出需要的字段，不加载完整实体，也不需要 Include。

```csharp
using Microsoft.EntityFrameworkCore;

public class WorkItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public ICollection<Comment> Comments { get; set; } = new List<Comment>();   // 集合导航初始化
}

public class Comment
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }        // 外键
    public string Content { get; set; } = string.Empty;
    public WorkItem? WorkItem { get; set; }    // 引用导航，可空
}

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<Comment> Comments => Set<Comment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Comment>()
            .HasOne(c => c.WorkItem)
            .WithMany(w => w.Comments)
            .HasForeignKey(c => c.WorkItemId)
            .OnDelete(DeleteBehavior.Restrict);   // 见第 2 节

        modelBuilder.Entity<Comment>().HasIndex(c => c.WorkItemId);  // 外键列索引，Day 7 原理
    }
}

public static class IncludeDemo
{
    public static async Task Run(AppDbContext db)
    {
        var item = await db.WorkItems
            .Include(w => w.Comments)             // 加载从表，通常生成 JOIN
            .FirstOrDefaultAsync(w => w.Id == 1);
        Console.WriteLine(item?.Comments.Count ?? 0);
    }
}
```

## 2. `DeleteBehavior` 与数据库级联的对应

`OnDelete` 决定删除主体时从表怎么办，与 Day 7 的 `ON DELETE` 一一对应：`Cascade` 连带删除从表（生成 `ON DELETE CASCADE`）、`Restrict` / `NoAction` 阻止删除被引用的行、`SetNull` 把可空外键置 NULL。EF Core 还有**客户端级联**：被跟踪的从表实体在 `SaveChanges` 时由 EF 自己发 DELETE；未被跟踪的从表则完全依赖数据库级联，两者行为不一致会埋坑，所以关系配置要与 Day 7 建表时的选择保持一致。

业务上要谨慎选 `Cascade`：一次删主体可能连带删掉大量从表记录，且 EF 生成的 DELETE 不显眼。公司里通常给「引用关系」用 `Restrict`，删除前在 Service 里显式检查并给 409（Day 13 的映射模式），或按需求确定软删除规则——本讲不定义 PRD 业务规则。

```csharp
// 删除前显式检查，给明确失败结果，而不是依赖级联悄悄删
public static async Task<bool> TryDeleteAsync(AppDbContext db, int id)
{
    var item = await db.WorkItems.FindAsync(id);
    if (item is null) return false;

    bool hasComments = await db.Comments.AnyAsync(c => c.WorkItemId == id);
    if (hasComments) return false;         // 被引用：交给 Controller 映射成 409

    db.WorkItems.Remove(item);
    return await db.SaveChangesAsync() == 1;
}
```

## 3. 异步查询 API 的分工与选型

数据库 I/O 一律用异步 API（仓库规范），对标 Day 6 的 `async`/`await` 原理：等待期间线程还给线程池，Web 应用才能扛住并发；用 `.Result` / `.Wait()` 阻塞等待在有同步上下文时可能死锁，也浪费线程。各方法分工：

- `ToListAsync` / `ToArrayAsync`：取多行；
- `FirstOrDefaultAsync`：取第一条，没有返回 `null`（`T?`），**按非主键条件查**时用；
- `SingleOrDefaultAsync`：断言最多一条，多于一条抛异常，适合按唯一键查；
- `AnyAsync`：只判断存在，翻译成 `EXISTS`/`TOP 1`，**不要**用 `CountAsync() > 0`；
- `CountAsync` / `SumAsync` / `MaxAsync`：在数据库侧聚合，不要把整表拉回内存再 LINQ to Objects 算；
- `FindAsync`：按主键查且**先查跟踪缓存**，命中不发 SQL，但不能带条件；
- `SaveChangesAsync`：提交变更，返回影响行数。

长查询应接受并把 `CancellationToken`（来自 `HttpContext.RequestAborted`）传给这些 API，客户端断开时能取消数据库查询，不浪费资源。`IQueryable` 的延迟执行同样成立：链式调用期间不发 SQL，只有这些终结方法才执行。

```csharp
public static class AsyncApiDemo
{
    public static async Task Run(AppDbContext db, CancellationToken ct)
    {
        bool exists = await db.WorkItems.AnyAsync(x => x.EstimateHours > 8m, ct);
        int total   = await db.WorkItems.CountAsync(ct);
        decimal sum = await db.WorkItems.SumAsync(x => x.EstimateHours, ct);

        var first = await db.WorkItems.FirstOrDefaultAsync(x => x.Title.StartsWith("写"), ct);
        var list  = await db.WorkItems.OrderBy(x => x.Id).Take(20).ToListAsync(ct);

        Console.WriteLine($"{exists} / {total} / {sum} / {first?.Title ?? "无"} / {list.Count}");
    }
}
```

## 4. `AsNoTracking` 原理、收益与副作用

跟踪查询时，EF Core 要为每行建立**原始值快照**、维护身份解析（同一主键只对应一个实体实例）与状态管理；只读列表查询根本不需要这些，`AsNoTracking()` 关掉跟踪可显著减少内存与 CPU 开销，也是教材 C04 明确要求掌握的写法。

副作用必须清楚：无跟踪实体**不在变更跟踪器里**，改它的属性后 `SaveChangesAsync` 不会生成 UPDATE（要靠 `Update` / `Attach` 显式附加）；同一主键在不同行可能被物化成**多个不同实例**（身份解析关闭），去重用 `Distinct` 时结果可能与预期不同；`Include` 与 `AsNoTracking` 可以组合，但从表实体同样无跟踪。所以「更新」路径用跟踪查询（`FindAsync` 或普通查询），「列表/报表/详情只读」路径用 `AsNoTracking`。若整个应用绝大多数查询都是只读，可在 `AddDbContext` 里设 `QueryTrackingBehavior.NoTracking` 全局默认，再对个别需要更新的查询显式 `AsTracking()`。

```csharp
public static class TrackingDemo
{
    // 只读列表：无跟踪 + 投影
    public static Task<List<WorkItemResponse>> ListAsync(AppDbContext db) =>
        db.WorkItems.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new WorkItemResponse { Id = x.Id, Title = x.Title })
            .ToListAsync();

    // 更新路径：必须跟踪，SaveChangesAsync 才能生成 UPDATE
    public static async Task<bool> RenameAsync(AppDbContext db, int id, string title)
    {
        var item = await db.WorkItems.FindAsync(id);
        if (item is null) return false;
        item.Title = title;
        return await db.SaveChangesAsync() == 1;
    }
}
```

## 5. 投影与查询效率：`SELECT` 到 DTO

`Select(x => new WorkItemResponse { ... })` 会被翻译成 `SELECT` 的**列清单**，只取需要的列；直接 `ToListAsync()` 再在内存里映射，则是把所有列（含 `nvarchar(max)` 长文本）拉回来，对应 Day 8「不写 `SELECT *`」的原理。投影还有一个关键优势：它**不需要 `Include`**——想拿「任务 + 评论数」，直接在投影里写 `x.Comments.Count()`，EF 翻译成子查询/聚合，既避免加载全部评论实体，也避免 N+1。

`Include` 是「加载完整相关实体」，投影是「只取要的字段」，两者不要叠加使用（Include 在投影前会被 EF 忽略，写了也是白写）。排查时用 `ToQueryString()` 看生成 SQL：确认列清单、JOIN 数量、有没有意外的第二条查询（Day 56 会深入 N+1 与慢查询）。

```csharp
public class WorkItemListItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public int CommentCount { get; set; }
    public string? AssigneeName { get; set; }
}

public static class ProjectionDemo
{
    public static async Task Run(AppDbContext db)
    {
        var query = db.WorkItems.AsNoTracking()
            .Select(x => new WorkItemListItem
            {
                Id = x.Id,
                Title = x.Title,
                CommentCount = x.Comments.Count(),       // 翻译成子查询，无需 Include
            });
        Console.WriteLine(query.ToQueryString());        // 检查生成的 SQL

        var rows = await query.ToListAsync();
        Console.WriteLine(rows.Count);
    }
}
```

## 6. 分页：稳定排序、总数与边界

`Skip` / `Take` 翻译成 `OFFSET / FETCH`，**必须有唯一确定的 `ORDER BY`**（Day 8 的 tie-breaker 原理）：只按 `CreatedAt DESC` 排序时同一时刻的多行顺序不稳定，翻页会重复或漏行，末尾补 `ThenBy(x => x.Id)`。总数用 `CountAsync()` **单独查一次**（不带 Skip/Take），和当前页一起装进 `PagedResult<T>` 返回；页码与页大小来自前端，必须先钳制边界（负数、超大页大小），配 Day 13 的 `PagingOptions`。

深分页（`OFFSET` 很大）代价高：数据库仍要扫描并丢弃前面所有行。数据量大时公司里改用 **keyset 分页**（记上一页最后一条的排序键，`WHERE CreatedAt < @last ORDER BY ... TAKE N`），能稳定走索引，但不支持直接跳到任意页。两种方案按业务是否要「跳页」选，不是性能上谁绝对更好。

```csharp
public class PagedResult<T>
{
    public int Total { get; init; }
    public int PageIndex { get; init; }
    public int PageSize { get; init; }
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();  // 空结果返回空数组
}

public static class PagingDemo
{
    public static async Task<PagedResult<WorkItemListItem>> GetPageAsync(
        AppDbContext db, int pageIndex, int pageSize, CancellationToken ct)
    {
        if (pageIndex < 1) pageIndex = 1;
        if (pageSize < 1 || pageSize > 100) pageSize = 20;

        var query = db.WorkItems.AsNoTracking();

        int total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)                                  // tie-breaker，稳定排序
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new WorkItemListItem { Id = x.Id, Title = x.Title })
            .ToListAsync(ct);

        return new PagedResult<WorkItemListItem>
        {
            Total = total, PageIndex = pageIndex, PageSize = pageSize, Items = items,
        };
    }
}
```

## 7. 可选条件与排序白名单

组合筛选时，**用 `if` 往 `IQueryable` 上按需加 `Where`**，而不是写 `(@p IS NULL OR col = @p)`：前者生成的 SQL 里根本没有多余条件，索引可用、执行计划稳定；后者是 Day 8 讲过的参数嗅探高发写法。因为 `IQueryable` 是延迟的，逐段 `query = query.Where(...)` 只是在表达式树上加节点，不会提前发 SQL。

排序字段**不能直接接前端字符串**拼进 `OrderBy`（既无法参数化列名，又会形成注入面与全表扫描）：用白名单 `switch` 映射到固定表达式，未知值走默认排序（列表按创建时间倒序）。这也是仓库规范「查询应考虑分页、排序白名单和只读查询」的落地方式。

```csharp
public static class FilterDemo
{
    public static async Task<List<WorkItemListItem>> SearchAsync(
        AppDbContext db, string? keyword, string? status, string? sortBy, CancellationToken ct)
    {
        IQueryable<WorkItem> query = db.WorkItems.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(keyword))
            query = query.Where(x => x.Title.StartsWith(keyword));   // 前缀匹配，可走索引
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(x => x.Status == status);            // 取值规则由需求另行确定

        IOrderedQueryable<WorkItem> ordered = sortBy switch
        {
            "hours" => query.OrderByDescending(x => x.EstimateHours).ThenBy(x => x.Id),
            "title" => query.OrderBy(x => x.Title).ThenBy(x => x.Id),
            _       => query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id),
        };

        return await ordered.Take(100)
            .Select(x => new WorkItemListItem { Id = x.Id, Title = x.Title })
            .ToListAsync(ct);
    }
}
```

## 8. 数据库 CRUD 的失败分支与事务边界

数据库版 CRUD 的形状：列表走 `AsNoTracking` + 投影 + 分页；详情走 `FirstOrDefaultAsync`（或 `FindAsync`）得到 `null` 即 404；新增 `Add` + `SaveChangesAsync`，唯一约束冲突（Day 10 唯一索引）映射成 409；更新**先查跟踪实体再改属性**，一次 `SaveChangesAsync` 由 EF Core 包在同一个事务里（Day 14 的事务边界）；删除先查、可检查引用关系再 `Remove`。所有失败给明确结果（`false` / `null` / 状态码），不把异常当流程控制；`SaveChangesAsync` 返回值是「影响行数」，可用来判断改动是否真的落库。

```csharp
public static class CrudServiceDemo
{
    public static async Task<bool> UpdateAsync(
        AppDbContext db, int id, UpdateWorkItemRequest request, CancellationToken ct)
    {
        var item = await db.WorkItems.FindAsync(new object[] { id }, ct);
        if (item is null) return false;                       // 404 的来源

        item.Title = request.Title.Trim();
        item.Description = request.Description;
        item.EstimateHours = request.EstimateHours;
        item.UpdatedAt = DateTime.UtcNow;
        return await db.SaveChangesAsync(ct) == 1;            // 一次事务、一次往返
    }

    public static async Task<bool> DeleteAsync(AppDbContext db, int id, CancellationToken ct)
    {
        var item = await db.WorkItems.FindAsync(new object[] { id }, ct);
        if (item is null) return false;
        if (await db.Comments.AnyAsync(c => c.WorkItemId == id, ct)) return false;  // 409 的来源

        db.WorkItems.Remove(item);
        return await db.SaveChangesAsync(ct) == 1;
    }
}
```

## 9. 综合：数据库 CRUD API

把关系映射、异步查询、`AsNoTracking`、投影、分页、可选条件、失败分支合成一个完整的 Controller：五个 Action 全异步，取消令牌从 `HttpContext.RequestAborted` 传入；列表返回 `PagedResult<T>`，详情/新增/更新/删除按 404/409/204 分支给明确结果。至此教材要求的 `Browser → Controller → Service → DbContext → SQL Server` 链路完整落地。

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/workitems")]
public class WorkItemsController : ControllerBase
{
    private readonly IWorkItemService _service;
    public WorkItemsController(IWorkItemService service) => _service = service;

    private CancellationToken Ct => HttpContext.RequestAborted;

    // GET /api/workitems?keyword=写&status=Open&pageIndex=1&pageSize=20
    [HttpGet]
    public async Task<ActionResult<PagedResult<WorkItemListItem>>> GetAll(
        [FromQuery] string? keyword, [FromQuery] string? status,
        [FromQuery] string? sortBy, [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 20)
        => Ok(await _service.GetPageAsync(keyword, status, sortBy, pageIndex, pageSize, Ct));

    // GET /api/workitems/7
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(WorkItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WorkItemResponse>> GetById(int id)
    {
        var dto = await _service.GetByIdAsync(id, Ct);
        return dto is null ? NotFound() : dto;
    }

    // POST /api/workitems
    [HttpPost]
    [ProducesResponseType(typeof(WorkItemResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<WorkItemResponse>> Create([FromBody] CreateWorkItemRequest request)
    {
        var result = await _service.CreateAsync(request, Ct);
        if (!result.IsSuccess)
            return Problem(title: "写入冲突", statusCode: StatusCodes.Status409Conflict);
        return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, result.Data);
    }

    // PUT /api/workitems/7
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateWorkItemRequest request)
    {
        var ok = await _service.UpdateAsync(id, request, Ct);
        return ok ? NoContent() : NotFound();
    }

    // DELETE /api/workitems/7
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var outcome = await _service.DeleteAsync(id, Ct);
        return outcome switch
        {
            DeleteOutcome.Deleted    => NoContent(),
            DeleteOutcome.NotFound   => NotFound(),
            _ => Problem(title: "仍被引用，无法删除", statusCode: StatusCodes.Status409Conflict),
        };
    }
}

public enum DeleteOutcome { Deleted, NotFound, Conflict }
```
