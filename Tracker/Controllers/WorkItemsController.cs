using Microsoft.AspNetCore.Mvc;
using Tracker.Dtos;
using Tracker.Services;

namespace Tracker.Controllers;

// ============================================================================
// WorkItemsController：工作项的接口层
// ----------------------------------------------------------------------------
// 与 ProductsController 同构：控制器只做 HTTP 语义翻译，业务规则在
// Services/WorkItemService.cs。两个控制器对照阅读，能清楚看到
// "同一套架构、不同业务规则"：商品有 SKU 唯一约束，工作项有乐观并发版本。
//
// [ApiController] 开启自动模型验证、绑定源推断、属性路由要求与统一错误格式；
// [Route("api/[controller]")] 中的 [controller] 占位符替换为类名去掉
// "Controller" 后缀 → WorkItems，所以前缀是 /api/WorkItems（保持不变，
// 避免破坏已有调用方）。
//
// CancellationToken 由框架用 HttpContext.RequestAborted 自动填入，
// 一路传到 EF Core，客户端断开时数据库查询也能提前取消。
//
// 【本文件承担的 HTTP 条件请求语义】（前端转全栈最值得迁移的一个类比）
// 浏览器缓存里的 ETag 是「GET 时判断资源变没变」；
// 这里的 ETag 是「写操作时判断你基于的版本是不是最新的」。
//   GET      → 响应头 ETag: "<base64>" + 响应体 version 字段
//   PUT/DEL  → 请求头 If-Match: "<base64>"
//   缺失     → 428 Precondition Required（RFC 6585）
//   不匹配   → 412 Precondition Failed（RFC 7232 §3.1）
//   成功     → 204 + 新的 ETag（PUT），调用方不必再 GET 就能继续编辑
// 版本只以 If-Match 为准，请求体里没有也不该有 version 字段。
// ============================================================================
[ApiController]
[Route("api/[controller]")]
public sealed class WorkItemsController(WorkItemService workItems) : ControllerBase
{
    [HttpGet("{id:int}")]
    public async Task<ActionResult<WorkItemResponse>> Get(int id, CancellationToken cancellationToken)
    {
        var item = await workItems.GetAsync(id, cancellationToken);
        if (item is null)
        {
            return NotFound();
        }

        WriteETag(item.Version);
        return Ok(item);
    }

    // GET /api/WorkItems                          第一页（默认 20 条）
    // GET /api/WorkItems?keyword=茶                按标题模糊筛选
    // GET /api/WorkItems?page=2&pageSize=5        翻页，可与其他参数叠加
    // 与 ProductsController.List 同构：[FromQuery] 复杂类型由 record 主构造函数
    // 绑定，[Range] 校验在进方法前自动 400；Service 只收纯 int 参数。
    // 列表每一项都带 version，但它是「查询那一刻」的版本，拿去 PUT 可能立刻 412
    // ——这是条件请求的正确行为，不是 bug。
    [HttpGet]
    public async Task<ActionResult<PagedResult<WorkItemResponse>>> List(
        [FromQuery] PaginationQuery pagination, string? keyword, CancellationToken cancellationToken) =>
        Ok(await workItems.ListAsync(keyword, pagination.Page, pagination.PageSize, cancellationToken));

    [HttpPost]
    public async Task<ActionResult<WorkItemResponse>> Create(WorkItemRequest request, CancellationToken cancellationToken)
    {
        var result = await workItems.CreateAsync(request, cancellationToken);
        switch (result.Status)
        {
            case WorkItemWriteStatus.InvalidTitle:
                ModelState.AddModelError(nameof(request.Title), "Title 不能只包含空白字符。");
                return ValidationProblem(ModelState);
            default:
                // 201 也回写 ETag：SaveChangesAsync 后 RowVersion 已由数据库生成并回填，
                // 前端拿到响应就能直接进入"编辑-提交"循环，少一次 GET。
                WriteETag(result.Item!.Version);
                return CreatedAtAction(nameof(Get), new { id = result.Item!.Id }, result.Item);
        }
    }

    // PUT 语义是整体替换，Title 与 Description 都由调用方给出；
    // 只改一个字段的标准做法是 PATCH + JsonPatchDocument（后续扩充点）。
    // [FromHeader(Name = "If-Match")] 有两个作用，缺一不可：
    //   1. 覆盖 [ApiController] 的绑定源推断，明确这个参数来自请求头而非 body/query；
    //   2. 让 OpenAPI 生成器把它写进文档的参数列表——否则前端按文档生成 SDK 时
    //      根本不知道必须带这个头（与 L1 分页参数名大小写是同一类契约缺口）。
    // 声明为 string? 而不加 [Required]：故意不让框架返回 400，
    // 因为「缺前提」在 HTTP 语义上应该是 428，且我们需要在 detail 里给出修复方法。
    // 所以 OpenAPI 里它会标为可选，而实际必需由 428 表达 —— 这是条件请求语义
    // 与标准参数元数据之间的取舍，见 docs/08-optimistic-concurrency.md。
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(
        int id,
        UpdateWorkItemRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken)
    {
        // 前置条件在进入业务层之前判定：Service 只需要 byte[]，不认识 HTTP 头。
        if (!TryResolveVersion(ifMatch, out var expectedVersion, out var preconditionProblem))
        {
            return preconditionProblem!;
        }

        var result = await workItems.UpdateAsync(id, request, expectedVersion, cancellationToken);
        switch (result.Status)
        {
            case WorkItemWriteStatus.InvalidTitle:
                return ValidationTitleProblem();
            case WorkItemWriteStatus.NotFound:
                return NotFound();
            case WorkItemWriteStatus.ConcurrencyConflict:
                return PreconditionFailed();
            default:
                // 204 也可以带 ETag：本次 UPDATE 让 rowversion 变了，回写新版本后
                // 调用方拿着它就能连续编辑，不必为了拿版本再发一次 GET。
                WriteETag(result.Item?.Version);
                return NoContent();
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(
        int id,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken)
    {
        if (!TryResolveVersion(ifMatch, out var expectedVersion, out var preconditionProblem))
        {
            return preconditionProblem!;
        }

        var status = await workItems.DeleteAsync(id, expectedVersion, cancellationToken);
        return status switch
        {
            WorkItemWriteStatus.NotFound => NotFound(),
            WorkItemWriteStatus.ConcurrencyConflict => PreconditionFailed(),
            _ => NoContent()
        };
    }

    // ------------------------------------------------------------------------
    // If-Match 解析：把 HTTP 前置条件翻译成业务层能用的 byte[]
    // ------------------------------------------------------------------------
    // 用 out IActionResult? 而不是抛异常：前置条件不满足是**可预期的客户端错误**，
    // 属于业务结论而非异常，不该让全局异常处理器记一条 Warning 日志。
    // 编解码规则集中在 Dtos/ConcurrencyToken.cs，这里只负责协议语义与状态码。
    // ------------------------------------------------------------------------
    private bool TryResolveVersion(string? header, out byte[] version, out IActionResult? problem)
    {
        version = Array.Empty<byte>();
        problem = null;

        // header 由 [FromHeader] 绑定而来；StringValues 对多值头会用逗号连接，
        // TryDecode 会明确拒绝逗号分隔的列表（不允许"悄悄取第一个"）。
        if (string.IsNullOrWhiteSpace(header))
        {
            problem = PreconditionRequired("缺少 If-Match 头");
            return false;
        }

        // If-Match: * 的语义是"只要资源存在就执行"（RFC 7232）。
        // 它绕过了版本比较，等于放弃并发保护，因此本项目明确拒绝并要求强 ETag。
        if (header.Trim() == "*")
        {
            problem = PreconditionRequired("If-Match: * 不提供版本，无法做并发控制，请传 GET 返回的强 ETag");
            return false;
        }

        if (!ConcurrencyToken.TryDecode(header, out version, out var reason))
        {
            // 分两类：缺头/无版本 → 428（"你没给前提"）；
            // 给了但格式非法/弱标签/长度不对 → 400（"你给的前提不合法"）。
            // 这个区分让调用方能从状态码直接判断该"补头"还是"修格式"。
            problem = reason == "缺少 If-Match 头"
                ? PreconditionRequired(reason)
                : Problem(title: "If-Match 格式无效", statusCode: StatusCodes.Status400BadRequest, detail: reason);
            return false;
        }

        return true;
    }

    private IActionResult PreconditionRequired(string reason) =>
        Problem(
            title: "需要前置条件",
            statusCode: 428,
            detail: $"{reason}。本接口要求乐观并发：先 GET 该资源，从响应头 ETag（或响应体 version 字段）取版本，再在 PUT / DELETE 时用 If-Match: \"<version>\" 原样回传。");

    private IActionResult PreconditionFailed() =>
        Problem(
            title: "前置条件失败",
            statusCode: StatusCodes.Status412PreconditionFailed,
            detail: "资源已被其它请求修改或删除，你提交时使用的版本已过期。请重新 GET 获取最新内容与 ETag 后再决定如何提交（不要自动重试覆盖）。");

    private void WriteETag(string? version)
    {
        var etag = ConcurrencyToken.FormatETag(version);
        if (etag.Length > 0)
        {
            // 用索引器而非强类型属性：IHeaderDictionary 的强类型头集合并不覆盖
            // 所有标准头，索引器对任意头名都成立，且 StringValues 支持隐式字符串转换。
            Response.Headers["ETag"] = etag;
        }
    }

    // 把"业务结论 → HTTP 响应"的重复翻译收在一处，
    // 保持与 InvalidTitle 分支一致的错误格式（ProblemDetails）。
    private IActionResult ValidationTitleProblem()
    {
        ModelState.AddModelError(nameof(UpdateWorkItemRequest.Title), "Title 不能只包含空白字符。");
        return ValidationProblem(ModelState);
    }
}
