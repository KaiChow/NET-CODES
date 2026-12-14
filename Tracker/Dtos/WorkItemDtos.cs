using System.ComponentModel.DataAnnotations;

namespace Tracker.Dtos;

// ============================================================================
// 工作项相关的 HTTP 契约（DTO）
// ----------------------------------------------------------------------------
// 与 ProductDtos.cs 同属契约层。放在 Dtos/ 而不是控制器文件末尾，是为了让
// 「契约」成为独立、可被前端与文档工具直接引用的一层，而不是实现细节。
//
// 为什么入参不直接用实体 WorkItem：防止 over-posting（调用方在 JSON 里塞 Id
// 影响主键），也让数据库以后新增内部字段不会意外出现在 API 契约里。
// 新增 RowVersion 后这条更明显了：实体有 8 字节二进制并发令牌，但请求 DTO
// 里完全没有它——版本走 If-Match 头，不占 body。
//
// 创建与更新拆成两个类型：字段目前相同，但契约的演化方向不同。
// 现在「更新要带版本」已经落地，却依然没有给 UpdateWorkItemRequest 加字段，
// 因为版本属于 HTTP 前置条件而非请求体内容；这正是提前拆开类型的收益：
// 落实乐观并发时，创建接口一行未改。
//
// 三层校验：
//   1. 编译期：Nullable enable 下 string 表示必须有值，string? 表示可以没有；
//   2. HTTP 层：[ApiController] + 下面的 DataAnnotations，进方法前自动 400；
//   3. 业务层：Services/WorkItemService.cs 里的 Trim 与空白复查，
//      补上「[Required] 管不到纯空格」的缺口。
//
// 说明：StringLength 是应用层约束，数据库列目前仍是 nvarchar(max)。
// 若要数据库层也一致，需新增迁移修改列类型——本次只为并发令牌加列，不改它。
// ============================================================================
public sealed record WorkItemRequest(
    [Required, StringLength(200)] string Title,
    [StringLength(2000)] string? Description);

public sealed record UpdateWorkItemRequest(
    [Required, StringLength(200)] string Title,
    [StringLength(2000)] string? Description);

// ============================================================================
// 响应契约：为什么多一个 Version 字段
// ----------------------------------------------------------------------------
// 【Version 是什么】实体 RowVersion（byte[8]）的 Base64 字符串。
// JSON 没有二进制类型，System.Text.Json 遇到 byte[] 也会转成 Base64；
// 在契约层显式用 string 表达，是为了让 OpenAPI 生成准确的 schema，
// 而不是出现一个"格式 unspecified 的 byte[]"。
//
// 【双通道设计】同一个值同时以响应字段 version 与响应头 ETag: "<base64>" 给出：
//   · version 字段：前端从 JSON 里直接取，接入成本低；
//   · ETag 头：标准 HTTP 条件请求语义，PUT/DELETE 用它做 If-Match 前提。
// 判定只以 If-Match 为准，避免"body 里一个版本、头里另一个版本"两处真相。
// 前端拿到后原样回传即可，不需要理解这 8 个字节的含义。
//
// 【为什么是 string?】理论上已保存的行一定有版本；可空是为了让"尚未持久化"
// 或"旧数据回填"这类过渡状态在类型上诚实，也让序列化不会产生 null 之外的猜测值。
// ============================================================================
public sealed record WorkItemResponse(int Id, string Title, string? Description, string? Version);
