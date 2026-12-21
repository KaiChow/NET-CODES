// Comment：任务的评论实体，对应 Comments 表（PRD 第 4 节）。
// 它是 WorkItem 的「从表 / 多端」，因此持有外键，删除行为由 AppDbContext 配成 Cascade：
// 删除任务时数据库自动带走评论，落实 PRD 5.5「遵循数据库关系约束」。

namespace WEB.API.Models
{
    public class Comment
    {
        public int Id { get; set; }

        // 外键 - 关联到 WorkItem
        // 非空 int（不是 int?）→ 列 NOT NULL，且 EF 把这条关系判定为「必需关系」，
        // 保证不存在不属于任何任务的孤儿评论（Day17 文档里特别强调的外键约束价值）。
        public int WorkItemId { get; set; }

        // 必填，最长 2000：Fluent API 的 IsRequired().HasMaxLength(2000)
        // 落成 nvarchar(2000) NOT NULL，长度与 UpdateModels 迁移一致。
        public string Content { get; set; } = string.Empty;

        // 记录评论人。本期 PRD 不含注册/登录，所以用字符串标识而非 User 外键；
        // 未单独配置长度，按 EF 约定落成 nvarchar(max)。
        public string CreatedBy { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        // 导航属性，表示评论属于哪个工作项
        // WorkItem? 用可空引用类型表达「加载评论时可能没有一起加载主体对象」，不是外键可空。
        // 关键原理（本项目的真实踩坑）：AppDbContext 必须用
        // HasOne(cm => cm.WorkItem).WithMany(w => w.Comments) 显式使用这个导航属性配对。
        // 若写成 HasOne<WorkItem>()（无导航），EF 会认为「Fluent 配的关系」和
        // 「导航属性暗示的关系」是两条独立关系，为后者生成影子属性 WorkItemId1
        // 以及多余的 FK / 索引 —— 历史迁移 InitialCreate 里就留下了这一列。
        public WorkItem? WorkItem { get; set; }
    }
}
