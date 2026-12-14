using Microsoft.AspNetCore.Mvc;
using Tracker.Dtos;
using Tracker.Services;

namespace Tracker.Controllers;

// ============================================================================
// ProductsController：商品的接口层（HTTP 语义翻译）
// ----------------------------------------------------------------------------
// 【分层后的职责】控制器现在只做三件事：
//   1. 用特性声明 URL 与 HTTP 方法（[Route] / [HttpGet] ...）；
//   2. 把请求交给 Service，并接收"业务结论"（BusinessResults.cs）；
//   3. 把结论翻译成正确的状态码与响应体。
// 业务规则（SKU 归一化、价格复查、查重、唯一约束冲突、并发）已移到
// Services/ProductService.cs，数据访问在 Data/AppDbContext.cs。
// 依赖方向单向：Controllers → Services → Data / Dtos，没有人依赖 Controllers。
//
// 【一次写请求的完整链路】
//   POST /api/products → [ApiController] 模型绑定 + 自动校验（第一、二层）
//   → 控制器调 ProductService.CreateAsync（第三层业务校验与数据编排）
//   → Service 返回 Success / InvalidPrice / SkuConflict
//   → 控制器翻译成 201 + Location / 400 / 409
//   → 真正的异常由 Middleware/GlobalExceptionHandler 兜底成 ProblemDetails
//
// 【为什么控制器变薄是"专业"而不是"多此一举"】
// 同一段业务规则以后可能被定时任务、消息队列或另一个接口复用；
// 若写在控制器里，就得复制粘贴或反向解析 HTTP 响应。
// 现在 Service 不引用 MVC，复用时不需要搬动任何 HTTP 概念。
//
// 【[ApiController] 提供的约定】
// 自动模型验证（校验失败进方法前返回 400 ProblemDetails）、绑定源推断、
// 属性路由要求、统一的错误响应格式。方法体因此可以信任输入。
// ============================================================================
[ApiController]
[Route("api/products")]
public sealed class ProductsController(ProductService products) : ControllerBase
{
    // 试读 GET /api/products/42。{id:int} 要求末段能解析为整数并把 42 交给 id；
    // /api/products/abc 匹配不到这条路由，方法里无需再做类型判断。
    [HttpGet("{id:int}")]
    // ActionResult<T> 把"成功时返回什么类型"写进签名，Swagger / OpenAPI
    // 才能推导出 200 响应结构，前端代码生成器也才有准确依据。
    public async Task<ActionResult<ProductResponse>> Get(int id, CancellationToken cancellationToken)
    {
        var product = await products.GetAsync(id, cancellationToken);
        return product is null ? NotFound() : Ok(product);
    }

    // 没有额外路径，所以 GET /api/products 进入列表方法；
    // ?keyword=茶 交给 keyword（string? 允许缺席），?page=1&pageSize=20
    // 由 [FromQuery] PaginationQuery 做构造函数绑定（缺省 Page=1 / PageSize=20）。
    //
    // 【为什么这里只有一行】
    // 边界校验（[Range]）属于 HTTP 层，由 [ApiController] 在进方法前自动完成
    // 并写成 400 ProblemDetails；查询编排（两条 SQL、稳定排序、投影）在 Services/。
    // 控制器只负责「绑定参数 → 调 Service → 包 200」，这就是分层后接口层的厚度。
    // ActionResult<PagedResult<ProductResponse>> 把响应类型写进签名，OpenAPI
    // 才能推导出带分页元数据的 200 响应结构；Service 收到的仍是纯 int 参数，
    // 不依赖任何 HTTP 绑定特性，可被非 HTTP 入口复用。
    [HttpGet]
    public async Task<ActionResult<PagedResult<ProductResponse>>> List(
        [FromQuery] PaginationQuery pagination, string? keyword, CancellationToken cancellationToken) =>
        Ok(await products.ListAsync(keyword, pagination.Page, pagination.PageSize, cancellationToken));

    [HttpPost]
    public async Task<ActionResult<ProductResponse>> Create(ProductRequest request, CancellationToken cancellationToken)
    {
        var result = await products.CreateAsync(request, cancellationToken);
        switch (result.Status)
        {
            case ProductCreateStatus.InvalidPrice:
                // ValidationProblem 返回 400 + ProblemDetails，与框架自动校验格式一致。
                ModelState.AddModelError(nameof(request.ReferencePrice), "Use at most two decimal places.");
                return ValidationProblem(ModelState);
            case ProductCreateStatus.SkuConflict:
                return Conflict(new { message = "SKU already exists." });
            default:
                // 201 Created 才是"创建成功"的标准状态码；CreatedAtAction
                // 生成 Location: /api/products/7，告诉客户端去哪读新资源。
                // nameof(Get) 让方法名参与编译期检查，重命名时不会悄悄失效。
                return CreatedAtAction(nameof(Get), new { id = result.Product!.Id }, result.Product);
        }
    }

    // PUT 语义是"整体替换资源"；这里业务上只允许改名，所以 DTO 只含 Name。
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Rename(int id, RenameProductRequest request, CancellationToken cancellationToken)
    {
        var updated = await products.RenameAsync(id, request.Name, cancellationToken);
        // 404 同时覆盖"本来就没有"与"并发被删"两种情况，语义一致。
        return updated ? NoContent() : NotFound();
    }

    // 与按编号查询路径相同，靠 HTTP 方法区分动作：路径表示资源，方法表示动作。
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var deleted = await products.DeleteAsync(id, cancellationToken);
        return deleted ? NoContent() : NotFound();
    }
}
