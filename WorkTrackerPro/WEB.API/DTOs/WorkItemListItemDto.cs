// DTO（Data Transfer Object）：隔离外部输入与持久化实体（AGENTS.md 第 5 节要求）。
// 作用有三：① 只输出列表需要的 7 个字段，不暴露 Description、UpdatedAt 与导航属性；
// ② 避免直接序列化 WorkItem 带来的循环引用（WorkItem.Comments → Comment.WorkItem）和超额数据；
// ③ 让 API 契约独立于数据库模型，将来改表结构不必同步改前端。
// 它同时是 EF 投影（Select）的目标：EF 只 SELECT DTO 用到的列，减少 IO。

using WEB.API.Models;   // 复用集中定义的枚举，保证 DTO 契约与实体、落库口径一致

namespace WEB.API.DTOs
{
    public class WorkItemListItemDto
    {
        public int Id { get; set; }

        // = string.Empty 满足 <Nullable>enable</Nullable> 的非 null 初始化要求；
        // 对外始终是字符串，不会出现 null 标题。
        public string Title { get; set; } = string.Empty;

        // 枚举属性：System.Text.Json 默认把枚举序列化为数字（0/1/2/3），
        // 与 HasConversion<int>() 的落库口径一致，前端需按同一套编号解释。
        // 若希望输出名称，要显式加 JsonStringEnumConverter，属于契约变更，不能随手改。
        public WorkItemStatus Status { get; set; }

        public WorkItemPriority Priority { get; set; }

        // 与实体的 int? 对齐：未分配时为 null，不能改成 int（否则 null 会变成 0 这个"假负责人"）。
        public int? AssigneeId { get; set; }

        public DateTime? DueDate { get; set; }

        public DateTime CreatedAt { get; set; }
    }
}
