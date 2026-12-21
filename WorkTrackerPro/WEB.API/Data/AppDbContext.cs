using Microsoft.EntityFrameworkCore;
using WEB.API.Models;

// ─────────────────────────────────────────────────────────────────────────────
// AppDbContext 是 EF Core 的「工作单元 + 映射配置中心」：
//  · 运行时：每个实例持有 ChangeTracker，跟踪查出的实体、把 LINQ 翻译为 SQL、在 SaveChanges 时提交事务；
//  · 设计时：dotnet ef 读取 OnModelCreating 生成的「模型元数据」，与
//    AppDbContextModelSnapshot.cs 比对，差异才被翻译成 Migration → SQL 脚本 → 数据库表结构。
//
// 最重要的认知（Day17 原理）：下面这些 Fluent API 不是运行时校验，而是「模型元数据」。
// 链路是 Fluent API → 模型快照 → Migration Up/Down → SQL 脚本 → 数据库。
// 所以改一个 HasMaxLength(200) 会产生一条 AlterColumn 迁移；
// 快照是累积的，来回改会留下一串翻转脚本（这也是坑 3 的成因）。
// 优先级：Fluent API > DataAnnotations > 约定。
// ─────────────────────────────────────────────────────────────────────────────

namespace WEB.API.Data
{
    public class AppDbContext : DbContext
    {
        // 构造函数接收 DbContextOptions：provider（UseSqlServer）与连接串由 Program.cs 的
        // AddDbContext 注入，上下文自身不硬编码任何连接信息。这样设计也才能让
        // dotnet ef 在设计时按同样方式构造出上下文（坑 2 的排查入口）。
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        // DbSet<T> 是查询入口（实现 IQueryable<T>），Set<T>() 把它注册进模型。
        // 注意：属性名只是代码里的名字，表名由 ToTable 决定，两者无需一致
        //（例如 Users 这个 DbSet 映射的是 TrainingUser 实体，ToTable("Users")）。
        // 定义 DbSet 属性，用于访问数据库中的表
        public DbSet<WorkItem> WorkItems => Set<WorkItem>();
        // 定义 DbSet 属性，用于访问数据库中的表
        public DbSet<Comment> Comments => Set<Comment>();

        public DbSet<WorkItemLog> WorkItemLogs => Set<WorkItemLog>();

        public DbSet<TrainingUser> Users => Set<TrainingUser>();

        // OnModelCreating 由 EF 在首次构建模型时调用一次（结果被缓存），
        // 作用是把「约定推断不出来的、或需要显式固定的」规则写清楚。
        protected override void OnModelCreating(ModelBuilder mb)
        {
            // ── 配置 WorkItem 实体（主表）─────────────────────────────────────
            mb.Entity<WorkItem>(w =>
            {
                // 显式 ToTable / HasKey：约定本来也会推断 Id 为主键、类名为表名，
                // 写出来的价值是「固定契约」——以后重命名类不会悄悄改表名。
                w.ToTable("WorkItems");
                w.HasKey(wi => wi.Id);

                // IsRequired + HasMaxLength → nvarchar(200) NOT NULL；
                // 与数据库列长一致是 PRD 4 的明确要求，也是避免运行时截断错误的防线。
                w.Property(wi => wi.Title).IsRequired().HasMaxLength(200);
                // 只给长度不 IsRequired：string? → nvarchar(2000) NULL。
                w.Property(wi => wi.Description).HasMaxLength(2000);

                // HasConversion<int>()：把枚举值以 int 写入数据库（默认 EF 会存成字符串名）。
                // 为什么选 int：紧凑、重命名枚举成员不动已有数据、便于按状态分组统计与排序；
                // 代价是列上无 CHECK 约束，绕过 API 的脚本能写 99，所以合法性必须在
                // API 层用 PrdRules.IsStatusEnumValid / IsPriorityEnumValid 挡住（PRD 5.2）。
                w.Property(wi => wi.Status).HasConversion<int>();
                w.Property(wi => wi.Priority).HasConversion<int>();

                // 配置 AssigneeId 为可空外键，并设置删除行为为 SetNull
                // HasOne<TrainingUser>().WithMany()：目标实体没有反向导航属性，所以用无参形式
                // 建立「单向关系」；HasForeignKey 指定外键，int? 让列可空（允许未分配）。
                // OnDelete(SetNull) 在 SQL Server 上生成 ON DELETE SET NULL：
                // 删除用户时任务仍在、负责人置空，符合 PRD 5.3/5.4「保留历史」的精神，
                // 同时也避开 SQL Server 对「多个级联路径」的限制。
                w.HasOne<TrainingUser>().WithMany().HasForeignKey(wi => wi.AssigneeId).OnDelete(DeleteBehavior.SetNull);

                // 配置索引，组合索引 Status 和 CreatedAt
                // 为「按状态筛选 + 按创建时间排序 + 分页」服务（Day19 的查询形状）。
                // 最左前缀原则：Status 在首列，带 Status 条件的查询才能用到；
                // 单独按 CreatedAt 排序还吃不到它，等筛选功能接上才发挥价值。
                w.HasIndex(x => new { x.Status, x.CreatedAt });
                // 配置索引，单独索引 AssigneeId
                // 外键列建索引有两个作用：支撑按负责人筛选；删除用户时数据库不必全表扫描找外键。
                w.HasIndex(x => x.AssigneeId);

            });

            // ── 配置 Comment 实体（从表）──────────────────────────────────────
            mb.Entity<Comment>(c =>
            {
                c.ToTable("Comments");
                c.HasKey(cm => cm.Id);
                c.Property(cm => cm.Content).IsRequired().HasMaxLength(2000);

                // 配置与 WorkItem 的关系，设置外键为 WorkItemId，并设置删除行为为 Cascade（级联删除）
                // 必须用现有的 WorkItem 导航属性配对，否则 EF 会再建一条关系并生成 WorkItemId1 影子列
                // 原理：HasOne(cm => cm.WorkItem).WithMany(w => w.Comments) 把「导航属性」和
                // 「外键」绑成同一条关系；若写成 HasOne<WorkItem>()，EF 会认为导航属性
                // 暗示另一条独立关系，自动建影子属性 WorkItemId1 + 额外 FK/索引
                //（历史迁移 InitialCreate 与快照里就有这一列，属于已修复的模型缺陷）。
                // OnDelete(Cascade)：删主表时数据库自动删评论，落实 PRD 5.5；
                // EF 对已被跟踪的实体还会在客户端做级联，两边行为要一致。
                c.HasOne(cm => cm.WorkItem).WithMany(w => w.Comments).HasForeignKey(cm => cm.WorkItemId).OnDelete(DeleteBehavior.Cascade);
                // 从表外键列建索引：支撑「查某任务的评论列表」，也避免删主表时全表扫描。
                c.HasIndex(x => x.WorkItemId);
            });
            // ── 配置 WorkItemLog 实体（从表）──────────────────────────────────
            mb.Entity<WorkItemLog>(l =>
            {
                l.ToTable("WorkItemLogs");
                l.HasKey(log => log.Id);
                // 与 Comment 的写法对比：WorkItemLog 类里「没有」导航属性，
                // 所以这里用 HasOne<WorkItem>().WithMany(w => w.Logs) 就能配出唯一一条关系，
                // 不会产生影子列。Cascade 让日志与评论的删除行为保持一致（PRD 5.5）。
                // 外键列索引 IX_WorkItemLogs_WorkItemId 支撑 GET /{id}/logs 的查询方向。
                l.HasOne<WorkItem>().WithMany(w => w.Logs).HasForeignKey(log => log.WorkItemId).OnDelete(DeleteBehavior.Cascade);
                l.HasIndex(x => x.WorkItemId);
            });

            // ── 配置 TrainingUser 实体（主表）─────────────────────────────────
            mb.Entity<TrainingUser>(u =>
            {
                u.ToTable("Users");
                u.HasKey(user => user.Id);
                // DisplayName 必填且最长 100；IsActive 未额外配置，按约定落成 bit NOT NULL。
                // 尚未配置的属性（Action/Operator/CreatedBy 等）按 EF 约定落成 nvarchar(max)，
                // 属于「模型配置还没写完」的部分，改动会生成 AlterColumn 迁移，需走变更审查。
                u.Property(user => user.DisplayName).IsRequired().HasMaxLength(100);
     
            });

        }
    }
}
