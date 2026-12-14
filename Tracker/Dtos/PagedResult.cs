using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace Tracker.Dtos;

// ============================================================================
// 分页契约：查询参数（PaginationQuery）与响应信封（PagedResult<T>）
// ----------------------------------------------------------------------------
// 【为什么单独成文件、放在契约层 Dtos/】
// 分页是「两个列表接口共有」的横切契约，不是某个控制器或某张表的细节。
// 放在契约层后，前端按它生成类型、OpenAPI 按它生成文档、Controller 与
// Service 都依赖它；依赖方向保持 Controllers → Services → Dtos 单向无环。
//
// 【为什么把上限收成常量 PaginationLimits】
// 「每页最多 100 条」这条规则同时出现在两处：HTTP 层的 [Range] 注解（挡住
// 非法请求）与 Service 层的防御性钳制（挡住非 HTTP 入口的调用）。两处写死
// 同一个数字迟早会漂移，所以用 const 做单一真相源。特性参数要求编译期常量，
// const 正好满足；这也解释了为什么不能用 static readonly 或配置值。
//
// 【为什么查询参数用 record 而不是散落的 int 参数】
// 1. 契约可复用：以后给列表加排序、筛选，只改这一个类型，两个控制器签名
//    不用各自新增参数；
// 2. 校验随契约走：[Range] 写在属性上，由 [ApiController] 在进方法前自动
//    执行模型验证并返回 400，业务方法不需要写 if；
// 3. OpenAPI 能从 [FromQuery] 复杂类型推导出独立的 query 参数。
// 代价：ASP.NET Core 需要靠「唯一公共构造函数」做构造函数绑定（record 的
// 主构造函数正好满足），并在缺省时用属性默认值 Page=1 / PageSize=20。
//
// 【三层校验在本文件里的位置】
// 第一层（编译期）：int 非可空、有默认值，调用方不可能不传却拿到 null；
// 第二层（HTTP 层）：[Range]，挡住 page=0、pageSize=-1、pageSize=999999；
// 第三层（业务层）：Services 里仍做 Math.Max / Math.Clamp 归一化，属于纵深
// 防御——校验规则调整、或将来用定时任务/消息队列复用 Service 时也不会出
// 负数 Skip 或无限 Take。
// ============================================================================

/// <summary>分页规则的单一真相源，供契约注解与业务层钳制共用。</summary>
public static class PaginationLimits
{
    // 上限是「防一次拉全表」的保护，不是业务规则：
    // 不设上限时 pageSize=int.MaxValue 会让 ToListAsync 试图把整表读进内存。
    public const int MaxPageSize = 100;
    public const int DefaultPageSize = 20;
}

/// <summary>列表接口的查询参数，由 [FromQuery] 从 URL 查询字符串绑定。</summary>
// 【为什么给属性显式指定 FromQuery(Name = ...)】
// .NET 属性名是 PascalCase，OpenAPI 默认会把 query 参数写成 Page / PageSize；
// 模型绑定虽然不区分大小写（所以 ?page=1 照样可用），但前端按 OpenAPI
// 生成 SDK 时会用文档里的名字，与实际 URL 约定不一致——契约就不自描述了。
// [FromQuery(Name=...)] 实现 IModelNameProvider，显式指定绑定名后，
// 文档、绑定、实际 URL 三者统一为 page / pageSize。
// 代价是契约层引用了 MVC 的一个绑定特性；但 Dtos/ 本就用 DataAnnotations
// 描述 HTTP 层校验，二者同属「契约元数据」，不构成层次倒挂（Service 仍不引用 MVC）。
// [property:] 目标说明符把特性放到 record 生成的属性上，而不是构造函数参数上。
public sealed record PaginationQuery(
    [property: FromQuery(Name = "page")] [Range(1, int.MaxValue)] int Page = 1,
    [property: FromQuery(Name = "pageSize")] [Range(1, PaginationLimits.MaxPageSize)] int PageSize = PaginationLimits.DefaultPageSize);

// ============================================================================
// 响应信封：为什么列表不再直接返回数组
// ----------------------------------------------------------------------------
// 裸数组只能告诉前端「这一页有什么」，无法告诉它「一共多少页、能不能翻」。
// 前端若自己猜总数，就得再发一次请求或把全部数据拉回去；把元数据放进
// 同一个响应，是一次往返内自描述的契约（REST 里叫 envelope / 信封）。
//
// 为什么用泛型 PagedResult<T>：两个列表只是元素类型不同，信封结构完全一样；
// 泛型避免复制两份几乎相同的类型，也让 Service 的返回签名保持精确类型。
//
// 为什么 Items 用 IReadOnlyList<T> 而不是 List<T>：契约层表达「调用方只读」，
// 防止上层误改集合；序列化不受影响（System.Text.Json 照常输出 JSON 数组）。
//
// 为什么把 TotalPages 算好返回而不是让前端算：
// 1. 服务端才知道真实的 TotalCount 与生效后的 PageSize（可能被防御性钳制）；
// 2. 避免各客户端对「向上取整」「空列表算 0 页还是 1 页」理解不一致。
// 本项目约定：空结果 TotalPages = 0。
//
// 为什么不是「游标分页 / keyset」：OFFSET 分页简单且支持随机跳页，适合当前
// 数据规模；深分页（page 很大）时数据库仍需跳过前面所有行，会越来越慢，
// 到那个规模应改成基于上一页最后 Id 的游标分页。这是明确的取舍，见
// docs/05-backend-knowledge-map.md 病例 1 与 docs/07-fundamentals.md 的 C 块。
// ============================================================================

/// <summary>分页响应：当前页数据 + 让调用方能自行翻页的元数据。</summary>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
