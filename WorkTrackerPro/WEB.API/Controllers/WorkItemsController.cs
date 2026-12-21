using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WEB.API.Data;
using WEB.API.DTOs;

// ─────────────────────────────────────────────────────────────────────────────
// Controller 处在链路 Browser → Controller → Service → DbContext → SQL Server 的第二格。
// 职责边界（AGENTS.md 第 5 节）：只做 HTTP 协议层的事——路由、模型绑定、状态码、DTO 转换，
// 不堆积复杂业务规则。本阶段 Service 层尚未落地（csproj 里只有空的 Services 目录），
// 所以暂时直接注入 AppDbContext；这是训练期的过渡形态，后续应把查询/校验抽进 Service。
// ─────────────────────────────────────────────────────────────────────────────

namespace WEB.API.Controllers
{
    // [Route("api/[controller]")] 中的 [controller] 是路由令牌，运行时替换为类名去掉
    // "Controller" 后缀的结果，即 api/WorkItems；ASP.NET Core 路由不区分大小写，
    // 因此对外等价于 PRD 第 6 节约定的 /api/workitems。
    // 类级路由 + 方法级 [HttpGet]/[HttpPost] 特性共同组成「特性路由」，
    // 比全局约定路由更直观地体现 REST 契约。
    [Route("api/[controller]")]
    // [ApiController] 启用 API 专属约定：特性路由成为必需、自动模型验证失败返回 400、
    // 自动推断 [FromBody] 等绑定源、错误统一包装成 ProblemDetails。
    // 没有它，参数绑定错误和验证错误会被静默吞掉或返回 200，排查成本极高。
    [ApiController]
    public class WorkItemsController : ControllerBase
    {
        // ControllerBase（而非 Controller）：只提供 HTTP 结果相关的辅助方法（Ok/NotFound/BadRequest），
        // 不含视图渲染支持，适合纯 Web API。

        // readonly 保证构造完成后引用不再被改写；更重要的是它必须是「实例字段」而不是 static。
        // 原理：AddDbContext 把 AppDbContext 注册为 Scoped，一个请求一个实例、请求结束即 Dispose；
        // DbContext 的 ChangeTracker 不是线程安全的。若用 static 保存，所有请求会共享同一个
        // 实例，首个请求释放后后续请求拿到已释放对象（ObjectDisposedException），
        // 且静态引用会一直持有上下文导致内存泄漏，同时触发 CS8618 可空性警告。
        private readonly AppDbContext _context;

        // 构造函数注入：DI 容器每请求创建 Controller 时自动解析 Scoped 的 AppDbContext 传入。
        // 绝不自己 new AppDbContext(...)，否则会绕过 provider 配置（连接串、迁移、拦截器）
        // 和生命周期管理。这也是为什么 Program.cs 必须先 AddDbContext。
        public WorkItemsController(AppDbContext context)
        {
            _context = context;
        }

        // 排序白名单（PRD 5.7「排序字段使用白名单」、AGENTS.md「不允许拼接用户输入形成 SQL」）。
        // 原理：外部传入的字符串先经 OrdinalIgnoreCase 字典映射成内部「规范字段名」，
        // 调用方永远无法把任意列名或 "Title; DROP TABLE ..." 之类的内容带进查询。
        // 后续实现动态排序时，只能用映射后的规范名去选择固定的表达式分支，不能拼 SQL/表达式字符串。
        // 说明：这组和 ResolveSort 是分页/排序功能的预留，当前 List() 尚未接线使用。
        private static readonly Dictionary<string, string> SortFields =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["createdat"] = "CreatedAt",
                ["duedate"] = "DueDate",
                ["priority"] = "Priority",
                ["title"] = "Title"
            };

        // 白名单的安全兜底：命中则返回规范字段名，未命中（null / 非法值）一律回退 "CreatedAt"。
        // 「默认允许」比抛异常更适合列表接口，同时保证下游永远拿到可信的、有限的取值集合。
        private static string ResolveSort(string? requested) =>
            requested is not null && SortFields.TryGetValue(requested, out var canonical)
                ? canonical : "CreatedAt";

        // GET: api/WorkItems —— PRD 第 6 节的任务列表端点（分页、筛选、排序尚未实现）。
        // 返回 ActionResult<PagedResult<WorkItemListItemDto>> 而非裸 DTO：
        // ActionResult<T> 允许方法在将来返回 NotFound()/BadRequest() 等不同状态码，
        // 同时仍能被 OpenAPI 正确推导出 200 的响应体类型。
        [HttpGet]
        public async Task<ActionResult<PagedResult<WorkItemListItemDto>>> List()
        {
            // AsNoTracking()：声明这是「只读查询」。原理是 EF 默认会把查出的实体登记进
            // ChangeTracker 并保存原始值快照，用于后续 SaveChanges 的差异比对；
            // 列表查询不做写操作，跳过跟踪可省掉快照内存与身份解析开销。
            // 注意：写操作（先查再改再 SaveChanges）绝对不能加它。
            // 另外 DbSet<T> 本身就是 IQueryable<T>，无需再 AsQueryable()。
            var query = _context.WorkItems.AsNoTracking();

            // CountAsync 被 EF 翻译成 SELECT COUNT(*)，是独立于下方取数的第二条 SQL。
            // 异步 I/O 的意义：等待数据库响应时释放线程池线程去服务其他请求，而不是阻塞等待。
            var totalCount = await query.CountAsync();

            // 从这里到 ToListAsync 都是「构建表达式树」，尚未执行任何 SQL。
            // EF Core 的查询管道会把整条 IQueryable 链翻译成一条 T-SQL，而不是先取全表再在内存里处理：
            //   OrderByDescending → ORDER BY [CreatedAt] DESC
            //   Select（投影到 DTO）→ SELECT 只列出 DTO 用到的那几列
            // 投影的两个作用：① 不读取 Description/UpdatedAt 等用不到的列，减少 IO；
            // ② 不把持久化实体（含导航属性）暴露给外部，避免超额数据与序列化循环引用（AGENTS.md 第 5 节要求 DTO 隔离）。
            // 索引原理补一句：库里组合索引 IX_WorkItems_Status_CreatedAt 以 Status 打头，
            // 按「最左前缀原则」，当前只按 CreatedAt 排序还吃不到这个索引；
            // 等接上按状态筛选的条件后，它才能同时服务筛选与排序。
            var items = await query
                .OrderByDescending(wi => wi.CreatedAt)
                .Select(wi => new WorkItemListItemDto
                {
                    Id = wi.Id,
                    Title = wi.Title,
                    Status = wi.Status,
                    Priority = wi.Priority,
                    CreatedAt = wi.CreatedAt,
                    DueDate = wi.DueDate,
                    AssigneeId = wi.AssigneeId
                })
                // ToListAsync 是「查询物化」的触发点：此刻才真正打开连接、执行 SQL、填充列表。
                // 它来自 Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions，
                // 所以文件顶部必须 using Microsoft.EntityFrameworkCore；否则在 .NET 10 下
                // 编译器会去匹配 System.Linq.AsyncEnumerable 的同名方法（针对 IAsyncEnumerable<T>），
                // 报 CS0411「无法推断类型参数」——这正是本项目之前编译失败的根因。
                .ToListAsync();

            // 直接返回对象：框架用 System.Text.Json 序列化为 200 + camelCase JSON，
            // 枚举按 HasConversion<int>() 的口径输出为数字。
            // 目前只填 TotalCount / Items，PageNumber / PageSize 还是默认值 0，
            // 且没有 Skip/Take —— 分页属于「未写完的功能」，此处保持原状。
            return new PagedResult<WorkItemListItemDto>
            {
                TotalCount = totalCount,
                Items = items
            };

        }

        // ── 以下四个是 dotnet new webapi 模板留下的占位端点，尚未实现（按要求保留不改）──
        // PRD 第 6 节给它们定的契约分别是：详情、新增、更新、删除；
        // 落地时应当引入 Create/Update DTO、PrdRules 校验、Result<T> 结果契约、
        // Service 层与写操作日志（WorkItemLog），并让所有写操作返回明确成功/失败结果（PRD 5.8）。
        // 这些 [FromBody] string 与 void 返回值只是脚手架形状，不是业务实现。

        // GET api/<WorkItemsController>/5
        [HttpGet("{id}")]
        public string Get(int id)
        {
            return "value";
        }

        // POST api/<WorkItemsController>
        [HttpPost]
        public void Post([FromBody] string value)
        {
        }

        // PUT api/<WorkItemsController>/5
        [HttpPut("{id}")]
        public void Put(int id, [FromBody] string value)
        {
        }

        // DELETE api/<WorkItemsController>/5
        [HttpDelete("{id}")]
        public void Delete(int id)
        {
        }
    }
}
