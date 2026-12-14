using Microsoft.EntityFrameworkCore;
using Tracker.Data;
using Tracker.Dtos;
using Tracker.Model;

namespace Tracker.Services;

// ============================================================================
// WorkItemService：工作项的业务层
// ----------------------------------------------------------------------------
// 与 ProductService 同构，方便对照阅读：同一套分层、同样的 CancellationToken
// 全链路、同样的 AsNoTracking + Select 投影、同样的并发异常转业务结论。
// 差别在业务规则：工作项没有唯一键，所以没有查重与唯一约束冲突分支，
// 但多了数据清洗（标题空白复查、描述空白统一成 NULL）与**乐观并发**。
//
// 依赖方向：Controllers → Services → Data；Service 不引用 MVC，也不返回
// IActionResult，业务结论由 BusinessResults.cs 的 enum + record 表达。
// 版本在这里以 byte[] 传递，编解码由 Dtos/ConcurrencyToken.cs 负责，
// HTTP 头与状态码完全不进入这一层。
// ============================================================================
public sealed class WorkItemService(AppDbContext db, ILogger<WorkItemService> logger)
{
    // ------------------------------------------------------------------------
    // 投影中间载体：为什么读路径要分两步
    // ------------------------------------------------------------------------
    // 数据库里 RowVersion 是 byte[8]，契约里是 Base64 string。
    // Convert.ToBase64String 无法翻译成 SQL，若直接写进 Select 表达式，
    // 就要依赖 EF Core 的「顶层投影客户端求值」——能用，但把翻译边界藏了起来。
    // 显式分两步更清楚也更可控：
    //   ① SQL 只负责取列（Id / Title / Description / RowVersion）；
    //   ② 在内存里把 byte[] 编成字符串，组装最终 DTO。
    // 这也再次说明 AsNoTracking 的边界：读路径不跟踪，写路径才跟踪。
    // internal 让它留在业务层内部，不成为对外契约的一部分。
    // ------------------------------------------------------------------------
    internal sealed record WorkItemRow(int Id, string Title, string? Description, byte[]? RowVersion);

    private static WorkItemResponse ToResponse(WorkItemRow row) =>
        new(row.Id, row.Title, row.Description, ConcurrencyToken.Encode(row.RowVersion));

    public async Task<WorkItemResponse?> GetAsync(int id, CancellationToken cancellationToken)
    {
        var row = await db.WorkItems
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new WorkItemRow(item.Id, item.Title, item.Description, item.RowVersion))
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : ToResponse(row);
    }

    // 与 ProductService.ListAsync 同构的分页查询，方便对照阅读。
    // 关键点与那边一致：两条 SQL（CountAsync 求总数 + ToListAsync 取当前页）、
    // 稳定排序在 Skip 之前、Skip/Take 翻译成 OFFSET/FETCH、Select 投影在最后、
    // 全链路 CancellationToken。差别只在筛选字段（标题 vs 商品名）与多取一列版本。
    // 上限常量同样取自 PaginationLimits，两个 Service 不会出现两套分页规则。
    public async Task<PagedResult<WorkItemResponse>> ListAsync(
        string? keyword, int page, int pageSize, CancellationToken cancellationToken)
    {
        // 防御性归一化：见 ProductService 同处的注释，属于三层校验的第三层。
        var normalizedPage = Math.Max(page, 1);
        var normalizedPageSize = Math.Clamp(pageSize, 1, PaginationLimits.MaxPageSize);
        var skip = (int)Math.Min((long)(normalizedPage - 1) * normalizedPageSize, int.MaxValue);

        var query = db.WorkItems.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            query = query.Where(item => item.Title.Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = totalCount == 0
            ? 0
            : (int)(((long)totalCount + normalizedPageSize - 1) / normalizedPageSize);

        var rows = await query
            .OrderBy(item => item.Id)
            .Skip(skip)
            .Take(normalizedPageSize)
            .Select(item => new WorkItemRow(item.Id, item.Title, item.Description, item.RowVersion))
            .ToListAsync(cancellationToken);

        var items = rows.Select(ToResponse).ToArray();
        return new PagedResult<WorkItemResponse>(items, normalizedPage, normalizedPageSize, totalCount, totalPages);
    }

    public async Task<WorkItemWriteResult> CreateAsync(WorkItemRequest request, CancellationToken cancellationToken)
    {
        // 业务层复查：框架的隐式 required 通常已拦下纯空格，
        // 这里保留归一化与复查作为纵深防御，也让 Service 可被非 HTTP 入口复用。
        if (!TryNormalizeTitle(request.Title, out var title))
        {
            return new WorkItemWriteResult(WorkItemWriteStatus.InvalidTitle, null);
        }

        var item = new WorkItem
        {
            Title = title,
            Description = NormalizeDescription(request.Description)
        };

        db.WorkItems.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        // SaveChangesAsync 之后 Id 与 RowVersion 都已由数据库生成并回填：
        // IsRowVersion() 隐含 ValueGeneratedOnAddOrUpdate，INSERT 语句会带
        // OUTPUT INSERTED.[Id], INSERTED.[RowVersion]。所以这里能直接给出
        // 新行的版本，让 201 响应带上 ETag，调用方可以立刻继续编辑。

        logger.LogInformation("工作项已创建，WorkItemId={WorkItemId}", item.Id);
        return new WorkItemWriteResult(WorkItemWriteStatus.Success, ToResponse(
            new WorkItemRow(item.Id, item.Title, item.Description, item.RowVersion)));
    }

    // ========================================================================
    // 更新：乐观并发的核心落点
    // ------------------------------------------------------------------------
    // expectedVersion 来自 HTTP 的 If-Match，由控制器解码后传入。
    // 【为什么 Service 收 byte[] 而不是字符串】Service 不该知道 ETag 语法、
    // 引号、Base64 这些 HTTP 契约细节；它只关心"客户端当时看到的是哪个版本"。
    // 非空类型也表达了一条约束：HTTP 层必须先把缺失 If-Match 挡成 428。
    // 非 HTTP 入口没有版本概念时只能传空数组，WHERE 必然不匹配 → 冲突，
    // 属于 fail-closed：宁可拒绝，也不会静默覆盖（见 docs/08）。
    // ========================================================================
    public async Task<WorkItemWriteResult> UpdateAsync(
        int id, UpdateWorkItemRequest request, byte[] expectedVersion, CancellationToken cancellationToken)
    {
        if (!TryNormalizeTitle(request.Title, out var title))
        {
            return new WorkItemWriteResult(WorkItemWriteStatus.InvalidTitle, null);
        }

        // 不加 AsNoTracking：更新需要原始值快照来生成只含变化列的 UPDATE。
        var item = await db.WorkItems.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (item is null)
        {
            return new WorkItemWriteResult(WorkItemWriteStatus.NotFound, null);
        }

        // --------------------------------------------------------------------
        // 【整份实现里最关键的一行】覆盖并发令牌的 OriginalValue
        // --------------------------------------------------------------------
        // 上面是跟踪查询，变更跟踪器已把「刚从库里读到的当前值」记成
        // RowVersion 的 OriginalValue。若直接 SaveChangesAsync，生成的
        //   UPDATE ... WHERE Id=@id AND RowVersion=@刚读到的值
        // 必然命中（那就是库里的值），跨请求的丢失更新一点没挡住——
        // 只是把并发窗口缩小到 SELECT 与 UPDATE 之间。
        //
        // 真正要比较的是**客户端当初看到的版本**（存在于 If-Match 头里）。
        // 把它写进 OriginalValue，WHERE 才表达「仅当这行还停在我看到的
        // 版本时才允许写」。EF Core 用 OriginalValue 生成并发令牌的 WHERE，
        // 用 CurrentValue 生成 SET，两者分工不同：
        // 设置 OriginalValue 不会把属性标成 Modified，也不改 CurrentValue。
        // --------------------------------------------------------------------
        db.Entry(item).Property(x => x.RowVersion).OriginalValue = expectedVersion;

        item.Title = title;
        item.Description = NormalizeDescription(request.Description);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            // WHERE 带并发令牌却影响了 0 行：可能是版本过期，也可能是行被并发删除。
            // 两者在 HTTP 语义上都算「If-Match 前提失效」，统一由控制器翻译成 412。
            // 这里刻意不再发一条 AnyAsync 去区分 404/412：少一次查询，
            // 也避免两个结论随并发窗口漂移。调用方重新 GET 自然会看到 404。
            logger.LogWarning(exception, "更新时版本已过期或行被并发删除，WorkItemId={WorkItemId}", id);
            return new WorkItemWriteResult(WorkItemWriteStatus.ConcurrencyConflict, null);
        }

        // SaveChangesAsync 后 RowVersion 已被 UPDATE ... OUTPUT 回填成新值。
        // 把更新后的行带回去，控制器据此回写新的 ETag（204 也能带 ETag）。
        return new WorkItemWriteResult(WorkItemWriteStatus.Success, ToResponse(
            new WorkItemRow(item.Id, item.Title, item.Description, item.RowVersion)));
    }

    // 删除同样带 If-Match：否则 A 读到、B 改了、A 仍能把已被别人更新过的行删掉，
    // 用户等于在陈旧信息上做了决定。DELETE 的 WHERE 也会带并发令牌，
    // 影响 0 行时 EF Core 同样抛 DbUpdateConcurrencyException。
    // 返回值从 bool 升级为 WorkItemWriteStatus：需要区分「不存在」与「版本过期」。
    public async Task<WorkItemWriteStatus> DeleteAsync(
        int id, byte[] expectedVersion, CancellationToken cancellationToken)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (item is null)
        {
            return WorkItemWriteStatus.NotFound;
        }

        db.Entry(item).Property(x => x.RowVersion).OriginalValue = expectedVersion;
        db.WorkItems.Remove(item);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            logger.LogWarning(exception, "删除时版本已过期或行被并发删除，WorkItemId={WorkItemId}", id);
            return WorkItemWriteStatus.ConcurrencyConflict;
        }

        return WorkItemWriteStatus.Success;
    }

    // 数据清洗集中在一处：空白描述统一存成 NULL，让"没写描述"在库里只有一种表示。
    // 若各处各自 Trim，迟早出现 "" / null / "  " 混存，查询和统计都要额外兜底。
    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    // 用 string? 接是为了让归一化逻辑自成闭环，即使校验规则调整也不会空引用。
    private static bool TryNormalizeTitle(string? title, out string normalized)
    {
        normalized = title?.Trim() ?? string.Empty;
        return normalized.Length > 0;
    }
}
