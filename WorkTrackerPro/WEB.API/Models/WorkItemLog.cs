// WorkItemLog：操作记录 / 审计日志实体，对应 WorkItemLogs 表。
// 作用：落实 PRD 5.6「更新任务时记录关键字段变化」，并支撑
// PRD 第 6 节的 GET /api/workitems/{id}/logs 端点与「新增→分配→更新状态」的演示链路。
// 与 Comment 一样是 WorkItem 的从表，删除行为同为 Cascade，保证两类从表行为一致。

namespace WEB.API.Models
{
    public class WorkItemLog
    {
        public int Id { get; set; }

        // 外键 - 关联到 WorkItem 
        // 非空 → NOT NULL 列 + 必需关系；并建有 IX_WorkItemLogs_WorkItemId 索引，
        // 让「查某任务的操作记录」走索引，也避免删主表时全表扫从表。
        public int WorkItemId { get; set; }

        // 动作名（如 Created / Assigned / StatusChanged），描述发生了什么。
        // 未配置 HasMaxLength，按 EF 约定落成 nvarchar(max)。
        public string Action { get; set; } = string.Empty;

        // 变化前后的值。声明为 string? 是因为「新增」没有旧值、「清空字段」没有新值，
        // 两侧都可能为空；对应数据库中的可空列。
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }

        // 操作者标识，与 Comment.CreatedBy 同理：本期无登录体系，用字符串记录。
        public string Operator { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        // 与 Comment 的对比（容易忽略的原理）：本类故意「没有」导航属性，
        // 所以 AppDbContext 里可以用 HasOne<WorkItem>().WithMany(w => w.Logs)
        // 配出唯一一条关系，EF 不会再生成 WorkItemId1 那样的影子列。
        // 有导航属性就必须用 HasOne(x => x.Nav) 配对，没有才用 HasOne<T>() 无参形式。
    }
}
