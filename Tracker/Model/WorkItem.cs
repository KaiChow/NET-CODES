namespace Tracker.Model
{
    // ========================================================================
    // WorkItem：实体（Entity），也叫 POCO / 数据模型
    // ----------------------------------------------------------------------------
    // 【职责边界】一个实例 ≈ dbo.WorkItem 表里的「一行」。
    // 实体只描述存储结构，不放业务逻辑、不放 HTTP 校验规则：
    //   · 输入校验、字段白名单属于 DTO（WorkItemRequest / UpdateWorkItemRequest）；
    //   · 返回给调用方的字段属于 WorkItemResponse；
    //   · 表结构细节（表名、架构、长度、索引、并发令牌）属于 AppDbContext.OnModelCreating。
    // 三者分开后，数据库加内部字段不会泄漏到 API，接口改契约也不用动实体。
    //
    // 【为什么是普通 class 而不是 record】
    // EF Core 靠「变更跟踪」工作：读出实体 → 修改属性 → 对比原始值快照生成 UPDATE。
    // 这要求实体是可变、且按引用比较的；record 的按值相等语义与不可变性
    // 会和变更跟踪器的行为冲突，所以实体用 class，DTO 才用 record。
    // ========================================================================
    public class WorkItem
    {
        // EF Core 约定：名为 Id 的属性自动识别为主键。
        // 迁移里配置成 SQL Server 的 identity(1,1) 自增列：插入时不用给值，
        // SaveChangesAsync 之后由数据库生成并回填到这个属性。
        public int Id { get; set; }

        // required（C# 11）：编译期强制"创建本类实例时必须给 Title 赋值"，
        // 忘了写会直接编译报错。它与 [Required] 不是一回事：
        //   · required / string? 是编译期的空安全（Nullable enable）；
        //   · [Required] 是运行时由 ASP.NET Core 针对 HTTP 输入做的校验。
        // 一个防开发者写错代码，一个防调用方传错数据，互补。
        required
        public string Title { get; set; }

        // string? 表示"可以没有值"，对应数据库列允许 NULL。
        // 默认值 string.Empty 让手工 new 出来的对象不会是 null；
        // 但真正写入数据库时，WorkItemService 的 NormalizeDescription
        // 会把空白描述统一成 null，保证"没写描述"在库里只有一种表示。
        // 这也说明：实体的默认值 ≠ 落库后的值，中间隔着一层数据清洗。
        public string? Description { get; set; } = string.Empty;

        // ====================================================================
        // 乐观并发令牌：SQL Server 的 rowversion（别名 timestamp）
        // --------------------------------------------------------------------
        // 【它是什么】数据库自动维护的 8 字节递增计数器，作用域是「整个数据库」，
        // 不是某一张表。每次 INSERT / UPDATE 该行时由引擎改写，应用无法赋值、
        // 也不该赋值。它不表示时间、不表示业务版本，只表示"这行变过没有"。
        //
        // 【为什么 byte[]?】C# 里没有对应的原生类型，EF Core 映射成 byte[8]。
        // 手工 new 出来、还没保存的实体上是 null；SaveChangesAsync 之后
        // EF Core 通过 INSERT/UPDATE ... OUTPUT INSERTED.[RowVersion] 把数据库
        // 生成的值回填进来（配置见 AppDbContext 的 IsRowVersion()）。
        //
        // 【为什么不自己用 int Version + 在代码里 ++】
        // 那样每个写路径都得记得加一并把旧值写进 WHERE，漏一处保护就静默失效；
        // rowversion 由数据库生成，正确性不依赖应用代码。这是选它的决定性理由。
        //
        // 【不要把它暴露成 byte[]】JSON 无法天然表达二进制，System.Text.Json 会
        // 把它序列化成 Base64 字符串。契约层统一用 string 表达，编解码集中在
        // Dtos/ConcurrencyToken.cs，避免各处各写一套 Convert.ToBase64String。
        // ====================================================================
        public byte[]? RowVersion { get; set; }
    }
}
