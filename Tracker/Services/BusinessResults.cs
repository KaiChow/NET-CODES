using Tracker.Dtos;

namespace Tracker.Services;

// ============================================================================
// 业务结果：Service 层向接口层返回的"业务结论"，不含任何 HTTP 概念
// ----------------------------------------------------------------------------
// 【为什么需要这一层类型】
// 如果 Service 直接返回 IActionResult / ActionResult<T>，业务层就依赖了
// ASP.NET Core MVC，层次会倒挂：将来用消息队列、定时任务或 gRPC 复用同一段
// 业务规则时，就得把 HTTP 状态码一起搬走，甚至要反向解析响应对象。
// 正确方向是：Service 只说"业务上发生了什么"（成功 / 价格不合法 / SKU 冲突 /
// 没找到 / 版本过期），由控制器把结论翻译成 201 / 400 / 409 / 404 / 412。
//
// 【为什么不用异常表达业务分支】
// "SKU 已存在""价格超过两位小数"是可预期的业务结果，不是异常。
// 用异常做流程控制会绕过编译期检查、打断调用栈，也让日志里混进大量噪声。
// 真正的异常（数据库不可用、违反唯一约束、并发冲突）才交给异常体系，
// 并由 Middleware/GlobalExceptionHandler 统一兜底。
//
// 注意 DbUpdateConcurrencyException 在这里的归属：它是 EF Core 抛出的异常，
// 但"版本不匹配"在业务上是**可预期的结论**，所以 Service 捕获后翻译成
// ConcurrencyConflict，不让异常穿透到全局异常处理器变成 500。
// 这正是"异常 → 业务结论"的边界：只有无法预判的故障才继续往上抛。
//
// 用 enum + record 而不是引入 Result<T> 第三方库：项目业务小，这两个类型
// 足以表达全部结论，避免为了"看起来专业"增加依赖和抽象层。
// ============================================================================

public enum ProductCreateStatus
{
    Success,
    InvalidPrice,
    SkuConflict
}

public sealed record ProductCreateResult(ProductCreateStatus Status, ProductResponse? Product);

public enum WorkItemWriteStatus
{
    Success,
    InvalidTitle,
    NotFound,
    // 版本过期（或行被并发删除）：EF Core 的 UPDATE/DELETE 因 WHERE 带并发令牌
    // 而影响了 0 行，抛 DbUpdateConcurrencyException 后归到这个结论。
    // 接口层翻译成 412 Precondition Failed，而不是 404 或 409。
    ConcurrencyConflict
}

// Item 复用两次：创建成功后是新行；更新成功后是**更新后的行**（含新 Version），
// 控制器用它回写新的 ETag，让调用方不必再 GET 一次就能继续编辑。
public sealed record WorkItemWriteResult(WorkItemWriteStatus Status, WorkItemResponse? Item);
