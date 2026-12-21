// 分页响应包装（PRD 第 6 节：items / total / page / pageSize；
// 本项目沿用现有命名 Items / TotalCount / PageNumber / PageSize，保持 API 规范一致）。
// 为什么单独包一层：列表接口既要给「当前页数据」，也要给「筛选后的总数」，
// 前端据此计算总页数；只返回数组无法分页，直接改实体类型又会泄露内部结构。

namespace WEB.API.DTOs
{
    // 泛型 T：同一套分页契约可承载 WorkItemListItemDto、未来的 CommentDto 等，
    // 不必为每种列表重复定义包装类。
    public class PagedResult<T>
    {
        // IReadOnlyList<T> 表达「只读集合」的意图，防止调用方误改返回结果；
        // 默认 Array.Empty<T>() 是共享的不可变空数组：既避免 null 造成的序列化歧义
        // （前端永远拿到 [] 而不是 null），也避免每次实例化都分配一个空 List。
        public IReadOnlyList<T> Items { get; set; } = Array.Empty<T>();

        // 筛选条件应用之后、分页之前的总条数（对应 SQL 的 COUNT(*)）。
        // 注意不是当前页条数，否则前端算不出总页数。
        public int TotalCount { get; set; }

        public int PageNumber { get; set; }

        public int PageSize { get; set; }

        // 当前状态说明：List() 只填了 Items 与 TotalCount，
        // PageNumber / PageSize 仍是默认值 0，也没有 Skip/Take —— 分页属于未写完的功能，保持原状。
    }
}
