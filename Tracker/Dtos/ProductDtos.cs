using System.ComponentModel.DataAnnotations;

namespace Tracker.Dtos;

// ============================================================================
// 商品相关的 HTTP 契约（DTO，Data Transfer Object）
// ----------------------------------------------------------------------------
// 【为什么独立成 Dtos/ 目录】
// 之前 DTO 写在控制器文件末尾，能跑，但契约类型被"藏"在实现文件里。
// 分层项目里契约是独立的一层：前端按它生成类型、Swagger 按它生成文档、
// Service 与 Controller 都依赖它。单独成目录后，依赖关系变成单向：
//   Controllers → Services → Dtos / Data，且没有人依赖 Controllers。
//
// 【为什么用 record 而不是 class】
// 主构造函数一行列出字段，编译器生成只读（init-only）属性、构造函数、
// ToString 与按值相等语义。DTO 是不可变的数据载体，正合适；
// 实体需要可变 + 按引用比较以配合 EF Core 变更跟踪，所以用 class。
//
// 【三层校验里的第二层】
// DataAnnotations 由 [ApiController] 在进入控制器方法前自动执行，失败返回 400。
//   [Required] 拒绝 null / 空串；[StringLength] 限长度；
//   [RegularExpression] 限制 SKU 为字母数字与连字符、以字母数字开头（1~32 位）；
//   [Range(typeof(decimal), ...)] 用 typeof 指定类型，因为特性参数只能是常量，
//   decimal 不能直接写进特性。
// 第三层（业务规则，如价格最多两位小数、SKU 查重）在 Services/ProductService.cs。
//
// 【按操作设计而非按表设计】
// ProductRequest（创建）、RenameProductRequest（只改名）、ProductResponse（响应）
// 各管一个场景，接口契约才不会被数据库表结构牵着走。
// ============================================================================

// record 是 C# 声明数据类型的写法。圆括号列出输入字段，编译器会生成对应属性，供控制器通过 request 读取。
public sealed record ProductRequest(
    [Required, StringLength(120)] string Name,
    [Required, RegularExpression(@"[A-Za-z0-9][A-Za-z0-9-]{0,31}")] string Sku,
    [Range(typeof(decimal), "0", "9999999999999999.99")] decimal? ReferencePrice);

public sealed record RenameProductRequest([Required, StringLength(120)] string Name);

public sealed record ProductResponse(int Id, string Name, string Sku, decimal? ReferencePrice);
