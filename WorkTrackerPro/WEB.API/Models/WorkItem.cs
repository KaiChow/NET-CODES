// ─────────────────────────────────────────────────────────────────────────────
// 实体（Entity）= 数据库表在内存中的映射，是普通 CLR 类（POCO），不继承 EF 基类。
// EF Core 靠「约定 + AppDbContext.OnModelCreating 里的 Fluent API」把属性映射成列，
// 查询出的实例再由 ChangeTracker 做变更跟踪。
// 分层原则：这里只放数据结构与导航属性，不放业务方法/校验
// （校验在 PrdRules 与 DTO 的 DataAnnotations，规则在后续 Service 层编排）。
// ─────────────────────────────────────────────────────────────────────────────

namespace WEB.API.Models
{

    // 状态集中定义（PRD 第 4 节「状态值应集中定义」）。
    // 默认底层类型是 int，Open = 0、InProgress = 1、Done = 2、Cancelled = 3 依次递增。
    // 关键原理：HasConversion<int>() 把这个编号原样写进数据库列，编号因此成了「数据契约」——
    // 调整成员顺序或插入新值，等于改变库里已有数字的含义，必须配迁移和数据订正，不能随手改。
    // 数据库列只是普通 int、没有 CHECK 约束，越界值要靠 PrdRules.IsStatusEnumValid 拦截（PRD 5.2）。
    public enum WorkItemStatus { Open, InProgress, Done, Cancelled }
    // 默认底层类型是 int，Low = 0、Normal = 1、High = 2、Urgent = 3 依次递增。
    // 与 Status 值域相同但语义独立，所以校验函数必须按类型分开，不能用 || 合并判定。
    public enum WorkItemPriority { Low, Normal, High, Urgent }
    public class WorkItem
    {
        // 主键：EF 约定会认 Id/类名Id，AppDbContext 里又用 HasKey 显式声明一遍（可读性与稳定性）。
        // 配合 SQL Server 的 IDENTITY(1,1) 由数据库生成值，新增时无需应用层赋值。
        public int Id { get; set; }

        // 必填 + 最长 200：由 Fluent API 的 IsRequired().HasMaxLength(200) 落成
        // nvarchar(200) NOT NULL，与数据库列长严格一致（PRD 4）。
        // = string.Empty 是为了满足 <Nullable>enable</Nullable> 下非 null 属性的初始化要求（避免 CS8618），
        // 真正的内容合法性由 IsTitleValid 与后续 DTO 校验负责。
        public string Title { get; set; } = string.Empty;

        // string? 是可空引用类型：EF 据此把列建为 NULL（nvarchar(2000) NULL，见 UpdateModels 迁移）。
        // PRD 4 明确 Description 可空，所以不能用 string（会被建成 NOT NULL）。
        public string? Description { get; set; }

        // 枚举属性在内存里是强类型，落库时被 HasConversion<int>() 转成 int。
        // 好处：紧凑、重命名成员不影响已有数据、便于 ORDER BY / GROUP BY（Day26 统计要按状态分组）；
        // 代价：直接看库不直观，且失去数据库层的取值约束。
        public WorkItemStatus Status { get; set; }
        public WorkItemPriority Priority { get; set; }

        // AssigneeId 是可空的，以允许未分配的工作项，非主键 
        // int? 让外键列可空；AppDbContext 中 HasOne<TrainingUser>().WithMany()
        // 声明这是「无导航属性」的单向关系，OnDelete(SetNull) 表示删除用户时任务保留、负责人置空。
        public int? AssigneeId { get; set; }

        // DateTime? → datetime2 NULL。截止日期可空；
        // 时间口径（UTC 存储还是团队既有策略）属于 PRD 第 9 节待确认项，实现前不擅自决定。
        public DateTime? DueDate { get; set; }

        // 非空的 datetime2 列。EF 不会自动填充时间（除非配置默认值或 SaveChanges 拦截器），
        // 所以新增/更新时由应用层显式赋值；UpdatedAt 配合 PRD 5.6「更新任务时记录关键字段变化」。
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        // 导航属性：不是数据库列，而是「一对多关系」中位于多端的集合，
        // 与 Comment.WorkItem / WorkItemLog 的外键配对。EF 用它做关联加载、级联删除的客户端处理。
        // 初始化成 new List<T>() 是为了让 workItem.Comments.Add(...) 在未加载数据时也不会 NullReference；
        // EF 在物化查询时会替换为自己的集合实现。
        // 注意：直接序列化实体会把导航属性一起带出，可能循环引用或超额传输，所以对外一律用 DTO。
        // 导航属性，表示一个工作项可以有多个评论和日志
        public ICollection<Comment> Comments { get; set; } = new List<Comment>();
        // 导航属性，表示一个工作项可以有多个日志
        public ICollection<WorkItemLog> Logs { get; set; } = new List<WorkItemLog>();
    }
}
