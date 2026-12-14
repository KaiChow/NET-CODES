using Microsoft.EntityFrameworkCore;
using Tracker.Data;
using Tracker.Dtos;
using Tracker.Model;

namespace Tracker.Services;

// ============================================================================
// ProductService：商品的业务层
// ----------------------------------------------------------------------------
// 【分层位置】Controllers → Services → Data(AppDbContext)。
// 本类承载「业务规则 + 数据访问编排」：SKU 归一化、价格位数复查、查重、
// 唯一约束冲突处理、并发竞态处理、数据清洗。控制器只剩 HTTP 语义翻译。
//
// 【依赖注入】主构造函数注入 AppDbContext 与 ILogger<ProductService>。
// Program.cs 里注册为 Scoped，与 AppDbContext 的生命周期一致：
// 同一请求内两者共享同一个 DbContext 实例（同一变更跟踪器与事务边界），
// 绝不能把 Service 注册成 Singleton——那会让 Scoped 的 DbContext 被长期持有。
//
// 【日志】使用结构化消息模板（{ProductId}、{Sku} 是命名占位符，不是字符串拼接）。
// 结构化日志能被日志系统按字段检索和聚合，例如"查出所有 SkuConflict"；
// 拼接成字符串后这些信息就丢失了。
// ============================================================================
public sealed class ProductService(AppDbContext db, ILogger<ProductService> logger)
{
    // 只读查询：AsNoTracking 跳过变更跟踪器的原始值快照，
    // Select 投影让 SQL 只取需要的列，同时不把实体暴露给上层。
    public Task<ProductResponse?> GetAsync(int id, CancellationToken cancellationToken) =>
        db.Products
            .AsNoTracking()
            .Where(product => product.Id == id)
            .Select(product => new ProductResponse(product.Id, product.Name, product.Sku, product.ReferencePrice))
            .SingleOrDefaultAsync(cancellationToken);

    // IQueryable 是"查询描述"而非结果：Where / OrderBy / Select 只构造表达式树，
    // 直到 ToListAsync / CountAsync 才翻译成 SQL 并执行（延迟执行）。
    // 因此可以先按 keyword 组合条件，再让「总数查询」与「当前页查询」共用
    // 同一个未执行的 query，各自翻译成一条 SQL，不会提前访问数据库。
    // Contains 会被翻译成 SQL 的模糊匹配（LIKE / CHARINDEX），在数据库侧过滤。
    //
    // 【为什么一个列表接口会发两条 SQL】
    // 前端既要当前页数据，也要知道总共有多少页/能不能翻。COUNT(*) 与
    // 带 OFFSET/FETCH 的查询无法合并成一条普通 SQL（除非用窗口函数，代价更高），
    // 所以是 CountAsync + ToListAsync 两次往返。这是分页的固有成本，不是浪费。
    // 两条语句之间不套事务，高并发写入时 TotalCount 与 Items 可能轻微不一致；
    // 对列表展示可接受，要求严格一致才需要快照隔离或单条窗口函数查询。
    public async Task<PagedResult<ProductResponse>> ListAsync(
        string? keyword, int page, int pageSize, CancellationToken cancellationToken)
    {
        // 第三层校验（业务层防御性归一化）：HTTP 层的 [Range] 已挡住非法值，
        // 但 Service 可能被定时任务、消息队列等非 HTTP 入口复用；在这里再钳一次，
        // 保证永远不会出现负数 Skip 或超过上限的 Take。规则来自 PaginationLimits，
        // 与契约注解共用同一个常量，避免两处规则漂移。
        var normalizedPage = Math.Max(page, 1);
        var normalizedPageSize = Math.Clamp(pageSize, 1, PaginationLimits.MaxPageSize);

        var query = db.Products.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            query = query.Where(product => product.Name.Contains(term));
        }

        // 第一条 SQL：SELECT COUNT(*) FROM Products WHERE ...
        // 必须用未加 Skip/Take 的 query，否则总数会变成"当前页条数"。
        var totalCount = await query.CountAsync(cancellationToken);

        // 向上取整用 long 计算再转回 int：totalCount 接近 int.MaxValue 时，
        // (totalCount + pageSize - 1) 用 int 会溢出。空结果约定为 0 页。
        var totalPages = totalCount == 0
            ? 0
            : (int)(((long)totalCount + normalizedPageSize - 1) / normalizedPageSize);

        // Skip 接收 int，超大 page 相乘可能溢出成负数；用 long 计算后钳到上限，
        // 超出时自然返回空页，而不是把负数 OFFSET 发给数据库。
        var skip = (int)Math.Min((long)(normalizedPage - 1) * normalizedPageSize, int.MaxValue);

        // 第二条 SQL：SELECT ... ORDER BY Id OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY
        // 顺序关键：稳定排序必须在 Skip 之前。SQL 不保证无 ORDER BY 时的行序，
        // 排序不稳定会让翻页出现重复行或漏行；自增主键 Id 提供全序。
        // Skip 之前绝不能出现 ToListAsync，否则变成"内存分页"——先把整表拉回内存。
        // Select 投影放在最后，让 SQL 只取需要的列且不暴露实体。
        var items = await query
            .OrderBy(product => product.Id)
            .Skip(skip)
            .Take(normalizedPageSize)
            .Select(product => new ProductResponse(product.Id, product.Name, product.Sku, product.ReferencePrice))
            .ToListAsync(cancellationToken);

        return new PagedResult<ProductResponse>(items, normalizedPage, normalizedPageSize, totalCount, totalPages);
    }

    public async Task<ProductCreateResult> CreateAsync(ProductRequest request, CancellationToken cancellationToken)
    {
        // 第三层校验（业务层）：数据库列是 decimal(18,2)，超出两位会被静默舍入，
        // 与其悄悄改掉调用方的金额，不如明确拒绝，让控制器返回 400。
        // `is decimal price` 是类型模式：decimal? 有值时把值取出到 price，同时完成 null 判断。
        if (request.ReferencePrice is decimal price && price != decimal.Round(price, 2))
        {
            return new ProductCreateResult(ProductCreateStatus.InvalidPrice, null);
        }

        // 归一化：ToUpperInvariant 而不是 ToUpper，后者依赖当前线程区域文化，
        // 某些语言（如土耳其语）里 i 的大写规则不同，会让编码去重结果不稳定。
        var sku = request.Sku.Trim().ToUpperInvariant();

        // 应用层查重：给出友好的"已存在"结论。
        // 但两个并发请求可能同时通过检查，所以还需要数据库唯一索引兜底（见下方 catch）。
        if (await db.Products.AnyAsync(product => product.Sku == sku, cancellationToken))
        {
            logger.LogInformation("新增商品被拒绝：SKU 已存在，Sku={Sku}", sku);
            return new ProductCreateResult(ProductCreateStatus.SkuConflict, null);
        }

        var product = new Product
        {
            Name = request.Name.Trim(),
            Sku = sku,
            ReferencePrice = request.ReferencePrice
        };

        // Add 只在变更跟踪器里标记 Added；SaveChangesAsync 才是工作单元的提交点，
        // 它在事务内生成 INSERT 并回填自增 Id，所以 Id 要到保存后才有值。
        db.Products.Add(product);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        // 数据库唯一索引拦住"检查通过后仍被并发插入"的漏网之鱼。
        // when 是异常过滤器：条件不成立时本 catch 根本不进入，异常继续上抛，
        // 交给 Middleware/GlobalExceptionHandler 统一处理，原始堆栈保持完整。
        catch (DbUpdateException exception) when (SqlServerErrors.IsUniqueViolation(exception))
        {
            logger.LogWarning(exception, "新增商品触发唯一约束冲突，Sku={Sku}", sku);
            return new ProductCreateResult(ProductCreateStatus.SkuConflict, null);
        }

        logger.LogInformation("商品已创建，ProductId={ProductId}, Sku={Sku}", product.Id, product.Sku);
        return new ProductCreateResult(
            ProductCreateStatus.Success,
            new ProductResponse(product.Id, product.Name, product.Sku, product.ReferencePrice));
    }

    // 返回 bool 表示"是否找到并更新成功"，由控制器翻译成 204 / 404。
    public async Task<bool> RenameAsync(int id, string name, CancellationToken cancellationToken)
    {
        // 故意不加 AsNoTracking：查出的实体要被变更跟踪器记录原始值快照，
        // 改 Name 后 SaveChangesAsync 才能对比出变化列、只生成该列的 UPDATE。
        var product = await db.Products.SingleOrDefaultAsync(product => product.Id == id, cancellationToken);
        if (product is null)
        {
            return false;
        }

        product.Name = name.Trim();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        // UPDATE 带 WHERE Id = @id，影响 0 行说明查到之后被别的请求删了。
        catch (DbUpdateConcurrencyException exception)
        {
            logger.LogWarning(exception, "改名时发生并发删除，ProductId={ProductId}", id);
            return false;
        }

        return true;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var product = await db.Products.SingleOrDefaultAsync(product => product.Id == id, cancellationToken);
        if (product is null)
        {
            return false;
        }

        db.Products.Remove(product); // 只标记 Deleted，真正发 SQL 的是 SaveChangesAsync
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            logger.LogWarning(exception, "删除时发生并发竞态，ProductId={ProductId}", id);
            return false;
        }

        return true;
    }
}
