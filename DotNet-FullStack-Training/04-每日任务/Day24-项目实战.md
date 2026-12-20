# Day 24：任务评论

## 1. 今天让项目多出什么

今天点亮 PRD 第 6 节里评论那两行：`GET /api/workitems/{id}/comments` 与 `POST /api/workitems/{id}/comments`，并把 Day 17 定下的外键与级联约束真正用起来。

**看到什么算对**：对不存在的任务发评论返回 `404`；成功新增返回 `201` 且带 `Location` 或新评论 id；评论列表按 `CreatedAt` 稳定排序、支持分页；删除任务后再查该任务的评论返回 `404` 或空列表（取决于你在 Day 16 的删除决策，见第 3 段）；`dotnet build` 0 错误。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 全链路，重点是**从表写入与主表存在性预检**，以及外键约束在运行时怎么起作用。

**依赖前一天的哪个可运行结果**：Day 23 的统一错误响应（`404` 现在是 `ProblemDetails` 形状）、Day 22 的 Service 分层、Day 20 的 CRUD（能造任务、能删任务）、Day 17 已应用的 Migration（`Comment` 表与 `FK_Comment_WorkItem_WorkItemId` 都在库里）。

**全局地图（沿用 Day 16，只标今天变化）**：链路不变；数据模型不变（消费 `Comment` 表与外键）；API 契约表今天点亮 `GET|POST /api/workitems/{id}/comments` 两行。

## 2. 先跑起来（知其然）

**第一步：加评论 DTO**（`api/DTOs/CommentDto.cs`）：

```csharp
using System.ComponentModel.DataAnnotations;

namespace WorkTrackerPro.Api.DTOs;

public class CommentCreateDto
{
    [Required(ErrorMessage = "评论内容不能为空")]
    [StringLength(2000, ErrorMessage = "评论最长 2000 字符")]
    public string Content { get; set; } = string.Empty;

    [Required(ErrorMessage = "创建人不能为空")]
    [StringLength(100, ErrorMessage = "创建人最长 100 字符")]
    public string CreatedBy { get; set; } = string.Empty;
}

public class CommentDto
{
    public int Id { get; set; }
    public int WorkItemId { get; set; }
    public string Content { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
```

`CreatedBy` 本期由请求传入（PRD 第 3 节说明训练阶段使用模拟用户，本期不含正式登录），Day 30 代码审查时把它列为已知简化，不要今天自己造一套认证。

**第二步：在 `IWorkItemService` 加两个方法**（方法片段，沿用 `WorkTrackerPro.Api.Services` 命名空间与已有 `using`）：

```csharp
Task<Result<PagedResult<CommentDto>>> GetCommentsAsync(int workItemId, int page, int pageSize);
Task<Result<CommentDto>> AddCommentAsync(int workItemId, CommentCreateDto dto);
```

在 `WorkItemService` 里实现（追加到类中；沿用该文件的 `using` 与 `namespace`）：

```csharp
public async Task<Result<PagedResult<CommentDto>>> GetCommentsAsync(
    int workItemId, int page, int pageSize)
{
    page = page < 1 ? 1 : page;
    pageSize = pageSize is < 1 or > 100 ? 20 : pageSize;

    if (!await _db.WorkItems.AsNoTracking().AnyAsync(w => w.Id == workItemId))
        return Result<PagedResult<CommentDto>>.Fail("任务不存在", "NotFound");

    IOrderedQueryable<Comment> ordered = _db.Comments.AsNoTracking()
        .Where(c => c.WorkItemId == workItemId)
        .OrderBy(c => c.CreatedAt)
        .ThenBy(c => c.Id);                       // 稳定排序

    var total = await ordered.CountAsync();
    var items = await ordered
        .Skip((page - 1) * pageSize).Take(pageSize)
        .Select(c => new CommentDto
        {
            Id = c.Id, WorkItemId = c.WorkItemId, Content = c.Content,
            CreatedBy = c.CreatedBy, CreatedAt = c.CreatedAt
        })
        .ToListAsync();

    return Result<PagedResult<CommentDto>>.Ok(new PagedResult<CommentDto>
    {
        Items = items, Total = total, Page = page, PageSize = pageSize
    });
}

public async Task<Result<CommentDto>> AddCommentAsync(int workItemId, CommentCreateDto dto)
{
    if (string.IsNullOrWhiteSpace(dto.Content))
        return Result<CommentDto>.Fail("评论内容不能为空", "BadRequest");

    // 外键存在性预检：给出明确 404，而不是让数据库抛 FK 冲突变成 500
    if (!await _db.WorkItems.AsNoTracking().AnyAsync(w => w.Id == workItemId))
        return Result<CommentDto>.Fail("任务不存在", "NotFound");

    var comment = new Comment
    {
        WorkItemId = workItemId,
        Content = dto.Content,
        CreatedBy = dto.CreatedBy,
        CreatedAt = DateTime.UtcNow
    };
    _db.Comments.Add(comment);
    await _db.SaveChangesAsync();                 // 单表写入，SaveChanges 自身即事务边界
    return Result<CommentDto>.Ok(new CommentDto
    {
        Id = comment.Id, WorkItemId = comment.WorkItemId,
        Content = comment.Content, CreatedBy = comment.CreatedBy,
        CreatedAt = comment.CreatedAt
    });
}
```

**第三步：在 `WorkItemsController` 追加两个动作**（方法片段，沿用 Day 19 该文件的 `namespace` 与 `using`；`_service` 已在 Day 22 注入）：

```csharp
[HttpGet("{id:int}/comments")]
public async Task<ActionResult<PagedResult<CommentDto>>> GetComments(
    int id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
{
    var r = await _service.GetCommentsAsync(id, page, pageSize);
    return r.IsSuccess ? r.Data! : MapError(r.Code, r.Error);
}

[HttpPost("{id:int}/comments")]
public async Task<ActionResult<CommentDto>> AddComment(int id, CommentCreateDto dto)
{
    var r = await _service.AddCommentAsync(id, dto);
    return r.IsSuccess
        ? CreatedAtAction(nameof(GetComments), new { id, page = 1, pageSize = 20 }, r.Data)
        : MapError(r.Code, r.Error);
}
```

`CreatedAtAction` 指向评论列表动作，`Location` 会带上任务 id 与分页参数；若想要指向单条评论需要提供 `GET /api/workitems/{id}/comments/{commentId}`，本期 PRD 没有这个端点，先不引入。

**第四步：构建并逐条验证**

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
curl -k -i -X POST https://localhost:7029/api/workitems/1/comments -H "Content-Type: application/json" -d '{"content":"开始实现","createdBy":"张三"}'
curl -k -i -X POST https://localhost:7029/api/workitems/1/comments -H "Content-Type: application/json" -d '{"content":"补充边界用例","createdBy":"李四"}'
curl -k "https://localhost:7029/api/workitems/1/comments?page=1&pageSize=10"
curl -k -i -X POST https://localhost:7029/api/workitems/99999/comments -H "Content-Type: application/json" -d '{"content":"x","createdBy":"张三"}'
curl -k -i https://localhost:7029/api/workitems/99999/comments
```

看到什么算对：前两条 `201 Created` 且 body 带自增 `id`；第三条返回 `items` 按 `CreatedAt` 升序、`total` 为 2、`page=1, pageSize=10`；第四条 `404` 且 body 是 Day 23 的 `ProblemDetails` 形状（`title: "资源不存在"`）；第五条同样 `404`。id 用 Day 19/20 实际存在的任务 id，若任务已被删除先用 `POST /api/workitems` 建一条并记住返回的 id。

再用只读 SQL 确认外键确实生效（不是靠应用判断）：

```sql
SELECT c.Id, c.WorkItemId, c.Content, c.CreatedBy
FROM [Comment] AS c
WHERE c.WorkItemId = 1
ORDER BY c.CreatedAt, c.Id;
```

## 3. 再看为什么（所以然）

**数据流**：拿 `AddCommentAsync` 看，Controller 绑定 `CommentCreateDto` → `[ApiController]` 跑 DataAnnotations（Day 23）→ Service 先 `AnyAsync` 查主表是否存在 → 不存在返回 `Result.Fail("NotFound")` → 存在则 `Add` 一条 `Comment` → `SaveChangesAsync` 生成参数化 `INSERT`（`WorkItemId` 由路由 id 来，不由请求体传，客户端改不了归属）→ 回填自增 Id → `201` + `Location`。列表路径则是 `AnyAsync` 预检 + `Join` 都不需要，直接按 `WorkItemId` 过滤的 `SELECT`，因为评论表里已经有外键列。

**为什么不写更简单的那种**：新手直觉是「直接插，让数据库报错再说」或「把 WorkItemId 放进请求体」：

```csharp
// 新手直觉版本：不预检、归属由客户端传
public class CommentCreateDto { public int WorkItemId { get; set; } public string Content { get; set; } }
_db.Comments.Add(new Comment { WorkItemId = dto.WorkItemId, ... });
await _db.SaveChangesAsync();
```

具体崩在哪：

- 不预检时，插入不存在的 `WorkItemId` 会触发外键约束冲突，EF Core 抛 `DbUpdateException`，经 Day 23 的 `UseExceptionHandler` 变成 500——但「任务不存在」是**预期内的业务分支**，应该是 404。PRD 5.8 要求明确结果，500 是错误分类。
- 把 `WorkItemId` 放进请求体，客户端能给任意任务挂评论，路由里的 `{id}` 与 body 里的值还可能不一致；用路由 id 是 REST 的基本约束，也让 `AGENTS.md` 的 DTO 隔离更有意义。
- 只靠数据库外键约束挡脏数据也不够：约束是最后防线，但错误信息不可控、无法转成前端能懂的 404；应用层预检 + 数据库约束是两层，不是二选一。

`SaveChangesAsync` 今天仍是单表写入，本身就是事务，不需要显式 `BeginTransaction`（`AGENTS.md` 要求事务边界必须解释）。Day 25 加入操作日志后，「更新任务 + 写日志」变成两个表的写入，那时才需要显式事务——今天的写法正好是明天的对照 baseline。

**失败路径**：任务不存在 → 404；内容全空格 → Service 的 400（`[Required]` 挡不住空格，和 Day 23 标题同理）；内容超长 / 创建人为空 → 模型校验 400；数据库连接失败 → 全局 500；并发重复提交 → 本期会产生两条评论（PRD 本期不含幂等要求，Day 30 列为已知风险）；任务被删除后查评论 → 预检返回 404。

**按 Day 16 决策记录取用的分支写法**（照自己那条记录取一条）：

- 决策 1 **物理删除 + Cascade**（Day 17 默认配置）：删任务时评论被数据库级联带走，之后 `GET /comments` 因为主表预检失败返回 404。
- 决策 1 **软删除 + Restrict**：任务行还在但被 `HasQueryFilter` 过滤，`AnyAsync` 走的是 `_db.WorkItems` 也会自动过滤，因此返回 404、评论仍保留在库里——PRD 5.4「完成任务后仍保留历史记录」在这条分支下更容易满足。
- 决策 3 若评论**允许编辑/删除**：`Comment` 要加 `UpdatedAt`，并新增 `PUT|DELETE /api/workitems/{id}/comments/{commentId}` 两个端点（API 契约表要相应更新）；本期不允许则保持现在的只追加形态。
- 决策 5 非 UTC：把 `CreatedAt = DateTime.UtcNow` 换成 Day 22 里统一的时间提供函数，别只改这一处。

## 4. 自己改一遍

不动 Service 分层骨架，做同结构的一件事：给评论列表加上 Day 21 那种「按创建人筛选」的可选参数 `?createdBy=`，并且确认 `total` 统计的是筛选后的行数。提示：用 `if (!string.IsNullOrWhiteSpace(createdBy))` 追加 `Where(c => c.CreatedBy == createdBy.Trim())`，注意与 `WorkItemId` 条件是 AND 关系。

**自我检查信号**：`?createdBy=张三` 只返回张三的评论且 `total` 相应变小；`?createdBy=` 等价于不筛选；`?createdBy=不存在` 返回 `items: []`、`total: 0` 而不是 404（主表预检仍要独立做）。能说出「为什么主表预检和评论筛选是两个独立判断」，就说明看懂了外键与业务分支的分工。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`CreatedAtAction(nameof(GetComments), ...)` 启动时或请求时报「No route matches the supplied values」，或 `Location` 里缺 `id`。
根因：`GetComments` 的路由模板是 `{id:int}/comments`，`CreatedAtAction` 提供的路由值里必须有 `id`；上面代码给的是 `new { id, page = 1, pageSize = 20 }`，若参数名写成 `workItemId` 就匹配不上。
修复：保持匿名对象键名与路由参数名一致；用 `-i` 看 `Location` 响应头是否是预期 URL。
下次如何识别：生成 URL 的报错先对照路由模板里的参数名，不是先改 Controller。

**坑 2**
现象：`AddCommentAsync` 里 `_db.Comments` 或 `Comment` 报「找不到类型」。
根因：`WorkItemService.cs` 的 `using WorkTrackerPro.Api.Models;` 在 Day 22 已加，但若前面某天把实体类放到了别的命名空间，这里就会断。
修复：确认 `api/Models/Comment.cs` 是 `namespace WorkTrackerPro.Api.Models;`（Day 16 定的约定），`WorkItemService.cs` 顶部有对应 using；不要靠把类挪到全局命名空间绕过。
下次如何识别：跨文件类型找不到先看命名空间与 using 的一致性。

**坑 3**
现象：删除某任务时报外键约束冲突，或删完评论还在（与决策不一致）。
根因：Day 17 给 `Comment` 配的 `OnDelete` 与你的删除决策不一致；`WorkItemLog` 的删除行为也可能不同，两类从表一个 Cascade 一个 Restrict 就会出现「评论走了、日志挡住删除」。
修复：按 `AGENTS.md` 不要删数据绕过；核对 `OnModelCreating` 里两类从表的 `OnDelete` 是否一致、是否符合 PRD 5.5；需要改就走一条新 Migration 并审查 Up/Down。
下次如何识别：删除类 500 先看外键与级联配置，不是加重试。

**坑 4**
现象：评论列表翻页出现重复行，或新评论插在列表中间。
根因：`OrderBy(c => c.CreatedAt)` 没有唯一 tie-breaker，同一时间插入的多行顺序不保证；或插入时间用了与列表展示不同的时间口径。
修复：保留 `ThenBy(c => c.Id)`；确认 `CreatedAt` 赋值与 Day 16 决策 5 的口径一致。
下次如何识别：只要用了 `Skip/Take`，就检查排序是否唯一确定顺序。

## 6. 这一遍留下了什么

现在能独立做的事：实现带主表存在性预检的从表写入；用路由 id 决定归属、不让客户端改外键；写出带稳定排序与分页的从表列表；把外键约束与业务 404 分成两层；用只读 SQL 核对真实写入结果。

现在能解释的事：为什么 `SaveChangesAsync` 单表写入就是事务、什么时候才需要显式事务；为什么「任务不存在」应该是 404 而不是让数据库抛 500；`Cascade` 与 `Restrict` 分别怎么影响删除后的评论；软删除的 `HasQueryFilter` 为什么会自动影响 `AnyAsync` 预检；为什么 `WorkItemId` 不能放进请求体。

**还不理解的点**（自己填）：
-
-
