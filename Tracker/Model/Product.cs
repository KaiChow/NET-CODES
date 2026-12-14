namespace Tracker.Model
{
    // ========================================================================
    // Product：商品实体，一个实例 ≈ Products 表里的「一行」
    // ----------------------------------------------------------------------------
    // 与 WorkItem 一样是 POCO：只描述存储结构，不放业务行为。
    // 输入契约在 ProductRequest / RenameProductRequest，输出契约在 ProductResponse，
    // 表结构规则（Sku 长度、价格精度、唯一索引）在 AppDbContext 的 Fluent API。
    // sealed 表示禁止被继承：EF Core 的实体继承会牵涉判别列、TPH 等映射策略，
    // 明确封起来可以避免误用，也让模型元数据更简单。
    // ========================================================================
    public sealed class Product
    {
        // get 和 set 分别允许读取和赋值。EF Core 按约定把名为 Id 的属性识别为主键，用来区分表中的每一行。
        // 这是「代理主键」（surrogate key）：只有数据库意义，不含业务含义，identity 自增生成。
        // 与之相对，下面的 Sku 是「业务键」（natural key），由用户输入、全局唯一。
        // 用代理主键做关联和外键，业务编码变化时才不会牵连其它表。
        public int Id { get; set; }

        // 按约定映射为 nvarchar(max) NOT NULL（非可空引用类型 + 约定推断）。
        // = string.Empty 让新建对象不出现 null，配合 [ApiController] 对非可空 string
        // 的隐式 required 校验，形成编译期与 HTTP 层的双重保障。
        public string Name { get; set; } = string.Empty;

        // 商品编码（Stock Keeping Unit），业务上的唯一标识。
        // 数据库列被 Fluent API 收窄成 nvarchar(32) NOT NULL，并建有唯一索引；
        // 控制器写入前会 Trim + ToUpperInvariant 归一化，让 abc 与 ABC 视为同一个编码。
        // 注意「唯一」由数据库索引保证，这里只是普通属性，实体本身不负责校验。
        public string Sku { get; set; } = string.Empty;

        // decimal? 而不是 double / float：金额需要十进制精确表示，
        // 二进制浮点无法精确表示 0.1 这类数，累加后会出现分位误差。
        // 可空（?）表示"尚未定价"，对应数据库允许 NULL。
        // AppDbContext 里 HasPrecision(18, 2) 把列定义为 decimal(18,2)，
        // 控制器又手写"最多两位小数"校验，是因为超过两位时数据库会静默舍入，
        // 在入口明确拒绝比悄悄改掉用户的输入更诚实。
        public decimal? ReferencePrice { get; set; }

    }

}
