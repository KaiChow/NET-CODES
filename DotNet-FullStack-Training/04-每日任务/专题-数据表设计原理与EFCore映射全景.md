# 专题：关系数据库表设计、表关系与 EF Core 代码建表约束（完整知识体系）

本专题围绕两个知识点展开：**① 数据表怎么设计、表和表之间的关系到底是什么；② 用 EF Core 以代码建表、建关系、建约束，每一行配置对应哪一行 DDL**。全篇是通用知识体系，不绑定任何具体项目：举例统一采用通用的电商业务域（客户 `Customer`、订单 `Order`、订单明细 `OrderItem`、商品 `Product`、标签 `Tag`、地址 `Address`、操作日志 `AuditLog`），SQL 以 SQL Server 方言为准，C# 以 `net10.0` + EF Core 为准。

```text
知识体系：三层模型 + 一座桥
概念层  需求 → 实体 / 属性 / 联系 / 键 / 基数        → ER 图（与数据库无关）
逻辑层  关系模式 / 函数依赖 / 范式 / 完整性约束      → 表 + 列 + 约束（与产品无关）
物理层  数据类型 / 索引 / 聚集键 / 分区 / 存储       → CREATE TABLE（与产品有关）
  桥    EF Core：CLR 类 ↔ IModel 元数据 ↔ Migration ↔ DDL
         约定 → 数据注解 → Fluent API（后者覆盖前者）
知识点 ① 覆盖概念层、逻辑层、物理层
知识点 ② 覆盖那座桥，并把桥两端逐行对上
```

```csharp
// 桥的全貌：一个实体类经过配置变成一张表
using Microsoft.EntityFrameworkCore;

public class Customer
{
    public int Id { get; set; }                       // 主键（候选键中被选中的那个）
    public string Name { get; set; } = string.Empty;  // 属性 → 列
    public string? Email { get; set; }                // T? → 可空列
    public ICollection<Order> Orders { get; set; } = new List<Order>(); // 联系 → 导航
}
// OnModelCreating 里的一行 HasOne/WithMany，就是概念层"联系"落到物理层"外键"的那座桥
```

## 1. 三层模型与 EF Core 在其中的位置（体系分工）

表设计不是"打开数据库开始建表"，而是三层依次收敛：**概念层**只关心业务里有哪些东西、它们怎么关联，产出 ER 图，与用不用 SQL Server 无关；**逻辑层**把 ER 图转成关系模式（表、列、键、函数依赖、范式、完整性约束），仍与具体数据库产品无关；**物理层**才决定 `nvarchar(200)` 还是 `varchar(200)`、聚集键是谁、建哪些索引、用什么填充因子，这才与 SQL Server 绑定。三层之间不能跳：跳过逻辑层直接写 `CREATE TABLE`，等于把"关系基数""可选性""范式"这些决定一次性和类型选择揉在一起，后面改一个业务含义就要动物理列。

EF Core 的准确定位是**逻辑层到物理层的桥**：CLR 类与 `OnModelCreating` 描述的是逻辑模型（实体、属性、关系、约束的意图），`IModel` 是合并后的元数据，Migration 与提供程序把它翻译成物理 DDL。所以"代码建表"不是让 C# 去写 `CREATE TABLE`，而是**用 C# 声明逻辑模型，由 EF Core 推导物理实现**。这也解释了为什么配置里没有"聚集索引怎么摆""页填充因子多少"这类纯物理选项——它们属于物理层，EF Core 只覆盖到逻辑层能表达的那部分，其余要用迁移里的原始 SQL 补。对照 TS/Vue 经验：三层模型更像"领域模型 → 接口契约 → 具体存储实现"的分层，而不是把 UI 状态直接序列化进 localStorage。

```sql
-- 同一份逻辑模型，物理层可有不同的落法（都属于物理层决策）
CREATE TABLE [Customer] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(200) NOT NULL,
    [Email] nvarchar(256) NULL,
    CONSTRAINT [PK_Customer] PRIMARY KEY CLUSTERED ([Id]),   -- 聚集键选择：物理层
    CONSTRAINT [UQ_Customer_Email] UNIQUE ([Email])           -- 唯一约束：逻辑层意图的物理实现
);
CREATE INDEX [IX_Customer_Name] ON [Customer] ([Name]);       -- 索引：物理层
```

```csharp
// 逻辑层意图用 C# 声明，物理细节由提供程序翻译
protected override void OnModelCreating(ModelBuilder b)
{
    b.Entity<Customer>(e =>
    {
        e.HasKey(x => x.Id);                         // 逻辑层：主键
        e.Property(x => x.Name).IsRequired().HasMaxLength(200); // 逻辑层：非空 + 长度
        e.HasIndex(x => x.Email).IsUnique();         // 逻辑层：唯一
        e.HasIndex(x => x.Name);                     // 物理层意图：索引
    });
}
```

## 2. 从需求到 ER：实体、属性、域、联系、键的识别方法

概念建模的第一步是把需求里的名词分类，判断依据不是词频，而是**该事物是否需要被别的行指向、是否有独立生命周期、是否需要被单独查询**。能独立存在、有唯一身份、会被引用 → 实体；只是描述某个实体的一个侧面且没有身份 → 属性；属性允许取值的集合 → 域（如"金额"域是 `decimal(18,2)` 且非负，"状态"域是有限枚举）；实体之间的业务关联 → 联系；能唯一确定一个实体实例的属性集 → 键。比如"客户的收货地址"若只用于展示、不会单独被引用，可作为 `Customer` 的一组列；若一个客户可有多个地址、地址要被订单引用、要单独维护，就必须升格为 `Address` 实体。

常见错误是**把"多值属性"塞成一列**（`Customer.Phones = "138...,139..."`）或**把"联系"当成属性**（`Order.CustomerName`）。前者违反 1NF，导致无法按电话查、无法加类型、无法约束格式；后者是第 12 节讲的传递依赖，客户改名后订单里的名字不会跟着变。识别方法很机械：对每个名词问三句——"它有自己的 Id 吗""它会被别的表引用吗""同一个父行会有几个它"。三句里有一句落到"有/会/多个"，就该拆表。对照 TS/Vue：前端 store 里习惯写嵌套对象 `{ id, name, addresses: [...] }`，内存靠引用挂在一起；关系模型里没有引用，只有值，嵌套集合必须落到另一张表并用外键指回来。

```sql
-- 多值属性拆成实体：一个客户多个收货地址
CREATE TABLE [Customer] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_Customer] PRIMARY KEY ([Id])
);
CREATE TABLE [Address] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,          -- 外键：联系的物理载体
    [City] nvarchar(50) NOT NULL,
    [Street] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_Address] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Address_Customer_CustomerId] FOREIGN KEY ([CustomerId])
        REFERENCES [Customer]([Id]) ON DELETE CASCADE
);
-- 反例：多值塞一列 → 1NF 违反，查询/约束/索引全部失效
-- ALTER TABLE [Customer] ADD [Phones] nvarchar(max) NULL;
```

```csharp
public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ICollection<Address> Addresses { get; set; } = new List<Address>(); // 联系 → 集合导航
}
public class Address
{
    public int Id { get; set; }
    public int CustomerId { get; set; }        // 外键标量
    public Customer Customer { get; set; } = null!; // 引用导航
    public string City { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
}
b.Entity<Address>().HasOne(x => x.Customer).WithMany(x => x.Addresses)
 .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
```

## 3. 关系的数学本质：关系、元组、属性、域与关系模式

"关系数据库"里的**关系（relation）**不是"表和表之间的连线"，而是一个数学集合：域的笛卡尔积的一个子集。形式化地，关系模式 `R(A1, A2, ..., An)` 中每个 `Ai` 是属性、取值来自某个域；一个**元组**是属性到域值的一行映射；所有元组的集合就是关系（表）。这个定义直接推出四条设计铁律：① **元组无序**（表的行没有天然顺序，`ORDER BY` 必须显式给）；② **属性无序**（列的物理顺序不影响语义，但影响存储与可读性）；③ **属性值是原子标量**（1NF，不能有数组/嵌套表/逗号分隔串）；④ **关系中不允许重复元组**（所以必须有键来唯一标识，且应显式声明主键）。

"表之间的关系"在这个体系里其实是**另一层概念**：一个关系模式 R 的某个属性子集取值必须出现在另一个关系模式 S 的某个键中，即外键（参照约束）。所以 ER 图上的连线不是新的数学对象，而是"域的取值范围被限定为另一张表的键集合"。理解这点后，"关系理不清"就能拆成两个独立问题：**关系模式本身怎么定（第 2、12 节）** 与 **模式之间的参照怎么定（第 4、19 节）**。EF Core 里 `IEntityType` 对应关系模式、`IProperty` 对应属性、`IForeignKey` 对应参照约束，这三层元数据正好与数学定义一一对应。

```sql
-- 关系模式 Order(Id, CustomerId, OrderDate, TotalAmount)：属性取原子值、行无序、需有键
CREATE TABLE [Order] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [OrderDate] datetime2 NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,      -- 域：非负、两位小数
    CONSTRAINT [PK_Order] PRIMARY KEY ([Id]),  -- 唯一标识元组
    CONSTRAINT [CK_Order_TotalAmount] CHECK ([TotalAmount] >= 0),  -- 域约束
    CONSTRAINT [FK_Order_Customer_CustomerId] FOREIGN KEY ([CustomerId])
        REFERENCES [Customer]([Id])             -- 属性值域被限定为 Customer.Id 的集合
);
SELECT * FROM [Order] ORDER BY [OrderDate];    -- 行无序：顺序必须显式给
```

```csharp
// IModel 元数据与数学定义的对应（运行时只读查看）
var et = b.Model.FindEntityType(typeof(Order));           // 关系模式
var pk = et?.FindPrimaryKey();                           // 键
var amount = et?.FindProperty(nameof(Order.TotalAmount));// 属性 + 类型/可空性
var fk = et?.GetForeignKeys().First();                   // 参照约束
// et.GetProperties() 的顺序 ≠ SQL 列顺序的语义依据，列顺序由迁移决定
```

## 4. 键的完整谱系：超键、候选键、主键、替代键、外键

键的概念在教材里常被跳过，但它正是"表关系理不清"的隐藏根源。按强度排序：**超键**（superkey）是任何能唯一确定元组的属性集；**候选键**（candidate key）是**最小**超键（去掉任一列就不再唯一）；**主键**（primary key）是从候选键中挑出来作为"对外被引用标准"的那一个；**替代键 / 备用键**（alternate key）是没被选为主键的其他候选键，仍需 `UNIQUE` 保证唯一；**外键**是一个关系的属性（集），其取值必须匹配另一个关系某个候选键的值；**复合键**由多列组成；**自然键**来自业务属性（身份证号、商品编码），**代理键**是系统生成的无业务含义键（`IDENTITY`）。

选型的核心权衡在第 16 节展开，这里先给规则：**主键要稳、窄、唯一、非空**。稳——业务值会变（客户改名、编码规则调整），变了就要级联更新所有引用行；窄——主键值会被复制到每个外键列与该表每个非聚集索引的叶节点，宽键放大存储与 IO；唯一与非空是实体完整性的要求（第 5 节）。替代键虽然不是主键，但**可以被外键引用**（`HasPrincipalKey` 就指向它），这是"外键引用业务编码而不是 Id"场景的标准做法。注意 SQL Server 中 `PRIMARY KEY` 默认建聚集索引，`UNIQUE` 约束默认建唯一非聚集索引——两者都保证唯一，物理实现与后续引用方式不同。

```sql
CREATE TABLE [Product] (
    [Id] int NOT NULL IDENTITY,                       -- 代理主键：稳、窄
    [Sku] nvarchar(32) NOT NULL,                       -- 自然键 / 候选键
    [Name] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_Product] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [AK_Product_Sku] UNIQUE ([Sku])         -- 替代键：仍可被外键引用
);
-- 外键引用替代键而非主键
CREATE TABLE [OrderItem] (
    [Id] int NOT NULL IDENTITY,
    [ProductSku] nvarchar(32) NOT NULL,
    CONSTRAINT [PK_OrderItem] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_OrderItem_Product_ProductSku] FOREIGN KEY ([ProductSku])
        REFERENCES [Product]([Sku])                     -- 指向 UNIQUE 列，合法
);
```

```csharp
b.Entity<Product>(e =>
{
    e.HasKey(x => x.Id);                    // 主键
    e.HasAlternateKey(x => x.Sku);          // 替代键 → CONSTRAINT [AK_Product_Sku] UNIQUE
    e.Property(x => x.Sku).IsRequired().HasMaxLength(32);
});
b.Entity<OrderItem>(e =>
{
    e.HasOne(x => x.Product).WithMany()
     .HasForeignKey(x => x.ProductSku)
     .HasPrincipalKey(x => x.Sku);          // 引用替代键，默认引用主键时才可省略
});
```

## 5. 完整性约束四分类：域、实体、参照、用户定义

把约束归到四类，就不必死记 `NOT NULL` / `CHECK` / `UNIQUE` / `FOREIGN KEY` 这些关键字。**域完整性**：每个属性的值必须来自合法域——`NOT NULL`（是否允许"未知"）、数据类型与长度、`CHECK`、`DEFAULT`、`UNIQUE` 都属此类。**实体完整性**：主键唯一且非空，保证每个元组可被区分，由 `PRIMARY KEY` / `UNIQUE` 实现。**参照完整性**：外键值要么为 NULL（若允许），要么必须等于被引用表中某个候选键值，由 `FOREIGN KEY` 实现。**用户定义完整性（业务规则）**：跨行、跨表或带业务语义的约束，单条 `CHECK` 表达不了（如"订单总额等于明细之和""一个客户最多 5 个默认地址"），要靠触发器、事务内校验或应用层保证。

四类的**执行者**也不同：前三类由数据库引擎在 `INSERT`/`UPDATE`/`DELETE` 时强制，任何应用 bug、任何绕过应用的脚本都绕不过；第四类常常需要应用与事务配合。这直接决定 EF Core 配置的定位：`IsRequired`、`HasMaxLength`、`HasCheckConstraint`、`HasIndex(...).IsUnique()`、`HasOne...HasForeignKey` 只是把前三类**意图声明成模型元数据**，真正兜底的是生成的 DDL。EF Core 不做事前实体验证（那是 ASP.NET Core 模型绑定验证的职责），超长字符串会一路走到数据库报错，业务层应把 `DbUpdateException` 翻译成明确结果（第 50 节）。

```sql
CREATE TABLE [Order] (
    [Id] int NOT NULL IDENTITY,                          -- 实体完整性：主键
    [CustomerId] int NOT NULL,                           -- 域完整性：NOT NULL
    [Status] tinyint NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE()),  -- 域完整性：DEFAULT
    CONSTRAINT [PK_Order] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Order_Status] CHECK ([Status] IN (0,1,2,3)),  -- 域完整性：CHECK
    CONSTRAINT [CK_Order_TotalAmount] CHECK ([TotalAmount] >= 0),
    CONSTRAINT [UQ_Order_Number] UNIQUE ([OrderNumber]), -- 实体完整性：候选键
    CONSTRAINT [FK_Order_Customer_CustomerId] FOREIGN KEY ([CustomerId])
        REFERENCES [Customer]([Id]) ON DELETE NO ACTION   -- 参照完整性
);
-- 用户定义完整性（跨行）：需触发器或应用事务
-- "订单总额 = SUM(明细.金额)" 无法用单列 CHECK 表达
```

```csharp
b.Entity<Order>(e =>
{
    e.HasKey(x => x.Id);                                   // 实体完整性
    e.Property(x => x.Status);                             // 域：tinyint
    e.Property(x => x.TotalAmount).HasPrecision(18, 2);     // 域：decimal(18,2)
    e.Property(x => x.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
    e.HasIndex(x => x.OrderNumber).IsUnique();             // 候选键
    e.ToTable("Order", t =>
    {
        t.HasCheckConstraint("CK_Order_Status", "[Status] IN (0,1,2,3)");
        t.HasCheckConstraint("CK_Order_TotalAmount", "[TotalAmount] >= 0");
    });
    e.HasOne(x => x.Customer).WithMany(x => x.Orders)
     .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict); // 参照完整性
});
```

## 6. 基数与可选性：0..1、1、0..*、1..* 怎么落到列上

基数（cardinality）描述联系两端"一个实例最多/最少关联几个对方实例"，可选性（optionality）描述"最少是 0 还是 1"。ER 图用乌鸦脚或 `min..max` 标注，但**它们在物理层全部由两件事决定**：外键列在哪一端、该列是否可空/是否唯一。可空 → 最小为 0；非空 → 最小为 1；有 `UNIQUE` → 最大为 1；无 `UNIQUE` → 最大为多。于是四种组合穷尽了所有二元联系：外键在多端且不唯一 → 1:N；外键在任一端且唯一 → 1:1；两端都放不下多个值 → M:N（需关联表）；外键指回同表 → 自引用。

映射成 EF Core 只有三个旋钮：CLR 可空性 / `IsRequired()` 决定 `NULL`，`HasIndex(...).IsUnique()` 或 `HasAlternateKey` 决定 `UNIQUE`，`HasForeignKey` 决定外键归属。一个容易忽略的不对称：**"一个客户可有多个订单"与"一个订单必须属于一个客户"是同一条外键的两端叙述**，不是两条关系；`Order.CustomerId NOT NULL` 同时表达了"订单端最小为 1、最大为 1"和"客户端最大为多"。公司里改需求（"允许匿名下单"）就是把 `CustomerId` 从 `NOT NULL` 改成 `NULL`，同时改变列可空性、写入校验、级联行为和所有 `INNER JOIN` 的语义——一个字符的 DDL 变化牵动整条链路。

| 两端基数 | 物理实现 | EF Core 表达 |
|---|---|---|
| `1 : 0..*` | 多端 `FK NOT NULL` | `HasOne().WithMany().HasForeignKey().IsRequired()` |
| `0..1 : 0..*` | 多端 `FK NULL` | 可空外键 + 不写 `IsRequired()` |
| `1 : 1` | `FK NOT NULL UNIQUE` 或共享主键 | `HasOne().WithOne().HasForeignKey<T>()` + 唯一索引 |
| `0..* : 0..*` | 关联表（两个 FK） | `HasMany().WithMany().UsingEntity()` |
| 自引用 `0..1 : 0..*` | 同表 `ParentId NULL` | `HasOne().WithMany()` 两端同类型 |

```sql
CREATE TABLE [Order] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,                 -- 订单端 1..1、客户端 0..*
    CONSTRAINT [FK_Order_Customer] FOREIGN KEY ([CustomerId]) REFERENCES [Customer]([Id])
);
CREATE TABLE [Shipment] (
    [Id] int NOT NULL IDENTITY,
    [OrderId] int NULL UNIQUE,                 -- 0..1 : 1，UNIQUE 把"多"压成"一"
    CONSTRAINT [FK_Shipment_Order] FOREIGN KEY ([OrderId]) REFERENCES [Order]([Id]) ON DELETE SET NULL
);
CREATE TABLE [Customer] ( [Id] int NOT NULL IDENTITY PRIMARY KEY );
```

```csharp
public class Order { public int CustomerId { get; set; } public Customer Customer { get; set; } = null!; }
public class Shipment { public int? OrderId { get; set; } public Order? Order { get; set; } }
b.Entity<Order>(e => e.HasOne(x => x.Customer).WithMany(x => x.Orders)
    .HasForeignKey(x => x.CustomerId).IsRequired());
b.Entity<Shipment>(e =>
{
    e.HasOne(x => x.Order).WithOne().HasForeignKey<Shipment>(x => x.OrderId)
     .IsRequired(false).OnDelete(DeleteBehavior.SetNull);
    e.HasIndex(x => x.OrderId).IsUnique();   // 唯一性来自这里，不是来自 HasOne
});
```

## 7. 一对一：UNIQUE 外键、共享主键与拆表理由

一对一在物理上仍是普通外键，只是给外键列加了 `UNIQUE`（或唯一索引），使同一个主表键最多出现一次；所以它是**一对多 + 唯一约束**，不是独立的关系种类。另一种实现是**共享主键**：从表的主键同时是外键（`PRIMARY KEY ([Id])` + `FOREIGN KEY ([Id]) REFERENCES 主表([Id])`），天然一一对应、无额外列，但从表不能自增生成 Id。为什么要把本可以放一列的信息拆成一对一表？常见理由：扩展信息只有部分行需要（避免主表大量 NULL 列）、大列不想拖累主表高频查询、敏感字段要单独授权、不同生命周期（如"订单开票信息"在开票后才产生）。

EF Core 里最容易懵的是**谁是从表**：`HasOne(...).WithOne(...)` 之后必须写 `HasForeignKey<从表类型>(x => x.外键)`，泛型参数就是持有外键列的一方；不写这一步，两端都只有引用导航时 EF 无法判断主体/依赖，抛「Unable to determine the principal end of an association」。可选性由 `IsRequired()` 与 CLR 可空性决定：必需一对一（`int` FK）与可选一对一（`int?` FK + 唯一索引）生成的 DDL 差一个 `NULL`，行为差一个"主表行可无从表行"。EF Core 会**自动给依赖端外键建唯一索引**（约定的特殊照顾），删掉或改成复合索引就会破坏一对一语义。

```sql
CREATE TABLE [OrderInvoice] (
    [Id] int NOT NULL IDENTITY,
    [OrderId] int NOT NULL,
    [InvoiceNo] nvarchar(50) NOT NULL,
    CONSTRAINT [PK_OrderInvoice] PRIMARY KEY ([Id]),
    CONSTRAINT [UQ_OrderInvoice_OrderId] UNIQUE ([OrderId]),   -- 一对一的关键
    CONSTRAINT [FK_OrderInvoice_Order_OrderId] FOREIGN KEY ([OrderId])
        REFERENCES [Order]([Id]) ON DELETE CASCADE
);
-- 共享主键变体：从表主键即外键
CREATE TABLE [OrderSetting] (
    [Id] int NOT NULL,                            -- 不 IDENTITY，值来自主表
    [NotifyOnShip] bit NOT NULL,
    CONSTRAINT [PK_OrderSetting] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_OrderSetting_Order_Id] FOREIGN KEY ([Id]) REFERENCES [Order]([Id])
);
```

```csharp
public class Order { public OrderInvoice? Invoice { get; set; } }
public class OrderInvoice
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public string InvoiceNo { get; set; } = string.Empty;
}
b.Entity<OrderInvoice>(e =>
{
    e.HasOne(x => x.Order).WithOne(x => x.Invoice)
     .HasForeignKey<OrderInvoice>(x => x.OrderId)  // 泛型参数 = 从表，决定 FK 归属
     .IsRequired().OnDelete(DeleteBehavior.Cascade);
    e.HasIndex(x => x.OrderId).IsUnique();         // 唯一性真正来源
});
// 共享主键：e.HasKey(x => x.Id); .HasForeignKey<OrderSetting>(x => x.Id);
```

## 8. 一对多：为什么外键必须在"多"的一端（1NF 推导）

一个客户有多个订单，把 `CustomerId` 放在 `Order` 上是唯一正确的形状：`Order` 每行只存一个值，满足 1NF 的属性原子性。反证很直接——若把"订单 Id 列表"放在 `Customer` 上，一列要存多个 Id，只能退化成逗号分隔字符串或 JSON，于是外键约束、参照完整性检查、`JOIN`、按订单建索引全部失效，且"删订单时要从字符串里扣掉一个 Id"变成应用层字符串操作。所以规则不是习惯，是被"属性值必须是原子标量"（第 3 节）逼出来的：**联系由"多"的一端持有"一"的一端候选键的值**。换个方向读同一条外键，就叫多对一，是同一条约束的两种叙述。

查询方向也由此确定：`WHERE Order.CustomerId = @id` 能走外键列索引按客户取订单；反过来"按订单号查客户名"要 `JOIN`。这决定了 ORM 里 `Include(x => x.Orders)` 生成的是从主表出发的 `LEFT JOIN` 或拆分查询，而 `Include(x => x.Customer)` 从多端出发是 `INNER/LEFT JOIN` 到单表，SQL 形状与返回行数的膨胀方式都不同。公司里写筛选、分页、统计时，先确认"过滤条件落在哪张表哪一列、该列有无索引"，本质就是顺着外键方向判断。

```sql
CREATE TABLE [Order] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,          -- "多"端持有"一"端键值
    [OrderDate] datetime2 NOT NULL,
    CONSTRAINT [PK_Order] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Order_Customer_CustomerId] FOREIGN KEY ([CustomerId])
        REFERENCES [Customer]([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_Order_CustomerId] ON [Order] ([CustomerId]);  -- 外键列索引
SELECT * FROM [Order] WHERE [CustomerId] = 7;                   -- 索引查找
SELECT c.[Name] FROM [Customer] c JOIN [Order] o ON o.[CustomerId] = c.[Id]
WHERE o.[Id] = 100;                                            -- 反向：JOIN
```

```csharp
public class Customer { public ICollection<Order> Orders { get; set; } = new List<Order>(); }
public class Order
{
    public int CustomerId { get; set; }        // 外键标量（多端）
    public Customer Customer { get; set; } = null!;  // 引用导航（多对一）
}
b.Entity<Order>(e =>
{
    e.HasOne(x => x.Customer).WithMany(x => x.Orders)
     .HasForeignKey(x => x.CustomerId)         // 表达式形参 x 属于"多"端
     .OnDelete(DeleteBehavior.Restrict);
    e.HasIndex(x => x.CustomerId);             // → CREATE INDEX [IX_Order_CustomerId]
});
```

## 9. 多对多：关联实体、带载荷关联与三元关系

两个"多"端无法互存键值，只能引入第三张表，每行存 `(左键, 右键)` 这一对值，于是"一个订单多个标签、一个标签多个订单"被拆成可索引、可约束的若干事实。关联表的主键有两种选法：`(左键, 右键)` 复合主键天然防重复、省一列；自增代理主键便于被别的表引用（复合键会扩散到每个外键与索引，第 16 节）。无论哪种，**两个外键列各自要有索引**（复合主键只覆盖最左列），且两个外键的删除行为要一致。

一旦关联本身有了属性（谁在什么时候加的标签、数量、单价、备注），它就不再是纯关联表，而是**关联实体（associative entity）**：`OrderItem` 就是 `Order` 与 `Product` 之间带 `Quantity`、`UnitPrice` 载荷的多对多解析结果，此时它有自己的 `Id` 与生命周期。三元联系（供应商—商品—地区 的供货价）同理，必须建成一张三外键的表，并给三个外键的组合加唯一约束，不能用 `UsingEntity` 简写表达。公司里常见的模型演进是"先跳过导航，等需求要记录关联属性再升级成关联实体"，Migration 会生成改主键/重建表的操作，成本远高于建模时问一句"这个关联有没有属性"。

```sql
CREATE TABLE [Tag] ( [Id] int NOT NULL IDENTITY PRIMARY KEY, [Name] nvarchar(50) NOT NULL );
CREATE TABLE [OrderTag] (                          -- 纯关联表
    [OrderId] int NOT NULL,
    [TagId] int NOT NULL,
    CONSTRAINT [PK_OrderTag] PRIMARY KEY ([OrderId], [TagId]),
    CONSTRAINT [FK_OrderTag_Order] FOREIGN KEY ([OrderId]) REFERENCES [Order]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_OrderTag_Tag] FOREIGN KEY ([TagId]) REFERENCES [Tag]([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_OrderTag_TagId] ON [OrderTag] ([TagId]);
CREATE TABLE [OrderItem] (                         -- 带载荷的关联实体
    [Id] int NOT NULL IDENTITY,
    [OrderId] int NOT NULL,
    [ProductId] int NOT NULL,
    [Quantity] int NOT NULL,
    [UnitPrice] decimal(18,2) NOT NULL,            -- 价格快照，不随商品现价变化
    CONSTRAINT [PK_OrderItem] PRIMARY KEY ([Id]),
    CONSTRAINT [UQ_OrderItem_Order_Product] UNIQUE ([OrderId], [ProductId]),
    CONSTRAINT [CK_OrderItem_Quantity] CHECK ([Quantity] > 0),
    CONSTRAINT [FK_OrderItem_Order] FOREIGN KEY ([OrderId]) REFERENCES [Order]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_OrderItem_Product] FOREIGN KEY ([ProductId]) REFERENCES [Product]([Id]) ON DELETE NO ACTION
);
```

```csharp
// 纯多对多：跳过导航，EF Core 自动建关联表
b.Entity<Order>().HasMany(x => x.Tags).WithMany(x => x.Orders)
 .UsingEntity(j => j.ToTable("OrderTag"));
// 带载荷：显式关联实体，配两条一对多
b.Entity<OrderItem>(e =>
{
    e.HasIndex(x => new { x.OrderId, x.ProductId }).IsUnique();
    e.Property(x => x.UnitPrice).HasPrecision(18, 2);
    e.ToTable(t => t.HasCheckConstraint("CK_OrderItem_Quantity", "[Quantity] > 0"));
    e.HasOne(x => x.Order).WithMany(x => x.Items).HasForeignKey(x => x.OrderId)
     .OnDelete(DeleteBehavior.Cascade);
    e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId)
     .OnDelete(DeleteBehavior.Restrict);
});
```

## 10. 自引用、层级结构与四种树形表设计模式

层级关系（分类树、上下级组织、评论回复）在表结构上仍是外键，只不过 `REFERENCES` 指向**自己这张表**：`ParentId NULL` 允许顶层行无父级，非空行必须指向同表已存在的 `Id`。DDL 顺序没有循环依赖问题（约束在建表语句内引用自己的表名合法），但**删除行为有硬限制**：SQL Server 不接受自引用 `ON DELETE CASCADE`（引入循环/多层级联路径，错误 1785），所以自引用几乎总用 `NO ACTION` / `Restrict`，由应用按层级顺序处理。查询层级通常用递归 CTE，`Include` 只能展开你写出来的层数。

四种常见树形模式各有取舍：**邻接表**（ParentId）写入简单、查子树需递归；**路径枚举**（存 `/1/4/9/`）查子树用 `LIKE '前缀%'` 快，但移动节点要改整条路径、长度受限；**嵌套集**（lft/rgt）查子树是范围扫描、无需递归，但插入/移动要重排大量行；**闭包表**（额外存所有祖先-后代对）查询最快、支持任意深度，代价是 O(深度) 的额外行与维护逻辑。选哪种取决于读/写比例与深度，这是"表设计"里少数需要主动选择存储模式的地方，普通业务用邻接表 + 递归 CTE 即可。

```sql
CREATE TABLE [Category] (
    [Id] int NOT NULL IDENTITY,
    [ParentId] int NULL,
    [Name] nvarchar(100) NOT NULL,
    CONSTRAINT [PK_Category] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Category_Category_ParentId] FOREIGN KEY ([ParentId])
        REFERENCES [Category]([Id])                 -- 指向自己，不能 ON DELETE CASCADE
);
WITH Tree AS (
    SELECT [Id], [ParentId], [Name] FROM [Category] WHERE [Id] = 1
    UNION ALL
    SELECT c.[Id], c.[ParentId], c.[Name] FROM [Category] c JOIN Tree t ON c.[ParentId] = t.[Id]
)
SELECT * FROM Tree;
-- 路径枚举变体：[Path] nvarchar(400) NOT NULL，查子树 WHERE [Path] LIKE '/1/%'
```

```csharp
public class Category
{
    public int? ParentId { get; set; }
    public Category? Parent { get; set; }
    public ICollection<Category> Children { get; set; } = new List<Category>();
    public string Name { get; set; } = string.Empty;
}
b.Entity<Category>(e =>
{
    e.HasOne(x => x.Parent).WithMany(x => x.Children)
     .HasForeignKey(x => x.ParentId)
     .OnDelete(DeleteBehavior.Restrict);      // 自引用禁 Cascade
    e.HasIndex(x => x.ParentId);
});
```

## 11. 弱实体、识别关系与复合键的传导

有一类实体的身份**不能脱离主实体独立存在**：`OrderItem` 离开某个 `Order` 就没有意义，`Comment` 离开文章就没有意义。概念上叫弱实体（weak entity），它与所有者之间的联系叫识别关系（identifying relationship），物理实现有两种：给弱实体一个自增代理主键，另加 `NOT NULL` 外键（公司项目常用，简单、易被引用）；或用**复合主键** `(OrderId, LineNo)`，其中 `OrderId` 同时是外键（识别关系的经典实现，行号在订单内唯一）。复合主键天然保证"同一订单内行号不重复"，且删除主表时级联语义清晰，代价是**任何引用该表的外键都必须带上全部键列**，任何非聚集索引也要带上全部键列——这就是第 4 节说的"复合键会扩散"。

EF Core 里复合主键只能用 `HasKey(x => new { ... })` 表达，且**不会**自动生成值；被引用时必须用 `HasPrincipalKey` 指定相同的列集合与顺序。选择规则很实用：弱实体若可能被别的表引用（如订单明细要被发货明细引用），用代理主键 + 唯一约束 `(OrderId, LineNo)`；若只在本表内使用且天然有序号语义，复合主键更简洁。这里也解释了为什么 `HasAlternateKey` / `UNIQUE` 常被用来"给代理主键之外补一个业务唯一性"：既保留窄外键，又守住业务规则。

```sql
-- 识别关系：复合主键，OrderId 既是主键一部分又是外键
CREATE TABLE [OrderLine] (
    [OrderId] int NOT NULL,
    [LineNo] int NOT NULL,
    [ProductId] int NOT NULL,
    [Quantity] int NOT NULL,
    CONSTRAINT [PK_OrderLine] PRIMARY KEY ([OrderId], [LineNo]),
    CONSTRAINT [FK_OrderLine_Order] FOREIGN KEY ([OrderId]) REFERENCES [Order]([Id]) ON DELETE CASCADE
);
-- 复合键扩散：引用它的表必须带全两列
CREATE TABLE [ShipmentLine] (
    [Id] int NOT NULL IDENTITY,
    [OrderId] int NOT NULL,
    [LineNo] int NOT NULL,
    CONSTRAINT [FK_ShipmentLine_OrderLine] FOREIGN KEY ([OrderId], [LineNo])
        REFERENCES [OrderLine]([OrderId], [LineNo])
);
```

```csharp
b.Entity<OrderLine>(e =>
{
    e.HasKey(x => new { x.OrderId, x.LineNo });   // 复合主键，无 IDENTITY
    e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId)
     .OnDelete(DeleteBehavior.Cascade);
});
b.Entity<ShipmentLine>(e =>
{
    e.HasOne<OrderLine>().WithMany()
     .HasForeignKey(x => new { x.OrderId, x.LineNo })
     .HasPrincipalKey(x => new { x.OrderId, x.LineNo }); // 列数、顺序、类型必须一致
});
```

## 12. 范式逐层推导：1NF → 2NF → 3NF → BCNF 与函数依赖

范式不是教条，是**用函数依赖消除更新异常**的一套推导。函数依赖 `X → Y` 表示"X 的值确定后 Y 唯一确定"。**1NF**：属性值原子、无重复组（多值属性拆表，第 2 节）。**2NF**：在 1NF 基础上消除**非主属性对候选键的部分依赖**——只对复合主键的表有意义，例如 `OrderLine(OrderId, ProductId, ProductName, Quantity)` 里 `ProductName` 只依赖 `ProductId` 而不依赖整个 `(OrderId, ProductId)`，应移到 `Product` 表。**3NF**：消除**非主属性对键的传递依赖**——`Order(Id, CustomerId, CustomerName)` 里 `CustomerName` 依赖 `CustomerId`、`CustomerId` 依赖 `Id`，于是 `CustomerName` 传递依赖主键，应移到 `Customer`。**BCNF**：更强，要求每个非平凡函数依赖的决定因素都是超键，处理"多个重叠候选键"的边界情况。

违反范式的后果统一叫**更新异常**：同一事实存多份，改一处漏一处（修改异常）、插入时缺少父信息插不进（插入异常）、删一行把不该删的事实也删掉（删除异常）。判断方法很机械：列出函数依赖图，看非键属性是否只依赖"整个键、且只依赖键"。再往上还有 4NF（多值依赖）、5NF（连接依赖），实际业务极少遇到，知道"范式层级越高、表越碎、JOIN 越多"即可。对照 TS/Vue：范式化像把组件状态拆成单一数据源，反范式化像为了渲染性能缓存一份派生数据，取舍逻辑相同。

```sql
-- 违反 3NF：CustomerName 传递依赖 Order.Id
-- CREATE TABLE [Order] (..., [CustomerId] int, [CustomerName] nvarchar(200));
-- 规范化后：名字只在 Customer 表一份，查询时 JOIN
SELECT o.[Id], c.[Name]
FROM [Order] o JOIN [Customer] c ON c.[Id] = o.[CustomerId];

-- 违反 2NF：ProductName 部分依赖复合键的一列
-- CREATE TABLE [OrderLine] ([OrderId], [ProductId], [ProductName], [Quantity], PRIMARY KEY([OrderId],[ProductId]));
CREATE TABLE [OrderLine] (
    [OrderId] int NOT NULL,
    [ProductId] int NOT NULL,
    [Quantity] int NOT NULL,
    CONSTRAINT [PK_OrderLine] PRIMARY KEY ([OrderId], [ProductId]),
    CONSTRAINT [FK_OrderLine_Product] FOREIGN KEY ([ProductId]) REFERENCES [Product]([Id])
);
```

```csharp
// 规范化后的实体：不映射冗余列，名字通过导航取得
public class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;   // 不写 CustomerName
}
var rows = await db.Orders.AsNoTracking()
    .Select(x => new { x.Id, CustomerName = x.Customer.Name })  // 投影时 JOIN
    .ToListAsync();
// 反范式只在"快照"语义下允许，见第 13 节
```

## 13. 反范式与快照冗余：什么时候允许重复存一份

公司里确实有刻意冗余，判断标准不是"性能不够就加字段"，而是**这份重复是不是历史快照、是否允许被后续修改改变**。`OrderItem.UnitPrice` 是下单时的价格快照，商品价格后来调整不能改写历史订单金额；`AuditLog.OldValue` / `NewValue` 是变更当时的值快照，日志要能还原历史而不能 `JOIN` 当前值。这类冗余是**时间维度上的不同事实**，不是范式错误，通常以"明细表 / 日志表 + 不参与主数据更新"明确语义。另一类合理冗余是**派生汇总**（`Order.TotalAmount` 存明细之和、`Customer.OrderCount` 存统计值），目的是避免高频聚合，代价是必须由同一事务维护或接受最终一致。

区分方法：问"主数据改了，这个副本要不要跟着改"——要跟着改就是违反 3NF，应拆掉并用 `JOIN`；不跟着改就是快照，保留并在字段命名/注释里写清"快照，不随 XX 变化"。第三种情况是**只读报表库/宽表**：明确声明它是派生数据、有重建流程、不作为写入源，此时反范式是架构选择而非建模失误。把这三种和"随手加个字段少写一次 JOIN"分开，就不会把范式和反范式对立起来。

```sql
-- 快照冗余（合理）：下单时的价格与商品名，不随 Product 现价变化
CREATE TABLE [OrderItem] (
    [Id] int NOT NULL IDENTITY,
    [OrderId] int NOT NULL,
    [ProductId] int NOT NULL,
    [UnitPrice] decimal(18,2) NOT NULL,        -- 快照
    [ProductName] nvarchar(200) NOT NULL,      -- 快照：商品改名后历史订单仍显示原名
    [Quantity] int NOT NULL,
    CONSTRAINT [FK_OrderItem_Order] FOREIGN KEY ([OrderId]) REFERENCES [Order]([Id]) ON DELETE CASCADE
);
-- 派生汇总（需同事务维护）：下单时在同一事务里写 TotalAmount
CREATE TABLE [Order] (
    [Id] int NOT NULL IDENTITY,
    [TotalAmount] decimal(18,2) NOT NULL,      -- = SUM(OrderItem.UnitPrice * Quantity)
    CONSTRAINT [CK_Order_TotalAmount] CHECK ([TotalAmount] >= 0)
);
```

```csharp
// 快照字段是真实映射的列，Service 层在写入时固定当时的值
public class OrderItem
{
    public decimal UnitPrice { get; set; }     // decimal，字面量用 10.5m 这种带 m 的形式
    public string ProductName { get; set; } = string.Empty;
    public int Quantity { get; set; }
}
// 派生汇总必须与明细在同一 SaveChanges 事务内维护，否则出现不一致
var item = new OrderItem { OrderId = order.Id, ProductId = p.Id,
                           UnitPrice = 29.90m, ProductName = p.Name, Quantity = 2 };
db.OrderItems.Add(item);
order.TotalAmount += 29.90m * 2;               // 同事务，SaveChanges 一起提交
await db.SaveChangesAsync();
```

## 14. NULL 语义、三值逻辑与 NOT NULL 设计原则

`NULL` 不是"空字符串"、不是 0、不是 `false`，而是**"值未知 / 不适用"的标记**，这也决定了 SQL 使用三值逻辑：`TRUE` / `FALSE` / `UNKNOWN`。任何与 `NULL` 的比较（`= NULL`、`> NULL`）结果都是 `UNKNOWN`，而 `WHERE` 只返回 `TRUE` 的行，所以 `WHERE Email = NULL` 永远查不到东西，必须写 `IS NULL`；`CHECK` 里 `UNKNOWN` 被视为**通过**，所以可空列的检查表达式要显式写 `IS NULL OR ...`；聚合 `SUM`/`AVG`/`COUNT(列)` 忽略 `NULL`，`COUNT(*)` 不忽略；`NOT IN` 子查询里只要出现一个 `NULL`，整条表达式可能退回 `UNKNOWN` 导致空结果，这是最隐蔽的一类边界。

设计原则因此是**能 `NOT NULL` 就 `NOT NULL`，并给 `DEFAULT`**：可空列让每个查询、每个 `JOIN`、每个索引、每个应用分支都要多处理一种状态。真正需要 `NULL` 的只有两种语义——"未知"（还没填）与"不适用"（无收货地址），且要在字段注释里区分。在 SQL Server 上，唯一索引把 `NULL` 也当作一个值，所以可空唯一列最多允许一行 `NULL`；要"多行 NULL 允许、非 NULL 唯一"，得用筛选唯一索引。CLR 侧对应 `string?` / `int?` / `DateTime?`（可空引用标注与 `Nullable<T>` 结构体的机制不同，但落到 SQL 都是 `NULL` 列），`IsRequired()` 把它写成 `NOT NULL`。

```sql
CREATE TABLE [Customer] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(200) NOT NULL,
    [Email] nvarchar(256) NULL,                 -- 未知/不适用，明确语义
    [IsActive] bit NOT NULL DEFAULT (1),        -- 能非空就非空 + DEFAULT
    CONSTRAINT [CK_Customer_Email] CHECK ([Email] IS NULL OR [Email] LIKE '%@%')
);
SELECT * FROM [Customer] WHERE [Email] = NULL;      -- 空结果：UNKNOWN 不被返回
SELECT * FROM [Customer] WHERE [Email] IS NULL;     -- 正确
-- UNIQUE 索引与 NULL：最多一行 NULL；允许多行 NULL 用筛选唯一索引
CREATE UNIQUE INDEX [UX_Customer_Email] ON [Customer] ([Email]) WHERE [Email] IS NOT NULL;
```

```csharp
public class Customer
{
    public string Name { get; set; } = string.Empty;  // 非空引用 → NOT NULL
    public string? Email { get; set; }                 // string? → NULL
    public bool IsActive { get; set; } = true;
}
b.Entity<Customer>(e =>
{
    e.Property(x => x.Name).IsRequired();
    e.Property(x => x.IsActive).HasDefaultValue(true);
    e.ToTable(t => t.HasCheckConstraint("CK_Customer_Email", "[Email] IS NULL OR [Email] LIKE '%@%'"));
    e.HasIndex(x => x.Email).IsUnique().HasFilter("[Email] IS NOT NULL");
});
```

## 15. 数据类型选择：与 CLR 的完整映射表

类型选择属于物理层，但会反噬逻辑层：**列的类型、长度、排序规则必须与引用它的外键列完全一致**，否则参照约束建不起来或比较行为异常。选型按四条走：够用最小（`tinyint` 存状态而非 `int`）、精确优先（金额用 `decimal`/`numeric` 而非 `float`/`real`，避免二进制浮点误差进入账目）、Unicode 与长度（`nvarchar(n)` 固定上限可建索引，`nvarchar(max)` 不能作索引键且可能行外存储）、时间口径（`datetime2` 精度可控，`datetimeoffset` 带时区，`date` 只存日期）。`varchar` 与 `nvarchar` 的隐式转换会让索引失效（SARGable 问题，第 20 节），所以同一业务域内要统一。

EF Core 的默认映射由提供程序决定：`int`→`int`、`long`→`bigint`、`short`→`smallint`、`byte`→`tinyint`、`bool`→`bit`、`decimal`→`decimal(18,2)`、`double`→`float`、`DateTime`→`datetime2`、`DateTimeOffset`→`datetimeoffset`、`Guid`→`uniqueidentifier`、`string`→`nvarchar(max)`（可空性另算）、`byte[]`→`varbinary(max)`。`HasMaxLength` 把 `nvarchar(max)` 收成 `nvarchar(n)`，`HasPrecision(p,s)` 固定十进制精度，`IsUnicode(false)` 改 `varchar`，`HasColumnType` 直接覆盖 SQL 类型文本（绕过推断，慎用）。金额在 C# 里一律 `decimal`，字面量带 `m`。

| CLR 类型 | 默认 SQL Server 类型 | 常用配置 | 选型说明 |
|---|---|---|---|
| `int` / `long` | `int` / `bigint` | `ValueGeneratedOnAdd` | 主键、外键默认 |
| `decimal` | `decimal(18,2)` | `HasPrecision(18,2)` | 金额、单价，禁 `double` |
| `string` | `nvarchar(max)` | `HasMaxLength(n)` / `IsUnicode(false)` | 不写长度不能建索引 |
| `DateTime` | `datetime2` | `HasPrecision(3)` / `HasColumnType("datetime2(3)")` | 时间口径统一 |
| `Guid` | `uniqueidentifier` | `HasDefaultValueSql("NEWSEQUENTIALID()")` | 分布式生成，注意页分裂 |
| `bool` | `bit` | `HasDefaultValue(false)` | 注意 CLR 默认值陷阱 |
| `byte[]` | `varbinary(max)` | `IsRowVersion()` → `rowversion` | 乐观并发标记 |
| 枚举 | `int` | `HasConversion<int>()` | 或 `<string>()`，见第 30 节 |

```sql
CREATE TABLE [Product] (
    [Id] int NOT NULL IDENTITY,
    [Sku] varchar(32) NOT NULL,                   -- 非 Unicode，与外键列要一致
    [Name] nvarchar(200) NOT NULL,
    [Price] decimal(18,2) NOT NULL,               -- 精确十进制
    [Status] tinyint NOT NULL,
    [CreatedAt] datetime2(3) NOT NULL,
    [RowVer] rowversion NOT NULL,                 -- 并发标记，每次更新自动变
    CONSTRAINT [CK_Product_Price] CHECK ([Price] >= 0)
);
```

```csharp
b.Entity<Product>(e =>
{
    e.Property(x => x.Sku).IsUnicode(false).HasMaxLength(32);  // → varchar(32)
    e.Property(x => x.Price).HasPrecision(18, 2);              // → decimal(18,2)
    e.Property(x => x.CreatedAt).HasPrecision(3);              // → datetime2(3)
    e.Property(x => x.RowVer).IsRowVersion();                  // → rowversion，并发标记
    e.ToTable(t => t.HasCheckConstraint("CK_Product_Price", "[Price] >= 0"));
});
```

## 16. 主键物理选型：IDENTITY、序列、HiLo、GUID 与页分裂

主键值由谁生成、按什么顺序生成，直接影响写入性能。`IDENTITY`（SQL Server 自增）顺序递增，插入总是落在聚集索引 B+树的最右页，页分裂少、缓存命中高；代价是值在**插入后**才知道（EF Core 用 `INSERT ... OUTPUT INSERTED.[Id]` 回读），批量插入难以预先建立父子关系。`SEQUENCE` 是可跨表共享的独立对象，可预取一个区间；**HiLo**（EF Core 的 `UseHiLo()`）就是"数据库分配高位、应用分配低位"，能在不往返数据库的情况下预知主键值，适合批量插入。`Guid`（`uniqueidentifier`）可离线生成、合并数据方便，但随机值作聚集键会在 B+树中间频繁插页，造成页分裂与碎片；缓解办法是 `NEWSEQUENTIALID()` 或客户端生成 COMB/UUIDv7 这类有序 GUID，或干脆让 GUID 只做非聚集唯一索引、另用 `IDENTITY` 作聚集键。

SQL Server 默认把 `PRIMARY KEY` 建成**聚集索引**，一张表只能有一个：聚集索引的叶节点就是数据行本身，所以键的顺序决定物理行的顺序。选聚集键的标准与主键略不同——窄、静态、递增、唯一。EF Core 里 `ValueGeneratedOnAdd()` 对应 `IDENTITY`，`UseHiLo()` 对应序列 + HiLo 算法，`ValueGeneratedNever()` 表示完全由应用赋值（导入历史数据、复合主键、共享主键都用它）。注意"给 `Id` 赋了 5 却插进去 1"的原因就是 `ValueGeneratedOnAdd` 下 EF 忽略非默认值并让数据库生成。

```sql
-- IDENTITY：顺序写入，最右页追加
CREATE TABLE [Order] ( [Id] int NOT NULL IDENTITY(1,1) PRIMARY KEY CLUSTERED );
-- 序列 + HiLo：应用预取区间，减少往返
CREATE SEQUENCE [OrderSeq] AS int START WITH 1 INCREMENT BY 10;  -- 高位步长 = HiLo 的 lo 上限
CREATE TABLE [Order2] (
    [Id] int NOT NULL PRIMARY KEY,
    CONSTRAINT [DF_Order2_Id] DEFAULT (NEXT VALUE FOR [OrderSeq]) FOR [Id]
);
-- 有序 GUID 缓解页分裂
CREATE TABLE [Order3] (
    [Id] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()) PRIMARY KEY NONCLUSTERED,
    [Seq] int NOT NULL IDENTITY,
    CONSTRAINT [UQ_Order3_Seq] UNIQUE CLUSTERED ([Seq])   -- 顺序列作聚集键
);
```

```csharp
b.Entity<Order>(e =>
{
    e.HasKey(x => x.Id);
    e.Property(x => x.Id).ValueGeneratedOnAdd();     // → IDENTITY
});
// HiLo：需先在模型里声明序列，生成 Migration 时建 SEQUENCE
b.Entity<BatchHeader>(e =>
{
    e.Property(x => x.Id).UseHiLo("OrderSeq", "dbo"); // 应用侧按块分配，可预知 Id
});
// 导入历史数据：关闭自增，显式赋值
b.Entity<ArchivedOrder>(e => e.Property(x => x.Id).ValueGeneratedNever());
```

## 17. 六类约束的 DDL 全景与执行时机分工

把约束按"挡住什么、什么时候执行、谁能绕过"分开，就不会觉得是一堆记不住的关键字。`NOT NULL` 挡缺失值；`DEFAULT` 在**未提供该列时**填值（不是"为空时填"）；`UNIQUE` 挡重复；`CHECK` 挡不满足布尔表达式的值；`PRIMARY KEY` = `NOT NULL` + `UNIQUE` + 聚集键；`FOREIGN KEY` 挡孤儿引用与破坏引用的删除。执行时机覆盖 `INSERT` / `UPDATE` / `DELETE`，由引擎在语句执行时强制，任何应用 bug、任何绕过应用的脚本都绕不过去。约束名建议自带语义（`PK_`、`FK_`、`UQ_`/`AK_`、`CK_`、`DF_`），因为后续迁移、报错信息、审查脚本都要按名字定位。

EF Core 侧一一对应：`IsRequired()` / 可空性 → `NULL`；`HasMaxLength` / `HasPrecision` → 类型；`HasDefaultValue(Sql)` → `DEFAULT`；`HasCheckConstraint` → `CHECK`；`HasIndex(...).IsUnique()` / `HasAlternateKey` → 唯一；`HasOne...HasForeignKey` → `FOREIGN KEY`；`HasKey` → `PRIMARY KEY`。要明确 EF Core **不做实体验证**：它把意图写成模型元数据，生成 DDL 后由数据库兜底，`SaveChanges` 失败统一抛 `DbUpdateException`，业务层负责翻译成明确结果（第 44 节）。`ALTER TABLE ... WITH NOCHECK` 这类"加约束但不检查历史数据"的操作在 EF 生成的迁移里不会出现，说明迁移默认信任已有数据。

```sql
CREATE TABLE [Order] (
    [Id] int NOT NULL IDENTITY,                                  -- PRIMARY KEY
    [OrderNumber] nvarchar(32) NOT NULL,
    [CustomerId] int NOT NULL,
    [Status] tinyint NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE()),      -- DEFAULT
    CONSTRAINT [PK_Order] PRIMARY KEY ([Id]),
    CONSTRAINT [UQ_Order_OrderNumber] UNIQUE ([OrderNumber]),   -- UNIQUE
    CONSTRAINT [CK_Order_Status] CHECK ([Status] IN (0,1,2,3)),
    CONSTRAINT [CK_Order_TotalAmount] CHECK ([TotalAmount] >= 0),
    CONSTRAINT [FK_Order_Customer_CustomerId] FOREIGN KEY ([CustomerId])
        REFERENCES [Customer]([Id]) ON DELETE NO ACTION
);
-- 违反的明确结果（都是语句被拒 + 回滚）
-- 515 NOT NULL / 2601,2627 唯一或主键 / 547 CHECK 或 FK / 8152,2628 截断
```

```csharp
b.Entity<Order>(e =>
{
    e.HasKey(x => x.Id);
    e.Property(x => x.OrderNumber).IsRequired().HasMaxLength(32);
    e.Property(x => x.TotalAmount).HasPrecision(18, 2);
    e.Property(x => x.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
    e.HasIndex(x => x.OrderNumber).IsUnique();
    e.ToTable("Order", t =>
    {
        t.HasCheckConstraint("CK_Order_Status", "[Status] IN (0,1,2,3)");
        t.HasCheckConstraint("CK_Order_TotalAmount", "[TotalAmount] >= 0");
    });
    e.HasOne(x => x.Customer).WithMany(x => x.Orders)
     .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
});
```

## 18. 外键完整行为：ON DELETE / ON UPDATE 四动作与多路径限制

删除或更新主表被引用键时，从表那些"指向它"的行怎么办，由 `ON DELETE` / `ON UPDATE` 决定。`NO ACTION`（SQL Server 里 `RESTRICT` 也翻译成它）拒绝操作并把检查**延迟到语句末**，允许触发器或级联先修复引用；`CASCADE` 连带删/改从表行，适合"从表行离开主表就没有意义"的强归属（订单明细属于订单）；`SET NULL` 把从表 FK 置空，要求列可空，适合"引用可选、主体要保留"；`SET DEFAULT` 置为默认值（要存在对应主表行）。SQL Server 不支持独立的 `RESTRICT` 关键字，也不支持 `ON UPDATE CASCADE` 与自引用/多路径组合的随意搭配。

两条硬限制来自同一套级联检查机制：**多层级联路径**（错误 1785）——若从 A 出发存在两条不同级联路径到达同一张表，引擎拒绝建约束，因为无法确定级联执行顺序；**自引用 CASCADE** 形成循环，同样被拒。解决方式永远是"多条路径中至少一条改 `NO ACTION`"，由应用按拓扑顺序显式处理。删除行为的执行在**同一条语句、同一个事务**内完成，任一步失败整条回滚，所以不会出现半截状态。`ON UPDATE CASCADE` 在代理主键（`IDENTITY` 不变）场景下几乎用不到，只有引用自然键/替代键时才需要考虑。

```sql
CREATE TABLE [OrderItem] (
    [Id] int NOT NULL IDENTITY,
    [OrderId] int NOT NULL,
    [ProductId] int NULL,
    CONSTRAINT [PK_OrderItem] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_OrderItem_Order_OrderId] FOREIGN KEY ([OrderId])
        REFERENCES [Order]([Id]) ON DELETE CASCADE,          -- 强归属
    CONSTRAINT [FK_OrderItem_Product_ProductId] FOREIGN KEY ([ProductId])
        REFERENCES [Product]([Id]) ON DELETE SET NULL        -- 可选引用
);
-- 删除主表：CASCADE 连带删明细；NO ACTION 的引用存在则整条 DELETE 回滚
DELETE FROM [Order] WHERE [Id] = 1;
-- Msg 1785: may cause cycles or multiple cascade paths（两条 CASCADE 路径指向同表时）
-- Msg 547: The DELETE statement conflicted with the REFERENCE constraint ...
```

```csharp
b.Entity<OrderItem>(e =>
{
    e.HasOne(x => x.Order).WithMany(x => x.Items)
     .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
    e.HasOne(x => x.Product).WithMany()
     .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
});
// 多路径冲突：把其中一条改成 Restrict（→ ON DELETE NO ACTION）
b.Entity<AuditLog>(e =>
{
    e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId)
     .OnDelete(DeleteBehavior.Restrict);
});
```

## 19. 索引结构原理：B+树、聚集/非聚集、堆、键查找与覆盖

索引不是约束，但表设计时必须与约束一起定。SQL Server 的索引是 **B+树**：根节点与中间节点存键范围导航，叶节点按顺序存键值 + 行定位符；范围查询能沿叶节点链表顺序读，等值查询从根定位到叶是 O(log n)。**聚集索引**的叶节点就是数据行本身（表按聚集键物理有序，一张表只有一个）；**非聚集索引**的叶节点存键 + 行定位符（堆上是 RID，有聚集键时是聚集键值），查非键列还要拿定位符回表，这一步叫**键查找（bookmark lookup）**，命中行数多时大量随机 IO，优化器可能直接改用全表扫描。**堆**（无聚集索引的表）更新行时可能发生转发记录，维护成本不同。

由此推出覆盖索引：把 `SELECT` 需要的列放进 `INCLUDE`，叶节点就能直接给出结果，省掉键查找。`CREATE UNIQUE INDEX` 除了防重复还承担"被外键引用"的职责（`REFERENCES` 要求被引用列唯一）。索引的代价是写放大：每个 `INSERT`/`UPDATE`/`DELETE` 都要维护所有相关 B+树，且键越宽、索引越多代价越大；填充因子（`FILLFACTOR`）留白页空间以减少页分裂，属于纯物理调优，EF Core 不表达，要在迁移里写原始 SQL。

```sql
CREATE CLUSTERED INDEX [CX_Order_OrderDate] ON [Order] ([OrderDate]);  -- 聚集键决定物理顺序
CREATE INDEX [IX_Order_CustomerId] ON [Order] ([CustomerId]);           -- 非聚集，叶存聚集键
CREATE INDEX [IX_Order_CustomerId_Cover] ON [Order] ([CustomerId])
    INCLUDE ([OrderNumber], [TotalAmount]);                            -- 覆盖索引，免键查找
CREATE UNIQUE INDEX [UX_Product_Sku] ON [Product] ([Sku]);             -- 可被外键引用
-- 键查找 vs 覆盖：同样按 CustomerId 查，后者无需回表
SELECT [OrderNumber], [TotalAmount] FROM [Order] WHERE [CustomerId] = 7;
```

```csharp
b.Entity<Order>(e =>
{
    e.HasIndex(x => x.CustomerId)
     .IncludeProperties(x => new { x.OrderNumber, x.TotalAmount }); // → INCLUDE（EF 9+）
    e.HasIndex(x => x.OrderDate).HasFillFactor(90);                  // 物理调优，生成 FILLFACTOR
});
b.Entity<Product>(e => e.HasIndex(x => x.Sku).IsUnique());
// 纯物理选项（填充因子/数据压缩/分区）EF 不覆盖时，在迁移里用 m.Sql(@"...") 补
```

## 20. 索引设计方法论：最左前缀、SARGable、选择度与写放大

复合索引 `(A, B, C)` 的叶节点按 `A` 再 `B` 再 `C` 排序，所以只有**从最左列开始的连续前缀**能用于定位：`WHERE A=... AND B=...` 命中，`WHERE A=...` 命中（前缀），`WHERE B=...` 用不上（跳过最左列）。列顺序原则：等值条件列在前、范围/排序列在后，同时兼顾选择度（高选择度列靠前能更快缩小范围）；`ORDER BY B` 要能利用索引，必须 `A` 已由等值条件固定。**SARGable**（可搜索参数化）判断的是"条件是否让引擎能定位到索引区间"：对列用函数（`YEAR(OrderDate)=2026`）、隐式类型转换（`varchar` 列与 `nvarchar` 参数比较）、前导通配 `LIKE '%abc'`、`OR` 跨列，都会让索引失效退化为扫描。

设计方法不是"给每个可能查的列建索引"，而是**按真实查询清单反推**：列出高频查询的 `WHERE` / `JOIN` / `ORDER BY` / `GROUP BY` 列，按最左前缀合并成尽量少的复合索引，再检查覆盖需求与写放大。外键列几乎总要单独建索引（第 8 节与第 21 节的删除成本）；选择性差的列（如 `bit` 状态）单独建索引通常没用，但适合做筛选索引或复合索引的后列。索引不是越多越好：每多一个，写入就多一棵要维护的 B+树，且优化器选择面变大可能选错计划。

```sql
CREATE INDEX [IX_Order_CustomerId_OrderDate] ON [Order] ([CustomerId], [OrderDate]);
-- 命中：等值列在前、排序列在后
SELECT * FROM [Order] WHERE [CustomerId] = 7 ORDER BY [OrderDate] DESC;
SELECT * FROM [Order] WHERE [CustomerId] = 7;                         -- 最左前缀命中
SELECT * FROM [Order] WHERE [OrderDate] > '2026-01-01';                -- 用不上，需单独索引
-- SARGable 失效对照
SELECT * FROM [Order] WHERE YEAR([OrderDate]) = 2026;                   -- 列上加函数 → Scan
SELECT * FROM [Order] WHERE [OrderDate] >= '2026-01-01' AND [OrderDate] < '2027-01-01'; -- Seek
SELECT * FROM [Customer] WHERE [Name] LIKE '%张%';                      -- 前导通配 → Scan
SELECT * FROM [Customer] WHERE [Name] LIKE '张%';                       -- 前缀 → Seek
-- 筛选索引：只索引关心的子集，省空间、选择性更好
CREATE INDEX [IX_Order_Active] ON [Order] ([CustomerId]) WHERE [Status] = 1;
```

```csharp
b.Entity<Order>(e =>
{
    e.HasIndex(x => new { x.CustomerId, x.OrderDate });   // 等值列在前，排序列在后
    e.HasIndex(x => x.CustomerId).HasFilter("[Status] = 1"); // → 筛选索引
});
// 查询侧保持 SARGable：用范围而不是对列套函数
var from = new DateTime(2026, 1, 1);
var to = from.AddYears(1);
var rows = await db.Orders.AsNoTracking()
    .Where(x => x.OrderDate >= from && x.OrderDate < to)  // → 参数化范围，可 Seek
    .Select(x => new { x.Id, x.TotalAmount })
    .ToListAsync();
```

## 21. 事务、锁与外键检查的执行顺序（原理）

数据库不是"存完再检查"，而是在语句执行过程中按关系拓扑维护完整性。插入从表行时，引擎先按外键值去主表被引用键上做查找，通常对主表键加**共享锁**防止并发事务在检查后删掉主表行；找不到就报 547 并拒绝该语句。删除主表行时反查从表引用：`NO ACTION` 在语句末检查，`CASCADE` 连带删除，`SET NULL` 置空；整个 `DELETE` 及其级联在**同一事务**里完成，任一步失败整条回滚。外键检查是**逐行**的，批量插入 N 行从表就有 N 次主表键查找；`CASCADE` 删除时若从表外键列没有索引，就要全表扫描找引用行——这就是外键列必须建索引的性能根据。

事务的 ACID 中，**隔离级别**决定并发时读到的版本：SQL Server 默认 `READ COMMITTED`，写操作持排他锁到事务结束，读操作持共享锁到语句结束；更高隔离级别（`REPEATABLE READ` / `SERIALIZABLE`）会扩大锁范围与持锁时间，避免幻读但增加阻塞；行版本隔离（`READ_COMMITTED_SNAPSHOT`）用版本链避免读写互相阻塞。锁升级（行锁→页锁→表锁）与多个事务以不同顺序访问相同表会引发死锁，引擎选一个牺牲者报 1205 并回滚。应用层对应的是 `SaveChanges` 内部的隐式事务：一次 `SaveChanges` 的所有语句要么全成、要么全滚，跨多次 `SaveChanges` 或跨库操作要显式 `BeginTransaction`。

```sql
BEGIN TRAN;
INSERT INTO [OrderItem] ([OrderId], [ProductId], [Quantity]) VALUES (999, 1, 1); -- Msg 547 孤儿外键
DELETE FROM [Order] WHERE [Id] = 1;    -- CASCADE 删明细；若另有 NO ACTION 引用 → 547，整条回滚
COMMIT;
-- 死锁（1205）典型：事务 A 改 Order 再改 Customer，事务 B 反序
-- 显式事务跨多次保存：BEGIN TRAN ... COMMIT / ROLLBACK，注意 XACT_STATE()
```

```csharp
// 跨多次 SaveChanges 的一致性要显式事务
using var tx = await db.Database.BeginTransactionAsync();
try
{
    order.TotalAmount = await db.OrderItems
        .Where(x => x.OrderId == order.Id).SumAsync(x => x.UnitPrice * x.Quantity);
    await db.SaveChangesAsync();
    db.AuditLogs.Add(new AuditLog { Action = "RecalcTotal", CreatedAt = DateTime.UtcNow });
    await db.SaveChangesAsync();
    await tx.CommitAsync();                 // 两次 SaveChanges 同事务
}
catch (DbUpdateException)
{
    await tx.RollbackAsync();               // 明确回滚，不留半截状态
    throw;
}
```

## 22. ORM 与 Code First：`IModel` 元数据体系与三层配置优先级

EF Core 是 ORM（对象关系映射），Code First 工作流指"先写 CLR 类与配置，再由工具生成数据库结构"。它的中枢是 **`IModel`**：一份只读的元数据图，包含 `IEntityType`（实体/表）、`IProperty`（属性/列）、`IKey`（主键/唯一键）、`IForeignKey`（参照约束）、`IIndex`（索引）、`INavigation`（导航）、`IValueConverter`（值转换）等。`DbSet<T>` 常被误解成"表"，其实它是**查询入口 + 模型发现的根**：模型从 `DbSet` 出发沿导航递归收集类型，再用 `ConventionSet`（约定）、数据注解、`OnModelCreating` 的 Fluent API 依次写入元数据，顺序是**约定 → 注解 → Fluent API，后者覆盖前者**。

`OnModelCreating` 只在**模型首次构建时执行一次**，结果按 `(DbContext 类型, 提供程序)` 缓存为 `IModel` 并复用，所以配置必须是静态的：不能按当前请求、当前用户、当前时间在这里改表名或查询过滤器。对照 TS/Vue：`IModel` 更像编译期确定的 schema 描述对象，不是运行时可变状态。公司项目统一用 Fluent API 的理由是能力边界：注解表达不了复合主键、替代键、索引与筛选、schema、级联行为、影子属性、值转换器、一对一从表指定、多对多关联表；注解还让纯业务类依赖特性程序集，污染分层。按实体拆成 `IEntityTypeConfiguration<T>` + `ApplyConfigurationsFromAssembly` 可以保持集中又可维护。

```csharp
using Microsoft.EntityFrameworkCore;

public class ShopDbContext : DbContext
{
    public ShopDbContext(DbContextOptions<ShopDbContext> options) : base(options) { }
    public DbSet<Customer> Customers => Set<Customer>();  // 模型发现的根 + 查询入口
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.ApplyConfigurationsFromAssembly(typeof(ShopDbContext).Assembly); // 按实体拆分配置
        // 运行时只读查看合并后的元数据（调试用，不是配置手段）
        // var et = b.Model.FindEntityType(typeof(Order));
        // var fk = et?.GetForeignKeys().First();
    }
}
public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> e)
    {
        e.ToTable("Order");
        e.HasKey(x => x.Id);
        e.Property(x => x.TotalAmount).HasPrecision(18, 2);
    }
}
```

## 23. 原理：约定引擎 `ConventionSet` 的执行顺序

不写一行配置时，`ConventionSet` 按固定顺序把 CLR 类型翻成 `IModel`：① 发现实体类型（`DbSet` + 导航可达类型）；② **主键约定**（名为 `Id` 或 `<类型名>Id` 的属性自动成主键，并给整型主键加 `ValueGeneratedOnAdd`）；③ **关系发现约定**（扫描导航属性，尝试把两端引用/集合导航配对：一端引用一端集合 = 一对多，两端引用 = 一对一，两端集合 = 多对多；多个候选或配对失败抛「Unable to determine the relationship represented by navigation property ...」）；④ **外键属性发现约定**（按 `<导航名><主表主键名>`、`<主表类型名><主表主键名>`、`<主表主键名>` 的优先级在从表找属性，找不到就创建**影子属性**并沿用该命名）；⑤ 类型映射、值生成、外键列索引等约定；⑥ 最后执行 `OnModelCreating` 的显式配置，直接改 `IMutableModel`，因此"最后赢"。

所以"命名对了自动配上、命名错了莫名多一列"不是玄学：`Order.CustomerId` 正好命中第 ④ 条。`Ignore()` / `NotMapped` 则把属性从模型中移除。理解执行顺序后，两类高频异常就能自行定位：导航属性配对歧义（需显式 `HasOne().WithMany()`）和外键列不符合命名约定（需显式 `HasForeignKey()`）。此外约定是**提供程序可插拔**的，`UseSqlServer` 会额外注册 SQL Server 相关约定（如 `IDENTITY`、`rowversion`、类型映射），换提供程序后同一份 CLR 模型会生成不同 DDL。

```csharp
// 约定全部命中：无需任何关系配置
public class Order
{
    public int Id { get; set; }                  // ② 主键约定
    public int CustomerId { get; set; }          // ④ 外键属性发现：<导航名>Id
    public Customer Customer { get; set; } = null!;  // ③ 引用导航
}
public class Customer
{
    public int Id { get; set; }
    public ICollection<Order> Orders { get; set; } = new List<Order>(); // ③ 集合导航
}
// 等价配置：HasOne(o => o.Customer).WithMany(c => c.Orders).HasForeignKey(o => o.CustomerId)
//          + 自动生成 IX_Order_CustomerId

// 约定失败例：两个同类型导航无法配对，必须显式
public class Order2
{
    public Customer? Buyer { get; set; }
    public Customer? Approver { get; set; }
    public int BuyerId { get; set; }
    public int ApproverId { get; set; }
}
b.Entity<Order2>(e =>
{
    e.HasOne(x => x.Buyer).WithMany().HasForeignKey(x => x.BuyerId);
    e.HasOne(x => x.Approver).WithMany().HasForeignKey(x => x.ApproverId);
});
// 影子属性：类里没有 CustomerId，EF 在模型里造一列，查询用 EF.Property<int>(x, "CustomerId")
```

## 24. `ToTable` / `HasColumnName` / `HasColumnType` 与覆盖语义的分工

表名默认取 `DbSet` 属性名（`Orders` → `Orders` 表），`ToTable("Order")` 改单数，`ToTable("Order", "sales")` 指定 schema，`ToTable("Order", t => ...)` 在指定表名的同时附加 `CHECK` 约束（表级配置）。列名默认取属性名，`HasColumnName` 改列名；`HasColumnType` 直接指定 SQL 类型文本。关键区分：`HasMaxLength` / `HasPrecision` / `IsUnicode` 是**描述 CLR 侧语义、由提供程序翻译**，`HasColumnType` 是**绕过推断、硬写 SQL 类型**，后者容易导致迁移与 CLR 类型不匹配（如 `string` 配 `varchar` 后 Unicode 行为变化），只在提供程序无法推断时用。

还有两个易混的能力：`HasComment` 生成列/表的扩展属性注释（SQL Server 用 `sp_addextendedproperty` 写进迁移），`ToTable(t => t.HasTrigger(...))` / `HasTrigger` 声明触发器以便迁移正确处理；`HasSchema` 可统一 schema。`HasColumnType("datetime2(3)")` 与 `HasPrecision(3)` 对 `DateTime` 的效果类似但元数据不同，改配置时 `ModelDiffer` 会据此算出 `AlterColumn` 操作（第 37 节）。

```csharp
b.Entity<Order>(e =>
{
    e.ToTable("Order", "sales", t =>                       // 表名 + schema + 表级约束
    {
        t.HasCheckConstraint("CK_Order_Status", "[Status] IN (0,1,2,3)");
        t.HasComment("订单主表");
    });
    e.Property(x => x.OrderNumber)
     .HasColumnName("order_no").HasMaxLength(32).HasComment("业务单号");
    e.Property(x => x.TotalAmount).HasPrecision(18, 2);    // → decimal(18,2)
    e.Property(x => x.CreatedAt).HasColumnType("datetime2(3)"); // 硬覆盖，慎用
});
```

```sql
CREATE TABLE [sales].[Order] (
    [Id] int NOT NULL IDENTITY,
    [order_no] nvarchar(32) NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [CreatedAt] datetime2(3) NOT NULL,
    CONSTRAINT [PK_Order] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Order_Status] CHECK ([Status] IN (0,1,2,3))
);
```

## 25. 主键、替代键、复合键与值生成策略的完整分工

`HasKey` 声明主键，EF 顺带给整型主键加 `ValueGeneratedOnAdd`（→ `IDENTITY`，插入后 `OUTPUT INSERTED.[Id]` 回读）；复合主键只能 `HasKey(x => new { ... })` 且**不**自增；`HasAlternateKey` 声明替代键（生成 `UNIQUE` 约束，可被 `HasPrincipalKey` 引用），适合"外键引用业务唯一编码而非 Id"（第 4 节）。`HasKey(...).HasName("PK_Orders")` 可固定约束名。值生成还有 `ValueGeneratedOnAddOrUpdate`（计算列/时间戳，应用永不赋值）、`ValueGeneratedOnUpdate`（部分场景）、`ValueGeneratedNever`（完全由应用赋值，用于复合主键、共享主键、导入历史数据）、`UseHiLo` / `UseSequence`（第 16 节）。

一个容易混淆的点是**临时值**：`ValueGeneratedOnAdd` 的实体在 `Added` 状态下，主键会被赋予一个临时负值（由 `TemporaryValueGenerator` 生成），以便 `ChangeTracker` 用 `(实体类型, 临时键)` 建立身份映射与关系 fixup；`SaveChanges` 时才换成数据库真值并回填外键。这解释了为什么"新增主表 + 新增从表、只设导航不设外键"也能正确插入（第 39 节）。`HasAlternateKey` 生成的列默认只读、不参与值生成，别把它当第二个主键使用。

```csharp
b.Entity<Order>(e =>
{
    e.HasKey(x => x.Id).HasName("PK_Order");
    e.Property(x => x.Id).ValueGeneratedOnAdd();       // IDENTITY + 临时值机制
    e.HasAlternateKey(x => x.OrderNumber);             // → AK_Order_OrderNumber UNIQUE
});
b.Entity<OrderLine>(e =>
{
    e.HasKey(x => new { x.OrderId, x.LineNo });        // 复合主键，无 IDENTITY
});
b.Entity<ArchivedOrder>(e =>
{
    e.Property(x => x.Id).ValueGeneratedNever();       // 应用赋值，用于导入
});
// 计算列：应用永不赋值，由数据库算
b.Entity<OrderItem>(e =>
{
    e.Property(x => x.LineTotal)
     .HasComputedColumnSql("[UnitPrice] * [Quantity]", stored: true);
});
```

```sql
CREATE TABLE [Order] (
    [Id] int NOT NULL IDENTITY,
    [OrderNumber] nvarchar(32) NOT NULL,
    CONSTRAINT [PK_Order] PRIMARY KEY ([Id]),
    CONSTRAINT [AK_Order_OrderNumber] UNIQUE ([OrderNumber])
);
ALTER TABLE [OrderItem] ADD [LineTotal] AS ([UnitPrice] * [Quantity]) PERSISTED;
```

## 26. 属性配置全套：`IsRequired` / `HasMaxLength` / `HasPrecision` / `IsUnicode` / 可空性联动

`IsRequired()` 生成 `NOT NULL`，`IsRequired(false)` 生成 `NULL`；但启用 `Nullable=enable` 后，**CLR 可空性本身就参与约定**：`string`（非空引用）与值类型默认按必需处理，`string?` / `int?` / `DateTime?` 生成 `NULL`。所以 `IsRequired` 多数时候只是把约定结果写死、防止后来有人把属性改成 `string?` 而悄悄放开约束；真正必须显式写的是"覆盖约定"或"防止被可空性改动影响核心列"。`int?` 与 `string?` 在 CLR 里机制不同（`Nullable<T>` 结构体 vs 编译期可空引用标注），落到 SQL 都是 `NULL` 列，这一点直接决定关系的可选性（第 6 节）。

其余属性级配置：`HasMaxLength(n)` 改列类型（`nvarchar(n)`，不写是 `nvarchar(max)`，后者**不能作索引键**）、`IsUnicode(false)` 改 `varchar`、`HasPrecision(p,s)` 改 `decimal(p,s)`、`IsFixedLength()` 改 `nchar/char`、`HasColumnOrder(n)` 影响迁移里列的顺序、`HasComment` 加注释、`HasSentinel` 控制"CLR 默认值代表未提供"的哨兵值（与第 27 节的默认值陷阱相关）。这些都是**模型元数据而非运行时校验**：EF Core 不拿 `MaxLength` 去验证字符串，超长字符串会走到数据库报 8152/2628，业务层翻译 `DbUpdateException`。

```csharp
public class Product
{
    public string Name { get; set; } = string.Empty;   // → nvarchar(200) NOT NULL
    public string? Description { get; set; }           // → NULL
    public decimal? ListPrice { get; set; }            // decimal? → NULL
    public string Sku { get; set; } = string.Empty;
}
b.Entity<Product>(e =>
{
    e.Property(x => x.Name).IsRequired().HasMaxLength(200);
    e.Property(x => x.Description).HasMaxLength(2000);
    e.Property(x => x.ListPrice).HasPrecision(18, 2);
    e.Property(x => x.Sku).IsUnicode(false).IsFixedLength(false).HasMaxLength(32);
    e.Property(x => x.Name).HasComment("商品名称");
});
// 反例：不写 HasMaxLength 就建索引 → nvarchar(max) 不能作索引键，迁移执行失败
// b.Entity<Product>().HasIndex(x => x.Name);
```

```sql
CREATE TABLE [Product] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(200) NOT NULL,
    [Description] nvarchar(2000) NULL,
    [ListPrice] decimal(18,2) NULL,
    [Sku] varchar(32) NOT NULL,
    CONSTRAINT [PK_Product] PRIMARY KEY ([Id])
);
-- 超长的明确结果：Msg 8152 / 2628，语句被拒，SaveChanges 抛 DbUpdateException
```

## 27. 默认值、计算列与并发标记的配置分工

`DEFAULT` 只在**插入语句没有提供该列值时**由引擎填充，不是"值为 NULL 时填"。`HasDefaultValue(const)` 生成常量默认值（EF 把 CLR 常量写进迁移），`HasDefaultValueSql("GETUTCDATE()")` 生成 SQL 表达式（每次插入由数据库求值，适合时间、序列、函数）。**最大陷阱来自值类型**：EF 把 CLR 默认值（`0`、`false`、`DateTime.MinValue`）视为"未提供值"，于是省略该列的 `INSERT` 让数据库填 `DEFAULT`；`IsActive` 配了 `HasDefaultValue(true)` 时，`new Customer { IsActive = false }` 插进去仍是 `true`。修复办法是把属性改成可空值类型（`bool?`，`null` 表示交给默认值、`false` 表示明确值），或 `ValueGeneratedNever()` 后每次显式赋值；EF 7+ 的 `HasSentinel` 也可显式指定哨兵值。

`HasComputedColumnSql(sql, stored: true)` 生成持久化计算列（`AS (...) PERSISTED`），应用永不赋值；`IsRowVersion()` 把 `byte[]` 映射为 `rowversion`（每次行更新自动递增），`IsConcurrencyToken()` 把列标记为并发令牌——两者都参与乐观并发：`SaveChanges` 的 `UPDATE ... WHERE [Id]=@id AND [RowVer]=@原始值` 影响 0 行时抛 `DbUpdateConcurrencyException`，这是"失败给明确结果"的典型场景。默认值/计算列改配置会产生 `AlterColumn` 迁移，在 SQL Server 上可能重建表，属于"改模型比改代码贵"（第 37 节）。

```csharp
b.Entity<Customer>(e =>
{
    e.Property(x => x.IsActive).HasDefaultValue(true);            // → DEFAULT (1)
    e.Property(x => x.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
    e.Property(x => x.RowVer).IsRowVersion();                     // → rowversion，自动变化
});
b.Entity<OrderItem>(e =>
{
    e.Property(x => x.LineTotal)
     .HasComputedColumnSql("[UnitPrice] * [Quantity]", stored: true); // 计算列，应用不赋值
});
// 陷阱：false 被当作"未提供"，插入后仍是 true
// 显式要 false：改成 bool?，或 ValueGeneratedNever() 由应用每次赋值
```

```sql
CREATE TABLE [Customer] (
    [Id] int NOT NULL IDENTITY,
    [IsActive] bit NOT NULL DEFAULT (1),
    [CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE()),
    [RowVer] rowversion NOT NULL,
    CONSTRAINT [PK_Customer] PRIMARY KEY ([Id])
);
INSERT INTO [Customer] ([Name]) VALUES (N'张三');           -- 省略列 → DEFAULT 填
INSERT INTO [Customer] ([Name], [IsActive]) VALUES (N'李四', 0); -- 显式给值，DEFAULT 不生效
-- 并发令牌的 UPDATE：影响 0 行 → DbUpdateConcurrencyException
UPDATE [Customer] SET [Name] = @p WHERE [Id] = @id AND [RowVer] = @originalRowVer;
```

## 28. `HasCheckConstraint`：数据库层防线与应用层校验的分工

`CHECK` 是附着在表上的布尔表达式，引擎在 `INSERT`/`UPDATE` 时逐行求值，为 `FALSE` 就拒绝；`NULL` 求值为 `UNKNOWN` 时**视为通过**，所以可空列的表达式必须显式写 `IS NULL OR ...`。它是"业务规则在数据库层的最后一道防线"：应用有 bug、有人直接跑脚本、别的系统写同一个库都绕不过去。EF Core 侧 `ToTable(t => t.HasCheckConstraint(名, sql))` 以字符串给出 SQL 表达式（EF 不解析它，原样写进迁移），所以列名要写数据库实际列名、方括号与引号要正确，名字由你指定，改表达式会生成 `DropCheckConstraint` + `AddCheckConstraint` 迁移。

与值转换的关系（第 30 节）要说清：`HasConversion<int>()` 只负责 CLR 枚举 ↔ 整数的映射，**不校验范围**，EF 会愉快地把 `(OrderStatus)99` 写成 99；补上 `CHECK ([Status] IN (0,1,2,3))` 才真正挡住非法值。职责边界因此是三层：前端/DTO 校验负责用户体验与早失败，EF 模型负责生成正确 DDL，`CHECK`/`FK`/`UNIQUE` 负责最终兜底；EF Core 本身不做实体验证，把 `DbUpdateException` 翻译成明确结果才是业务层该做的事。跨行、跨表的规则（"总额等于明细之和"）单条 `CHECK` 表达不了，属于第 5 节的用户定义完整性，需触发器或事务内校验。

```csharp
b.Entity<Order>(e =>
{
    e.Property(x => x.Status).HasConversion<int>();      // 只映射，不校验范围
    e.ToTable("Order", t =>
    {
        t.HasCheckConstraint("CK_Order_Status", "[Status] IN (0,1,2,3)");
        t.HasCheckConstraint("CK_Order_TotalAmount", "[TotalAmount] >= 0");
        t.HasCheckConstraint("CK_Order_Email", "[Email] IS NULL OR [Email] LIKE '%@%'"); // 可空列放行
    });
});
// 反例：只转换不 CHECK，(OrderStatus)99 可写入，按状态分组统计出现幽灵分组
```

```sql
ALTER TABLE [Order] ADD CONSTRAINT [CK_Order_Status] CHECK ([Status] IN (0,1,2,3));
UPDATE [Order] SET [Status] = 99 WHERE [Id] = 1;
-- Msg 547: The UPDATE statement conflicted with the CHECK constraint ...
```

## 29. 索引配置全套：`HasIndex` / `IsUnique` / `HasFilter` / `IncludeProperties` / `HasDatabaseName`

`HasIndex` 声明的索引在迁移里变成 `CreateIndexOperation`，SQL Server 提供程序生成 `CREATE [UNIQUE] INDEX [IX_<表>_<列1>_<列2>] ON [表] ([列1], [列2]) [INCLUDE (...)] [WHERE ...]`；列名按 `HasIndex` 中属性顺序拼接，这是最左前缀的直接来源。`IsUnique()` 加 `UNIQUE`（可被 `HasPrincipalKey` 引用），`HasDatabaseName` 固定名字，`HasFilter` 生成筛选索引（SQL Server 特有），`IncludeProperties` 加包含列形成覆盖索引，`HasFillFactor` 设置填充因子，`IsDescending` 可指定降序键列（对复合索引的排序方向有意义）。EF Core 的约定**自动为外键列建非唯一索引**，显式写只为改名、加筛选/包含列或明确表达意图。

`IsUnique()` 生成唯一**索引**，`HasAlternateKey` 生成 `UNIQUE`**约束**——两者都能保证唯一性并可被外键引用，但迁移操作名与后续引用方式不同。SQL Server 唯一索引把 `NULL` 也当值，可空唯一列最多一行 NULL；要"多行 NULL 允许"用 `HasFilter("[Col] IS NOT NULL")`。索引不是越多越好（第 20 节写放大），配置时应把"业务查询模式"与"约定自动生成的外键索引"分开看：前者必须手写，后者通常只做增强。

```csharp
b.Entity<Order>(e =>
{
    e.HasIndex(x => new { x.CustomerId, x.OrderDate })
     .HasDatabaseName("IX_Order_CustomerId_OrderDate")
     .IncludeProperties(x => new { x.TotalAmount });     // → INCLUDE
    e.HasIndex(x => x.CustomerId).HasFilter("[Status] = 1"); // → 筛选索引
    e.HasIndex(x => x.OrderNumber).IsUnique();            // → CREATE UNIQUE INDEX
    e.HasIndex(x => x.OrderDate).HasFillFactor(90);       // → WITH (FILLFACTOR = 90)
});
b.Entity<OrderItem>(e => e.HasIndex(x => x.OrderId));    // 约定也会生成，显式写便于固定名
```

```sql
CREATE INDEX [IX_Order_CustomerId_OrderDate] ON [Order] ([CustomerId], [OrderDate])
    INCLUDE ([TotalAmount]);
CREATE INDEX [IX_Order_CustomerId] ON [Order] ([CustomerId]) WHERE [Status] = 1;
CREATE UNIQUE INDEX [IX_Order_OrderNumber] ON [Order] ([OrderNumber]);
CREATE INDEX [IX_Order_OrderDate] ON [Order] ([OrderDate]) WITH (FILLFACTOR = 90);
CREATE INDEX [IX_OrderItem_OrderId] ON [OrderItem] ([OrderId]);
-- 唯一索引违反的明确结果：Msg 2601 / 2627 Cannot insert duplicate key
```

## 30. 值转换与枚举：`HasConversion`、`ValueConverter`、`ValueComparer`

值转换器工作在**提供程序与 CLR 之间的边界**：写库时把 CLR 值转成 provider 值（参数化），读库时转回（物化）。`HasConversion<int>()` 把枚举存 `int`，`HasConversion<string>()` 存名字，自定义 `ValueConverter<TModel, TProvider>` 可做任意映射；`ValueComparer` 则告诉变更跟踪器"两个值何时算相等/如何取快照哈希"，对可变类型（数组、集合、JSON 对象）必须配，否则 `DetectChanges` 判不出改动。转换器不影响列名、可空性、索引，且只对**被映射的那一列**生效，与 `IsRequired` / `HasMaxLength` 正交。

关键收益是查询侧不变：`Where(x => x.Status == OrderStatus.Paid)` 仍用强类型枚举写，EF 在生成参数时套用转换器，SQL 是 `WHERE [Status] = @p`（参数值 2 或 `'Paid'`）。选型看长期成本：`int` 窄、索引小、比较快，但**枚举成员重排/插入会改变数值含义**（`Open=0, Paid=1` 中间插一个值就错位）、可读性差、必须配 `CHECK` 兜底；`string` 可读、重排安全，但列更宽、索引更大，且**改成员名会破坏已有数据**（除非同步写数据迁移）。用 `HasConversion<string>()` 时通常要配 `HasMaxLength` 固定列宽，否则生成 `nvarchar(max)` 无法建索引。

```csharp
public enum OrderStatus { Created, Paid, Shipped, Cancelled }

b.Entity<Order>(e =>
{
    e.Property(x => x.Status).HasConversion<int>();    // → [Status] int NOT NULL
    e.ToTable(t => t.HasCheckConstraint("CK_Order_Status", "[Status] IN (0,1,2,3)"));
    // 自定义转换器 + 比较器（可变类型必须给比较器）
    e.Property(x => x.Tags)
     .HasConversion(
        v => string.Join(',', v),
        v => v.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(),
        new ValueComparer<List<string>>(
            (a, b) => a!.SequenceEqual(b!),
            v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
            v => v.ToList()));
});
var paid = await db.Orders.AsNoTracking()
    .Where(x => x.Status == OrderStatus.Paid)         // → WHERE [Status] = @p (值 1)
    .CountAsync();
```

```sql
-- int 转换 + CHECK：窄、快，需要约束与集中定义兜底
[Status] int NOT NULL,
CONSTRAINT [CK_Order_Status] CHECK ([Status] IN (0,1,2,3))
-- string 转换的等价形状
-- [Status] nvarchar(20) NOT NULL,
-- CONSTRAINT [CK_Order_Status] CHECK ([Status] IN (N'Created',N'Paid',N'Shipped',N'Cancelled'))
```

## 31. 关系配置语法总纲：链式调用每个方法各管什么

这串最容易让人一头雾水的调用，当成一句结构化话读就清楚了。以 `b.Entity<OrderItem>().HasOne(x => x.Order).WithMany(x => x.Items).HasForeignKey(x => x.OrderId)` 为例：`b.Entity<OrderItem>()` 是**配置起点**（不一定是从表）；`HasOne(x => x.Order)` 声明该端有一个**引用导航**（单个对象），`HasOne<Customer>()` 不带 lambda 表示没有导航属性、只有关系；`WithMany(x => x.Comments)` 切到另一端声明**集合导航**，`WithMany()` 空参数表示另一端没有集合导航，`WithOne(...)` 表示一对一；`HasForeignKey(x => x.OrderId)` 指定**从表**上哪一列存主表键值，它同时确定主体/依赖——**调用它的这一端就是从表**；`HasPrincipalKey(...)` 可选，指定主表哪一列被引用（默认主键）；最后 `.IsRequired()` / `.OnDelete(...)` 补可选性与删除行为。

最容易错的是 **`HasForeignKey` 表达式形参的类型**：从 `b.Entity<Order>()` 起点写 `HasMany(x => x.Items).WithOne(x => x.Order).HasForeignKey(x => x.OrderId)` 时，`x` 又回到 `OrderItem`。所以**决定外键归属的是 `HasForeignKey` 表达式的类型，不是 `Entity<T>()` 的 T**。这解释了为什么 `HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId)` 能成立：`x` 属于 `Order`，外键在 `Order` 上，指向 `Customer` 主键。`HasPrincipalKey` 则把默认引用的主键换成替代键/唯一键，是"外键 = 从表列 + 主表被引用键"这一完整闭环的另一端。

```csharp
b.Entity<OrderItem>(e =>
{
    e.HasOne(x => x.Order)             // ① 起点端：引用导航（OrderItem.Order）
     .WithMany(x => x.Items)           // ② 另一端：集合导航（Order.Items）
     .HasForeignKey(x => x.OrderId)    // ③ 外键列在从表 OrderItem（x 是 OrderItem）
     .HasPrincipalKey(x => x.Id)       // ④ 可省略，默认引用主表主键
     .IsRequired()                     // ⑤ → [OrderId] int NOT NULL
     .OnDelete(DeleteBehavior.Cascade);// ⑥ → ON DELETE CASCADE
});
// 从主表起点写，等价；HasForeignKey 的 x 仍是 OrderItem
b.Entity<Order>(e => e.HasMany(x => x.Items).WithOne(x => x.Order)
    .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade));
// 无导航属性的关系：WithMany() 空参数
b.Entity<AuditLog>(e => e.HasOne<Order>().WithMany()
    .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict));
// 反例：.HasForeignKey(x => x.Id) 中 x 是 OrderItem，Id 是自己的主键，语义错
```

## 32. 关系配置矩阵：一对多、一对一、多对多、自引用、无导航与影子属性

同一条一对多关系，导航属性可配成四种形状，DDL **完全一样**（外键列与约束不变），差别只在 CLR 侧访问方式与 EF 能否自动"关系修复"：① 双向（从表引用导航 + 主表集合导航）；② 单向引用（只有从表导航，`WithMany()`）；③ 单向集合（只有主表导航，`WithOne()`）；④ 完全无导航（`HasOne<T>().WithMany()` + `HasForeignKey` 或字符串列名）。**影子外键**是第 ④ 种的自然延伸：从表类里连外键属性都没有，EF 在模型里创建只存在于元数据的属性，列名按第 23 节的命名规则生成，可用 `HasForeignKey("OrderId")` 字符串版显式指定；影子属性在 `Include`、变更跟踪里都能用，但代码里要 `EF.Property<int>(x, "OrderId")` 访问。

选型原则：业务代码需要按外键过滤/赋值（分页、批量更新、DTO 映射）就保留显式外键属性，公司项目基本都这么做；影子 FK 适合纯关联表或不想让持久化细节进领域模型。一对一必须写 `HasForeignKey<从表>` 泛型参数决定 FK 归属（第 7 节）；复合外键要 `HasForeignKey(x => new { ... })` 配 `HasPrincipalKey(x => new { ... })`，列数、顺序、类型必须完全一致；自引用语法与普通一对多同构，但要显式 `OnDelete(DeleteBehavior.Restrict)` 避开 1785。

```csharp
// ① 双向
b.Entity<OrderItem>().HasOne(x => x.Order).WithMany(x => x.Items)
 .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
// ② 单向引用
b.Entity<OrderItem>().HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId);
// ③ 单向集合
b.Entity<Order>().HasMany(x => x.Items).WithOne().HasForeignKey(x => x.OrderId);
// ④ 无导航 + 影子外键
b.Entity<AuditLog>().HasOne<Order>().WithMany()
 .HasForeignKey("OrderId").OnDelete(DeleteBehavior.Restrict);
var ids = await db.Set<AuditLog>().AsNoTracking()
    .Where(x => EF.Property<int>(x, "OrderId") == 42).Select(x => x.Id).ToListAsync();
// 一对一
b.Entity<OrderInvoice>().HasOne(x => x.Order).WithOne(x => x.Invoice)
 .HasForeignKey<OrderInvoice>(x => x.OrderId).HasIndex(x => x.OrderId).IsUnique();
// 复合外键（主表需先有对应替代键/唯一索引）
b.Entity<ShipmentLine>().HasOne<OrderLine>().WithMany()
 .HasForeignKey(x => new { x.OrderId, x.LineNo })
 .HasPrincipalKey(x => new { x.OrderId, x.LineNo });
// 自引用
b.Entity<Category>().HasOne(x => x.Parent).WithMany(x => x.Children)
 .HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
```

## 33. `UsingEntity` 与显式关联实体：skip navigation 原理

EF Core 的**跳过导航（skip navigation）**让 `HasMany(...).WithMany(...)` 直接表达多对多：EF 在模型里**自动生成一个关联实体类型**（CLR 里没有对应类，属共享类型实体/影子实体），表名按两端类型名拼接，两个外键列按 `<导航属性名><主键名>` 命名，复合主键由两列组成，两个外键默认 `ON DELETE CASCADE`。`UsingEntity` 定制这个隐式关联实体，常见的三个 lambda 分别配：中间实体本身（表名、列名、额外列、索引与键）、它到左端的关系、它到右端的关系——理解成"先造出中间那张表，再补两条一对多"就不难。

带载荷时不要用简写：显式定义关联实体类（如 `OrderItem`），配两条 `HasOne.WithMany`，这样 `Quantity`、`UnitPrice` 才能在代码里赋值、被 `Include` 和查询；三元联系同理必须显式建表并给三外键组合加唯一约束。关联表防重复靠 `(左键, 右键)` 复合主键，或代理主键 + `HasIndex(...).IsUnique()`；用代理主键时**必须**补唯一约束，否则业务上能插入两条相同关联。模型演进成本很高：从跳过导航升级成关联实体会产生改主键/重建表的迁移，建模时应先问"这个关联有没有属性"。

```csharp
b.Entity<Order>(e =>
{
    e.HasMany(x => x.Tags).WithMany(x => x.Orders)
     .UsingEntity(j =>
     {
         j.ToTable("OrderTag");                       // 中间表名
         j.Property<int>("OrderId").HasColumnName("OrderId");
         j.Property<int>("TagId").HasColumnName("TagId");
         j.HasKey("OrderId", "TagId");                // 复合主键防重复
         j.HasIndex("TagId");                         // 另一端外键索引
         j.Property<DateTime>("CreatedAt").HasDefaultValueSql("GETUTCDATE()");
     });
});
// 带载荷：显式关联实体（公司业务推荐）
b.Entity<OrderItem>(e =>
{
    e.HasKey(x => x.Id);
    e.HasIndex(x => new { x.OrderId, x.ProductId }).IsUnique();
    e.HasOne(x => x.Order).WithMany(x => x.Items).HasForeignKey(x => x.OrderId)
     .OnDelete(DeleteBehavior.Cascade);
    e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId)
     .OnDelete(DeleteBehavior.Restrict);
});
```

```sql
CREATE TABLE [OrderTag] (
    [OrderId] int NOT NULL,
    [TagId] int NOT NULL,
    [CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE()),
    CONSTRAINT [PK_OrderTag] PRIMARY KEY ([OrderId], [TagId]),
    CONSTRAINT [FK_OrderTag_Order_OrderId] FOREIGN KEY ([OrderId])
        REFERENCES [Order]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_OrderTag_Tag_TagId] FOREIGN KEY ([TagId])
        REFERENCES [Tag]([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_OrderTag_TagId] ON [OrderTag] ([TagId]);
```

## 34. `DeleteBehavior` 全表：数据库端与内存端的两套语义

`DeleteBehavior` 之所以让人晕，是因为它同时描述**两件事**：生成什么样的 `ON DELETE` 子句，以及 `SaveChanges` 时对**已被 ChangeTracker 跟踪**的从表实体做什么。带 `Client` 前缀的只在内存端生效，数据库端生成 `ON DELETE NO ACTION`；不带前缀的翻译成对应 DDL。SQL Server 没有 `RESTRICT` 关键字，所以 `DeleteBehavior.Restrict` 生成 `ON DELETE NO ACTION`，差异在内存端：`Restrict` 检测到被跟踪的从表实体时提前抛 `InvalidOperationException`，`NoAction` 把判断完全交给数据库（得到 `DbUpdateException`）。

必需关系（`IsRequired()` 且 FK 不可空）默认 `Cascade`；可选关系（可空 FK）默认 `ClientSetNull`——"加载过的从表实体 FK 置 null，没加载的由数据库 `NO ACTION` 决定"，于是**同一操作在不同加载状态下结果不同**，这是最经典的坑，公司里几乎总是显式写 `.OnDelete(...)`。还要注意 `Cascade` 在数据库端执行：未加载的从表行照样被删，但 EF 侧已跟踪的实体状态不会因此改变，之后代码若还拿着被删实体引用，它仍是 `Unchanged`——内存与数据库不同步的常见来源。必需 FK 配 `SetNull` 会在 `NOT NULL` 列上生成无意义的 DDL，删除时要么数据库报错要么 EF 提前抛异常。

| `DeleteBehavior` | 生成的 SQL | 内存端（已跟踪从表） |
|---|---|---|
| `Cascade` | `ON DELETE CASCADE` | 标记删除 |
| `ClientCascade` | `ON DELETE NO ACTION` | 标记删除（要求已加载） |
| `SetNull` | `ON DELETE SET NULL` | FK 置 null |
| `ClientSetNull`（可选关系默认） | `ON DELETE NO ACTION` | FK 置 null |
| `Restrict` | `ON DELETE NO ACTION` | 提前抛 `InvalidOperationException` |
| `NoAction` | `ON DELETE NO ACTION` | 不处理，交给数据库 |

```csharp
b.Entity<OrderItem>(e =>
{
    e.HasOne(x => x.Order).WithMany(x => x.Items).HasForeignKey(x => x.OrderId)
     .IsRequired().OnDelete(DeleteBehavior.Cascade);   // 显式覆盖默认
    e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId)
     .OnDelete(DeleteBehavior.SetNull);                 // 覆盖 ClientSetNull 默认
});
b.Entity<AuditLog>(e => e.HasOne<Order>().WithMany()
    .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict));
```

```sql
CONSTRAINT [FK_OrderItem_Order_OrderId] FOREIGN KEY ([OrderId])
    REFERENCES [Order]([Id]) ON DELETE CASCADE
CONSTRAINT [FK_OrderItem_Product_ProductId] FOREIGN KEY ([ProductId])
    REFERENCES [Product]([Id]) ON DELETE SET NULL
-- Restrict / NoAction / ClientSetNull 都翻译成 ON DELETE NO ACTION
```

## 35. 继承映射、Owned Types、ComplexType 与表拆分

有些表结构看起来像关系，其实不是外键。**继承映射**有三种策略：TPH（Table Per Hierarchy，默认）整个继承层次共用一张表，加鉴别器列 `Discriminator`，子类特有列必须可空（其他子类的行没有这些值），读快无 JOIN、写浪费；TPT（Table Per Type）每个类型一张表、子类表主键即父类表外键，规范化但查询要 JOIN 多张表；TPC（Table Per Concrete type）每个具体类型一张完整表、无鉴别器、无 JOIN，但公共列重复且跨类型查询要 `UNION`。EF Core 用 `HasDiscriminator<string>("Kind").HasValue<X>("X")` / `UseTptMappingStrategy()` / `UseTpcMappingStrategy()` 选择。

**Owned type（值对象）**：被拥有的类型没有独立主键、不能有 `DbSet`、不能被别处引用，列默认**平铺到主表**（`Address_City`），或 `OwnsOne(...).ToTable(...)` 拆表共享主键并由 EF 自动管理级联；它表达"离开所有者就没有意义"。**ComplexType**（EF 8+）更轻：无键、无身份、不作为实体跟踪，适合纯值组合。**表拆分**（两个实体 `ToTable("同一张表")` + 共享主键 + `HasOne.WithOne`）让多个实体映射到同一行，用于把大表拆成多个逻辑对象；**实体拆分**则把一个实体的属性分到多张表。区分要点：关系靠外键连接可独立查询的表，owned/拆分靠列或共享键从属于同一身份。

```csharp
// TPH：一张表 + 鉴别器
b.Entity<Payment>().HasDiscriminator<string>("Kind")
 .HasValue<CardPayment>("CARD").HasValue<CashPayment>("CASH");
// TPT / TPC 切换
// b.Entity<Payment>().UseTptMappingStrategy();
// Owned type：平铺到主表
b.Entity<Customer>().OwnsOne(x => x.Address, a =>
{
    a.Property(p => p.City).HasMaxLength(50).HasColumnName("City");
    a.Property(p => p.Street).HasMaxLength(200).HasColumnName("Street");
});
// 表拆分：两个实体共享同一张表与主键
b.Entity<Order>().ToTable("Order");
b.Entity<OrderDetail>().ToTable("Order");
b.Entity<Order>().HasOne(x => x.Detail).WithOne().HasForeignKey<OrderDetail>(x => x.Id);
```

```sql
-- TPH
CREATE TABLE [Payment] (
    [Id] int NOT NULL IDENTITY,
    [Kind] nvarchar(max) NOT NULL,          -- 鉴别器
    [CardLast4] nvarchar(4) NULL,           -- 子类特有列必须可空
    CONSTRAINT [PK_Payment] PRIMARY KEY ([Id])
);
-- OwnsOne 平铺：没有 [Address] 表、没有 FK
CREATE TABLE [Customer] (
    [Id] int NOT NULL IDENTITY,
    [City] nvarchar(50) NULL,
    [Street] nvarchar(200) NULL,
    CONSTRAINT [PK_Customer] PRIMARY KEY ([Id])
);
```

## 36. 全局查询过滤器、软删除与种子数据

`HasQueryFilter` 给实体加一条**始终附加到查询**的 `WHERE` 条件，是软删除、多租户隔离的标准实现。原理上它属于 `IModel` 元数据，编译查询时由查询翻译管线把过滤器表达式与用户的 `Where` 合并；`Include` 生成的导航查询也会带上被加载端的过滤器（除非用 `IgnoreQueryFilters()` 显式绕过）。关键陷阱：**过滤器不改变数据库约束**——软删除时主表行还在，所以外键 `ON DELETE CASCADE` 永远不触发，从表行的可见性要靠**每个相关实体各自配过滤器**；只给主表配过滤器会出现"主表查不到、从表还能查到"的孤儿可见数据。过滤器还影响 `DeleteBehavior` 的选择（软删除通常用 `Restrict`）。

过滤器要静态（第 22 节 `IModel` 缓存），多租户这类动态值要用上下文里的字段参与表达式，并让 `IModelCacheKeyFactory` 把该值纳入缓存键，否则不同租户会共用同一份模型。`HasData` 是**种子数据**：写进迁移的 `InsertDataOperation`，主键必须显式给（不能用自动生成值），且要与迁移一起版本化；改种子数据会生成新的 `UpdateData` / `DeleteData`，适合字典表、初始配置，不适合业务数据。

```csharp
public class ShopDbContext : DbContext
{
    public int TenantId { get; set; }                // 参与过滤器，需纳入模型缓存键
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Order>().HasQueryFilter(x => !x.IsDeleted && x.TenantId == TenantId);
        b.Entity<OrderItem>().HasQueryFilter(x => !x.IsDeleted); // 从表也要配，避免孤儿可见
        b.Entity<OrderStatus>(e =>
        {
            e.HasData(new OrderStatus { Id = 1, Name = "Created" },   // 主键必须显式给
                      new OrderStatus { Id = 2, Name = "Paid" });
        });
    }
}
// 绕过过滤器（管理端、数据修复）
var all = await db.Orders.IgnoreQueryFilters().AsNoTracking().ToListAsync();
```

```sql
-- 迁移里种子数据生成的语句
INSERT INTO [OrderStatus] ([Id], [Name]) VALUES (1, N'Created'), (2, N'Paid');
-- 过滤器对应的 SQL 形状（参数化）
SELECT * FROM [Order] WHERE [IsDeleted] = 0 AND [TenantId] = @tenantId;
```

## 37. 原理：模型快照 → ModelDiffer → MigrationOperation → SQL 生成器

`OnModelCreating` 产出的是内存里的 `IModel`，数据库"上次是什么样"由 `AppDbContextModelSnapshot.cs` 记录（上一次迁移结束时模型的 C# 序列化表示）。`migrations add` 做的事是：**用 `ModelDiffer` 比较"当前 IModel"与"快照 IModel"，产出一组 `MigrationOperation`**（`CreateTableOperation`、`AddColumnOperation`、`CreateIndexOperation`、`AddForeignKeyOperation`、`AlterColumnOperation`、`DropTableOperation`、`InsertDataOperation`…），写进 `<时间戳>_名称.cs` 的 `Up`（正向）与 `Down`（逆向），同时更新快照。`migrations script` 再把操作列表交给 `SqlServerMigrationsSqlGenerator` 翻译成 `CREATE TABLE` / `CREATE INDEX` / `ALTER TABLE` 等 SQL 文本——**只生成脚本不执行**，`database update` 才执行。

这解释四个现象：① 改一个 `HasMaxLength(200)` 会产生 `AlterColumn`，在 SQL Server 上可能重建表并丢数据，所以"改模型比改代码贵"；② 快照是**累积的**，来回改模型会留下一串翻转迁移，只有 `(Pending)` 的迁移能 `migrations remove`；③ `Down` 里 `DROP TABLE` 必须**先删从表再删主表**，否则违反外键；④ 提供程序可插拔，同一组 `MigrationOperation` 交给不同生成器会产出不同方言。自定义操作（如 `m.Sql("CREATE ...")` 建索引视图、分区函数、触发器）在 `Up` 里手写原始 SQL，`Down` 里必须给对应逆操作，否则回滚不干净。

```csharp
// <时间戳>_InitialCreate.cs（生成物，节选）
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder m)
    {
        m.CreateTable(
            name: "Order",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                          .Annotation("SqlServer:Identity", "1, 1"),
                CustomerId = table.Column<int>(type: "int", nullable: false),
                TotalAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Order", x => x.Id);
                table.ForeignKey("FK_Order_Customer_CustomerId", x => x.CustomerId,
                    principalTable: "Customer", principalColumn: "Id",
                    onDelete: ReferentialAction.NoAction);
                table.CheckConstraint("CK_Order_Status", "[Status] IN (0,1,2,3)");
            });
        m.CreateIndex("IX_Order_CustomerId", "Order", "CustomerId");
        m.Sql("CREATE TRIGGER ...");                // 自定义物理层对象，Down 里要有 DROP TRIGGER
    }
    protected override void Down(MigrationBuilder m)
    {
        m.DropTable("OrderItem");                   // 先删从表
        m.DropTable("Order");
        m.DropTable("Customer");
    }
}
```

```text
dotnet ef migrations add InitialCreate --output-dir Data/Migrations
dotnet ef migrations list --no-build                      # InitialCreate (Pending)
dotnet ef migrations script --no-build -o InitialCreate.sql  # 只出脚本，数据库不变
dotnet ef migrations remove                              # 仅 Pending 可撤
dotnet ef database update                                # 执行并记录迁移 Id
```

## 38. 原理：`__EFMigrationsHistory`、幂等脚本与 `EnsureCreated` 的边界

执行 `database update` 时，EF 先确保 `__EFMigrationsHistory` 表存在（列 `MigrationId`、`ProductVersion`），再按迁移文件的时间戳顺序逐个执行 `Up`，每成功一个就插入一行 MigrationId；已存在 Id 的迁移直接跳过。`migrations script -i` 生成**幂等脚本**：每个迁移块外面包 `IF NOT EXISTS (SELECT * FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'...')`，于是同一脚本可重复执行、可跨环境补齐缺失的迁移，是生产发布的常用形态。多提供程序/多上下文场景要用 `MigrationsHistoryTable`、`MigrationsAssembly`、`--context` 区分历史表与程序集，避免互相覆盖。

`EnsureCreated()` 与 `Migrate()` 是两条不同的路：前者按当前 `IModel` 直接建库建表、**不创建迁移历史表、不执行迁移**，之后模型一改就无法增量演进（只能删库重建或用 `EnsureDeleted`），只适合一次性测试库；后者走完整迁移链。`IMigrationsSqlGenerator` 与 `IModelDiffer` 都可自定义，但训练/常规项目里几乎不需要。`Design` 包与 `dotnet-ef` 工具是两件事：设计时 EF 要能构造 `DbContext`（连接串缺失会报「No database provider has been configured for this DbContext」），而运行时错误才看 SQL 与数据——这条区分能快速定位"设计时报错"还是"运行时报错"。

```sql
-- 幂等脚本的形状
IF NOT EXISTS (SELECT * FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261221000000_InitialCreate')
BEGIN
    CREATE TABLE [Customer] (...);
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261221000000_InitialCreate', N'10.0.15');
END;
-- 只读查看已应用迁移
SELECT [MigrationId], [ProductVersion] FROM [__EFMigrationsHistory] ORDER BY [MigrationId];
```

```csharp
// 两条路的边界：EnsureCreated 不走迁移历史
// await db.Database.EnsureCreatedAsync();   // 仅测试库，之后无法增量演进
await db.Database.MigrateAsync();            // 生产/训练库：执行 Pending 迁移并记录历史
var pending = await db.Database.GetPendingMigrationsAsync();   // 只读查看
var applied = await db.Database.GetAppliedMigrationsAsync();
```

## 39. 原理：变更跟踪、DetectChanges、关系修复与 `SaveChanges` 拓扑排序

`DbContext` 的 `ChangeTracker` 给每个被跟踪实体保存状态（`Added` / `Modified` / `Deleted` / `Unchanged`）与**原始值快照**；`DetectChanges` 在 `Add`、`Attach`、`SaveChanges`、多数查询入口被调用，比对当前值与快照决定哪些属性进入 `UPDATE`。**关系修复（fixup）** 是它的自动行为：设置某实体的导航属性时，EF 同步反向导航并把主表主键值写进从表外键属性；反之只设外键时，若对应主实体已被跟踪，也会把它挂到集合导航里。触发前提是**对象已进入跟踪器**：只 `new` 不 `Add` 不会产生 fixup。`ValueGeneratedOnAdd` 的实体在 `Added` 状态下主键是临时负值，正是为了让 fixup 能在真值产生前建立关系（第 25 节）。

`SaveChanges` 插入时按**外键拓扑排序**：先插主表行拿自增 Id，再插从表行，保证从表写 FK 时主表行已存在；删除则按反向拓扑，避免违反外键。`SaveChanges` 内部包一个事务，失败整批回滚，但 ChangeTracker 中实体状态**不复位**，重试前可用 `ChangeTracker.Clear()`。由此推出两个常见现象：① 只设导航不设 FK，已跟踪时 `SaveChanges` 也能生成正确 `INSERT`；② 从 `AsNoTracking` 查询或反序列化 DTO 得到的实体**未被跟踪**，fixup 不发生，只设导航不设 FK 会让外键列为 NULL/0 并触发 547/515——公司里 Service 层因此偏好显式赋外键值，它不依赖跟踪状态、便于批量更新与 DTO 映射。

```csharp
// ① 已跟踪：只设导航，fixup 填 FK，SaveChanges 按拓扑顺序插入
var customer = new Customer { Name = "张三" };
var order = new Order { Customer = customer, TotalAmount = 59.80m,
                        Status = OrderStatus.Created, CreatedAt = DateTime.UtcNow };
db.Orders.Add(order);                    // Add 触发 DetectChanges → fixup
await db.SaveChangesAsync();
// INSERT [Customer] ... OUTPUT INSERTED.[Id];
// INSERT [Order] ([CustomerId], ...) VALUES (@id, ...);  ← Id 来自上一句

// ② 显式 FK：不依赖跟踪，适合 DTO → 实体
db.OrderItems.Add(new OrderItem { OrderId = order.Id, ProductId = 3,
                                  UnitPrice = 29.90m, Quantity = 2 });
await db.SaveChangesAsync();

// ③ 反例：AsNoTracking 对象未被跟踪，fixup 不生效
var detached = await db.Orders.AsNoTracking().FirstAsync(x => x.Id == 1);
detached.Customer = customer;            // 无人跟踪，CustomerId 不会变
// 正确：detached.CustomerId = customer.Id; db.Update(detached);
```

## 40. 原理：查询翻译、`Include`、N+1、`AsNoTracking` 与批量操作

LINQ 查询不是"取回数据再过滤"：EF 把表达式树交给查询翻译管线，经预处理、`SqlExpression` 优化、参数化，最后由提供程序生成 SQL（第 30 节的值转换器在参数化/物化处生效）。所以 `Where` 在 SQL 里是 `WHERE`、`Select` 是 `SELECT` 列裁剪、`Skip/Take` 是 `OFFSET/FETCH`，投影到匿名类型能避免 `SELECT *` 与不必要的键查找。`Include` 展开导航时生成 `JOIN`（单查询）或按 `AsSplitQuery()` 拆成多条查询——集合导航的 `JOIN` 会让主表行因从表行重复而**行数膨胀**，拆分查询用多次往返换取不重复传输，是大集合导航的常用选择。

**N+1 问题**来自"先查列表、再对每行访问导航属性"：未配置延迟加载时导航为空，配了延迟加载代理则每行触发一次额外查询（N 次），应改用 `Include` 或一次性投影。**`AsNoTracking`** 关闭变更跟踪与原始值快照，只读列表查询更省内存、更快，代价是不做 fixup、不能靠 `SaveChanges` 直接更新，且同一实体在结果中可能出现重复实例。**`ExecuteUpdate` / `ExecuteDelete`**（EF 7+）直接翻译成 `UPDATE`/`DELETE` 而不加载实体，性能好但**绕过 ChangeTracker 与内存端级联**，数据库端 `ON DELETE CASCADE` 仍生效、客户端级联不生效，且不会自动维护派生列与审计字段——这是"性能与副作用"必须一起权衡的地方。

```csharp
// 投影 + 分页 + 只读：一次 SQL，列裁剪、无跟踪
var page = await db.Orders.AsNoTracking()
    .Where(x => x.Status == OrderStatus.Paid)
    .OrderByDescending(x => x.CreatedAt).Skip(0).Take(20)
    .Select(x => new { x.Id, x.TotalAmount, CustomerName = x.Customer.Name })
    .ToListAsync();
// 集合导航：拆分查询避免 JOIN 行数膨胀
var withItems = await db.Orders.AsNoTracking().Include(x => x.Items)
    .AsSplitQuery().Where(x => x.Id == 1).ToListAsync();
// 批量操作：绕过 ChangeTracker，不触发客户端级联
int affected = await db.Orders
    .Where(x => x.Status == OrderStatus.Cancelled && x.CreatedAt < DateTime.UtcNow.AddYears(-1))
    .ExecuteDeleteAsync();        // → DELETE ... WHERE ...；数据库端 CASCADE 仍生效
await db.Products.Where(x => x.ListPrice == null)
    .ExecuteUpdateAsync(s => s.SetProperty(p => p.ListPrice, 0m)); // 字面量带 m
```

```sql
-- Include 单查询：主表行随明细重复，列数多、行数膨胀
SELECT o.*, i.* FROM [Order] o LEFT JOIN [OrderItem] i ON i.[OrderId] = o.[Id] WHERE o.[Id] = 1;
-- AsSplitQuery：两条，各自不膨胀
SELECT * FROM [Order] WHERE [Id] = 1;
SELECT * FROM [OrderItem] WHERE [OrderId] = 1;
-- ExecuteDelete 生成的形状
DELETE FROM [Order] WHERE [Status] = 3 AND [CreatedAt] < @p;
```

## 41. 综合：从零设计一套完整模型 —— ER → DDL → Fluent API 逐行对照

把全篇收成一次完整推导。需求：客户可有多个收货地址和多个订单；订单有多个明细、多个标签；明细引用商品并保留价格快照；订单有可选的一对一发票；分类是自引用树；操作日志引用订单。按第 2 节识别实体，按第 6–11 节定关系，按第 12–13 节定范式与快照，按第 17–20 节定约束与索引，得到 **8 张表、8 条关系**。

关系清单：`Customer 1—* Address`（CASCADE）、`Customer 1—* Order`（NO ACTION）、`Order 1—* OrderItem`（CASCADE）、`Product 1—* OrderItem`（SET NULL 或 NO ACTION）、`Order 1—1 OrderInvoice`（CASCADE + UNIQUE）、`Order *—* Tag`（关联表 `OrderTag`）、`Category 自引用`（NO ACTION）、`Order 1—* AuditLog`（NO ACTION，切断第二级联路径）。约束清单：8 个 `IDENTITY` 主键、`OrderNumber` 唯一、`Status` 与金额的 `CHECK`、各字符串列长度与 `NOT NULL`、关联表唯一组合；索引按"按客户查订单并按时间排序""按状态筛选""按订单查明细"与所有外键列来建。

```sql
CREATE TABLE [Customer] (
    [Id] int NOT NULL IDENTITY, [Name] nvarchar(200) NOT NULL, [Email] nvarchar(256) NULL,
    CONSTRAINT [PK_Customer] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Customer_Email] CHECK ([Email] IS NULL OR [Email] LIKE '%@%')
);
CREATE TABLE [Address] (
    [Id] int NOT NULL IDENTITY, [CustomerId] int NOT NULL,
    [City] nvarchar(50) NOT NULL, [Street] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_Address] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Address_Customer] FOREIGN KEY ([CustomerId]) REFERENCES [Customer]([Id]) ON DELETE CASCADE
);
CREATE TABLE [Product] (
    [Id] int NOT NULL IDENTITY, [Sku] varchar(32) NOT NULL,
    [Name] nvarchar(200) NOT NULL, [Price] decimal(18,2) NOT NULL,
    CONSTRAINT [PK_Product] PRIMARY KEY ([Id]),
    CONSTRAINT [AK_Product_Sku] UNIQUE ([Sku]),
    CONSTRAINT [CK_Product_Price] CHECK ([Price] >= 0)
);
CREATE TABLE [Order] (
    [Id] int NOT NULL IDENTITY, [OrderNumber] nvarchar(32) NOT NULL,
    [CustomerId] int NOT NULL, [Status] tinyint NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL, [CreatedAt] datetime2 NOT NULL DEFAULT (GETUTCDATE()),
    CONSTRAINT [PK_Order] PRIMARY KEY ([Id]),
    CONSTRAINT [UQ_Order_OrderNumber] UNIQUE ([OrderNumber]),
    CONSTRAINT [CK_Order_Status] CHECK ([Status] IN (0,1,2,3)),
    CONSTRAINT [CK_Order_TotalAmount] CHECK ([TotalAmount] >= 0),
    CONSTRAINT [FK_Order_Customer] FOREIGN KEY ([CustomerId]) REFERENCES [Customer]([Id]) ON DELETE NO ACTION
);
CREATE TABLE [OrderItem] (
    [Id] int NOT NULL IDENTITY, [OrderId] int NOT NULL, [ProductId] int NULL,
    [UnitPrice] decimal(18,2) NOT NULL, [ProductName] nvarchar(200) NOT NULL, [Quantity] int NOT NULL,
    CONSTRAINT [PK_OrderItem] PRIMARY KEY ([Id]),
    CONSTRAINT [UQ_OrderItem_Order_Product] UNIQUE ([OrderId], [ProductId]),
    CONSTRAINT [CK_OrderItem_Quantity] CHECK ([Quantity] > 0),
    CONSTRAINT [FK_OrderItem_Order] FOREIGN KEY ([OrderId]) REFERENCES [Order]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_OrderItem_Product] FOREIGN KEY ([ProductId]) REFERENCES [Product]([Id]) ON DELETE SET NULL
);
CREATE TABLE [OrderInvoice] (
    [Id] int NOT NULL IDENTITY, [OrderId] int NOT NULL, [InvoiceNo] nvarchar(50) NOT NULL,
    CONSTRAINT [PK_OrderInvoice] PRIMARY KEY ([Id]),
    CONSTRAINT [UQ_OrderInvoice_OrderId] UNIQUE ([OrderId]),
    CONSTRAINT [FK_OrderInvoice_Order] FOREIGN KEY ([OrderId]) REFERENCES [Order]([Id]) ON DELETE CASCADE
);
CREATE TABLE [Tag] ( [Id] int NOT NULL IDENTITY PRIMARY KEY, [Name] nvarchar(50) NOT NULL );
CREATE TABLE [OrderTag] (
    [OrderId] int NOT NULL, [TagId] int NOT NULL,
    CONSTRAINT [PK_OrderTag] PRIMARY KEY ([OrderId], [TagId]),
    CONSTRAINT [FK_OrderTag_Order] FOREIGN KEY ([OrderId]) REFERENCES [Order]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_OrderTag_Tag] FOREIGN KEY ([TagId]) REFERENCES [Tag]([Id]) ON DELETE CASCADE
);
CREATE TABLE [Category] (
    [Id] int NOT NULL IDENTITY, [ParentId] int NULL, [Name] nvarchar(100) NOT NULL,
    CONSTRAINT [PK_Category] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Category_Category] FOREIGN KEY ([ParentId]) REFERENCES [Category]([Id])
);
CREATE TABLE [AuditLog] (
    [Id] int NOT NULL IDENTITY, [OrderId] int NOT NULL,
    [Action] nvarchar(50) NOT NULL, [OldValue] nvarchar(500) NULL, [NewValue] nvarchar(500) NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_AuditLog] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_AuditLog_Order] FOREIGN KEY ([OrderId]) REFERENCES [Order]([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_Order_CustomerId_CreatedAt] ON [Order] ([CustomerId], [CreatedAt]);
CREATE INDEX [IX_Order_Status] ON [Order] ([Status]);
CREATE INDEX [IX_OrderItem_OrderId] ON [OrderItem] ([OrderId]);
CREATE INDEX [IX_OrderTag_TagId] ON [OrderTag] ([TagId]);
CREATE INDEX [IX_AuditLog_OrderId] ON [AuditLog] ([OrderId]);
CREATE INDEX [IX_Category_ParentId] ON [Category] ([ParentId]);
CREATE INDEX [IX_Address_CustomerId] ON [Address] ([CustomerId]);
```

## 42. 综合：一份完整 `OnModelCreating` 与它生成的 DDL 逐行对照

下面把第 41 节的表结构完整翻成 Fluent API，并在注释里标出每一行生成的 DDL 对象。**每行 C# 都能指到一行 SQL**，这就是"代码建表"的全部秘密；反过来，看到 DDL 里的 `ON DELETE SET NULL`、`UNIQUE`、`CHECK`，也应能立刻说出对应哪个 API。注意 `ToTable(名, t => t.HasCheckConstraint(...))` 把表名与表级约束写在一次调用里，避免 `ToTable` 重复调用导致表名回退；所有一对多都显式写 `HasForeignKey` 与 `OnDelete`，不依赖约定默认值——这是公司里评审能过、加载状态不影响结果的配置形状。

```csharp
public class ShopDbContext : DbContext
{
    public ShopDbContext(DbContextOptions<ShopDbContext> options) : base(options) { }
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<OrderInvoice> Invoices => Set<OrderInvoice>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Customer>(e =>
        {
            e.ToTable("Customer", t => t.HasCheckConstraint(
                "CK_Customer_Email", "[Email] IS NULL OR [Email] LIKE '%@%'")); // → CHECK
            e.HasKey(x => x.Id);                                   // → PK_Customer / IDENTITY
            e.Property(x => x.Name).IsRequired().HasMaxLength(200); // → nvarchar(200) NOT NULL
            e.Property(x => x.Email).HasMaxLength(256);            // → nvarchar(256) NULL
            e.OwnsOne(x => x.DefaultAddress, a =>                  // → 平铺列，不是表也不是 FK
                a.Property(p => p.City).HasMaxLength(50).HasColumnName("DefaultCity"));
        });
        b.Entity<Address>(e =>
        {
            e.HasOne(x => x.Customer).WithMany(x => x.Addresses)
             .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade); // → FK + CASCADE
            e.HasIndex(x => x.CustomerId);                        // → IX_Address_CustomerId
        });
        b.Entity<Product>(e =>
        {
            e.HasAlternateKey(x => x.Sku);                        // → AK_Product_Sku UNIQUE
            e.Property(x => x.Sku).IsUnicode(false).HasMaxLength(32); // → varchar(32)
            e.Property(x => x.Price).HasPrecision(18, 2);         // → decimal(18,2)
            e.ToTable("Product", t => t.HasCheckConstraint("CK_Product_Price", "[Price] >= 0"));
        });
        b.Entity<Order>(e =>
        {
            e.ToTable("Order", t => t.HasCheckConstraint("CK_Order_Status", "[Status] IN (0,1,2,3)"));
            e.Property(x => x.Status).HasConversion<int>();       // → tinyint/int，不校验范围
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("GETUTCDATE()"); // → DEFAULT
            e.HasIndex(x => x.OrderNumber).IsUnique();            // → UQ_Order_OrderNumber
            e.HasIndex(x => new { x.CustomerId, x.CreatedAt });   // → 复合索引，最左前缀
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Customer).WithMany(x => x.Orders)
             .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict); // → NO ACTION
        });
        b.Entity<OrderItem>(e =>
        {
            e.HasIndex(x => new { x.OrderId, x.ProductId }).IsUnique(); // → UQ_...
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.ToTable("OrderItem", t => t.HasCheckConstraint("CK_OrderItem_Quantity", "[Quantity] > 0"));
            e.HasOne(x => x.Order).WithMany(x => x.Items)
             .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId)
             .OnDelete(DeleteBehavior.SetNull);                   // → ON DELETE SET NULL
        });
        b.Entity<OrderInvoice>(e =>
        {
            e.HasOne(x => x.Order).WithOne(x => x.Invoice)
             .HasForeignKey<OrderInvoice>(x => x.OrderId)         // 泛型参数 = 从表
             .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.OrderId).IsUnique();                // 一对一唯一性来源
        });
        b.Entity<Order>(e => e.HasMany(x => x.Tags).WithMany(x => x.Orders)
            .UsingEntity(j => { j.ToTable("OrderTag"); j.HasKey("OrderId", "TagId"); j.HasIndex("TagId"); }));
        b.Entity<Category>(e =>
        {
            e.HasOne(x => x.Parent).WithMany(x => x.Children)
             .HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict); // 自引用禁 Cascade
            e.HasIndex(x => x.ParentId);
        });
        b.Entity<AuditLog>(e =>
        {
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId)
             .OnDelete(DeleteBehavior.Restrict);                  // 切断第二级联路径，避开 1785
            e.HasIndex(x => x.OrderId);
        });
    }
}
```

## 43. 综合：从原理反推写法 —— 错误配置会生成什么

把原理反过来用：看到一段配置，先推它会生成什么 DDL、运行时会出什么结果，就能在跑迁移之前发现大部分问题。推理依据永远三层：约定引擎怎么补默认（第 23 节）、`ModelDiffer` 会算出什么操作（第 37 节）、数据库约束在语句执行时怎么拦（第 21 节）。下面每组都给出具体生成物或失败结果，而不是笼统说"这样不好"。

```csharp
// ① 只写导航、不写 HasForeignKey，且属性名不合约定
public class OrderItem { public Order? Order { get; set; } public int RefKey { get; set; } }
// 结果：约定按 <导航名><主键名> 造影子列 [OrderId]，RefKey 变成普通 int 列，
//       外键与业务字段各存一份、永远不同步 → 显式 .HasForeignKey(x => x.RefKey)

// ② HasConversion<int>() 不加 CHECK
// 结果：[Status] 无任何范围约束，(OrderStatus)99 可写入 → 按状态分组统计出现幽灵分组

// ③ 必需 FK 配 SetNull / 可空 FK 未显式 OnDelete
// 结果：NOT NULL 列上 ON DELETE SET NULL 无意义；可选关系默认 ClientSetNull
//       → DDL 是 NO ACTION，加载状态不同结果不同（第 34 节）

// ④ 无 HasMaxLength 的 string 上建索引
// b.Entity<Order>().HasIndex(x => x.OrderNumber);   // → nvarchar(max)
// 结果："Column 'OrderNumber' ... invalid for use as a key column in an index"

// ⑤ 多对多不配 UsingEntity、以后要加 CreatedAt
// 结果：生成 [OrderTag] 与 [OrdersId]/[TagsId] 列名，与命名规范不符；
//       升级成关联实体会产生改主键/重建表的迁移

// ⑥ 只给主表配 HasQueryFilter 做软删除
// 结果：从表行仍可查出，且 CASCADE 永不触发 → 每个相关实体都要配过滤器

// ⑦ 两个同类型导航不显式指定（第 23 节）
// 结果：InvalidOperationException "Unable to determine the relationship represented by navigation property ..."
```

```sql
-- ① 的实际生成物：影子列 + 无关列并存
CREATE TABLE [OrderItem] (
    [Id] int NOT NULL IDENTITY,
    [RefKey] int NOT NULL,                  -- 业务以为的外键，其实只是普通列
    [OrderId] int NULL,                     -- 约定造出的影子外键列
    CONSTRAINT [PK_OrderItem] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_OrderItem_Order_OrderId] FOREIGN KEY ([OrderId])
        REFERENCES [Order]([Id]) ON DELETE NO ACTION
);
-- ④ 的报错形状：Msg 1919 / 1916，索引键列类型非法
```

## 44. 综合：边界与失败结果的明确值

表设计与映射的最后一环是"失败时到底发生什么"。数据库给的从来不是异常对象，而是**错误号 + 语句被拒 + 事务回滚**；EF Core 统一包成 `DbUpdateException`（`SqlException` 在 `InnerException`），业务层要按错误号翻译成明确的 `false` / `null` / 错误码返回，而不是让异常冒泡成 500，也不把异常当流程控制。SQL Server 常见号：547（外键或 CHECK 冲突）、2601/2627（唯一索引或主键重复）、515（不允许 NULL）、8152/2628（截断）、1785（多层级联路径，属建表期错误）、1205（死锁）、`DbUpdateConcurrencyException`（并发令牌影响 0 行）。`SaveChanges` 内部有事务，一条语句失败**整批回滚**，但 ChangeTracker 状态不复位，重试前 `ChangeTracker.Clear()` 或分离实体。

边界值同样要给明确结果：可空 FK 在 `SET NULL` 后从表行该列变成 `NULL`，查"未分配"要 `IS NULL` 而不是期望出现某个字符串；`DEFAULT` 只在列缺席时生效，显式给 `NULL` 会被 `NOT NULL` 拒绝；`CHECK` 里 `NULL` 求 `UNKNOWN` 视为通过，可空列检查要写 `IS NULL OR ...`；唯一索引里 NULL 也算一个值，可空唯一列最多一行 NULL；软删除下所有查询要统一过滤器，否则"约束还在、行却查不到"会让人误以为外键失效。把"表设计""运行时行为""失败结果"三层连起来看，才是完整的知识点闭环。

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;

public static async Task<(bool ok, string? error)> TryDeleteCustomer(DbContext db, int customerId)
{
    try
    {
        var c = await db.Set<Customer>().FindAsync(customerId);
        if (c is null) return (false, "CUSTOMER_NOT_FOUND");     // 明确失败值
        db.Set<Customer>().Remove(c);
        await db.SaveChangesAsync();                              // 内部事务，失败整批回滚
        return (true, null);
    }
    catch (DbUpdateConcurrencyException) { return (false, "CONCURRENT_MODIFICATION"); }
    catch (DbUpdateException ex) when (ex.InnerException is SqlException sql)
    {
        return sql.Number switch
        {
            547 => (false, "REFERENCED_BY_OTHER_ROWS"),          // FK / CHECK 冲突
            2601 or 2627 => (false, "DUPLICATE_KEY"),
            515 => (false, "REQUIRED_VALUE_MISSING"),
            8152 or 2628 => (false, "VALUE_TOO_LONG"),
            1205 => (false, "DEADLOCK_RETRYABLE"),
            _ => (false, $"DB_ERROR_{sql.Number}")
        };
    }
    // 回滚后 ChangeTracker 状态未复位，重试前可 db.ChangeTracker.Clear();
}
```

```sql
-- 边界与失败结果一览（语句被拒 + 回滚，不产生半行数据）
INSERT INTO [OrderItem] ([OrderId], [ProductId], [Quantity]) VALUES (999, 1, 1); -- 547 孤儿外键
UPDATE [Order] SET [Status] = 99 WHERE [Id] = 1;                                  -- 547 CHECK
INSERT INTO [Order] ([OrderNumber], [CustomerId], [Status], [TotalAmount])
VALUES (N'DUP-001', 1, 0, 0m);                                                   -- 2601 唯一（若已存在）
INSERT INTO [OrderItem] ([OrderId], [Quantity]) VALUES (NULL, 1);                  -- 515 NOT NULL
INSERT INTO [Order] ([OrderNumber], [CustomerId], [Status], [TotalAmount])
VALUES (REPLICATE(N'a', 33), 1, 0, 0m);                                          -- 8152/2628 截断
-- 可空 FK 的明确结果：删商品 → OrderItem.ProductId = NULL
SELECT * FROM [OrderItem] WHERE [ProductId] IS NULL;   -- "未指定"用 IS NULL，不是字符串
```
