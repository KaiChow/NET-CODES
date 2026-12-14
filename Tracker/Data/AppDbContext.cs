using Microsoft.EntityFrameworkCore;
using Tracker.Model;

namespace Tracker.Data
{
    // ========================================================================
    // AppDbContext：EF Core 的「数据库会话」，也是数据访问层的核心
    // ----------------------------------------------------------------------------
    // 【DbContext 到底代表什么】它同时承担两种经典模式：
    //   · 工作单元（Unit of Work）：跟踪本次会话里所有实体的增删改状态，
    //     SaveChangesAsync 时一次性在事务中提交；
    //   · 仓储（Repository）入口：每个 DbSet<T> 对应一张表的查询入口。
    // 一个实例 = 一次会话 = 一个请求（Program.cs 里注册为 Scoped）。
    // 它内部还持有变更跟踪器（ChangeTracker）、数据库连接与模型元数据缓存。
    //
    // 【约定优先，配置兜底】（Convention over Configuration）
    // EF Core 先按约定推测：名为 Id 的属性 → 主键；string → nvarchar(max)；
    // 类名 → 表名（DbSet 属性名优先）；可空引用类型 → 允许 NULL。
    // 当约定不够用时，有三种方式覆盖，优先级从低到高：
    //   1. 约定（Convention）
    //   2. 数据注解（DataAnnotations，写在实体上，如 [Required]）
    //   3. Fluent API（本文件 OnModelCreating，优先级最高，也不污染实体类）
    // 本项目把表结构规则集中在 Fluent API，实体类保持干净的 POCO。
    // ========================================================================
    public class AppDbContext:DbContext
    {
        // 构造函数由 DI 容器调用（不是我们手动 new）。
        // DbContextOptions<AppDbContext> 里封装了 Program.cs 配置的 UseSqlServer(连接串)
        // 等全部选项；base(options) 把选项交给基类，基类据此创建与数据库的会话。
        // 这就是为什么控制器里注入就能用、却看不到任何连接串或 new 的原因。
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {

        }

        // DbSet<T> 是"表的查询入口"，本质是 IQueryable<T> 的根。
        // 读取这个属性只是拿到查询对象，不会加载整张表；
        // 只有执行 ToListAsync / SingleOrDefaultAsync / AnyAsync 等终止操作时才发 SQL。
        // 命名用复数（WorkItems / Products）是习惯用法，与物理表名无必然关系。
        public DbSet<WorkItem> WorkItems => Set<WorkItem>();

        // 控制器通过 db.Products 查询和修改商品。读取这个属性本身不会把整张表加载进来。
        // Set<T>() 是基类方法：按类型从模型中取出对应的 DbSet，等价于声明一个字段，
        // 但写起来更短，也不需要在构造函数里初始化。
        public DbSet<Product> Products => Set<Product>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // OnModelCreating 在「模型首次构建」时被调用一次，结果会被 EF Core 缓存，
            // 之后每个 DbContext 实例复用同一份模型元数据，不会每次请求重算。
            // 迁移（Migrations）与 ModelSnapshot 正是以这里描述的模型为依据生成的，
            // 所以改了这一处，通常就要配套生成新迁移，代码与数据库结构才一致。

            modelBuilder.Entity<Product>(product =>
            {
                // 覆盖约定：Sku 从 nvarchar(max) 收窄为 nvarchar(32) 且 NOT NULL。
                // 与 ProductsController 里 ProductRequest 的 [StringLength] 形成两层防护：
                // 入口先拦非法输入，数据库层再保证落库数据一定合规。
                product.Property(item => item.Sku).HasMaxLength(32).IsRequired();
                // decimal(18,2)：共 18 位、小数 2 位。金额用 decimal 而不是 double/float，
                // 因为后者是二进制浮点，0.1 这类十进制数无法精确表示，累加会产生误差。
                product.Property(item => item.ReferencePrice).HasPrecision(18, 2);
                // 在 Sku 上建唯一索引：数据库层的"防重复"最终防线。
                // 控制器先用 AnyAsync 查重（体验更好、能返回友好 409），
                // 但两个并发请求可能同时通过检查，此时数据库唯一索引会抛 2601/2627，
                // 由 SqlServerErrors.IsUniqueViolation 捕获并转成 409。这就是双保险。
                product.HasIndex(item => item.Sku).IsUnique();
            });


            modelBuilder.Entity<WorkItem>(entity =>
            {
                // 显式指定物理表名为 dbo 架构下的单数 WorkItem。
                // 若只靠约定，EF Core 会按 DbSet 属性名生成 "WorkItems"，
                // 而初始迁移里建的表叫 "WorkItem"，两者不一致就会查错表。
                entity.ToTable("WorkItem", "dbo");

                // 显式声明主键。虽然 Id 已被约定识别为主键，写出来是为了：
                // 让表结构意图一目了然，也防止将来实体改名时约定悄悄失效。
                entity.HasKey(x => x.Id);

                // Title 不允许为 NULL（对应迁移里的 nvarchar(max) NOT NULL）。
                // 注意这只是数据库约束；HTTP 层的必填校验在 WorkItemRequest 的 [Required] 上。
                entity.Property(x => x.Title)
                    .IsRequired();

                // Description 未调用 IsRequired()，因此按约定 + string? 推断为允许 NULL。
                // 显式写出这一行是为了表达对"允许为空"的确认，便于与快照对照。
                entity.Property(x => x.Description);

                // ================================================================
                // 乐观并发令牌：IsRowVersion()
                // ----------------------------------------------------------------
                // 【这一行同时声明了三件事】
                //   1. 列类型是 SQL Server 的 rowversion（timestamp 的现行名称）；
                //   2. ValueGeneratedOnAddOrUpdate：值由数据库生成，应用不能写，
                //      INSERT / UPDATE 后由 EF Core 用 OUTPUT 子句取回并回填；
                //   3. 把它标记为**并发令牌（concurrency token）**：EF Core 在生成
                //      UPDATE / DELETE 时，会把该属性的「原始值」追加进 WHERE：
                //        UPDATE [WorkItem] SET [Title]=@p ...
                //        WHERE [Id]=@id AND [RowVersion]=@original;
                //      影响 0 行 → 抛 DbUpdateConcurrencyException。
                //
                // 【为什么写在 Fluent API 而不是实体上用 [Timestamp]】
                // 两者等价，但本项目的约定是「表结构规则集中在 OnModelCreating，
                // 实体保持干净 POCO」（见文件头三种配置来源）。更重要的是：
                // 这正好演示「改 OnModelCreating 必须配套生成迁移」——
                // ModelSnapshot 由这里描述的模型生成，只改代码不生成迁移就会
                // 出现模型漂移，查询会因找不到 RowVersion 列直接报错。
                //
                // 【注意】EF Core 没有「名为 RowVersion 的 byte[] 自动变 rowversion」
                // 这种约定，必须显式配置；否则它只是一列普通的 varbinary(max)。
                // ================================================================
                entity.Property(x => x.RowVersion).IsRowVersion();
            });
        }
    }
}
