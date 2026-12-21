# 专题：SQL 数据库操作与关键字详解

## 1. 一条 SQL 语句的骨架：关键字分成哪几类、谁先谁后

看不懂「写法」的第一个原因，是没有意识到 SQL 不是「一行命令」，而是**由若干子句按固定位置拼起来的声明式句子**。每个关键字都是某个子句的开头，子句的位置不能随意换：`SELECT` 后面跟「要返回什么列」，`FROM` 后面跟「从哪张表取」，`WHERE` 后面跟「哪些行留下」。你可以把一条查询理解成一个流水线：先确定数据源，再逐层过滤，再分组，再排序，最后才决定返回哪些列和多少行。所以 `WHERE` 写在 `FROM` 前面是语法错误，不是风格问题。

按作用把 T-SQL 关键字分成五类，之后所有写法都落在这五类里：**DDL**（Data Definition Language，`CREATE` / `ALTER` / `DROP` / `TRUNCATE`，改结构）、**DML**（Data Manipulation Language，`INSERT` / `UPDATE` / `DELETE` / `MERGE`，改数据）、**DQL**（`SELECT` 及其全部子句，查数据）、**TCL**（Transaction Control，`BEGIN TRAN` / `COMMIT` / `ROLLBACK` / `SAVE TRAN`，管事务边界）、**DCL**（`GRANT` / `DENY` / `REVOKE`，管权限）。`CREATE INDEX`、`CREATE VIEW`、`CREATE PROCEDURE` 属于 DDL 而不是 DML，因为它改的是元数据。另一个容易混的是 `EXEC`：它不是语句类别，只是「调用已存在的存储过程或动态 SQL」的动词。

和 C# / TypeScript 的差别值得先说清：C# 是**过程式**语言，语句按你写的顺序执行；SQL 是**声明式**语言，你只描述「要什么结果」，由优化器决定「怎么取」，而且子句的**书写顺序**和**逻辑执行顺序**不一致（第 31 节会完整拆）。JS 里 `array.filter().sort().map()` 的链式顺序就是执行顺序，SQL 里 `SELECT` 写在最前面却几乎最后才被计算——这是新手把 `WHERE` 里写别名报错、把 `HAVING` 当成第二个 `WHERE` 的根本原因。另外 SQL 不区分大小写（`SELECT` 与 `select` 等价），字符串内容却受排序规则影响是否区分大小写，这与 TS 的 `===` 完全不同。

```sql
-- 一条语句的「子句位置地图」：每个关键字开头的子句都有固定位置，不能换位
USE [ShopDb];                       -- USE：切换当前数据库上下文（会话级，不是语句级）
GO                                  -- GO：批处理分隔符，客户端指令而非 T-SQL 关键字

SELECT                              -- DQL：决定「返回哪些列」，逻辑上接近最后计算
    o.OrderId,                      --   列名；o 是 FROM 里给 [Order] 起的表别名
    o.TotalAmount,                  --   decimal(18,2) 列，SQL 数值字面量不带 m
    CASE WHEN o.TotalAmount >= 1000.00 THEN N'大单' ELSE N'普通' END AS OrderLevel
                                    --   CASE ... WHEN ... THEN ... ELSE ... END：行内分支表达式
                                    --   AS：给表达式起列别名；N'' 前缀表示 Unicode 字符串
FROM [Order] AS o                   -- FROM：数据源；AS 可省略写成 [Order] o
WHERE o.IsDeleted = 0               -- WHERE：行级过滤，最早执行的过滤层
  AND o.CreatedAt >= '20260101'     --   AND / OR / NOT：布尔连接；日期用无分隔符 'YYYYMMDD' 最稳
GROUP BY o.OrderId, o.TotalAmount, o.CreatedAt, o.IsDeleted
                                    -- GROUP BY：分组键；SELECT 里非聚合列必须出现在分组键中
HAVING SUM(od.Quantity) > 0         -- HAVING：分组后过滤，可以用聚合函数
ORDER BY o.CreatedAt DESC, o.OrderId ASC;
                                    -- ORDER BY：最后定序；DESC 降序 / ASC 升序（默认升序）
                                    -- ; 语句终止符；SQL Server 多行写法可省，建议一律写

-- 关键词分类速查（DDL / DML / DQL / TCL / DCL 各一行）
-- CREATE TABLE [Order] (...);                 DDL：建结构
-- INSERT INTO [Order] (...) VALUES (...);     DML：加数据
-- SELECT ... FROM [Order] WHERE ...;          DQL：读数据
-- BEGIN TRAN; ... COMMIT;                    TCL：包事务
-- GRANT SELECT ON [Order] TO [app_reader];   DCL：给权限
```

## 2. `USE` / `GO` / 分号 / 方括号 / 注释：脚本层关键字到底管什么

初学最容易把 `GO` 当成 SQL 语句，其实它是 **sqlcmd / SSMS 客户端识别的批处理分隔符**，数据库引擎根本不认识它。它的作用是「把前面攒下的语句一次性发给服务器，然后清空会话级的声明缓存」。这解释了两件常见怪事：在 `GO` 之前声明的局部变量 `@x` 在 `GO` 之后不可用（变量作用域是批处理）；`CREATE PROCEDURE` 必须是批处理的**第一条**语句，所以前面通常要加一个 `GO`。同理 `USE` 改变的是当前会话的默认数据库，它影响后续所有未加库名限定的对象解析。

`[]` 方括号是**标识符引用符**，用来包住与关键字冲突、含空格或含特殊字符的名字（`[Order]` 是表名，不加括号时 `ORDER` 会被解析成 `ORDER BY` 的关键字而报错）。它与 MySQL 的反引号、标准 SQL 的双引号是同类东西；SQL Server 在 `QUOTED_IDENTIFIER ON`（默认）下也接受 `"Order"`，但公司脚本统一用方括号。`N'...'` 里的 `N` 是 **National** 前缀，表示后面是 Unicode 字符串字面量，写入 `nvarchar` 列时必须带，否则会先按 `varchar` 编码再隐式转换，中文可能变问号或触发排序规则转换。

`;` 是语句终止符。SQL Server 大多数场合可省，但两类语句强制要求：CTE 的 `WITH` 前面（若不是批处理首句）必须写上一条语句的 `;`，以及 `MERGE` 语句结尾必须 `;`。现代公司规范一律每句加分号，因为不加分号的旧写法在新版本里被逐步标记为弃用。注释三种：`--` 单行、`/* */` 多行（可嵌套）、以及脚本头部的元数据注释。变量用 `@name`，系统全局变量用 `@@` 前缀（`@@ROWCOUNT`、`@@IDENTITY`、`@@TRANCOUNT`），表变量 `@t`、临时表 `#t`（会话级）/ `##t`（全局级）——这些 `@` `#` 前缀不是运算符，是命名空间标记。

```sql
USE [ShopDb];                          -- 切换会话默认库，后续 [Order] 解析为 ShopDb.dbo.[Order]
GO                                     -- 批处理结束：上面语句已发送，变量/临时对象作用域边界

SET NOCOUNT ON;                        -- 抑制「(N 行受影响)」消息，减少客户端往返噪声
SET XACT_ABORT ON;                     -- 运行时错误自动回滚整个事务（公司事务模板标配）

DECLARE @tenantId INT = 7;             -- DECLARE：声明局部变量；@ 前缀 + 类型 + 可带初始化
DECLARE @cutoff DATE = '20260101';
DECLARE @affected INT = 0;             -- 显式初始化，避免 NULL 参与后续运算

-- 反例：GO 之后 @tenantId 已失效，下面这句会报「必须声明标量变量 "@tenantId"」
-- SELECT * FROM [Order] WHERE TenantId = @tenantId;

BEGIN
    SELECT @affected = COUNT(*)        -- SELECT @var = 表达式：给变量赋值（不返回结果集）
    FROM [Order]
    WHERE TenantId = @tenantId AND CreatedAt >= @cutoff;

    IF @affected = 0                   -- IF / ELSE：T-SQL 的流程控制，只控「执行哪条语句」
        PRINT N'无符合条件的订单';      -- PRINT：返回消息而非结果集
    ELSE
        PRINT CONCAT(N'命中 ', @affected, N' 行');
END
GO                                    -- 新批处理：@tenantId 等局部变量在此全部失效

/* 多行注释可嵌套：
   /* 内层注释 */
   仍属注释范围 */
SELECT N'中文' AS UnicodeText,        -- N 前缀保证 nvarchar 语义
       '中文'  AS VarcharText,        -- 无 N 前缀：按数据库默认代码页的 varchar 处理
       [Order] .OrderId              -- 方括号让关键字名能当表名；点号是「架构.对象」限定
FROM dbo.[Order];
```

## 3. `CREATE TABLE` 逐字拆：列定义里每个关键字各挡住什么

`CREATE TABLE 表名 (列定义, 表级约束)` 的括号里有两种东西：**列定义**（列名 + 类型 + 列级约束）和**表级约束**（`CONSTRAINT 名 ...`，用于涉及多列或需要命名的约束）。列定义的每个关键字都对应数据库会替你做的一次检查：`NOT NULL` 拒绝写入 NULL；`PRIMARY KEY` 同时施加 NOT NULL + UNIQUE + 建立聚集索引（默认）；`IDENTITY(seed, increment)` 让引擎代生成值；`DEFAULT` 在 INSERT 未给该列值时填值；`UNIQUE` 建唯一索引挡重复；`CHECK (表达式)` 每次写入求值，结果为 FALSE 就拒绝（注意结果为 UNKNOWN 时**放行**，第 35 节讲三值逻辑）；`REFERENCES 表(列)` 建外键约束。

`CONSTRAINT 名字` 是**命名约束**写法，强烈建议在正式脚本里写：不写名字时 SQL Server 会生成 `PK__Order__3213E83F...` 这类带随机后缀的名字，日后 `ALTER TABLE DROP CONSTRAINT` 时无法写出稳定脚本，自动化迁移会失败。命名惯例：`PK_表`、`FK_子表_父表`、`UQ_表_列`、`CK_表_列`、`DF_表_列`。类型写法也有讲究：`DECIMAL(18,2)` 的 18 是总精度（含小数位）、2 是小数位数；`NVARCHAR(50)` 的 50 是**字符数**而非字节数；`VARCHAR(MAX)` 与 `NVARCHAR(MAX)` 超过 8000/4000 字节会转行外存储，不能当普通小列随便用。

`IDENTITY` 只在插入时由引擎发号，不能 UPDATE，也不保证连续（回滚、删除、批量插入失败都会留空洞）。`ON DELETE CASCADE` / `ON UPDATE CASCADE` / `SET NULL` / `SET DEFAULT` / `NO ACTION` 是外键上的**参照动作**，写在 `REFERENCES` 之后。SQL Server 对「多条级联路径」有 1785 限制：同一个表不能通过两条不同路径被级联影响，此时必须改成 `NO ACTION` 由应用层按序删除。

```sql
CREATE TABLE [Customer] (
    [CustomerId]  INT IDENTITY(1,1) NOT NULL,        -- IDENTITY(种子,步长)：引擎发号，不可更新
    [Name]        NVARCHAR(100)      NOT NULL,       -- N 类型；NOT NULL 挡住 NULL
    [Email]       NVARCHAR(256)      NULL,           -- 显式允许 NULL（默认就是 NULL，写出来是给读者看）
    [Level]       TINYINT            NOT NULL
                  CONSTRAINT [DF_Customer_Level] DEFAULT (1),   -- 命名 DEFAULT
    [CreatedAt]   DATETIME2(3)       NOT NULL
                  CONSTRAINT [DF_Customer_CreatedAt] DEFAULT (SYSDATETIME()),
    [RowVersion]  ROWVERSION         NOT NULL,       -- 每次 UPDATE 自动变的 8 字节并发标记
    CONSTRAINT [PK_Customer] PRIMARY KEY CLUSTERED ([CustomerId]),
                  -- 表级主键：CLUSTERED 决定物理排序，PRIMARY KEY 默认 CLUSTERED
    CONSTRAINT [UQ_Customer_Email] UNIQUE ([Email]), -- UNIQUE 允许多个 NULL（SQL Server 只算一个 NULL 重复）
    CONSTRAINT [CK_Customer_Level] CHECK ([Level] BETWEEN 1 AND 5)
);

CREATE TABLE [Order] (
    [OrderId]     INT IDENTITY(1,1) NOT NULL,
    [OrderNo]     NVARCHAR(32)      NOT NULL,
    [CustomerId]  INT               NOT NULL,        -- 外键列：类型必须与被引列完全一致
    [TotalAmount] DECIMAL(18,2)     NOT NULL
                  CONSTRAINT [DF_Order_TotalAmount] DEFAULT (0.00),
    [Status]      TINYINT           NOT NULL,
    [IsDeleted]   BIT               NOT NULL CONSTRAINT [DF_Order_IsDeleted] DEFAULT (0),
    [CreatedAt]   DATETIME2(3)      NOT NULL,
    CONSTRAINT [PK_Order] PRIMARY KEY CLUSTERED ([OrderId]),
    CONSTRAINT [UQ_Order_OrderNo] UNIQUE ([OrderNo]),
    CONSTRAINT [FK_Order_Customer] FOREIGN KEY ([CustomerId])
        REFERENCES [Customer] ([CustomerId])        -- REFERENCES：引用的表与列（默认引用主键）
        ON DELETE NO ACTION                         -- 有客户订单时禁止删客户，由应用层先删明细
        ON UPDATE NO ACTION,
    CONSTRAINT [CK_Order_Status]    CHECK ([Status] IN (0,1,2,3)),
    CONSTRAINT [CK_Order_Total]     CHECK ([TotalAmount] >= 0.00)
);

CREATE TABLE [OrderDetail] (
    [DetailId]    INT IDENTITY(1,1) NOT NULL,
    [OrderId]     INT               NOT NULL,
    [ProductId]   INT               NOT NULL,
    [Quantity]    INT               NOT NULL,
    [UnitPrice]   DECIMAL(18,2)     NOT NULL,        -- 下单时价格快照：刻意冗余，不随商品调价变化
    CONSTRAINT [PK_OrderDetail] PRIMARY KEY ([DetailId]),
    CONSTRAINT [FK_OrderDetail_Order] FOREIGN KEY ([OrderId])
        REFERENCES [Order] ([OrderId]) ON DELETE CASCADE,  -- 删订单连带删明细（单一路径）
    CONSTRAINT [CK_OrderDetail_Quantity] CHECK ([Quantity] > 0),
    CONSTRAINT [CK_OrderDetail_UnitPrice] CHECK ([UnitPrice] >= 0.00)
);
```

## 4. `ALTER TABLE` 全套：`ADD` / `ALTER COLUMN` / `DROP` / `WITH CHECK` 的写法分工

表上线后改结构用的关键字是 `ALTER TABLE`，后面接四类动作：`ADD`（加列或加表级约束）、`ALTER COLUMN`（改类型/可空性）、`DROP COLUMN` / `DROP CONSTRAINT`（删除）、以及 `SWITCH` / `REBUILD` 等分区与索引维护动作。约束是**独立对象**，所以删约束必须 `DROP CONSTRAINT [名字]` 而不是用 `DROP COLUMN`——这正是第 3 节强调命名约束的原因。加列时如果给 `NOT NULL`，必须同时给 `DEFAULT`，否则表中已有行无法填充新列，语句报错；给 `DEFAULT ... WITH VALUES` 才会把默认值**立即写进已有行**，不加 `WITH VALUES` 时已有行的该列为 NULL 语义由元数据补（可空列）或仅对新行生效。

`WITH CHECK` / `WITH NOCHECK` 是加外键或 CHECK 时控制「是否校验已有数据」的开关。默认 `WITH CHECK` 会扫描全表验证历史数据，不符则加约束失败（这是好事，能暴露脏数据）；`WITH NOCHECK` 跳过校验并把约束标记为**不可信（is_not_trusted）**，优化器随后不会用这个约束做逻辑简化，可能导致本可跳过的联接仍然执行。生产脚本里出现 `WITH NOCHECK` 应视为需要评审的信号，事后要用 `ALTER TABLE ... WITH CHECK CHECK CONSTRAINT [名]` 重新校验并恢复 trusted 状态（注意那句里 `CHECK` 出现两次，一次是开关、一次是动作，看着怪但语法如此）。

改列类型的代价常被低估：`ALTER COLUMN` 从 `INT` 改 `BIGINT`、从 `VARCHAR(50)` 改 `VARCHAR(200)` 通常是元数据变更（快速），但 `VARCHAR` 改 `NVARCHAR`、`NULL` 改 `NOT NULL`、`DECIMAL` 缩小精度都要**逐行重写/校验数据**，会长时间持锁并写大量日志。改可空性为 NOT NULL 前必须先把 NULL 刷成确定值，否则报 515 错误（不能将 NULL 插入列）。因此公司脚本的稳妥顺序是：先加可空列 → 批量回填 → 再加 DEFAULT/约束 → 最后改 NOT NULL，每一步都可独立回滚。

```sql
-- 1) 加列：NOT NULL 必须配 DEFAULT，否则已有行无处取值
ALTER TABLE [Order] ADD [Remark] NVARCHAR(500) NULL;
ALTER TABLE [Order] ADD [PaidAmount] DECIMAL(18,2) NOT NULL
    CONSTRAINT [DF_Order_PaidAmount] DEFAULT (0.00) WITH VALUES;  -- WITH VALUES 立即回填已有行

-- 2) 改列：先清 NULL，再改 NOT NULL；缩小/换类型会逐行重写并持锁
UPDATE [Order] SET [Remark] = N'' WHERE [Remark] IS NULL;   -- IS NULL 才是判空的写法，= NULL 永远 UNKNOWN
ALTER TABLE [Order] ALTER COLUMN [Remark] NVARCHAR(500) NOT NULL;

-- 3) 加约束：命名 + WITH CHECK 校验历史数据
ALTER TABLE [Order] WITH CHECK
    ADD CONSTRAINT [CK_Order_PaidAmount] CHECK ([PaidAmount] <= [TotalAmount]);
-- 反例：WITH NOCHECK 跳过校验，约束变 not trusted，优化器无法据此简化计划
-- ALTER TABLE [Order] WITH NOCHECK ADD CONSTRAINT ... ;

-- 4) 恢复 trusted（两个 CHECK 的含义不同，别删）
ALTER TABLE [Order] WITH CHECK CHECK CONSTRAINT [CK_Order_PaidAmount];

-- 5) 删约束 / 删列：约束是独立对象，名字必须是建表时给的名字
ALTER TABLE [Order] DROP CONSTRAINT [CK_Order_PaidAmount];
-- ALTER TABLE [Order] DROP COLUMN [Remark];  -- 有约束/索引依赖时会先报错 5074，需先删依赖

-- 6) 幂等写法：SQL Server 2016+ 支持 IF EXISTS / CREATE OR ALTER / ADD ... IF NOT EXISTS
DROP INDEX IF EXISTS [IX_Order_CustomerId] ON [Order];
ALTER TABLE [Order] ADD [Source] TINYINT NULL;   -- 老版本用 IF COL_LENGTH('[Order]','Source') IS NULL 判断
```

## 5. `CREATE INDEX` / `DROP INDEX` / `IF EXISTS` / `CREATE OR ALTER`：索引与幂等写法

索引 DDL 的关键字不多但每个都影响物理结构：`CREATE [UNIQUE] [CLUSTERED | NONCLUSTERED] INDEX 名 ON 表 (列 [ASC|DESC], ...) [INCLUDE (列...)] [WHERE 条件] [WITH (选项)]`。`CLUSTERED` 决定表的物理行顺序（每表仅一个，主键默认就是它）；`NONCLUSTERED` 是独立的 B+树，叶子节点存索引键 + 行定位符（聚集键或 RID）。`UNIQUE` 不只是「加速」，它同时**施加约束**：重复键写入直接报 2601/2627。`INCLUDE` 里的列不参与键的排序与查找，只挂在叶子层让查询「覆盖」，从而省掉 Key Lookup 回表；`WHERE` 建的是**筛选索引**（filtered index），只对满足条件的行建索引，适合 `IsDeleted = 0` 这类高度倾斜的软删除列。

`WITH (FILLFACTOR = 90, ONLINE = ON, SORT_IN_TEMPDB = ON)` 是物理选项：`FILLFACTOR` 留页内空闲空间以减少随机键插入的页分裂，`ONLINE = ON` 让建/重建索引期间表仍可读写（代价是更慢、更多日志和额外版本存储）。`DROP INDEX 名 ON 表` 的写法与 `CREATE` 不同——索引名不是全局唯一，必须带 `ON 表`；而 `ALTER TABLE DROP CONSTRAINT` 删的是约束，主键/唯一约束自带的索引**不能直接 DROP INDEX**（报 3723），要删约束本身。

脚本可重复执行靠三个幂等关键字：`DROP ... IF EXISTS`（2016+）、`CREATE OR ALTER`（2016 SP1+，用于过程/视图/函数/触发器）、`ALTER TABLE ... ADD ... IF NOT EXISTS` 的替代写法 `IF COL_LENGTH(...) IS NULL`。公司发布脚本要求「跑两次结果一致」，因此不能用裸 `CREATE`（第二次必报 2714「数据库中已存在名为…的对象」）。注意 `CREATE OR ALTER` **不能**用于表和索引，别想当然套用。

```sql
-- 幂等发布脚本骨架
DROP INDEX IF EXISTS [IX_Order_CustomerId_CreatedAt] ON [Order];
GO

-- 复合非聚集索引：键列顺序决定最左前缀能否被用上
CREATE NONCLUSTERED INDEX [IX_Order_CustomerId_CreatedAt]
    ON [Order] ([CustomerId] ASC, [CreatedAt] DESC)
    INCLUDE ([Status], [TotalAmount])       -- 覆盖列：不参与查找，只避免回表
    WHERE [IsDeleted] = 0                  -- 筛选索引：索引里只放有效订单
    WITH (FILLFACTOR = 90, ONLINE = ON, SORT_IN_TEMPDB = ON);

-- 唯一筛选索引：既加速又挡重复；NULL 在 SQL Server 唯一索引中只允许出现一次
-- 注意名字不能与建表时的约束 [UQ_Order_OrderNo] 重名（同名对象会报 1913）
CREATE UNIQUE INDEX [UQ_Order_OrderNo_Active] ON [Order] ([OrderNo]) WHERE [IsDeleted] = 0;

-- 查现有索引元数据（只读，公司排查写法）
SELECT i.name AS IndexName, i.type_desc, i.is_unique, i.has_filter, i.filter_definition,
       c.name AS ColumnName, ic.is_included_column, ic.key_ordinal
FROM sys.indexes AS i
JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.object_id = OBJECT_ID(N'dbo.[Order]')     -- OBJECT_ID 取对象 id；N 前缀不能少
ORDER BY i.name, ic.key_ordinal;

-- CREATE OR ALTER 只能用于可编程对象，不能用于表/索引
CREATE OR ALTER VIEW [dbo].[v_ActiveOrder] AS
    SELECT [OrderId], [CustomerId], [TotalAmount], [Status], [CreatedAt]
    FROM [Order]
    WHERE [IsDeleted] = 0;
GO
-- 反例：CREATE OR ALTER TABLE [Order] (...) 是语法错误；表结构变更只能用 ALTER TABLE
```

## 6. `INSERT` 全套：`VALUES` / 表值构造 / `INSERT ... SELECT` / `OUTPUT` / `DEFAULT` / `DEFAULT VALUES`

`INSERT INTO 表 (列清单) VALUES (值清单)` 里，`INTO` 可省，但**列清单强烈建议不省**：省略列清单意味着按建表列顺序一一对应，一旦有人 `ALTER TABLE ADD` 一列，所有旧脚本立刻错位或报错。`VALUES` 后面可以跟多组括号做**表值构造**（SQL Server 2008+，单语句最多 1000 行），比一千条 `INSERT` 少一千次往返和日志刷写。`INSERT ... SELECT` 则是把查询结果直接落表，公司里批量归档、快照、报表落表都用它；它不产生中间结果集给客户端，是引擎内部的「读+写」一条语句。

取回刚生成的自增主键是公司代码必做的事，三种写法分工明确：`SCOPE_IDENTITY()` 返回**当前会话、当前作用域**最后生成的标识值（首选，不受触发器里另一次插入影响）；`@@IDENTITY` 是**当前会话跨作用域**最后一个（会被触发器里的插入污染）；`IDENT_CURRENT('表名')` 是**跨会话**的表级最后值（并发下可能拿到别人的号，绝不用于业务）。更稳妥的是 `OUTPUT INSERTED.列` 子句：它把本次 DML 影响的行作为结果集返回，多行插入也能一次拿全，还能把新旧值 `OUTPUT deleted.X, inserted.X INTO @表变量` 落进审计表。

`DEFAULT` 关键字写在 `VALUES` 里表示「这一列用定义的默认值」，`DEFAULT VALUES` 则是整行全用默认值；`SET IDENTITY_INSERT 表 ON` 才允许显式写入 `IDENTITY` 列（数据迁移用，同一会话同时只能对一张表为 ON）。失败语义也要明确：主键/唯一冲突报 2627 或 2601，外键不存在报 547，CHECK 失败报 547，`NOT NULL` 缺值报 515，字符串超长报 8152/2628——这些都是**语句被整体拒绝**（不是部分成功），可用 `TRY...CATCH` 捕获后返回明确错误号，而不是靠异常当流程控制。

```sql
-- 1) 单行 + OUTPUT 取回自增键（公司里创建订单的标准形状）
DECLARE @newOrder TABLE ([OrderId] INT NOT NULL, [OrderNo] NVARCHAR(32) NOT NULL);
DECLARE @customerId INT = 7;

INSERT INTO [Order] ([OrderNo], [CustomerId], [TotalAmount], [Status], [CreatedAt])
OUTPUT INSERTED.[OrderId], INSERTED.[OrderNo] INTO @newOrder    -- INSERTED 是本次写入后的行版本
VALUES (N'SO-20261221-0001', @customerId, 268.50, 0, SYSDATETIME());

SELECT [OrderId], [OrderNo] FROM @newOrder;     -- 明确结果：一行；失败时语句报错、无部分写入

-- 2) 多行表值构造 + DEFAULT 关键字
INSERT INTO [Order] ([OrderNo], [CustomerId], [TotalAmount], [Status], [CreatedAt])
VALUES (N'SO-20261221-0002', 7, 99.00,  0, SYSDATETIME()),
       (N'SO-20261221-0003', 8, 129.90, DEFAULT, SYSDATETIME());  -- DEFAULT → 用 DF_ 约束的值

-- 3) INSERT ... SELECT：批量归档，一次语句完成读+写
INSERT INTO [OrderArchive] ([OrderId], [OrderNo], [TotalAmount], [CreatedAt])
SELECT [OrderId], [OrderNo], [TotalAmount], [CreatedAt]
FROM [Order]
WHERE [IsDeleted] = 1 AND [CreatedAt] < '20250101';
SELECT @@ROWCOUNT AS ArchivedRows;   -- @@ROWCOUNT：上一条语句影响的行数，紧跟语句读才有意义

-- 4) 需要显式写 IDENTITY 时（数据迁移），必须成对开关
SET IDENTITY_INSERT [Customer] ON;
INSERT INTO [Customer] ([CustomerId], [Name]) VALUES (9001, N'迁移客户');
SET IDENTITY_INSERT [Customer] OFF;

-- 5) 取标识值的三种写法对比
-- SCOPE_IDENTITY()  当前会话+当前作用域   首选，不受触发器影响
-- @@IDENTITY        当前会话+跨作用域     会被触发器内的插入污染，不要用
-- IDENT_CURRENT()   跨会话的表级最后值   并发下可能取到别人的号，绝不用

-- 6) 反例对照
-- INSERT INTO [Order] VALUES (N'SO-1', 7, 10.00, 0, SYSDATETIME());       -- 省列清单：加列即错位
-- INSERT INTO [Order] ([OrderNo]) VALUES (N'SO-1');                        -- 缺 NOT NULL 列 → 515
-- INSERT INTO [Order] ([OrderNo],[CustomerId],[Status],[CreatedAt])
--      VALUES (N'SO-20261221-0001', 7, 0, SYSDATETIME());                  -- 单号重复 → 2627
```

## 7. `UPDATE` 全套：`SET` 表达式、`FROM ... JOIN` 更新、`OUTPUT` 与 `@@ROWCOUNT`

`UPDATE 表 SET 列 = 表达式, 列2 = 表达式2 [FROM ...] [WHERE 条件]` 中，`SET` 右侧的表达式**全部基于更新前的行值求值**（类似一次快照），所以 `SET a = b, b = a` 在 SQL Server 里能直接交换两列值，这与 C# 里逐条赋值需要临时变量不同，也与 TS 里 `obj.a = obj.b; obj.b = obj.a` 的语义不同。`WHERE` 省略时更新全表——这是最危险也最常见的写法事故，因此公司规范要求更新前先 `BEGIN TRAN`、用相同条件 `SELECT COUNT(*)` 核对、再看 `@@ROWCOUNT`。

T-SQL 特有的 `UPDATE ... FROM ... JOIN` 写法能把关联表的列参与计算或过滤：`UPDATE o SET o.TotalAmount = d.SumAmount FROM [Order] o JOIN (SELECT ...) d ON ...`。要注意当 `FROM` 里一个目标行匹配到**多行**时，SQL Server 不报错，而是**任取一行**的值来更新（不确定结果），这类隐蔽 bug 比报错更难查；因此子查询必须先保证对目标键唯一（用 `GROUP BY` 或 `ROW_NUMBER` 去重）。标准 SQL 里没有 `UPDATE ... FROM`，对应写法是 `UPDATE ... SET ... WHERE EXISTS (...)`，迁移到其他数据库时要改写。

`OUTPUT` 在 `UPDATE` 里同时提供 `INSERTED.*`（更新后的值）和 `DELETED.*`（更新前的值），做审计日志不需要额外触发器或第二次查询。`@@ROWCOUNT` 返回上一条语句影响的行数（注意 `SET @x = @@ROWCOUNT` 本身也是一条语句，之后 `@@ROWCOUNT` 会变成 1，所以要立刻存进变量）。返回 0 是**明确结果**而非异常：「条件没命中」和「值本来就等于目标值」都会得到 0 或部分行数（SQL Server 的 `@@ROWCOUNT` 计的是被语句触及的行，即使值没变化也计入）。并发下还要配 `WHERE` 里的 `RowVersion` 或状态条件做乐观并发，失败时得到 0 行并由业务分支返回明确提示，而不是抛异常兜底。

```sql
BEGIN TRAN;                                     -- 事务边界，确认影响行数后再 COMMIT

-- 1) 常规更新：SET 右侧全部基于更新前的行求值
UPDATE [Order]
SET    [Status] = 1,
       [PaidAmount] = [TotalAmount]           -- 引用的是本行更新前的值，不是上一行 SET 的结果
WHERE  [OrderId] = 1001 AND [Status] = 0;      -- 状态条件 = 乐观并发保护
DECLARE @rc INT = @@ROWCOUNT;                   -- 紧跟语句读取，存进变量
IF @rc = 0
    PRINT N'未命中：订单不存在或状态已变更（明确结果，不是异常）';
COMMIT;

-- 2) UPDATE ... FROM ... JOIN：用明细汇总回填订单金额
UPDATE o
SET    o.[TotalAmount] = d.[SumAmount]
OUTPUT INSERTED.[OrderId], DELETED.[TotalAmount] AS OldAmount, INSERTED.[TotalAmount] AS NewAmount
FROM   [Order] AS o
JOIN   (SELECT [OrderId], SUM([Quantity] * [UnitPrice]) AS [SumAmount]
        FROM [OrderDetail]
        GROUP BY [OrderId]) AS d                 -- GROUP BY 保证对 o 是一对一，避免任取一行
       ON d.[OrderId] = o.[OrderId]
WHERE  o.[Status] = 0;

-- 3) 反例：FROM 里一对多会「任取一行」，结果不确定且不报错
-- UPDATE o SET o.[TotalAmount] = od.[UnitPrice]
-- FROM [Order] o JOIN [OrderDetail] od ON od.[OrderId] = o.[OrderId];

-- 4) 交换两列：SQL Server 一次快照求值，无需临时变量
UPDATE [Order] SET [PaidAmount] = [TotalAmount], [TotalAmount] = [PaidAmount]
WHERE [OrderId] = 1001;                          -- 业务上未必合理，仅演示 SET 求值语义

-- 5) 缺失 WHERE 的后果 + 安全写法
-- UPDATE [Order] SET [Status] = 3;             -- 全表更新，事故级写法
DECLARE @targetIds TABLE ([OrderId] INT PRIMARY KEY);
INSERT INTO @targetIds ([OrderId]) VALUES (1001), (1002);
UPDATE o SET o.[Status] = 2
FROM [Order] AS o JOIN @targetIds AS t ON t.[OrderId] = o.[OrderId]
WHERE o.[Status] = 1;
SELECT @@ROWCOUNT AS UpdatedRows;
```

## 8. `DELETE` / `TRUNCATE TABLE` / `DROP TABLE`：三个「删」的分工与代价

`DELETE FROM 表 [WHERE ...]` 是 DML：**逐行删除**，每行写事务日志、触发 `DELETE` 触发器、可被回滚、不重置 `IDENTITY` 值、可以带 `WHERE` 和 `OUTPUT DELETED.*`、可以被外键约束挡住（有子行时 `NO ACTION` 报 547）。`TRUNCATE TABLE 表` 是 DDL：**直接释放整表的数据页**（deallocate extents），只记录页释放的极少日志、不触发触发器、不能带 `WHERE`、不能回滚到某一行但**本身仍在事务内可整体回滚**、会重置 `IDENTITY` 种子、要求表没有被外键引用（即使子表为空也报 4712）、需要对表的 `ALTER` 权限。`DROP TABLE` 则把表对象连同数据、索引、约束、触发器一并删除，之后对象名都不存在。

选型很直接：清空临时/ staging 表用 `TRUNCATE`（快、日志少），按条件删业务数据一律 `DELETE`（要日志、要触发器、要回滚、要 `OUTPUT` 审计），下线对象才用 `DROP`。删除大量数据时的公司写法是**分批 `DELETE TOP (N)` 循环**：一次删 5000 行以内，避免单次事务日志暴涨、锁升级为表锁阻塞业务、以及长时间持锁；每批之间 `COMMIT` 释放锁并让日志可截断。注意 `DELETE TOP (N)` 不带 `ORDER BY` 时删除哪 N 行不确定，但「循环直到删完」这个目的是确定的，所以可以接受；若要求按序删，用 CTE + `ROW_NUMBER` 先圈定行。

`DELETE` 也支持 `FROM ... JOIN` 写法（`DELETE o FROM [Order] o JOIN ...`），第一个 `FROM` 前面写目标表别名，第二个 `FROM` 开始是关联源，新手常在这里多写或少写一个 `FROM` 导致语法错误。与 `TRUNCATE` 不同，`DELETE` 后表的 `IDENTITY` 下一个值继续递增，所以「删光了再插，主键不是 1」是正常现象，不是 bug。

```sql
-- 1) 带 OUTPUT 的条件删除：审计落到表变量，明确知道删了什么
DECLARE @deleted TABLE ([OrderId] INT, [OrderNo] NVARCHAR(32));
DELETE FROM [Order]
OUTPUT DELETED.[OrderId], DELETED.[OrderNo] INTO @deleted
WHERE  [IsDeleted] = 1 AND [CreatedAt] < '20240101';
SELECT COUNT(*) AS DeletedCount FROM @deleted;     -- 0 行是明确结果：没有可删数据

-- 2) DELETE ... FROM ... JOIN：删除「没有明细的孤儿订单」
DELETE o
FROM   [Order] AS o
LEFT JOIN [OrderDetail] AS od ON od.[OrderId] = o.[OrderId]
WHERE  od.[DetailId] IS NULL AND o.[Status] = 0;   -- LEFT JOIN 后用 IS NULL 找不匹配行

-- 3) 分批删除：控制日志与锁，循环直到 @@ROWCOUNT = 0
WHILE 1 = 1                                      -- WHILE + BREAK：T-SQL 循环
BEGIN
    DELETE TOP (5000) FROM [OrderLog]            -- TOP 也可用于 DELETE，不带 ORDER BY
    WHERE [CreatedAt] < '20230101';
    IF @@ROWCOUNT = 0 BREAK;                     -- 明确终止条件，防止死循环
    -- 真实脚本这里会 COMMIT 一次并可选 WAITFOR DELAY '00:00:00.100' 让出锁
END

-- 4) TRUNCATE：清空 staging 表，快、重置 IDENTITY、不触发触发器、不可带 WHERE
TRUNCATE TABLE [OrderImportStaging];
-- 反例：TRUNCATE TABLE [Order];  -- 被 FK_OrderDetail_Order 引用 → 4712，即使子表为空

-- 5) 三者对照（现象 → 关键字）
-- DELETE  : 逐行日志 / 触发器 / 可 WHERE / 可回滚 / IDENTITY 不重置 / 需 DELETE 权限
-- TRUNCATE: 页释放日志 / 无触发器 / 全表 / 事务内可整体回滚 / IDENTITY 重置 / 需 ALTER 权限
-- DROP    : 删除对象本身，表定义、索引、约束一并消失

-- 6) 幂等删表（发布脚本）
DROP TABLE IF EXISTS [OrderImportStaging];
```

## 9. `MERGE`：`USING` / `ON` / `WHEN MATCHED` / `NOT MATCHED` 的写法与陷阱

`MERGE 目标 USING 源 ON 匹配条件 WHEN MATCHED THEN ... WHEN NOT MATCHED [BY TARGET] THEN ... WHEN NOT MATCHED BY SOURCE THEN ... OUTPUT $action ...;` 把「有则更新、无则插入、（可选）源里没有则删除」合成**一条原子语句**，公司里做批量同步/upsert 很常见。关键字分工：`USING` 后面可以是表、视图或派生表（常写成 `VALUES (...), (...) AS 源(列...)`）；`ON` 是匹配条件（必须能唯一匹配，否则报 8672「MERGE 语句尝试多次更新或删除同一行」）；`WHEN MATCHED` 命中时走 `UPDATE`/`DELETE`，可追加 `AND 附加条件` 做 `WHEN MATCHED AND 源.X <> 目标.X THEN UPDATE` 避免无意义更新；`WHEN NOT MATCHED` 默认指 `BY TARGET`（目标没有、源有 → INSERT）；`WHEN NOT MATCHED BY SOURCE` 指源没有、目标有 → 常用于 `DELETE` 或软删除 `UPDATE`。

`OUTPUT $action, inserted.*, deleted.*` 里的 `$action` 是 MERGE 专用的伪列，返回 `INSERT`/`UPDATE`/`DELETE` 三个字符串，用它可以直接统计本次同步各做了多少行。**必须以分号结尾**，漏掉 `;` 报 10713，是新手最常踩的语法错。`OUTPUT` 不能带 `INTO` 到带索引/约束的普通表以外的目标时也要注意：输出到表变量最安全。

选型上要诚实：`MERGE` 语法紧凑但 historically 有不少优化器与触发器的边界问题，公司里也常改用「`UPDATE` + `INSERT ... WHERE NOT EXISTS` 包在事务里」的两段式写法，好处是每一步影响行数清晰、容易排查。`MERGE` 的真正优势是**单语句原子性 + 一次扫描源表 + 完整 OUTPUT 审计**，适合大批量同步；小批量或需要精细控制顺序时用两段式。无论哪种，`ON` 条件列上必须有唯一索引来保证一对一匹配，否则 8672 会在运行中才暴露。

```sql
DECLARE @incoming TABLE ([OrderNo] NVARCHAR(32) NOT NULL PRIMARY KEY,
                         [CustomerId] INT NOT NULL, [TotalAmount] DECIMAL(18,2) NOT NULL);
INSERT INTO @incoming VALUES (N'SO-20261221-0001', 7, 268.50),
                             (N'SO-20261221-0009', 9, 59.00);

DECLARE @actions TABLE ([Act] NVARCHAR(10), [OrderNo] NVARCHAR(32), [OldAmount] DECIMAL(18,2), [NewAmount] DECIMAL(18,2));

MERGE [Order] AS t                              -- 目标表
USING @incoming AS s                            -- 源：表变量/派生表/VALUES 构造
ON t.[OrderNo] = s.[OrderNo]                    -- 匹配条件：必须有唯一索引保证一对一
WHEN MATCHED AND t.[TotalAmount] <> s.[TotalAmount]   -- 附加条件：金额没变就不更新，减少日志与触发器
    THEN UPDATE SET t.[TotalAmount] = s.[TotalAmount]
WHEN NOT MATCHED BY TARGET                      -- 目标无、源有 → 插入
    THEN INSERT ([OrderNo], [CustomerId], [TotalAmount], [Status], [CreatedAt])
         VALUES (s.[OrderNo], s.[CustomerId], s.[TotalAmount], 0, SYSDATETIME())
WHEN NOT MATCHED BY SOURCE AND t.[IsDeleted] = 0 AND t.[CreatedAt] >= '20261221'
    THEN UPDATE SET t.[IsDeleted] = 1           -- 源无、目标有 → 软删除，不物理删
OUTPUT $action, INSERTED.[OrderNo], DELETED.[TotalAmount], INSERTED.[TotalAmount]
       INTO @actions;                          -- 分号必须写，漏写报 10713

SELECT [Act], COUNT(*) AS RowCount FROM @actions GROUP BY [Act];  -- 明确的 INSERT/UPDATE 计数

-- 两段式等价写法（同一事务内，步数与行数更可控）
BEGIN TRAN;
UPDATE t SET t.[TotalAmount] = s.[TotalAmount]
FROM [Order] AS t JOIN @incoming AS s ON s.[OrderNo] = t.[OrderNo]
WHERE t.[TotalAmount] <> s.[TotalAmount];
INSERT INTO [Order] ([OrderNo], [CustomerId], [TotalAmount], [Status], [CreatedAt])
SELECT s.[OrderNo], s.[CustomerId], s.[TotalAmount], 0, SYSDATETIME()
FROM @incoming AS s
WHERE NOT EXISTS (SELECT 1 FROM [Order] AS t WHERE t.[OrderNo] = s.[OrderNo]);
COMMIT;
```

## 10. `SELECT` 子句全家福：书写顺序与逻辑执行顺序不是一回事

`SELECT` 语句的完整骨架是：`[WITH CTE] SELECT [ALL|DISTINCT] [TOP (n) [PERCENT] [WITH TIES]] 列/表达式 [INTO 新表] FROM 数据源 [JOIN ...] [WHERE ...] [GROUP BY ...] [HAVING ...] [ORDER BY ...] [OFFSET n ROWS FETCH NEXT m ROWS ONLY] [OPTION (...)]`。这一段几乎每个关键字后面都能再接子句，正是「写法看不懂」的集中区。关键结论：**书写顺序是 SELECT → FROM → WHERE → GROUP BY → HAVING → SELECT 列 → ORDER BY → TOP/OFFSET，而逻辑执行顺序是 FROM/JOIN → WHERE → GROUP BY → HAVING → SELECT（计算列与别名）→ DISTINCT → ORDER BY → TOP/OFFSET**。别名在 `SELECT` 里才产生，所以 `WHERE` 里不能用列别名（报 207「列名无效」），但 `ORDER BY` 可以，因为它在 SELECT 之后；`GROUP BY` 里也不能用别名，同理。

这个顺序能解释一批常见报错与怪现象：`WHERE 聚合函数` 报 147（聚合不应出现在 WHERE 中，因为分组还没发生），必须放 `HAVING`；`SELECT` 里的非聚合列必须出现在 `GROUP BY` 里（报 8120），因为分组后一行代表一组，引擎不知道该取组内哪一行的列值；`DISTINCT` 在 `ORDER BY` 之前，所以 `SELECT DISTINCT` 的 `ORDER BY` 列必须出现在选择列表中（报 145），否则排序依据在去重后不存在。`TOP` 与 `ORDER BY` 组合才是「前 N 名」，没有 `ORDER BY` 的 `TOP` 只是「任取 N 行」。

`INTO 新表` 是 `SELECT` 的一个可选关键字，会把结果集**建表写入**（`SELECT ... INTO [Tmp] FROM ...`），新表不继承索引/约束/触发器，只继承列类型与 `IDENTITY` 属性，常用于临时快照；注意它属于 DDL+DML 混合动作，在事务里会持锁。与 TS 的差别：`SELECT` 返回的是**无序的行集合**（关系模型里集合无序），只有显式 `ORDER BY` 才有顺序保证；JS 数组天然有索引顺序，别把「上次查出来是这个顺序」当成保证。

```sql
-- 一条语句塞满关键字，逐行标注它属于哪个子句、逻辑上何时执行
WITH ActiveOrder AS (                            -- WITH：CTE，逻辑上等价于先物化一个派生表
    SELECT [OrderId], [CustomerId], [TotalAmount], [CreatedAt]
    FROM [Order]
    WHERE [IsDeleted] = 0                       -- ① WHERE 最先过滤行
)
SELECT DISTINCT TOP (10) WITH TIES              -- ⑥ DISTINCT 去重；⑦ TOP 取前 N；WITH TIES 带上并列行
       a.[CustomerId],                          -- ⑤ SELECT 计算列与别名（此处无别名）
       COUNT(*) AS OrderCount,                  --   聚合 + AS 别名：别名在这一步才存在
       SUM(a.[TotalAmount]) AS TotalAmount
FROM ActiveOrder AS a                           -- ① FROM + JOIN 确定数据源（最先）
INNER JOIN [Customer] AS c ON c.[CustomerId] = a.[CustomerId]
WHERE a.[CreatedAt] >= '20260101'               -- ① WHERE：不能用下面定义的 OrderCount 别名
GROUP BY a.[CustomerId]                         -- ② 分组；非聚合列必须在此
HAVING SUM(a.[TotalAmount]) > 500.00            -- ③ HAVING：分组后过滤，可以用聚合
ORDER BY TotalAmount DESC, a.[CustomerId] ASC   -- ④ ORDER BY：可用 SELECT 别名，可加 tie-breaker
OFFSET 0 ROWS FETCH NEXT 10 ROWS ONLY           -- ⑧ 分页（与 TOP 一般二选一，这里演示位置）
OPTION (RECOMPILE);                             -- OPTION：查询提示，影响优化器不改写语义

-- 反例三条（报错号是明确的失败结果）
-- SELECT [OrderId], UPPER([OrderNo]) AS No FROM [Order] WHERE No = 'X';       -- 207 列名 'No' 无效
-- SELECT [CustomerId], COUNT(*) FROM [Order] WHERE COUNT(*) > 1;              -- 147 聚合不应在 WHERE
-- SELECT [CustomerId], COUNT(*) FROM [Order] GROUP BY [CustomerId]
--        HAVING COUNT(*) > 1 ORDER BY [CreatedAt];                            -- 8120/145 列不在分组或选择列表
```

## 11. `FROM` 与 `JOIN` 全家：`INNER` / `LEFT` / `RIGHT` / `FULL` / `CROSS` / `APPLY` 的写法与选型

`FROM 表 [AS] 别名` 后面接一串 `JOIN 表 [AS] 别名 ON 条件`，`ON` 后面写的是**两表如何匹配**的布尔表达式。`INNER JOIN` 只保留两边都匹配的行；`LEFT [OUTER] JOIN` 保留左表全部行，右表无匹配时补 NULL；`RIGHT JOIN` 反过来（可读性差，公司里一律改写成换边 `LEFT JOIN`）；`FULL [OUTER] JOIN` 两边都保留，用于「对账找两边各自缺失」；`CROSS JOIN` 是笛卡尔积（无 `ON`），常用于生成「所有客户 × 所有月份」的骨架；`CROSS APPLY` / `OUTER APPLY` 是 T-SQL 特有的**横向联接**：右侧可以是**引用左侧列**的表值函数或派生子查询，对左表每一行求值一次（类似 LATERAL），典型用法是「每个客户取最近 3 单」。

`OUTER` 关键字可省（`LEFT JOIN` 即 `LEFT OUTER JOIN`），`INNER` 也可省（裸 `JOIN` 默认 INNER），但公司脚本建议写全以免读者猜。最容易错的是**把右表条件放在 `WHERE` 而不是 `ON`**：`LEFT JOIN ... ON ... WHERE 右表.列 = 值` 会把右表为 NULL 的补空行全部过滤掉，`LEFT JOIN` 悄悄退化成 `INNER JOIN`；正确写法是把右表条件写进 `ON` 里。反过来，`ON` 里放「只针对左表的常量条件」对 INNER JOIN 无影响、对 LEFT JOIN 也只影响匹配行为，语义容易混乱，建议过滤左表一律用 `WHERE`。

性能上 `JOIN` 的物理实现由优化器在 Nested Loops / Merge Join / Hash Join 里选（第 32 节细讲），但写法能决定优化器有没有得选：`ON` 条件两边列类型必须一致（隐式转换会让索引失效）、联接列上要有索引、不要在 `ON` 里对列套函数（写成 `ON YEAR(a.CreatedAt) = YEAR(c.CreatedAt)` 会退化成全表扫描）。别名 `AS` 可省但不建议省，多表语句里 `o.` `c.` 前缀能让 `SELECT` 里每个列归属一目了然，也能避免两表同名列引发 209「列名不明确」。

```sql
-- 1) INNER + LEFT 组合：订单列表带客户名，客户被删时仍要显示订单
SELECT o.[OrderId], o.[OrderNo], c.[Name] AS CustomerName, o.[TotalAmount]
FROM [Order] AS o
LEFT JOIN [Customer] AS c ON c.[CustomerId] = o.[CustomerId]   -- 右表条件写 ON，不是 WHERE
                         AND c.[Level] >= 1
WHERE o.[IsDeleted] = 0;                                        -- 左表过滤放 WHERE

-- 2) 反例：右表条件落 WHERE 会让 LEFT JOIN 退化成 INNER JOIN
-- SELECT o.[OrderId], c.[Name] FROM [Order] o
-- LEFT JOIN [Customer] c ON c.[CustomerId] = o.[CustomerId]
-- WHERE c.[Level] >= 1;      -- c.[Level] IS NULL 的补空行被过滤

-- 3) LEFT JOIN + IS NULL 找「没有明细的订单」（反连接，比 NOT IN 安全）
SELECT o.[OrderId]
FROM [Order] AS o
LEFT JOIN [OrderDetail] AS od ON od.[OrderId] = o.[OrderId]
WHERE od.[DetailId] IS NULL;

-- 4) FULL JOIN 对账：找出只存在于一侧的记录
SELECT COALESCE(a.[OrderNo], b.[OrderNo]) AS OrderNo,
       a.[TotalAmount] AS SysAmount, b.[TotalAmount] AS FinanceAmount
FROM [Order] AS a
FULL JOIN [FinanceSnapshot] AS b ON b.[OrderNo] = a.[OrderNo]
WHERE a.[OrderNo] IS NULL OR b.[OrderNo] IS NULL
   OR a.[TotalAmount] <> b.[TotalAmount];       -- 注意 NULL <> NULL 为 UNKNOWN，需额外处理

-- 5) CROSS JOIN 造骨架：客户 × 月份，再 LEFT JOIN 汇总补数
SELECT c.[CustomerId], m.[MonthStart], ISNULL(t.[Amount], 0.00) AS Amount
FROM [Customer] AS c
CROSS JOIN (VALUES ('20260101'), ('20260201'), ('20260301')) AS m([MonthStart])
LEFT JOIN (SELECT [CustomerId], [MonthStart], SUM([TotalAmount]) AS [Amount]
           FROM [Order] GROUP BY [CustomerId], [MonthStart]) AS t
       ON t.[CustomerId] = c.[CustomerId] AND t.[MonthStart] = m.[MonthStart];

-- 6) CROSS APPLY / OUTER APPLY：右侧可引用左侧列，每客户取最近 3 单
SELECT c.[CustomerId], c.[Name], t.[OrderId], t.[TotalAmount]
FROM [Customer] AS c
OUTER APPLY (SELECT TOP (3) o.[OrderId], o.[TotalAmount]
             FROM [Order] AS o
             WHERE o.[CustomerId] = c.[CustomerId]   -- 引用左表列：普通 JOIN 的子查询做不到
             ORDER BY o.[CreatedAt] DESC) AS t;      -- OUTER 保证左表行不因无单而消失
```

## 12. `WHERE` 谓词全家：`IN` / `BETWEEN` / `LIKE` / `IS NULL` / `EXISTS` 的写法边界

`WHERE` 后面是**谓词（结果为 TRUE/FALSE/UNKNOWN 的表达式）**，只有 TRUE 的行留下。关键字分工：`=`/`<>`/`>`/`>=`/`<`/`<=` 做比较（`<>` 是标准写法，`!=` 是 T-SQL 扩展）；`AND`/`OR`/`NOT` 连接（AND 优先级高于 OR，多条件必须加括号，否则筛选范围完全变样）；`IN (值列表)` 等价于多个 `OR =`；`BETWEEN a AND b` 是**闭区间**且包含边界，`DATETIME` 列上用 `BETWEEN '20260101' AND '20260131'` 会漏掉 1 月 31 日 00:00 之后的数据，正确写法是半开区间 `>= '20260101' AND < '20260201'`；`IS NULL` / `IS NOT NULL` 是判空唯一正确写法（`= NULL` 结果恒为 UNKNOWN，一行都不返回）；`EXISTS (子查询)` 只判断子查询是否返回行，比 `IN` 更适合大表关联。

`LIKE '模式'` 的通配符是 `%`（任意长度含 0）和 `_`（单个字符），`[abc]` 字符类、`[^abc]` 否定类，`ESCAPE '\'` 指定转义符来查找字面量 `%` 或 `_`。关键性能结论：**前缀匹配 `LIKE N'SO-2026%'` 是 SARGable 的（能用索引 seek），前导通配 `LIKE N'%0001'` 必然全表扫描**，因为 B+树按前缀排序，无法从未知前缀起查。`NOT IN` 与子查询搭配时有著名的 NULL 陷阱：只要子查询结果里含一个 NULL，`NOT IN` 对整个列表的求值变成 UNKNOWN，返回**空集**（不是「不匹配的行」）；用 `NOT EXISTS` 或 `LEFT JOIN ... IS NULL` 可规避。`EXISTS` 子查询里写 `SELECT 1` 是惯例，因为引擎只需要判断行是否存在，不取具体列。

`IN` 列表长度有上限（SQL Server 对 `IN` 值列表有表达式复杂度限制，大量值应改用表值参数/临时表 + `JOIN`），且与 `EXISTS` 的选型边界是：`IN` 适合**静态小列表**（`Status IN (0,1,2)`，可读性好、参数嗅探稳定），`EXISTS` 适合**关联子查询**（外层行驱动内层，内层联接列有索引时可走 seek），`JOIN` 适合**需要取右表列**或需要去重明确的场景。三者的执行计划常常被优化器改写成相同形状，但写法决定了 NULL 语义和可读性——`(0,1,2)` 这种列表一眼能审查，嵌套三层 `EXISTS` 不能。

```sql
DECLARE @from DATE = '20260101', @to DATE = '20260201';

SELECT [OrderId], [OrderNo], [Status], [CreatedAt], [TotalAmount]
FROM [Order]
WHERE [IsDeleted] = 0
  AND ([Status] IN (0, 1) OR ([Status] = 2 AND [TotalAmount] >= 1000.00))  -- 括号显式定优先级
  AND [CreatedAt] >= @from AND [CreatedAt] < @to;   -- 半开区间：覆盖整个 1 月含 1/31 全天
-- 反例：AND [CreatedAt] BETWEEN '20260101' AND '20260131'  → 漏掉 1/31 00:00:00.003 之后的行

-- LIKE 的四种形状与 SARGable 结论
SELECT [OrderNo] FROM [Order] WHERE [OrderNo] LIKE N'SO-2026%';       -- 前缀匹配，可走索引 Seek
SELECT [OrderNo] FROM [Order] WHERE [OrderNo] LIKE N'%-0001';         -- 前导通配，必然 Scan
SELECT [OrderNo] FROM [Order] WHERE [OrderNo] LIKE N'SO-2026____-____'; -- _ 精确占位
SELECT [OrderNo] FROM [Order] WHERE [Remark] LIKE N'100\%' ESCAPE '\';  -- ESCAPE 查字面量 %
-- 反例：WHERE [OrderNo] LIKE '%' + @kw + '%' 高频查询应改用全文检索或额外倒排结构

-- EXISTS：关联子查询，内层联接列有索引时走 Seek
SELECT c.[CustomerId], c.[Name]
FROM [Customer] AS c
WHERE EXISTS (SELECT 1 FROM [Order] AS o
              WHERE o.[CustomerId] = c.[CustomerId] AND o.[Status] = 1);

-- NOT IN 的 NULL 陷阱：子查询含 NULL 时整体返回空集
-- SELECT * FROM [Customer] WHERE [CustomerId] NOT IN
--       (SELECT [CustomerId] FROM [Blacklist]);   -- Blacklist.CustomerId 可空且有 NULL → 0 行
SELECT c.[CustomerId], c.[Name]
FROM [Customer] AS c
WHERE NOT EXISTS (SELECT 1 FROM [Blacklist] AS b
                  WHERE b.[CustomerId] = c.[CustomerId]);   -- 正确写法：NULL 不影响 EXISTS 判定

-- IS NULL / IS NOT NULL 与三值逻辑
SELECT COUNT(*) AS NullRemark FROM [Order] WHERE [Remark] IS NULL;
-- SELECT COUNT(*) FROM [Order] WHERE [Remark] = NULL;   -- 恒为 UNKNOWN → 0，且不报错
```

## 13. `GROUP BY` 与聚合函数：`COUNT(*)` / `COUNT(列)` / `GROUPING SETS` 的差别

`GROUP BY 列1, 列2` 把 `WHERE` 之后的行按分组键的**组合值**压成一行，之后 `SELECT` 里每一列要么出现在分组键里，要么被聚合函数包住。常用聚合：`COUNT(*)` 计行数（含 NULL 行）、`COUNT(列)` 只计该列**非 NULL** 的行、`COUNT(DISTINCT 列)` 去重计数、`SUM`/`AVG`/`MIN`/`MAX`。除 `COUNT(*)` 外，所有聚合都**忽略 NULL**：`AVG` 的分母是非 NULL 行数而不是总行数，这会让「平均分」与业务口径不一致；`SUM` 对空组返回 NULL（不是 0），所以报表里要写 `ISNULL(SUM(...), 0.00)`。`AVG` 对 `INT` 列返回 `INT`（截断小数），要 `AVG(CAST(x AS DECIMAL(18,2)))` 才得到小数。`MIN`/`MAX` 可用于日期和字符串（按排序规则比较），`SUM` 只能用于数值。

`GROUPING SETS` / `ROLLUP` / `CUBE` 是「一次扫描出多种分组层级」的写法：`GROUP BY ROLLUP (a, b)` 生成 `(a,b)`、`(a)`、`()` 三种层级（小计 + 总计），`CUBE (a,b)` 生成全部组合 `(a,b)`、`(a)`、`(b)`、`()`，`GROUPING SETS ((a,b),(a),())` 则精确列出想要的层级。`GROUPING(列)` 函数返回 1/0，用来区分「这一行的 NULL 是 ROLLUP 生成的小计占位」还是「数据本身就是 NULL」——不用它，报表里会分不清「总计」和「分组键为空的那组」。

物理实现上聚合有 **Stream Aggregate**（输入已按分组键有序，流式逐组输出，内存 O(1) 组大小，常配索引或 Sort）与 **Hash Aggregate**（建哈希表，输入无需有序，内存与组数成正比，组数极大时会溢出到 tempdb）。所以 `GROUP BY` 的列顺序若与现有索引键顺序一致，可能省掉一次 Sort；而 `GROUP BY` 一个高基数列（如 `OrderId`）会产生几乎与行数相等的组数，代价接近全表扫描加哈希构建。与 TS 里 `reduce` 的差别：SQL 聚合在引擎内按集合处理，不保证组内行序；`STRING_AGG` 要显式 `WITHIN GROUP (ORDER BY ...)` 才能定序。

```sql
-- 1) 基础分组 + COUNT 两种写法的差别
SELECT [CustomerId],
       COUNT(*)            AS OrderCount,        -- 全部行数
       COUNT([PaidAmount]) AS PaidCount,        -- PaidAmount 非 NULL 的行数（NOT NULL 列时与上行相同）
       COUNT(DISTINCT [Status]) AS StatusKinds, -- 去重计数
       ISNULL(SUM([TotalAmount]), 0.00) AS TotalAmount,  -- 空组 SUM 为 NULL，兜 0
       AVG(CAST([TotalAmount] AS DECIMAL(18,2))) AS AvgAmount,  -- 已是 decimal，避免 INT 截断
       MIN([CreatedAt]) AS FirstOrderAt, MAX([CreatedAt]) AS LastOrderAt
FROM [Order]
WHERE [IsDeleted] = 0
GROUP BY [CustomerId]
HAVING COUNT(*) >= 2;

-- 2) ROLLUP：一次扫描出「客户×状态小计 + 客户小计 + 总计」
SELECT [CustomerId], [Status],
       GROUPING([CustomerId]) AS IsTotalRow,   -- 1 = ROLLUP 生成的占位 NULL
       GROUPING([Status])     AS IsSubtotalRow,
       SUM([TotalAmount]) AS Amount
FROM [Order]
GROUP BY ROLLUP ([CustomerId], [Status])
ORDER BY GROUPING([CustomerId]), [CustomerId], GROUPING([Status]), [Status];

-- 3) GROUPING SETS：只要指定层级，不要 CUBE 的全组合
SELECT [CustomerId], [Status], SUM([TotalAmount]) AS Amount
FROM [Order]
GROUP BY GROUPING SETS (([CustomerId], [Status]), ([CustomerId]), ());

-- 4) STRING_AGG：组内拼接，顺序必须显式给（SQL Server 2017+）
SELECT [CustomerId],
       STRING_AGG([OrderNo], N',') WITHIN GROUP (ORDER BY [CreatedAt] DESC) AS RecentOrderNos
FROM [Order]
GROUP BY [CustomerId];

-- 5) 反例
-- SELECT [CustomerId], [OrderNo], COUNT(*) FROM [Order] GROUP BY [CustomerId];  -- 8120 列不在分组/聚合中
-- SELECT [CustomerId], SUM([TotalAmount]) FROM [Order] WHERE SUM([TotalAmount]) > 0 GROUP BY [CustomerId];
--   → 147 聚合不能出现在 WHERE，必须 HAVING
```

## 14. `HAVING` vs `WHERE`：为什么聚合过滤只能写在分组之后

`WHERE` 与 `HAVING` 都做「过滤」，但作用对象完全不同：`WHERE` 过滤的是**分组前的原始行**，发生在 `FROM/JOIN` 之后、`GROUP BY` 之前；`HAVING` 过滤的是**分组后的组**，发生在 `GROUP BY` 之后。因此 `WHERE` 里不能出现聚合函数（报 147），`HAVING` 里可以；`WHERE` 里不能引用 `SELECT` 别名（报 207），`HAVING` 里同样不能（别名在更后面产生），要重复写完整表达式或用 CTE/派生表先算好。

选型有一条很实用的性能规则：**能用 `WHERE` 的条件绝不放到 `HAVING`**。因为 `WHERE` 越早过滤，参与分组与哈希聚合的行数越少；把 `o.IsDeleted = 0` 写在 `HAVING` 里，引擎得先把所有已删除订单也分组聚合一遍再丢掉，白白多算。只有当条件本身依赖聚合结果（`COUNT(*) > 5`、`SUM(...) BETWEEN ...`）时才必须用 `HAVING`。另外 `HAVING` 里写非聚合列时必须该列在 `GROUP BY` 中，否则同样 8120。

一个常见混淆：`WHERE` 里对可空列做 `= 值` 会**同时排除 NULL 行**（因为 UNKNOWN 不留下），而 `HAVING` 里对聚合结果做比较时，聚合已经忽略 NULL，两者语义口径不同，报表对不上数时优先查这一层。与 TS/JS 的差别：`array.filter()` 可以链式调多次且顺序由你定，SQL 的过滤层级是固定的两个位置，不能「先按聚合结果过滤再分组」。

```sql
-- 正确分工：行级条件放 WHERE（早过滤），组级条件放 HAVING
SELECT [CustomerId], COUNT(*) AS OrderCount, SUM([TotalAmount]) AS Amount
FROM [Order]
WHERE [IsDeleted] = 0                       -- ① 先剔行：减少进入分组的行数
  AND [CreatedAt] >= '20260101'
GROUP BY [CustomerId]                       -- ② 分组
HAVING COUNT(*) >= 3                        -- ③ 组级：依赖聚合，只能放这里
   AND SUM([TotalAmount]) > 500.00
ORDER BY Amount DESC;

-- 反例：把行级条件下放到 HAVING，语义仍对但代价高得多
-- SELECT [CustomerId], COUNT(*) FROM [Order] GROUP BY [CustomerId]
-- HAVING [IsDeleted] = 0;   -- 8120：非聚合列未分组；且即使合法也要先全量分组

-- 别名不能在 HAVING 用，两种改法
-- 改法 A：重复表达式（简单场景）
SELECT [CustomerId], SUM([TotalAmount]) AS Amount
FROM [Order] GROUP BY [CustomerId]
HAVING SUM([TotalAmount]) > 500.00;         -- 不能写 HAVING Amount > 500.00 → 207
-- 改法 B：CTE 先算，外层用普通 WHERE 过滤聚合结果
WITH Totals AS (
    SELECT [CustomerId], SUM([TotalAmount]) AS Amount FROM [Order] GROUP BY [CustomerId]
)
SELECT [CustomerId], [Amount] FROM Totals WHERE [Amount] > 500.00;  -- 外层是新的 SELECT，WHERE 合法

-- NULL 口径差异示例：AVG 忽略 NULL，WHERE = 排除 NULL
SELECT COUNT(*) AS AllRows, COUNT([Remark]) AS NonNullRemark,
       AVG(CAST([TotalAmount] AS DECIMAL(18,2))) AS AvgOfAll   -- TotalAmount NOT NULL 时无差异
FROM [Order];
```

## 15. `ORDER BY` / `ASC` / `DESC` / `TOP` / `OFFSET FETCH`：分页与稳定排序

`ORDER BY 表达式 [ASC|DESC], ...` 是**唯一**保证结果顺序的子句；`ASC` 是默认值。SQL Server 没有 `NULLS FIRST/LAST` 语法（PostgreSQL/Oracle 有），NULL 在升序时排最前、降序时排最后，想控制就用 `ORDER BY CASE WHEN 列 IS NULL THEN 1 ELSE 0 END, 列`。`ORDER BY` 里可以写 `SELECT` 别名、表达式、列序号（`ORDER BY 2` 指第 2 列，可读性差，公司禁用），以及 `COLLATE` 指定排序规则。若 `SELECT DISTINCT` 或 `GROUP BY`/`UNION` 存在，`ORDER BY` 的表达式必须能从选择列表推导出来（否则报 145/104）。

`TOP (n) [PERCENT] [WITH TIES]` 与 `OFFSET n ROWS FETCH NEXT m ROWS ONLY` 是两种取子集的写法。`TOP` 在 `ORDER BY` 之后计算，所以 `TOP (10) ... ORDER BY Amount DESC` 才是「金额前 10」；`WITH TIES` 会把与第 n 名并列的行也带上（结果可能超过 n 行），`PERCENT` 按百分比取（向上取整）。`OFFSET/FETCH` 是标准 SQL 分页写法，**必须配 `ORDER BY`**（否则报 11104），`OFFSET` 行数可以是变量或表达式，`FETCH NEXT` 也可用变量；不写 `FETCH` 时表示「跳过前 n 行后全取」。

分页的关键陷阱是**不稳定排序**：若 `ORDER BY` 的键有重复值（`CreatedAt` 大量相同），引擎不保证两次查询返回相同顺序，翻页时会出现「第 1 页出现过的行在第 2 页又出现」或漏行。修法是给 `ORDER BY` 追加唯一 tie-breaker（通常是主键）：`ORDER BY CreatedAt DESC, OrderId DESC`。另一个性能点：`OFFSET 100000 ROWS FETCH NEXT 20 ROWS ONLY` 引擎仍需**逻辑上跳过前 10 万行**（按键扫描/索引跳过），深分页会越来越慢；公司里大数据量用 **keyset pagination**（记住上一页最后一行的排序键，下一页用 `WHERE (CreatedAt, OrderId) < (上一页值)` 形式，SQL Server 用 `AND` 组合比较）代替 `OFFSET`。

```sql
DECLARE @pageSize INT = 20, @pageIndex INT = 3;   -- 0 基页号

-- 1) 标准分页：ORDER BY 必须写，且带唯一 tie-breaker 保证稳定
SELECT [OrderId], [OrderNo], [CreatedAt], [TotalAmount]
FROM [Order]
WHERE [IsDeleted] = 0
ORDER BY [CreatedAt] DESC, [OrderId] DESC        -- OrderId 兜底，避免相同时间乱序
OFFSET @pageIndex * @pageSize ROWS
FETCH NEXT @pageSize ROWS ONLY;

-- 2) TOP 的三种形态
SELECT TOP (10) [OrderId], [TotalAmount] FROM [Order] ORDER BY [TotalAmount] DESC;       -- 前 10
SELECT TOP (10) WITH TIES [OrderId], [TotalAmount] FROM [Order] ORDER BY [TotalAmount] DESC; -- 并列全带
SELECT TOP (1) PERCENT [OrderId] FROM [Order] ORDER BY [CreatedAt] DESC;                -- 百分比

-- 3) keyset pagination（深分页替代方案）：记住上一页最后一行
DECLARE @lastCreatedAt DATETIME2(3) = '20261220 10:00:00.000', @lastOrderId INT = 8800;
SELECT TOP (@pageSize) [OrderId], [OrderNo], [CreatedAt], [TotalAmount]
FROM [Order]
WHERE [IsDeleted] = 0
  AND ([CreatedAt] < @lastCreatedAt
       OR ([CreatedAt] = @lastCreatedAt AND [OrderId] < @lastOrderId))  -- 复合键「小于上一页末行」
ORDER BY [CreatedAt] DESC, [OrderId] DESC;      -- 走索引 Seek，不随页码变慢

-- 4) NULL 排序位置的控制（SQL Server 无 NULLS FIRST/LAST）
SELECT [OrderId], [PaidAt] FROM [Order]
ORDER BY CASE WHEN [PaidAt] IS NULL THEN 1 ELSE 0 END, [PaidAt] DESC;  -- 非空在前

-- 5) 反例
-- SELECT TOP (10) [OrderId] FROM [Order];                     -- 无 ORDER BY：任取 10 行
-- SELECT [OrderId] FROM [Order] OFFSET 20 ROWS FETCH NEXT 10 ROWS ONLY;  -- 11104 缺 ORDER BY
-- SELECT DISTINCT [CustomerId] FROM [Order] ORDER BY [TotalAmount];      -- 145 排序列不在选择列表
```

## 16. `DISTINCT` / `UNION` / `UNION ALL` / `EXCEPT` / `INTERSECT`：集合运算的写法与代价

`SELECT DISTINCT 列...` 对**整个选择列表的组合**去重，不是只对第一列；它逻辑上在 `SELECT` 之后、`ORDER BY` 之前执行，物理上常由 Hash Aggregate 或 Sort Distinct 实现，因此大结果集上的 `DISTINCT` 会引入一次排序/哈希甚至 tempdb 溢出。很多「多加个 DISTINCT 就变慢」的查询，根因是 `JOIN` 一对多产生了重复行，正确做法是修 `JOIN` 条件或改 `EXISTS`，而不是用 `DISTINCT` 把重复盖掉——掩盖问题的同时付出全量去重代价。

`UNION` / `UNION ALL` / `EXCEPT` / `INTERSECT` 是**集合运算符**，要求上下两段 `SELECT` 的列数相同、对应列类型可隐式转换，结果列名取第一段的名字，`ORDER BY` 只能写在**最后一段之后**（作用于整体结果）。`UNION` 会去重（等价于 `UNION ALL` + `DISTINCT`），`UNION ALL` 不去重、直接串接，性能差别很大：确定两段不会重叠时（如按状态分区、按月份分表）一律用 `UNION ALL`。`EXCEPT` 返回「在左不在右」的差异行（自动去重），`INTERSECT` 返回交集（自动去重），两者都是**基于整个行值且 NULL 视为相等**的比较，这点与 `WHERE ... <> ...` 的三值逻辑不同——`EXCEPT` 里两个 NULL 行会被判为相同而抵消。

优先级上 `INTERSECT` 高于 `EXCEPT`/`UNION`，多运算符混用应加括号明确。与 LINQ/TS 的对应关系（只说差异）：LINQ 的 `Distinct()` 用默认相等比较器，SQL 的 `DISTINCT` 用列类型与排序规则比较（字符串尾随空格、`COLLATE` 大小写敏感与否都会影响是否算重复）；JS `Set` 用 SameValueZero，`NaN` 与自身相等，而 SQL 里没有 NaN，只有 NULL 与三值逻辑，语义不能照搬。

```sql
-- 1) DISTINCT 作用于整行组合
SELECT DISTINCT [CustomerId], [Status] FROM [Order];   -- (客户,状态) 组合去重
-- 反例：用 DISTINCT 掩盖 JOIN 一对多产生的重复
-- SELECT DISTINCT o.[OrderId] FROM [Order] o JOIN [OrderDetail] od ON od.[OrderId] = o.[OrderId];
-- 正解：不需要明细列时改用 EXISTS
SELECT o.[OrderId] FROM [Order] AS o
WHERE EXISTS (SELECT 1 FROM [OrderDetail] AS od WHERE od.[OrderId] = o.[OrderId]);

-- 2) UNION ALL 合并两段确定不重叠的数据（归档 + 在线）
SELECT [OrderId], [OrderNo], [TotalAmount] FROM [Order] WHERE [IsDeleted] = 0
UNION ALL
SELECT [OrderId], [OrderNo], [TotalAmount] FROM [OrderArchive] WHERE [IsDeleted] = 0
ORDER BY [OrderId];                              -- ORDER BY 只能放最后，作用于整体

-- 3) UNION 会全量去重，等价于 UNION ALL + DISTINCT
SELECT [CustomerId] FROM [Order] WHERE [Status] = 1
UNION
SELECT [CustomerId] FROM [Order] WHERE [Status] = 2;

-- 4) EXCEPT：找出「有订单但从未付款」的客户（自动去重，NULL 视为相等）
SELECT [CustomerId] FROM [Order]
EXCEPT
SELECT [CustomerId] FROM [Payment] WHERE [Success] = 1;

-- 5) INTERSECT：同时满足两个条件的客户
SELECT [CustomerId] FROM [Order] WHERE [Status] = 1
INTERSECT
SELECT [CustomerId] FROM [Order] WHERE [TotalAmount] >= 1000.00;

-- 6) 反例：列数/类型不一致、ORDER BY 位置错
-- SELECT [OrderId], [OrderNo] FROM [Order] UNION ALL SELECT [OrderId] FROM [OrderArchive];  -- 205 列数不等
-- SELECT [OrderId] FROM [Order] ORDER BY [OrderId] UNION ALL SELECT [OrderId] FROM [OrderArchive]; -- 156 语法错
```

## 17. `CASE WHEN` / `IIF` / `ISNULL` / `COALESCE` / `NULLIF`：表达式分支与 NULL 兜底

`CASE` 有两种形式：**简单 CASE**（`CASE 列 WHEN 值1 THEN 结果1 ... [ELSE 结果] END`，只能做等值比较）和**搜索 CASE**（`CASE WHEN 布尔表达式 THEN 结果 ... END`，能做任意条件，公司里绝大多数用这个）。`CASE` 是**表达式**不是语句：返回一个标量值，可以出现在 `SELECT`、`WHERE`、`ORDER BY`、`GROUP BY`、`UPDATE SET`、`CHECK` 约束里；所有分支的返回类型必须可隐式转换，转换按 **数据类型优先级**（`datetime` > `decimal` > `int` > `nvarchar` > `varchar` 等）取最高优先级，混合 `int` 与 `nvarchar` 分支会报 245 转换失败。没写 `ELSE` 时无命中返回 NULL——这是明确的失败值，写报表时容易被忽略。`CASE` 按分支顺序**短路求值**，但聚合函数作为分支时可能仍被提前计算，不要依赖它避开除零。

`IIF(条件, 真值, 假值)` 是 `CASE WHEN` 的语法糖（SQL Server 2012+），可读性见仁见智，嵌套两层以上应改回 `CASE`。`ISNULL(表达式, 替代值)` 是 T-SQL 函数，只有两个参数，结果类型**取第一个参数的类型**（`ISNULL(@intCol, 9999)` 若 `@intCol` 是 `smallint`，替代值会被截断到 `smallint` 范围）；`COALESCE(表达式1, 表达式2, ...)` 是标准 SQL，参数可多个，返回第一个非 NULL，结果类型按所有参数的数据类型优先级决定，等价于一个搜索 `CASE` 但更简洁。`NULLIF(a, b)` 在 `a = b` 时返回 NULL、否则返回 `a`，最经典用途是**避免除零**：`SUM(x) / NULLIF(COUNT(*), 0)`，除数为 NULL 时整个表达式为 NULL 而不是报 8134 除零错误——用明确结果代替异常，正是公司代码要的失败语义。

与 C# 的差别：C# 的 `??` / `?.` 只处理 `null`，SQL 的 NULL 参与**三值逻辑**，比较、布尔连接、`NOT IN` 都会被 UNKNOWN 污染；`ISNULL` 相当于 `??` 但类型规则不同，`CASE` 相当于三元/switch 表达式但分支返回类型由引擎统一。TS 里 `??` 只兜 `null/undefined`，`||` 还会兜 0/空串，SQL 里没有「假值」概念，0 和空串都是正常值，只有 NULL 需要兜。

```sql
-- 1) 搜索 CASE：状态转文案 + 金额分档，ELSE 明确兜底
SELECT [OrderId],
       CASE WHEN [Status] = 0 THEN N'待付款'
            WHEN [Status] = 1 THEN N'已付款'
            WHEN [Status] = 2 THEN N'已发货'
            WHEN [Status] = 3 THEN N'已完成'
            ELSE N'未知状态' END AS StatusText,
       CASE WHEN [TotalAmount] >= 1000.00 THEN N'大单'
            WHEN [TotalAmount] >= 100.00  THEN N'常规'
            ELSE N'小额' END AS AmountLevel
FROM [Order];

-- 2) 简单 CASE 只能等值；IIF 是 CASE 的糖
SELECT [OrderId], CASE [Status] WHEN 0 THEN N'待付款' ELSE N'其他' END AS T1,
       IIF([IsDeleted] = 0, N'有效', N'已删') AS T2
FROM [Order];

-- 3) CASE 用在 ORDER BY / UPDATE SET / 条件聚合
SELECT [CustomerId],
       SUM(CASE WHEN [Status] = 1 THEN [TotalAmount] ELSE 0.00 END) AS PaidAmount,  -- 条件聚合
       COUNT(CASE WHEN [Status] = 0 THEN 1 END) AS PendingCount      -- CASE 无 ELSE 返回 NULL，COUNT 忽略
FROM [Order] GROUP BY [CustomerId];
UPDATE [Order] SET [Status] = CASE WHEN [PaidAmount] >= [TotalAmount] THEN 1 ELSE [Status] END
WHERE [Status] = 0;

-- 4) ISNULL / COALESCE / NULLIF 的分工
SELECT ISNULL([Remark], N'') AS Remark1,                  -- 结果类型是 Remark 的 nvarchar(500)
       COALESCE([Remark], [OrderNo], N'') AS Remark2,     -- 多参数，类型按优先级统一
       SUM([TotalAmount]) / NULLIF(COUNT(*), 0) AS AvgAmount  -- 空组不报 8134，返回 NULL
FROM [Order] GROUP BY [Remark], [OrderNo];

-- 5) 分支类型不一致导致 245（明确失败值：语句报错，不返回部分结果）
-- SELECT CASE WHEN [Status] = 0 THEN 1 ELSE N'一' END FROM [Order];  -- int 与 nvarchar，优先级取 int → 转换失败

-- 6) 无 ELSE 的 CASE 返回 NULL，WHERE 里不会留下
SELECT [OrderId] FROM [Order]
WHERE (CASE WHEN [Status] = 1 THEN 1 END) = 1;   -- 其余行 CASE 得 NULL，= 1 为 UNKNOWN，被过滤
```

## 18. `CAST` / `CONVERT` / `TRY_CAST` / `TRY_CONVERT` / `PARSE`：转换写法的失败结果

`CAST(表达式 AS 类型[(精度)])` 是标准 SQL 转换，`CONVERT(类型[(长度)], 表达式 [, style])` 是 T-SQL 扩展，多出的 `style` 参数专门控制**日期/字符串与数值的格式**（如 `CONVERT(VARCHAR(10), GETDATE(), 23)` 得 `YYYY-MM-DD`，`style 112` 得 `YYYYMMDD`，`126` 是 ISO8601）。写报表、导出、拼接单号时 `CONVERT` 的 style 无可替代；纯类型转换用 `CAST` 更贴近标准、更易迁移。

`TRY_CAST` / `TRY_CONVERT` / `TRY_PARSE`（2012+）是「失败给明确值」的一族：转换不了时**返回 NULL 而不是抛 245/241/8115 错误**，正好用于导入脏数据的场景——`WHERE TRY_CAST(Col AS INT) IS NULL` 一把筛出坏行，`INSERT ... SELECT TRY_CAST(...)` 让坏行落成 NULL 再统一处理，不需要 `TRY...CATCH` 或正则预处理。`PARSE` / `TRY_PARSE` 依赖 .NET 文化（culture），比 `CONVERT` 慢得多，且只做字符串→日期/数值，公司里基本不用，除非明确要按 `en-US` 等文化解析。

隐式转换是性能陷阱的重灾区：当比较两侧类型不同时，SQL Server 按**数据类型优先级**把低优先级一侧转换到高优先级一侧。若被转换的是**列**而不是参数（例如 `nvarchar` 列与 `int` 参数比较，`nvarchar` 优先级低于 `int`... 实际 `int` 高于 `nvarchar`），列上套了隐式 `CONVERT` 会让索引 Seek 变 Scan。同理 `.NET` 里 `nvarchar` 参数默认情况下 EF Core 映射为 `nvarchar`，与 `varchar` 列比较也会触发列侧转换。写法上的对策：参数/字面量类型与列类型一致，字符串加 `N` 前缀匹配 `nvarchar`，日期用 `'YYYYMMDD'` 无分隔符形式避免受 `DATEFORMAT` 影响。

```sql
-- 1) CAST / CONVERT 与 style 的常用形状
SELECT CAST(123 AS DECIMAL(18,2)) AS D,
       CAST('20261221' AS DATE) AS Dt,
       CONVERT(VARCHAR(10), SYSDATETIME(), 23)  AS IsoDate,     -- 2026-12-21
       CONVERT(VARCHAR(8),  SYSDATETIME(), 112) AS CompactDate, -- 20261221
       CONVERT(VARCHAR(30), SYSDATETIME(), 126) AS Iso8601;     -- 2026-12-21T22:47:06.

-- 2) TRY_ 家族：脏数据导入给明确结果而不是抛异常
DECLARE @raw TABLE ([AmountText] NVARCHAR(50), [DateText] NVARCHAR(50));
INSERT INTO @raw VALUES (N'268.50', N'20261221'), (N'abc', N'bad'), (N'99.00', N'20261222');
SELECT [AmountText],
       TRY_CAST([AmountText] AS DECIMAL(18,2)) AS Amount,   -- 'abc' → NULL，不报 8114/245
       TRY_CONVERT(DATE, [DateText], 112)      AS Dt        -- 'bad' → NULL
FROM @raw
WHERE TRY_CAST([AmountText] AS DECIMAL(18,2)) IS NOT NULL;  -- 只留下能转的行

-- 3) 反例：裸 CAST 遇到坏数据整条语句失败（明确错误号）
-- SELECT CAST([AmountText] AS DECIMAL(18,2)) FROM @raw;   -- 8114 转换 nvarchar 到 numeric 失败

-- 4) 隐式转换让索引失效：列侧被 CONVERT 包住
-- 列 [OrderNo] 是 nvarchar(32)，参数写成 int 或用错前缀都可能触发列侧转换
DECLARE @kw NVARCHAR(32) = N'SO-20261221-0001';   -- N 前缀与列类型一致
SELECT [OrderId] FROM [Order] WHERE [OrderNo] = @kw;          -- 可走 Seek
-- SELECT [OrderId] FROM [Order] WHERE [OrderNo] = 12345;     -- 列侧隐式转 int，索引失效
-- SELECT [OrderId] FROM [Order] WHERE LEFT([OrderNo], 10) = N'SO-2026122';  -- 列上套函数同样失效

-- 5) 长度截断也是明确失败值
-- SELECT CAST(N'这是一段很长的备注...' AS NVARCHAR(5));  -- 静默截断为 5 字符（CAST/CONVERT 到短类型）
-- INSERT INTO [Order] ([OrderNo], ...) VALUES (REPLICATE(N'X', 40), ...);  -- 8152/2628 语句被拒
```

## 19. 常用函数写法：日期、字符串、`STRING_AGG` / `STRING_SPLIT` 的关键字含义

日期族： `GETDATE()` 返回 `datetime`（精度约 3.33ms），`SYSDATETIME()` 返回 `datetime2(7)`（更高精度），`SYSUTCDATETIME()` 返回 UTC，公司里新表用 `DATETIME2(3)` 配 `SYSDATETIME()`。`DATEADD(单位, 数值, 日期)` 做加减（单位关键字 `DAY`/`MONTH`/`YEAR`/`HOUR`/`MINUTE`/`SECOND`/`WEEK` 等，不能写成字符串常量的动态形式），`DATEDIFF(单位, 开始, 结束)` 返回跨越的**单位边界数**而不是精确时长（`DATEDIFF(DAY, '23:59', '00:01')` 跨一天返回 1），`DATEDIFF_BIG` 用于大跨度，`EOMONTH` 取月末，`DATEPART`/`DATENAME` 取部分，`FORMAT` 按 .NET 格式串输出但**很慢**（CLR 调用，逐行开销），报表里应改用 `CONVERT` 的 style。

字符串族：`LEN` 忽略尾随空格、`DATALENGTH` 返回字节数（`nvarchar` 是字符数×2），`LEFT/RIGHT/SUBSTRING(列, 起点, 长度)` 起点从 1 开始（这与 JS 的 0 基、负数索引完全不同），`CHARINDEX(子串, 列)` 返回 1 基位置、找不到返回 **0**（不是 -1，与 JS `indexOf` 相反），`PATINDEX('%模式%', 列)` 支持通配符，`REPLACE`/`STUFF`/`TRIM`/`LTRIM`/`RTRIM`/`UPPER`/`LOWER`/`REPLICATE`/`CONCAT`（`CONCAT` 把 NULL 当空串处理，而 `+` 拼接遇 NULL 整串为 NULL——这是明确的语义差别）。`STRING_AGG(列, 分隔符) WITHIN GROUP (ORDER BY ...)` 组内拼接（2017+，兼容级别 110+），`STRING_SPLIT(串, 分隔符)` 把串拆成表（返回 `value` 列，2016+，2022 起支持 `enable_ordinal` 参数返回序号）。

比较语义再强调一次：SQL 字符串比较受**排序规则**影响（`CI` 不区分大小写、`AS` 区分重音、尾随空格在 `=` 比较中被忽略），而 C# 的 `string.Equals` 默认区分大小写且序数/文化比较要显式选；TS 的 `===` 是严格相等不做隐式转换。把前端的「相等」直觉搬到 SQL 会踩不少坑。

```sql
-- 1) 日期：半开区间 + DATEADD，避免在列上套函数（SARGable）
DECLARE @now DATETIME2(3) = SYSDATETIME();
SELECT DATEADD(DAY, -30, @now) AS From30Days,
       DATEADD(MONTH, 1, @now) AS NextMonth,
       EOMONTH(@now) AS MonthEnd,
       DATEDIFF(DAY, '20261201', '20261231') AS DayBoundaryCount,
       CONVERT(VARCHAR(10), @now, 23) AS IsoDate;
SELECT [OrderId] FROM [Order]
WHERE [CreatedAt] >= DATEADD(DAY, -30, @now)    -- 函数作用在参数侧，列侧干净 → 可 Seek
  AND [CreatedAt] < @now;
-- 反例：WHERE DATEDIFF(DAY, [CreatedAt], @now) <= 30  -- 列上套函数 → 索引失效

-- 2) 字符串：1 基、找不到返回 0、CONCAT 与 + 的 NULL 差别
SELECT [OrderNo],
       SUBSTRING([OrderNo], 4, 8) AS DatePart,          -- 起点 1 基
       CHARINDEX(N'-', [OrderNo]) AS FirstDashPos,      -- 找不到返回 0，不是 -1
       LEN([OrderNo]) AS CharLen, DATALENGTH([OrderNo]) AS ByteLen,
       CONCAT([Remark], N'/', [OrderNo]) AS SafeConcat  -- Remark 为 NULL 时当空串
FROM [Order];
-- SELECT [Remark] + N'/' + [OrderNo] FROM [Order];     -- Remark 为 NULL 时整串 NULL

-- 3) STRING_AGG 分组拼接（顺序必须 WITHIN GROUP 显式给）
SELECT [CustomerId],
       STRING_AGG([OrderNo], N',') WITHIN GROUP (ORDER BY [CreatedAt] DESC) AS OrderNos
FROM [Order] GROUP BY [CustomerId];

-- 4) STRING_SPLIT 把前端传来的逗号串拆成表，再 JOIN 查询
DECLARE @ids NVARCHAR(MAX) = N'1001,1002,1003';
SELECT o.[OrderId], o.[OrderNo]
FROM [Order] AS o
JOIN STRING_SPLIT(@ids, N',') AS s ON s.[value] = CAST(o.[OrderId] AS NVARCHAR(32));
-- 注意 CAST 在列侧会失效；更稳的写法是先把 s.value 转成表变量/临时表再 JOIN

-- 5) FORMAT 慢，报表用 CONVERT style 代替
-- SELECT FORMAT([CreatedAt], 'yyyy-MM-dd') FROM [Order];   -- 逐行 CLR 调用，大结果集明显慢
SELECT CONVERT(VARCHAR(10), [CreatedAt], 23) FROM [Order];
```

## 20. 子查询、`WITH` CTE 与递归 CTE：写法形状与作用域

子查询按返回形状分三类：**标量子查询**（返回单列单行，可当值用在 `SELECT`/`WHERE` 里，返回多行报 512）、**列子查询**（单列多行，配 `IN`/`ANY`/`ALL`/`EXISTS`）、**派生表**（多行多列，写在 `FROM` 后必须给别名，否则报 102）。**相关子查询**指内层引用了外层列（`WHERE o.CustomerId = c.CustomerId`），逻辑上对外层每行求值一次；优化器常把它改写成 Join，但写法上仍要意识到它不是「先跑一次内层」。`EXISTS` 里的 `SELECT 1` 与 `SELECT *` 无性能差别（引擎不取列），但 `SELECT 1` 表达意图更清楚。

`WITH CTE名 [(列清单)] AS (SELECT ...) [, 第二个CTE AS (...)] 主语句` 是**公用表表达式**：把一段查询命名，主语句里可多次引用。它不是临时表也不自动物化——优化器通常把 CTE **内联展开**，同一个 CTE 被引用两次可能被执行两次；需要真正只算一次时应先落 `#临时表` 或表变量。CTE 的作用域只有**紧随其后的一条语句**，下一句就不可见了；若不是批处理首句，前面的语句必须以 `;` 结尾（公司里直接写 `;WITH ...` 最保险）。`CREATE VIEW`/`CREATE PROCEDURE` 不能包在 CTE 里用。

递归 CTE 的形状是 `WITH CTE AS (锚点查询 UNION ALL 递归查询引用CTE自身) 主语句 OPTION (MAXRECURSION n)`：锚点给出起点行，递归成员不断引用 CTE 自己向下展开，直到不再产生新行；`MAXRECURSION 0` 表示不限层数（有死循环风险，默认 100，超出报 530）。典型用途是展开 `ParentId` 自引用的层级树、生成连续日期序列。与 TS 的差别：JS 里递归是自己写函数调用栈，SQL 里是由引擎按集合迭代（每次迭代处理一整层），所以「层数」和「每层行数」决定代价，且必须显式设终止条件。

```sql
-- 1) 派生表必须给别名；标量子查询返回多行是明确错误
SELECT o.[OrderId], t.[DetailCount]
FROM [Order] AS o
JOIN (SELECT [OrderId], COUNT(*) AS [DetailCount]   -- 派生表：先聚合到一对一，避免 UPDATE/JOIN 任取一行
      FROM [OrderDetail] GROUP BY [OrderId]) AS t
     ON t.[OrderId] = o.[OrderId];
-- SELECT (SELECT [OrderNo] FROM [Order]) AS X;    -- 512 子查询返回多个值

-- 2) 相关子查询 vs EXISTS 改写
SELECT c.[CustomerId],
       (SELECT COUNT(*) FROM [Order] AS o WHERE o.[CustomerId] = c.[CustomerId]) AS OrderCount
FROM [Customer] AS c;                             -- 相关子查询：逻辑上每客户一次

-- 3) CTE：可多次引用、可链式定义；作用域只有紧跟的一条语句
;WITH PaidOrder AS (
    SELECT [OrderId], [CustomerId], [TotalAmount]
    FROM [Order] WHERE [Status] = 1 AND [IsDeleted] = 0
), CustomerTotal AS (
    SELECT [CustomerId], SUM([TotalAmount]) AS Amount FROM PaidOrder GROUP BY [CustomerId]
)
SELECT c.[CustomerId], c.[Name], ISNULL(ct.Amount, 0.00) AS Amount
FROM [Customer] AS c LEFT JOIN CustomerTotal AS ct ON ct.[CustomerId] = c.[CustomerId]
ORDER BY Amount DESC;                            -- 之后再加 SELECT ... FROM PaidOrder → 208 对象名无效

-- 4) 递归 CTE：展开 ParentId 层级，带路径与层数
;WITH Tree AS (
    SELECT [CategoryId], [ParentId], [Name], 0 AS [Lvl],
           CAST([Name] AS NVARCHAR(1000)) AS [Path]
    FROM [Category] WHERE [ParentId] IS NULL    -- 锚点成员
    UNION ALL
    SELECT c.[CategoryId], c.[ParentId], c.[Name], t.[Lvl] + 1,
           CAST(t.[Path] + N'/' + c.[Name] AS NVARCHAR(1000))
    FROM [Category] AS c JOIN Tree AS t ON c.[ParentId] = t.[CategoryId]  -- 递归成员引用自身
)
SELECT [CategoryId], [Lvl], [Path] FROM Tree ORDER BY [Path]
OPTION (MAXRECURSION 100);                       -- 默认 100 层，超出报 530；0 = 不限（危险）

-- 5) 生成连续日期骨架（递归 CTE 的另一常见用法）
;WITH D AS (
    SELECT CAST('20260101' AS DATE) AS [Day]
    UNION ALL SELECT DATEADD(DAY, 1, [Day]) FROM D WHERE [Day] < '20260131'
)
SELECT [Day] FROM D OPTION (MAXRECURSION 0);
```

## 21. 窗口函数：`OVER` / `PARTITION BY` / `ROW_NUMBER` / `LAG` 的写法体系

窗口函数形状是 `函数() OVER ([PARTITION BY 分区列] [ORDER BY 排序列] [ROWS|RANGE 帧])`。`OVER` 定义「这一行的计算窗口」，`PARTITION BY` 把行集切成互不相干的分区（**不同于 `GROUP BY`：不压缩行数，每行仍返回一行**），`ORDER BY` 决定分区内的顺序（对排名/累计类函数是必需的），`ROWS`/`RANGE` 帧进一步把窗口限制为「前 N 行到当前行」这类滑动区间。`ROWS` 按物理行数、`RANGE` 按排序键值（同值行算同一帧，SQL Server 的 `RANGE` 只支持 `UNBOUNDED`/`CURRENT ROW`），默认帧是 `RANGE BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW`。

函数分四类：**排名**（`ROW_NUMBER` 连续唯一序号、`RANK` 并列跳号 1,1,3、`DENSE_RANK` 并列不跳号 1,1,2、`NTILE(n)` 分桶）、**聚合窗口**（`SUM/COUNT/AVG/MIN/MAX() OVER (...)` 做累计与分区小计，不需要 `GROUP BY`）、**前后行**（`LAG(列, 偏移, 默认值)` / `LEAD` 取前/后一行的值，偏移默认 1，默认值可给明确兜底）、**首尾值**（`FIRST_VALUE` / `LAST_VALUE`，注意 `LAST_VALUE` 要显式写帧否则只看到当前行）。典型公司用法：`ROW_NUMBER() OVER (PARTITION BY 客户 ORDER BY 时间 DESC)` 编号后取 `rn = 1` 得到每客户最新单（去重）、累计销售额、环比（用 `LAG` 取上期值算差额）。

窗口函数在**逻辑执行顺序**上位于 `HAVING` 之后、`DISTINCT` 之前，因此不能直接出现在 `WHERE` 里（报 4108「窗口函数只能出现在 SELECT 或 ORDER BY 子句中」），要过滤窗口结果必须套一层 CTE/派生表再 `WHERE rn = 1`。物理上常由 **Window Spool + Sort/Stream Aggregate** 实现，`PARTITION BY + ORDER BY` 的列若与索引键一致可省一次 Sort，否则大结果集上排序成本显著。与 LINQ 的差别：C# 里 `GroupBy` 会把序列压成分组序列、组内要再 `Select`；SQL 窗口函数把「分区聚合」直接贴回每一行，写出来更紧凑但要注意帧的语义。

```sql
-- 1) ROW_NUMBER 去重：每客户最新一单（必须套 CTE 才能按 rn 过滤）
;WITH Ranked AS (
    SELECT o.[OrderId], o.[CustomerId], o.[CreatedAt], o.[TotalAmount],
           ROW_NUMBER() OVER (PARTITION BY o.[CustomerId] ORDER BY o.[CreatedAt] DESC, o.[OrderId] DESC) AS rn
    FROM [Order] AS o WHERE o.[IsDeleted] = 0
)
SELECT [OrderId], [CustomerId], [TotalAmount] FROM Ranked WHERE rn = 1;
-- 反例：WHERE ROW_NUMBER() OVER (...) = 1 → 4108 窗口函数不能出现在 WHERE

-- 2) 四种排名的差别（并列时）
SELECT [CustomerId], [TotalAmount],
       ROW_NUMBER() OVER (ORDER BY [TotalAmount] DESC) AS rn,
       RANK()       OVER (ORDER BY [TotalAmount] DESC) AS rk,      -- 1,1,3
       DENSE_RANK() OVER (ORDER BY [TotalAmount] DESC) AS dr,      -- 1,1,2
       NTILE(4)     OVER (ORDER BY [TotalAmount] DESC) AS quartile
FROM [Order];

-- 3) 分区累计与滑动帧：ROWS 按物理行，RANGE 按键值
SELECT [OrderId], [CreatedAt], [TotalAmount],
       SUM([TotalAmount]) OVER (PARTITION BY [CustomerId] ORDER BY [CreatedAt]
                                ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS RunningTotal,
       SUM([TotalAmount]) OVER (PARTITION BY [CustomerId] ORDER BY [CreatedAt]
                                ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) AS Last3Total,
       COUNT(*) OVER (PARTITION BY [CustomerId]) AS CustomerOrderCount
FROM [Order];

-- 4) LAG / LEAD 做环比，默认值给明确结果（首行没有上一期）
;WITH Monthly AS (
    SELECT [CustomerId], [MonthStart], SUM([TotalAmount]) AS Amount
    FROM [Order] GROUP BY [CustomerId], [MonthStart]
)
SELECT [CustomerId], [MonthStart], [Amount],
       LAG([Amount], 1, 0.00) OVER (PARTITION BY [CustomerId] ORDER BY [MonthStart]) AS PrevAmount,
       [Amount] - LAG([Amount], 1, 0.00) OVER (PARTITION BY [CustomerId] ORDER BY [MonthStart]) AS Delta
FROM Monthly;

-- 5) LAST_VALUE 的帧陷阱
SELECT [OrderId], [TotalAmount],
       LAST_VALUE([TotalAmount]) OVER (ORDER BY [CreatedAt]
           ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) AS LastAmount  -- 显式全帧才对
FROM [Order];
```

## 22. `CREATE OR ALTER PROCEDURE` / `EXEC` / 参数 / `SET NOCOUNT ON`：把操作封装成可调用对象

`CREATE OR ALTER PROCEDURE [dbo].[名] @参数 类型 [= 默认值] [OUTPUT] AS BEGIN ... END` 里的关键字：`OR ALTER` 让脚本可重复执行（2016 SP1+）；`@参数` 是局部变量式的形参，可给默认值实现可选参数；`OUTPUT` 标记该参数为**输出参数**（调用方也要写 `OUTPUT` 才会收到值）；`AS` 之后是过程体，通常 `BEGIN ... END` 包住；`SET NOCOUNT ON` 放在过程体开头，抑制每条 DML 的「(N 行受影响)」消息——不关掉时客户端/ORM 会把这些消息当成额外结果集，是「DataReader 里有意外结果集」的经典原因。

调用写法 `EXEC [dbo].[名] @参数 = 值, @out = @变量 OUTPUT;` 或简写 `EXEC 名 值1, 值2`（按位置传参，脆弱，公司禁用），`EXECUTE` 是同义词。返回值有两条通道：`RETURN int`（只能返回整数，约定 0 成功、非 0 失败码，适合状态而非数据）与 `OUTPUT` 参数（可返回任意类型）；业务数据在过程体里用 `SELECT` 返回结果集。过程内可以 `BEGIN TRAN`/`TRY...CATCH`，但**不要在过程里随便 COMMIT 掉调用方的事务**（`@@TRANCOUNT` 变化会让外层回滚失败），需要嵌套时用 `SAVE TRAN`。

`CREATE OR ALTER VIEW` / `CREATE FUNCTION`（标量函数与内联表值函数）/ `CREATE TRIGGER` 也是同一批 DDL 关键字。特别提醒：**标量 UDF 在旧版本里逐行调用且阻止并行**，公司里能用内联表值函数或 `CROSS APPLY` 改写就不要用标量函数；视图里不要写 `SELECT *`（表加列时视图不自动刷新，需 `sp_refreshview`，或直接显式列清单）；`CREATE VIEW` 不能带 `ORDER BY`（除非配 `TOP`/`OFFSET`，且即使写了也不保证外层有序）。

```sql
-- 创建：OR ALTER 幂等；OUTPUT 参数；NOCOUNT；TRY/CATCH；RETURN 明确状态
CREATE OR ALTER PROCEDURE [dbo].[usp_PayOrder]
    @OrderId INT,
    @Amount  DECIMAL(18,2),
    @NewStatus TINYINT = 1,               -- 默认值 = 可选参数
    @Affected INT OUTPUT                  -- OUTPUT：调用方也要写 OUTPUT
AS
BEGIN
    SET NOCOUNT ON;                       -- 抑制 (N 行受影响) 消息
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRAN;
        UPDATE [Order]
        SET    [Status] = @NewStatus, [PaidAmount] = @Amount
        WHERE  [OrderId] = @OrderId AND [Status] = 0;
        SET @Affected = @@ROWCOUNT;       -- 明确结果：0 = 未命中/状态已变
        IF @Affected = 0
        BEGIN
            ROLLBACK; RETURN 2;          -- 非 0 状态码，不用异常当流程控制
        END
        INSERT INTO [Payment] ([OrderId], [Amount], [Success], [CreatedAt])
        VALUES (@OrderId, @Amount, 1, SYSDATETIME());
        COMMIT;
        RETURN 0;                        -- 0 = 成功
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK;    -- XACT_STATE：1 可提交 / -1 不可提交只能回滚 / 0 无事务
        SET @Affected = 0;
        RETURN ERROR_NUMBER();           -- 返回明确错误号（547/2627/1205 等）
    END CATCH
END
GO

-- 调用：命名参数 + OUTPUT + 接收 RETURN
DECLARE @rc INT, @n INT = 0;
EXEC @rc = [dbo].[usp_PayOrder] @OrderId = 1001, @Amount = 268.50, @Affected = @n OUTPUT;
SELECT @rc AS ReturnCode, @n AS AffectedRows;

-- 视图与内联表值函数：显式列清单，视图不写 ORDER BY
CREATE OR ALTER VIEW [dbo].[v_ActiveOrder] AS
    SELECT [OrderId], [CustomerId], [TotalAmount], [Status], [CreatedAt]
    FROM [Order] WHERE [IsDeleted] = 0;
GO
CREATE OR ALTER FUNCTION [dbo].[ufn_OrderTotal](@OrderId INT)
RETURNS TABLE AS RETURN
    (SELECT [OrderId], SUM([Quantity] * [UnitPrice]) AS Total
     FROM [OrderDetail] WHERE [OrderId] = @OrderId GROUP BY [OrderId]);
GO
SELECT o.[OrderId], f.[Total]
FROM [Order] AS o CROSS APPLY [dbo].[ufn_OrderTotal](o.[OrderId]) AS f;  -- 表值函数可引用左表列
```

## 23. TCL 事务全家：`BEGIN TRAN` / `COMMIT` / `ROLLBACK` / `SAVE TRAN` / `XACT_ABORT`

`BEGIN TRANSACTION [事务名]`（简写 `BEGIN TRAN`）开启显式事务并把 `@@TRANCOUNT` 加 1；`COMMIT [TRAN]` 减 1，减到 0 时**真正提交**（日志刷写、释放锁）；`ROLLBACK [TRAN]` 把整个事务回滚到最外层起点并把 `@@TRANCOUNT` 归 0（嵌套事务里的 ROLLBACK 会**把所有层一起回滚**，这一点与 C# 的嵌套 `TransactionScope` 直觉不同）；`SAVE TRAN 保存点` 只做标记，配合 `ROLLBACK TRAN 保存点` 可回滚到标记处而不结束整个事务，用于「一批里某条失败不影响其余」。SQL Server 默认 **autocommit**：没有显式 `BEGIN TRAN` 时每条语句自成一个事务并立即提交，这解释了「脚本跑到一半失败，前面几条已经生效」。

`SET XACT_ABORT ON` 让运行时错误（如约束冲突、死锁）**自动回滚整个事务**；OFF（默认）时有些错误只终止当前语句、事务继续，后续 `COMMIT` 会把部分结果提交——这是数据不一致的经典来源，公司事务模板一律 `ON`。`@@TRANCOUNT` 判断嵌套深度，`XACT_STATE()` 判断事务是否可提交（1 活跃可提交、-1 不可提交只能回滚、0 无事务），`TRY...CATCH` 里用 `ERROR_NUMBER()` / `ERROR_MESSAGE()` / `ERROR_SEVERITY()` / `ERROR_STATE()` / `ERROR_LINE()` 取明确错误信息。

事务的**边界选择**是设计问题而非语法问题：事务应覆盖「必须同生共死的最小语句集」，不要包住耗时的外部调用或用户交互；长时间事务持有锁、阻止日志截断、放大死锁窗口。`TRY...CATCH` 配合 `XACT_STATE()` 的标准模板见上节代码：Catch 里先判断再回滚，最后返回错误号给调用方，而不是把异常继续往上抛当作流程控制。与 ADO.NET/EF Core 的对应关系（只说差异）：`SaveChanges()` 本身已在一个事务里包住所有生成的 DML，手写 `BEGIN TRAN` 是为了把「EF 的 SaveChanges + 原生 SQL/多次 SaveChanges」编组到同一事务，需要 `db.Database.BeginTransaction()` 并传给上下文，不能只在 SQL 侧 `BEGIN TRAN` 而让 EF 另开连接。

```sql
-- 标准事务模板：XACT_ABORT + TRY/CATCH + XACT_STATE + 明确返回
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRAN;
    INSERT INTO [Order] ([OrderNo], [CustomerId], [TotalAmount], [Status], [CreatedAt])
    VALUES (N'SO-20261221-0100', 7, 0.00, 0, SYSDATETIME());
    DECLARE @oid INT = SCOPE_IDENTITY();
    INSERT INTO [OrderDetail] ([OrderId], [ProductId], [Quantity], [UnitPrice])
    VALUES (@oid, 101, 2, 59.00), (@oid, 102, 1, 129.90);
    UPDATE [Order] SET [TotalAmount] = 59.00 * 2 + 129.90 WHERE [OrderId] = @oid;
    COMMIT;                              -- @@TRANCOUNT 归 0，日志刷写、锁释放
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK;
    SELECT ERROR_NUMBER() AS ErrNo, ERROR_MESSAGE() AS ErrMsg, ERROR_LINE() AS ErrLine;
END CATCH

-- 嵌套事务与 SAVE TRAN：内层 ROLLBACK 会回滚全部，SAVE 才只回滚一部分
BEGIN TRAN;
  INSERT INTO [OrderLog] ([OrderId], [Action]) VALUES (1, N'开始');
  SAVE TRAN MarkA;
    INSERT INTO [OrderLog] ([OrderId], [Action]) VALUES (1, N'可撤销的步骤');
  ROLLBACK TRAN MarkA;                  -- 只撤销到 MarkA；事务仍活跃
  INSERT INTO [OrderLog] ([OrderId], [Action]) VALUES (1, N'保留的步骤');
COMMIT;

-- @@TRANCOUNT 观察嵌套（BEGIN 加 1，COMMIT 减 1，只有减到 0 才真提交）
SELECT @@TRANCOUNT AS Depth;
-- 反例：BEGIN TRAN; ... 忘 COMMIT → 连接归还池时若未回滚，锁一直持有，业务被阻塞
-- 反例：XACT_ABORT OFF（默认）时某条语句失败但事务继续，后续 COMMIT 提交部分结果
```

## 24. `SET` 会话选项与锁提示：`NOCOUNT` / `IDENTITY_INSERT` / `ISOLATION LEVEL` / `WITH (NOLOCK)`

`SET` 后面接的多数是**会话级选项**，影响当前连接之后所有语句的行为：`SET NOCOUNT ON`（抑制行数消息）、`SET IDENTITY_INSERT 表 ON|OFF`（允许显式写自增列，同时只能一张表为 ON）、`SET XACT_ABORT ON`、`SET ANSI_NULLS ON`（`= NULL` 恒 UNKNOWN，现代默认且不可再关）、`SET QUOTED_IDENTIFIER ON`（双引号当标识符）、`SET DATEFORMAT ymd`、`SET LANGUAGE`、`SET TRANSACTION ISOLATION LEVEL <级别>`。隔离级别关键字有 `READ UNCOMMITTED`、`READ COMMITTED`（默认）、`REPEATABLE READ`、`SERIALIZABLE`、`SNAPSHOT`、`READ COMMITTED SNAPSHOT`（后者是**数据库选项** `ALTER DATABASE ... SET READ_COMMITTED_SNAPSHOT ON`，不是会话 SET）。

`WITH (NOLOCK)` 是**表提示**（等价于 `READUNCOMMITTED`），只作用于该表、该语句，允许脏读：可能读到未提交的数据、重复读同一行或漏行（页拆分时），不是「不加锁的加速开关」；报表类允许近似值的场景才用，涉及金额/状态判断的语句禁用。相关提示：`WITH (UPDLOCK)` 取更新锁防并发改同一行（配合 `HOLDLOCK` 实现可串行化范围的经典「取号/抢占」写法）、`WITH (ROWLOCK)` / `PAGLOCK` / `TABLOCK` 指定锁粒度、`WITH (READPAST)` 跳过被锁的行（做队列表消费）、`WITH (INDEX(名))` 强制索引、`OPTION (RECOMPILE)` 是**查询提示**而非表提示，写在语句末尾。

选型代价要讲透：锁提示是「绕过优化器默认决策」的补丁，会随数据分布变化失效；能用隔离级别 + 短事务 + 合适索引解决的，不要上来就加 `NOLOCK`。与 EF Core/ADO.NET 的差别：C# 里 `IsolationLevel` 是 `BeginTransaction` 的参数，SQL 里 `SET TRANSACTION ISOLATION LEVEL` 影响整个会话后续事务；`NOLOCK` 对应 LINQ 侧没有直接等价物（EF Core 没有内置脏读开关，只能写原生 SQL 或 `WITH (NOLOCK)` 视图），别以为 `AsNoTracking()` 和它有关系——`AsNoTracking` 只关变更跟踪，与数据库锁无关。

```sql
-- 1) 会话选项：通常放在脚本头/过程头
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;                        -- = NULL 恒 UNKNOWN，现代默认
SET DATEFORMAT ymd;
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;   -- 默认：读已提交，读完即释放共享锁

-- 2) 队列表消费：UPDLOCK + READPAST + ROWLOCK 的经典组合
BEGIN TRAN;
DECLARE @next TABLE ([OrderId] INT NOT NULL);
INSERT INTO @next ([OrderId])
SELECT TOP (1) [OrderId] FROM [OrderQueue] WITH (UPDLOCK, READPAST, ROWLOCK)
ORDER BY [CreatedAt];                     -- UPDLOCK 防别人同时取到同一行；READPAST 跳过已锁行
-- 业务处理 ...
DELETE FROM [OrderQueue] WHERE [OrderId] IN (SELECT [OrderId] FROM @next);
COMMIT;

-- 3) NOLOCK 的适用与禁用边界
SELECT COUNT(*) AS ApproxCount FROM [Order] WITH (NOLOCK);   -- 允许近似的看板；可能重复/漏行
-- SELECT SUM([TotalAmount]) FROM [Order] WITH (NOLOCK) WHERE [Status] = 1;  -- 对账金额禁用

-- 4) 强制索引与查询提示（排查手段，非日常写法）
SELECT [OrderId] FROM [Order] WITH (INDEX([IX_Order_CustomerId_CreatedAt]))
WHERE [CustomerId] = 7
OPTION (RECOMPILE);                       -- 每次重编译，避开参数嗅探带来的坏计划

-- 5) 会话级 vs 数据库级：READ_COMMITTED_SNAPSHOT 是 ALTER DATABASE 选项
-- ALTER DATABASE [ShopDb] SET READ_COMMITTED_SNAPSHOT ON;  -- 行版本控制，读不阻塞写
-- 与 SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED 不同：后者允许脏读，前者读已提交快照

-- 6) 反例：把 NOLOCK 当万能加速、把 AsNoTracking 当成 NOLOCK
-- 两者毫无关系；NOLOCK 是数据库表提示，AsNoTracking 只是 EF Core 不跟踪实体
```

## 25. `EXEC()` / `sp_executesql` / `QUOTENAME`：动态 SQL 与参数化的正确写法

动态 SQL 有两个入口：`EXEC('字符串')` 把拼接好的字符串当语句执行，**无法参数化**；`sp_executesql @stmt, @params, @p1 = 值, ...` 把语句文本与参数声明分开传，参数在引擎内仍是**强类型参数**而非文本替换。两者的差别不只是安全：参数化能让优化器**复用执行计划**（缓存按语句文本+参数声明匹配），拼接版每个不同关键字值都是一条新文本，导致计划缓存膨胀与编译开销；参数化还避免日期/字符串的格式与转义问题，也不会因为值里带单引号直接语法错。

拼接版必须做两件事才不至于注入：用 `QUOTENAME(标识符)` 给对象/列名加方括号并转义内嵌 `]`，以及用 `REPLACE(@值, '''', '''''')` 把字面量里的单引号翻倍。**永远不要用字符串拼接把用户输入拼进语句**，正确做法是把用户输入作为参数传给 `sp_executesql`；只有表名、列名、排序方向这类**不能参数化**的部分才需要拼接，且必须用 `QUOTENAME` + 白名单校验。注意 `sp_executesql` 里的参数作用域是内部的：外部局部变量不能直接引用，必须在 `@params` 里声明并用 `@p = @外部变量` 传入；`OUTPUT` 参数也能在 `@params` 里声明后带回值。

`EXEC` 还有另一种形状：`EXEC 过程名 @参数 = 值`（第 22 节），与 `EXEC('字符串')` 同名但含义不同，看写法时要靠括号和字符串区分。动态 SQL 里 `SET @sql = ...` 的文本要用 `NVARCHAR(MAX)`（因为 `sp_executesql` 的 `@stmt` 要求是 Unicode），别用 `VARCHAR` 导致中文条件丢失。与 C# / TS 的差别：JS 里模板字符串拼 SQL 是同样的注入风险，`SqlParameter`/`sp_executesql` 对应参数化查询；EF Core 的 `FromSqlInterpolated` / `ExecuteSqlInterpolated` 内部就是生成参数化 `sp_executesql`，而 `FromSqlRaw` 拼字符串等价于 `EXEC()`，风险相同。

```sql
DECLARE @tableName NVARCHAR(128) = N'Order',
        @sortCol   NVARCHAR(128) = N'CreatedAt',
        @status    TINYINT = 1,
        @minAmount DECIMAL(18,2) = 100.00,
        @sql       NVARCHAR(MAX),
        @params    NVARCHAR(MAX);

-- 正确：值参数化，只有列名/表名拼接且用 QUOTENAME 转义
IF @sortCol NOT IN (N'CreatedAt', N'TotalAmount', N'OrderId')  -- 白名单：列名不能来自用户自由输入
    SET @sortCol = N'CreatedAt';
SET @sql = N'SELECT [OrderId], [TotalAmount], ' + QUOTENAME(@sortCol) +
           N' FROM ' + QUOTENAME(@tableName) +
           N' WHERE [Status] = @pStatus AND [TotalAmount] >= @pMin ORDER BY ' + QUOTENAME(@sortCol) + N' DESC';
SET @params = N'@pStatus TINYINT, @pMin DECIMAL(18,2)';
EXEC sys.sp_executesql @sql, @params, @pStatus = @status, @pMin = @minAmount;  -- 计划可复用

-- 带 OUTPUT 参数把结果带回外层
DECLARE @cnt INT;
SET @sql = N'SELECT @pCnt = COUNT(*) FROM [Order] WHERE [Status] = @pStatus';
EXEC sys.sp_executesql @sql, N'@pStatus TINYINT, @pCnt INT OUTPUT', @pStatus = @status, @pCnt = @cnt OUTPUT;
SELECT @cnt AS MatchedRows;               -- 明确结果：整数，无行时 0

-- 反例 1：字符串拼接把用户输入直接塞进语句（SQL 注入）
-- SET @sql = N'SELECT * FROM [Order] WHERE [OrderNo] = ''' + @userInput + N'''';
-- EXEC(@sql);   -- 输入 ' OR 1=1 -- 即泄露全表；参数化后该串只被当成一个普通值

-- 反例 2：EXEC() 无法参数化且每次生成新文本，计划缓存膨胀
-- EXEC(N'SELECT * FROM [Order] WHERE [Status] = ' + CAST(@status AS NVARCHAR(10)));

-- 反例 3：QUOTENAME 用于值、或没做白名单
-- SET @sql = N'... WHERE [OrderNo] = ' + QUOTENAME(@userInput);  -- QUOTENAME 只给标识符，返回带 [] 的名字
```

## 26. DCL 与架构限定：`GRANT` / `DENY` / `REVOKE` / `CREATE SCHEMA` / `dbo`

`GRANT 权限 ON 对象 TO 主体`、`DENY 权限 ON 对象 TO 主体`、`REVOKE 权限 ON 对象 FROM 主体` 三个关键字的分工常被混：`GRANT` 授予允许，`DENY` **显式拒绝且优先于任何 GRANT**（用户通过角色继承来的权限也会被 DENY 覆盖），`REVOKE` 只是**移除之前那条 GRANT/DENY 记录**，不是「拒绝」——撤销后用户可能仍通过角色拥有权限。权限粒度可以是对象级（`SELECT ON [dbo].[Order]`）、架构级（`SELECT ON SCHEMA::[dbo]`）、数据库级（`CREATE TABLE`），主体（principal）可以是登录名映射的用户、数据库角色（`db_datareader`）、自定义角色或应用角色。

`dbo` 是默认**架构（schema）**，不是数据库名；完整对象名是 `服务器.数据库.架构.对象`，日常写 `dbo.[Order]` 或 `[Order]`（解析到用户的默认架构，通常是 dbo）。`CREATE SCHEMA [sales] AUTHORIZATION [dbo]` 创建架构，之后 `CREATE TABLE [sales].[Order]` 与 `dbo.[Order]` 是两张不同的表。权限排查时用 `sys.database_principals` / `sys.database_permissions` / `fn_my_permissions` 只读查询，`HAS_PERMS_BY_NAME` 返回 1/0 的明确结果。

公司里的实际写法是**按角色授权**：建 `app_reader`/`app_writer` 角色，`GRANT SELECT ON SCHEMA::[dbo] TO [app_reader]`、`GRANT INSERT, UPDATE, DELETE ON SCHEMA::[dbo] TO [app_writer]`，再把登录用户加进角色（`ALTER ROLE ... ADD MEMBER ...`），而不是逐个用户逐张表 GRANT。存储过程可以成为安全边界：只授予 `EXECUTE ON [dbo].[usp_PayOrder]`，不授予底层表权限，这样调用方只能通过过程改数据（ownership chaining 生效时过程内访问的表不额外检查权限）。与 C# 的差别：应用层的 `[Authorize]` / JWT 角色是**应用身份**，数据库连接串里的用户是**数据库主体**，两者是两层独立权限，不能互相替代。

```sql
-- 1) 按角色授权：一次授予架构级权限，之后只管成员
CREATE ROLE [app_reader];                      -- CREATE ROLE：数据库角色
CREATE ROLE [app_writer];
GRANT SELECT ON SCHEMA::[dbo] TO [app_reader];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dbo] TO [app_writer];
ALTER ROLE [app_reader] ADD MEMBER [report_user];   -- ADD MEMBER 把用户加入角色

-- 2) DENY 优先于 GRANT；REVOKE 只是移除记录
DENY DELETE ON [dbo].[Order] TO [app_writer];   -- 即使角色里有 DELETE，也显式拒绝
REVOKE DELETE ON [dbo].[Order] FROM [app_writer];  -- 移除 DENY 记录，不等于拒绝/授予
GRANT EXECUTE ON [dbo].[usp_PayOrder] TO [app_reader];  -- 只给过程执行权，不给表权限

-- 3) 架构：dbo 是架构名，完整名是 库.架构.对象
CREATE SCHEMA [sales] AUTHORIZATION [dbo];
CREATE TABLE [sales].[Order] ([OrderId] INT NOT NULL PRIMARY KEY);
SELECT [OrderId] FROM [sales].[Order];         -- 与 [dbo].[Order] 是两张表

-- 4) 只读排查权限（返回明确 1/0）
SELECT HAS_PERMS_BY_NAME(N'dbo.[Order]', N'OBJECT', N'SELECT') AS CanRead;
SELECT dp.[name] AS Principal, dp.[type_desc], perm.[permission_name], perm.[state_desc]
FROM sys.database_principals AS dp
LEFT JOIN sys.database_permissions AS perm ON perm.[grantee_principal_id] = dp.[principal_id]
WHERE dp.[name] IN (N'app_reader', N'app_writer', N'report_user');

-- 5) 反例
-- REVOKE SELECT ON [dbo].[Order] FROM [app_reader];  -- 用户仍可能通过 db_datareader 拥有读取权
-- GRANT SELECT ON [Order] TO [app_reader];          -- 未限定架构时按默认架构解析，脚本换环境可能指错对象
```

## 27. 元数据只读查法：`INFORMATION_SCHEMA` / `sys.*` / `OBJECT_ID` / `OBJECTPROPERTY`

排查「表存不存在、列是什么类型、约束叫什么、索引建没建」时不用打开图形界面，直接查系统视图。`INFORMATION_SCHEMA.TABLES` / `COLUMNS` / `TABLE_CONSTRAINTS` / `REFERENTIAL_CONSTRAINTS` 是**ANSI 标准视图**，跨数据库可读性好但信息不全（不含筛选索引、包含列、分区等）；`sys.tables` / `sys.columns` / `sys.indexes` / `sys.index_columns` / `sys.foreign_keys` / `sys.check_constraints` / `sys.default_constraints` 是 **SQL Server 原生目录视图**，信息最全，公司脚本用它。`OBJECT_ID(N'dbo.[Order]')` 把对象名换成 `object_id`（不存在时返回 NULL，是明确的失败值），`OBJECT_NAME(id)` 反向，`OBJECTPROPERTY(id, 'TableHasIdentity')` 返回 1/0/NULL，`COL_LENGTH('表','列')` 返回字节长度或 NULL（不存在时），常用于幂等脚本判断列是否存在。

`sys.*` 之间靠 `object_id` / `column_id` / `index_id` 连接，写起来像在查一张「描述数据库结构的数据库」。典型组合：`sys.indexes` + `sys.index_columns` + `sys.columns` 看索引键与包含列；`sys.foreign_keys` + `sys.foreign_key_columns` 看外键列映射；`sys.sql_modules` 看视图/过程的定义文本（`definition` 列）。另外 `sp_help '表名'`、`sp_columns`、`sp_helpindex` 是快捷存储过程，返回**多个结果集**，适合交互式查看但不适合脚本解析。

`sp_readerrorlog` / `sys.dm_exec_requests` / `sys.dm_os_wait_stats` 属于 DMV（动态管理视图），返回运行时状态而非元数据；`sys.dm_exec_requests` 里 `blocking_session_id`、`wait_type`、`status` 是排查「语句卡住」的第一手信息。与 EF Core 的差别：C# 侧 `__EFMigrationsHistory` 表只记录**迁移名与产品版本**，不记录表结构；要确认真实结构必须查这些系统视图，不能靠模型快照推断。

```sql
-- 1) 对象是否存在：OBJECT_ID 返回 NULL 是明确失败值
SELECT OBJECT_ID(N'dbo.[Order]') AS TableObjectId,
       OBJECTPROPERTY(OBJECT_ID(N'dbo.[Order]'), N'TableHasIdentity') AS HasIdentity,
       COL_LENGTH(N'dbo.[Order]', N'OrderNo') AS OrderNoBytes;   -- nvarchar(32) → 64

-- 2) 列清单与类型（原生目录视图，含精度/可空性/默认值）
SELECT c.[column_id], c.[name], t.[name] AS TypeName, c.[max_length], c.[precision], c.[scale],
       c.[is_nullable], c.[is_identity], dc.[definition] AS DefaultDefinition
FROM sys.columns AS c
JOIN sys.types AS t ON t.[user_type_id] = c.[user_type_id]
LEFT JOIN sys.default_constraints AS dc ON dc.[object_id] = c.[default_object_id]
WHERE c.[object_id] = OBJECT_ID(N'dbo.[Order]')
ORDER BY c.[column_id];

-- 3) 约束全景：主键/唯一/外键/CHECK，含是否被信任
SELECT k.[name], k.[type_desc], k.[is_not_trusted], k.[is_disabled],
       OBJECT_NAME(k.[parent_object_id]) AS ParentTable,
       k.[definition] AS CheckDefinition
FROM sys.objects AS k
WHERE k.[parent_object_id] = OBJECT_ID(N'dbo.[Order]')
  AND k.[type] IN ('PK','UQ','F','C','D');
SELECT fk.[name], fk.[delete_referential_action_desc], fk.[update_referential_action_desc],
       OBJECT_NAME(fk.[referenced_object_id]) AS ReferencedTable
FROM sys.foreign_keys AS fk WHERE fk.[parent_object_id] = OBJECT_ID(N'dbo.[OrderDetail]');

-- 4) 索引键 / 包含列 / 筛选条件
SELECT i.[name], i.[type_desc], i.[is_unique], i.[has_filter], i.[filter_definition],
       c.[name] AS ColumnName, ic.[key_ordinal], ic.[is_included_column]
FROM sys.indexes AS i
JOIN sys.index_columns AS ic ON ic.[object_id] = i.[object_id] AND ic.[index_id] = i.[index_id]
JOIN sys.columns AS c ON c.[object_id] = ic.[object_id] AND c.[column_id] = ic.[column_id]
WHERE i.[object_id] = OBJECT_ID(N'dbo.[Order]') AND i.[name] IS NOT NULL
ORDER BY i.[name], ic.[key_ordinal];

-- 5) ANSI 视图：跨库可读，但看不到包含列/筛选索引
SELECT [TABLE_SCHEMA], [TABLE_NAME], [TABLE_TYPE] FROM INFORMATION_SCHEMA.TABLES;
SELECT [COLUMN_NAME], [DATA_TYPE], [CHARACTER_MAXIMUM_LENGTH], [IS_NULLABLE]
FROM INFORMATION_SCHEMA.COLUMNS WHERE [TABLE_NAME] = N'Order';

-- 6) 运行时被阻塞的语句（DMV，非元数据）
SELECT r.[session_id], r.[status], r.[blocking_session_id], r.[wait_type], r.[command],
       r.[wait_time]
FROM sys.dm_exec_requests AS r WHERE r.[blocking_session_id] <> 0;
```

## 28. 原理：逻辑执行顺序与优化器流水线（解析 → 绑定 → 简化 → 基数估计 → 物理算子）

一条 `SELECT` 交到引擎后不是「照着写的顺序跑」，而是先经过编译流水线：**解析（Parse）** 检查语法、把文本切成逻辑树；**绑定（Bind/Algebrize）** 把名字解析成对象 id、列 id，校验类型与权限，此时 `WHERE` 里引用 `SELECT` 别名会报 207；**简化与逻辑重写（Simplification）** 做常量折叠、谓词下推、把 `IN`/`EXISTS`/`JOIN` 归一化成相似的逻辑算子、去掉恒真/恒假分支（如 `1=0` 直接变空计划）；**基数估计（Cardinality Estimation）** 依据统计信息估算每一步会流出多少行；**物理优化** 在候选计划里按代价选联接算法、联接顺序、索引访问路径，生成可执行计划并缓存。

这解释了第 10 节的**逻辑执行顺序**：`FROM/JOIN → WHERE → GROUP BY → HAVING → SELECT(表达式/别名) → 窗口函数 → DISTINCT → ORDER BY → TOP/OFFSET`。它是「语义上的求值顺序」，用来判断哪个子句能看见哪个结果，而**不是物理执行顺序**——优化器完全可以把 `WHERE` 条件下推到 `JOIN` 之前（谓词下推），或把 `GROUP BY` 的聚合提前做一部分（局部聚合），只要最终结果与按逻辑顺序求值一致即可。所以「SQL 是声明式」的确切含义是：你声明结果关系，引擎自由选择等价的关系代数表达式。

代价模型里最敏感的输入是**基数估计**：低估行数会选 Nested Loops + Key Lookup（行数一多就变成成千上万次回表），高估会选 Hash Join 并申请过多内存授予（memory grant，可能溢出 tempdb 或挤占其他查询）。统计信息过期、参数嗅探（第 33 节）、列上套函数导致无法用直方图，都会让估计偏离几个数量级。与 C#/TS 的差别：C# 的 LINQ to Objects 是按你写的算子顺序执行的（延迟执行但不重排），LINQ to Entities / SQL 则会重排与改写——`Where().Select()` 里 `Select` 的表达式可能根本没在客户端执行，而是被翻译成 `SELECT` 列清单。

```sql
-- 用「同一结果、不同写法」观察逻辑顺序约束与优化器等价改写
-- A：逻辑上 FROM → WHERE → GROUP BY → HAVING → SELECT → ORDER BY
SELECT [CustomerId], COUNT(*) AS Cnt
FROM [Order] WHERE [IsDeleted] = 0 GROUP BY [CustomerId] HAVING COUNT(*) > 1
ORDER BY Cnt DESC;

-- B：把过滤放进派生表，结果等价；优化器通常会把谓词下推合并成与 A 几乎相同的计划
SELECT [CustomerId], COUNT(*) AS Cnt
FROM (SELECT [CustomerId] FROM [Order] WHERE [IsDeleted] = 0) AS x
GROUP BY [CustomerId] HAVING COUNT(*) > 1 ORDER BY Cnt DESC;

-- C：恒假分支被简化掉，计划里可能不出现表扫描（常量折叠）
SELECT [OrderId] FROM [Order] WHERE 1 = 0;

-- D：参数化让同一文本复用计划；文本不同则各自缓存
EXEC sys.sp_executesql N'SELECT [OrderId] FROM [Order] WHERE [CustomerId] = @p', N'@p INT', @p = 7;
EXEC sys.sp_executesql N'SELECT [OrderId] FROM [Order] WHERE [CustomerId] = @p', N'@p INT', @p = 8;

-- 观察计划缓存与估计行数（只读 DMV）
SELECT cp.[usecounts], cp.[size_in_bytes], st.[text]
FROM sys.dm_exec_cached_plans AS cp
CROSS APPLY sys.dm_exec_sql_text(cp.[plan_handle]) AS st
WHERE st.[text] LIKE N'%[Order]%' AND cp.[objtype] IN (N'Adhoc', N'Prepared');
-- 反例：把 ORDER BY 当成物理「先排序再过滤」的开关；有无 ORDER BY 不改变过滤语义，只改变结果顺序保证
```

## 29. 原理：三种物理联接（Nested Loops / Merge / Hash）与复杂度对照

优化器为 `JOIN` 选三种物理算子之一，选型依据是**两侧估算行数、是否已排序、可用索引、内存预算**。**Nested Loops Join**：对外层每一行，用内层索引（或扫描）找匹配行，复杂度约 O(外层行数 × log 内层行数)（内层有索引时）或 O(外×内)（内层无索引）。适合「外层小、内层联接列有索引」——这正是 OLTP 里按主键/外键取少量行的典型形状，且能流水线输出第一行，不需要额外内存。**Merge Join**：要求两侧输入都按联接键有序（常由索引或额外 Sort 提供），然后像拉链一样双指针各扫一遍，复杂度 O(m + n)，无需哈希内存，适合两侧都大且已有序；若需要排序，代价要加上 O(m log m + n log n)。**Hash Join**：对较小的一侧（build input）建哈希表，再逐行扫描另一侧（probe input）探测，复杂度约 O(m + n)，但需要与 build 侧行数成正比的内存，内存不足会**溢出到 tempdb**（hash bailout，性能骤降），且是阻塞式算子（build 完才能输出第一行）。

由此推出写法的实际影响：在联接列上建索引，等于给优化器提供「Nested Loops + Index Seek」或「Merge Join 免 Sort」的可能；`ON` 条件写成 `ON f(a.列) = f(b.列)` 或类型不一致触发隐式转换时，有序性与 Seek 都没了，只剩 Hash Join 或全扫描。`OPTION (HASH JOIN)` / `LOOP JOIN` / `MERGE JOIN` 提示可以强制某类算子（排查用，日常别写），`OPTION (FORCE ORDER)` 强制联接顺序。看执行计划时，`Estimated Number of Rows` 与 `Actual Number of Rows` 差 100 倍以上通常意味着统计信息或估计模型出了问题，而不是「联接算法选错了」。

对照 C# 里的 `List.Join`/`Dictionary` 查找：手写 `Dictionary` 建索引再循环匹配，本质就是 Hash Join 的 build/probe 两步；两个已排序数组双指针归并就是 Merge Join；`foreach` 里再 `Where` 一遍就是无索引 Nested Loops（O(n²)）。差别在于 SQL 由优化器按代价自动选，你通过索引与写法「提供选项」而不是直接指定算法。

```sql
-- 1) 小外层 + 内层有索引 → 优化器倾向 Nested Loops + Index Seek
SELECT o.[OrderId], c.[Name]
FROM [Customer] AS c
JOIN [Order] AS o ON o.[CustomerId] = c.[CustomerId]   -- IX_Order_CustomerId 提供内层 Seek
WHERE c.[CustomerId] = 7;                              -- 外层只有 1 行

-- 2) 两侧大且按联接键有序 → Merge Join 免排序（或只付一次 Sort）
SELECT o.[OrderId], d.[DetailId]
FROM [Order] AS o
JOIN [OrderDetail] AS d ON d.[OrderId] = o.[OrderId]   -- 两表都以 OrderId 为聚集/索引键
ORDER BY o.[OrderId];

-- 3) 两侧大且无序、无可用索引 → Hash Join，注意内存授予与 tempdb 溢出
SELECT COUNT(*) FROM [Order] AS o
JOIN [OrderLog] AS l ON l.[OrderNo] = o.[OrderNo];     -- 若 OrderNo 无索引，需建哈希表

-- 4) 强制算子/顺序（仅排查用）
SELECT o.[OrderId], c.[Name] FROM [Order] AS o JOIN [Customer] AS c ON c.[CustomerId] = o.[CustomerId]
OPTION (LOOP JOIN, FORCE ORDER, RECOMPILE);

-- 复杂度对照（写进讲解，便于记忆）
-- Nested Loops : 外层小 + 内层有索引 → O(外 × log 内)；无内层索引退化 O(外 × 内)
-- Merge Join   : 两侧按键有序 → O(m + n)，无序时另加排序 O(m log m + n log n)
-- Hash Join    : 期望 O(m + n)，需 O(build 行数) 内存；内存不足溢出 tempdb，阻塞式输出

-- 反例：ON 里对列套函数 → 有序性与 Seek 同时失效，只剩扫描/哈希
-- SELECT ... FROM [Order] o JOIN [Customer] c ON CAST(o.[CustomerId] AS NVARCHAR(20)) = c.[Code];
```

## 30. 原理：SARGable 与索引失效写法全集、隐式转换与排序规则

**SARGable**（Search ARGument ABLE）指谓词能写成「索引键与一个常量/参数直接比较」的形式，从而让 B+树做 Seek 而不是 Scan。判断标准是**列单独出现在比较的一侧、且没有被函数/运算/类型转换包裹**。能让索引失效的典型写法：列上套函数（`WHERE YEAR(CreatedAt) = 2026`、`LEFT(OrderNo, 10) = ...`）、列参与算术（`WHERE TotalAmount * 2 > 1000`）、隐式转换（列与更高优先级类型比较、参数缺少 `N` 前缀导致 `nvarchar` 列侧转换）、前导通配 `LIKE '%x'`、对复合索引跳过最左列（`INDEX(A,B)` 却只 `WHERE B = ...`）、`OR` 连接不同列且无覆盖索引、`NOT` / `<>` / `NOT IN` 这类选择性差的否定谓词（优化器可能直接选 Scan）、以及用 `ISNULL(列, 值) = 值` 代替 `列 = 值 OR 列 IS NULL` 的前者写法。

对应的改写是**把运算从列侧挪到参数侧**：`YEAR(CreatedAt) = 2026` → `CreatedAt >= '20260101' AND CreatedAt < '20270101'`；`TotalAmount * 2 > 1000` → `TotalAmount > 500.00`；`LEFT(OrderNo,10)=N'SO-2026122'` → `OrderNo LIKE N'SO-2026122%'`（前缀匹配可 Seek）；`ISNULL(Col,0)=0` → `(Col = 0 OR Col IS NULL)`。复合索引的**最左前缀**规则来自 B+树按 `(A,B,C)` 字典序排列：只有先确定 A 才能在 A 内定位 B，所以 `WHERE A = ? AND B > ?` 可用，`WHERE B = ?` 只能扫描（除非有以 B 打头的另一个索引）。`INCLUDE` 列不参与查找但能让查询**覆盖**（Covering），省掉 Key Lookup 回表——回表是逐行的随机 I/O，行数一多比全表扫描还慢，优化器会在估算行数超过某个阈值时干脆选 Scan。

排序规则（collation）也影响 Seek：列的 collation 与参数/表达式不同时，比较需要转换，可能触发列侧 `CONVERT`；`CI`（Case Insensitive）与 `CS`、`AI`/`AS` 决定相等判定，而 `=` 比较会忽略尾随空格（`LEN` 也忽略），所以 `'abc' = 'abc '` 为 TRUE 但 `LIKE 'abc'` 不为真。与 C# 的差别：C# 里 `DateTime.Year == 2026` 只是内存属性读取，没有「索引」概念；SQL 里同一句写成函数形式就把一次 O(log n) 的 Seek 变成 O(n) 的 Scan，这是 ORM 生成的 SQL 需要审查的核心原因之一。

```sql
-- 失效写法 → 等价 SARGable 改写（逐行对照）
DECLARE @y INT = 2026, @prefix NVARCHAR(32) = N'SO-2026122%', @amt DECIMAL(18,2) = 500.00;

-- SELECT ... WHERE YEAR([CreatedAt]) = @y;                 列侧函数 → Scan
SELECT [OrderId] FROM [Order]
WHERE [CreatedAt] >= DATEFROMPARTS(@y, 1, 1) AND [CreatedAt] < DATEFROMPARTS(@y + 1, 1, 1);  -- Seek

-- SELECT ... WHERE [TotalAmount] * 2 > 1000.00;            列侧算术 → Scan
SELECT [OrderId] FROM [Order] WHERE [TotalAmount] > @amt;   -- 参数侧换算 → Seek

-- SELECT ... WHERE LEFT([OrderNo], 10) = N'SO-2026122';    列侧函数 → Scan
SELECT [OrderId] FROM [Order] WHERE [OrderNo] LIKE @prefix; -- 前缀 LIKE → Seek

-- SELECT ... WHERE ISNULL([Remark], N'') = N'';            列侧函数 → Scan
SELECT [OrderId] FROM [Order] WHERE [Remark] = N'' OR [Remark] IS NULL;

-- 复合索引 [IX_Order_CustomerId_CreatedAt] (CustomerId, CreatedAt) 的最左前缀
SELECT [OrderId] FROM [Order] WHERE [CustomerId] = 7 AND [CreatedAt] >= '20260101';  -- 两键都用上
SELECT [OrderId] FROM [Order] WHERE [CustomerId] = 7;                               -- 用最左列
-- SELECT [OrderId] FROM [Order] WHERE [CreatedAt] >= '20260101';                   -- 跳过最左 → 不能 Seek

-- 覆盖：INCLUDE 列让查询不用回表
-- 已有 IX_Order_CustomerId_CreatedAt INCLUDE (Status, TotalAmount)
SELECT [CustomerId], [CreatedAt], [Status], [TotalAmount]
FROM [Order] WHERE [CustomerId] = 7;      -- 全部列都在索引里，无 Key Lookup

-- 隐式转换：参数类型/前缀与列不一致
DECLARE @no NVARCHAR(32) = N'SO-20261221-0001';
SELECT [OrderId] FROM [Order] WHERE [OrderNo] = @no;        -- nvarchar 对 nvarchar，可 Seek
-- SELECT [OrderId] FROM [Order] WHERE [OrderNo] = 'SO-20261221-0001';  -- 无 N 前缀，varchar 字面量
-- SELECT [OrderId] FROM [Order] WHERE [OrderNo] = 1001;     -- 列侧隐式转 int，索引失效

-- 排序规则与尾随空格（只说明差异，不改列定义）
SELECT CASE WHEN N'abc' = N'abc ' THEN 1 ELSE 0 END AS TrailingSpaceEqual;  -- 1：= 忽略尾随空格
```

## 31. 原理：WAL / 事务日志、锁与隔离级别、死锁 1205、写放大

SQL Server 用 **WAL（Write-Ahead Logging）**：数据页的修改在写入磁盘数据文件之前，对应的**日志记录必须先写到事务日志（.ldf）**。`COMMIT` 的实质是把该事务的日志记录刷到日志盘（log flush），此后即使数据页还在缓冲池里没落盘，重启时也能靠日志重做（REDO）或回滚（UNDO）。所以事务日志是**顺序写**，这是数据库能承受大量小事务的物理基础；反过来，日志无法截断（长事务、未备份、复制/AlwaysOn 未同步）会导致日志文件持续增长直到磁盘满（错误 9002）。`DELETE` 逐行删会为每行写日志，`TRUNCATE` 只记录页释放，这正是第 8 节两者速度差几个数量级的原因。

锁的粒度从细到粗是 `ROW` → `PAGE` → `EXTENT` → `TABLE` → `DATABASE`，引擎会按代价**锁升级**（约 5000 把行锁后尝试升级为表锁），大批量 `UPDATE` 因此可能阻塞整张表的读写。隔离级别决定读锁行为：`READ UNCOMMITTED` 不加共享锁（脏读）、`READ COMMITTED` 读完即释放共享锁（默认，仍可能有不可重复读）、`REPEATABLE READ` 持有共享锁到事务结束、`SERIALIZABLE` 还锁范围（防幻读）、`SNAPSHOT` / `READ_COMMITTED_SNAPSHOT` 用**行版本**（tempdb 版本链）让读不阻塞写，代价是版本存储开销与 14 字节行版本标记。**死锁**（错误 1205）发生在两个事务互相持有对方需要的锁，引擎按回滚代价选一个作为牺牲品（victim）自动回滚，另一次继续；`SET DEADLOCK_PRIORITY LOW` 可主动让自己当牺牲品，`TRY...CATCH` 里捕获 1205 后按明确次数重试是标准做法（不是把异常当流程控制，而是有界的重试策略）。

**写放大**来自三个地方：每行的日志、每个索引的对应修改（表上有 6 个非聚集索引，一次 `INSERT` 就是 7 次 B+树插入）、以及页分裂（随机键插入到已满页时，页一分为二并移动约一半行，产生额外日志与碎片）。这解释了为什么「索引越多查询越快」是错的：读多写少的报表库可多建，写密集的订单表每个索引都要算进写入成本。与 C# 的差别：应用内存里的 `List<T>` 修改没有日志与锁；数据库的每次 `UPDATE` 都同时是「内存页修改 + 顺序日志写 + 锁持有 + 索引维护」四件事，事务边界因此必须短。

```sql
-- 1) 一次 UPDATE 引发的多个动作（观察日志量：只读 DMV/dmf）
BEGIN TRAN;
UPDATE [Order] SET [Status] = 2 WHERE [OrderId] = 1001;
SELECT COUNT(*) AS LogRecords
FROM sys.fn_dblog(NULL, NULL) WHERE [Transaction ID] IN
    (SELECT [Transaction ID] FROM sys.fn_dblog(NULL, NULL) WHERE [Operation] = N'LOP_BEGIN_XACT');
ROLLBACK;
-- 说明：sys.fn_dblog 是未公开函数，仅用于本地理解日志结构，生产排查请用官方 DMV/扩展事件

-- 2) 死锁：事务 A / B 以相反顺序访问同一批行（会话 1 / 会话 2 分别在两个连接执行）
-- 会话 1:
BEGIN TRAN; UPDATE [Order] SET [Status] = 1 WHERE [OrderId] = 1001;
--           WAITFOR DELAY '00:00:05';
--           UPDATE [Order] SET [Status] = 1 WHERE [OrderId] = 1002; COMMIT;
-- 会话 2:
BEGIN TRAN; UPDATE [Order] SET [Status] = 2 WHERE [OrderId] = 1002;
--           WAITFOR DELAY '00:00:05';
--           UPDATE [Order] SET [Status] = 2 WHERE [OrderId] = 1001; COMMIT;  -- 其中一个被选为 victim → 1205

-- 3) 有界重试模板：1205 / 1205 类死锁与 3961 快照冲突给明确重试次数
DECLARE @retry INT = 0, @done BIT = 0;
WHILE @retry < 3 AND @done = 0
BEGIN
    BEGIN TRY
        BEGIN TRAN;
        UPDATE [Order] SET [Status] = 2 WHERE [OrderId] = 1001;
        COMMIT;
        SET @done = 1;                       -- 明确结果：成功
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK;
        IF ERROR_NUMBER() IN (1205, 3961) SET @retry = @retry + 1;   -- 只重试可重试错误
        ELSE SET @retry = 3;                -- 其他错误号不重试，直接退出
    END CATCH
END
SELECT @done AS Succeeded, @retry AS RetryCount;

-- 4) 锁升级观察与规避：分批写，每批 < 5000 行锁
WHILE 1 = 1
BEGIN
    UPDATE TOP (4000) [Order] SET [IsDeleted] = 1
    WHERE [IsDeleted] = 0 AND [CreatedAt] < '20200101';
    IF @@ROWCOUNT = 0 BREAK;
END

-- 5) 隔离级别与行版本（会话级 / 数据库级分开）
SET TRANSACTION ISOLATION LEVEL SNAPSHOT;   -- 需先 ALTER DATABASE ... SET ALLOW_SNAPSHOT_ISOLATION ON
-- ALTER DATABASE [ShopDb] SET READ_COMMITTED_SNAPSHOT ON;  -- 数据库选项，不是 SET
-- 反例：长事务里包住 HTTP 调用 → 锁与日志版本链长期不释放，9002/阻塞随之而来
```

## 32. 原理：NULL 三值逻辑、`ANSI_NULLS` 与 CHECK 的 UNKNOWN 放行

SQL 的布尔逻辑是**三值**：TRUE / FALSE / UNKNOWN。任何与 NULL 的普通比较（`= NULL`、`<> NULL`、`NULL > 5`、`NULL = NULL`）结果都是 UNKNOWN。真值表里关键几条：`TRUE AND UNKNOWN = UNKNOWN`、`FALSE AND UNKNOWN = FALSE`、`TRUE OR UNKNOWN = TRUE`、`NOT UNKNOWN = UNKNOWN`。`WHERE` 只保留 TRUE，UNKNOWN 与 FALSE 一样被丢弃——这解释了「为什么 `WHERE 列 <> 1` 没返回 NULL 那些行」，以及第 12 节 `NOT IN` 遇 NULL 整表返回空集：`x NOT IN (1, 2, NULL)` 展开为 `x<>1 AND x<>2 AND x<>NULL`，最后一项恒 UNKNOWN，整体不可能为 TRUE。

`SET ANSI_NULLS ON`（现代默认，且未来版本强制）规定 `= NULL` 恒 UNKNOWN；历史上 OFF 时 `= NULL` 会当 `IS NULL` 用，公司脚本不要依赖旧行为，判空一律 `IS NULL` / `IS NOT NULL`。**CHECK 约束与 WHERE 的判定不同**：约束只在表达式求值为 **FALSE** 时拒绝，UNKNOWN 视为通过（因为约束的语义是「不允许明显违反」，NULL 意味着信息不足）。所以 `CHECK (Status IN (0,1,2))` 允许 Status 为 NULL 的行通过——若列本身是 NOT NULL 则无所谓，若可空就要额外加 `Status IS NOT NULL` 或把列设为 NOT NULL。这也是「加了 CHECK 还是有脏数据」的常见原因。

聚合与 NULL 的交互前面提过但要系统记：`COUNT(*)` 计所有行、`COUNT(列)`/`SUM`/`AVG`/`MIN`/`MAX` 忽略 NULL；全为 NULL 时 `SUM`/`AVG` 返回 NULL（不是 0），`COUNT(列)` 返回 0；`GROUP BY` 把多个 NULL 归为**同一组**（与 `=` 比较 NULL 不同，分组按「是否等价」处理），而 `UNIQUE` 索引里多个 NULL 被视为重复只允许一个。`EXCEPT`/`INTERSECT`/`UNION` 里 NULL 也视为相等。与 C# 的差别：`null == null` 在 C# 里是 true，SQL 里是 UNKNOWN；C# 的 `bool?` 三值逻辑与 SQL 相似但 `&&` 的规则不同；TS 里 `undefined`/`null` 是两种值，SQL 只有一种 NULL 且没有「假值」概念（0、'' 都是正常值）。

```sql
-- 1) 三值逻辑真值表：CASE 的 ELSE 用来区分 FALSE 与 UNKNOWN
SELECT N'TRUE AND UNKNOWN' AS Expr,
       CASE WHEN (1=1) AND (NULL=1) THEN N'TRUE'
            WHEN NOT ((1=1) AND (NULL=1)) THEN N'FALSE' ELSE N'UNKNOWN' END AS Result
UNION ALL
SELECT N'FALSE AND UNKNOWN', CASE WHEN (1=0) AND (NULL=1) THEN N'TRUE'
            WHEN NOT ((1=0) AND (NULL=1)) THEN N'FALSE' ELSE N'UNKNOWN' END
UNION ALL
SELECT N'TRUE OR UNKNOWN',  CASE WHEN (1=1) OR (NULL=1) THEN N'TRUE'
            WHEN NOT ((1=1) OR (NULL=1)) THEN N'FALSE' ELSE N'UNKNOWN' END;

-- 2) 判空唯一正确写法
SELECT [OrderId] FROM [Order] WHERE [Remark] IS NULL;
-- SELECT [OrderId] FROM [Order] WHERE [Remark] = NULL;            -- 0 行，且不报错
-- SELECT [OrderId] FROM [Order] WHERE [Remark] <> N'A';           -- NULL 行不会被返回

-- 3) NOT IN 遇 NULL 为空集；NOT EXISTS / LEFT JOIN 不受影响
DECLARE @list TABLE ([V] INT NULL);
INSERT INTO @list VALUES (1), (2), (NULL);
SELECT N'NOT IN' AS Method, COUNT(*) AS Cnt FROM [Customer]
WHERE [CustomerId] NOT IN (SELECT [V] FROM @list);              -- 0
SELECT N'NOT EXISTS' AS Method, COUNT(*) AS Cnt FROM [Customer] AS c
WHERE NOT EXISTS (SELECT 1 FROM @list AS l WHERE l.[V] = c.[CustomerId]);  -- 正常结果

-- 4) CHECK 对 UNKNOWN 放行
CREATE TABLE [CkDemo] ([Id] INT IDENTITY PRIMARY KEY, [Score] INT NULL,
    CONSTRAINT [CK_CkDemo_Score] CHECK ([Score] BETWEEN 0 AND 100));
INSERT INTO [CkDemo] ([Score]) VALUES (50), (NULL);   -- NULL 通过（表达式为 UNKNOWN，不是 FALSE）
BEGIN TRY
    INSERT INTO [CkDemo] ([Score]) VALUES (150);      -- 547：FALSE 才拒绝，语句被整体拒绝
END TRY
BEGIN CATCH
    SELECT ERROR_NUMBER() AS ErrNo, N'CHECK 判定为 FALSE' AS Note;  -- 明确错误号，不中断后续脚本
END CATCH
SELECT [Id], [Score], CASE WHEN [Score] IS NULL THEN N'NULL 被放行' ELSE N'有值' END AS Note FROM [CkDemo];

-- 5) 聚合/分组/唯一索引对 NULL 的三种口径
SELECT COUNT(*) AS AllRows, COUNT([Score]) AS NonNull, SUM([Score]) AS SumVal, AVG([Score]) AS AvgVal FROM [CkDemo];
SELECT [Score], COUNT(*) AS Cnt FROM [CkDemo] GROUP BY [Score];    -- NULL 归为一组
-- CREATE UNIQUE INDEX [UQ_CkDemo_Score] ON [CkDemo]([Score]);      -- 2601：只允许一个 NULL
```

## 33. 原理：统计信息、基数估计、参数嗅探与 `OPTION (RECOMPILE)` / `OPTIMIZE FOR`

统计信息（statistics）是引擎为列/索引维护的**数据分布摘要**：直方图最多 200 个步长（step），记录 `RANGE_HI_KEY`、`EQ_ROWS`、`AVG_RANGE_ROWS` 等，加上密度向量与 `All density`。优化器用它估算 `WHERE 列 = @p` 会流出多少行，进而选联接算法、索引、内存授予。`AUTO_CREATE_STATISTICS` / `AUTO_UPDATE_STATISTICS` 默认开启，但统计更新有**阈值**（旧模型约 20% 行变更，新模型更敏感），大表上「数据早就变了、统计还没更新」会让估计严重失真。`UPDATE STATISTICS 表 [索引] WITH FULLSCAN` 手动全量刷新，`sp_updatestats` 全库刷新，但都是重操作（扫描 + 可能阻塞），要在低峰做。

**参数嗅探（parameter sniffing）**：存储过程或参数化查询第一次执行时，优化器「嗅探」当时的参数值生成并缓存计划；后续用分布完全不同的参数值复用同一计划就可能灾难性变慢（例如 `@status = 3` 只有 10 行 → Nested Loops，后来 `@status = 0` 有 200 万行仍用同一计划 → 200 万次 Key Lookup）。这不是 bug，是「计划复用」与「计划最优」的固有矛盾。应对写法按侵入性递增：把参数值赋给局部变量（让优化器用平均密度而非具体值，SQL Server 会视其为未知）、`OPTION (RECOMPILE)`（每次重编译，牺牲 CPU 换最优计划，适合低频重查询）、`OPTION (OPTIMIZE FOR (@p = 某典型值))` 或 `OPTIMIZE FOR UNKNOWN`、`WITH RECOMPILE` 建过程、以及把不同分布的数据分流到不同查询文本。`OPTION (RECOMPILE)` 与 `WITH (NOLOCK)` 一样是排查/兜底手段，不要默认给所有语句加。

从原理反推写法：稳定小结果集的 OLTP 查询用参数化 + 稳定计划；参数分布倾斜明显的报表查询用 `RECOMPILE`；统计信息要定期维护；`Estimated vs Actual Number of Rows` 差 100 倍以上时先查统计信息与参数嗅探，而不是先加索引。与 EF Core 的差别：LINQ 生成的 SQL 大多参数化（字面量变成 `@__p_0`），所以同样会遇到参数嗅探；EF 的 `AsNoTracking`、`AsSplitQuery` 影响的是跟踪与结果集形状，不改变优化器的基数估计。

```sql
-- 1) 看统计信息与直方图（只读）
SELECT s.[name], s.[auto_created], s.[user_created], sp.[rows], sp.[modification_counter],
       sp.[last_updated]
FROM sys.stats AS s
CROSS APPLY sys.dm_db_stats_properties(s.[object_id], s.[stats_id]) AS sp
WHERE s.[object_id] = OBJECT_ID(N'dbo.[Order]');
DBCC SHOW_STATISTICS (N'dbo.[Order]', [IX_Order_CustomerId_CreatedAt]) WITH HISTOGRAM;  -- 直方图步长

-- 2) 手动刷新（重操作，低峰执行）
-- UPDATE STATISTICS [Order] [IX_Order_CustomerId_CreatedAt] WITH FULLSCAN;

-- 3) 参数嗅探的三种处理写法
CREATE OR ALTER PROCEDURE [dbo].[usp_OrderByStatus] @Status TINYINT
AS
BEGIN
    SET NOCOUNT ON;
    -- 写法 A：局部变量屏蔽嗅探，优化器用平均密度估计
    DECLARE @s TINYINT = @Status;
    SELECT [OrderId], [TotalAmount] FROM [Order] WHERE [Status] = @s;
    -- 写法 B：每次重编译，按当前值选最优计划
    SELECT [OrderId], [TotalAmount] FROM [Order] WHERE [Status] = @Status OPTION (RECOMPILE);
    -- 写法 C：固定按某个典型值优化，或按未知值（密度）优化
    SELECT [OrderId] FROM [Order] WHERE [Status] = @Status OPTION (OPTIMIZE FOR (@Status = 1));
    SELECT [OrderId] FROM [Order] WHERE [Status] = @Status OPTION (OPTIMIZE FOR UNKNOWN);
END
GO
EXEC [dbo].[usp_OrderByStatus] @Status = 1;

-- 4) 从估计偏差反推（开启实际计划后对比 Estimated/Actual Number of Rows）
SET STATISTICS IO ON;      -- 返回逻辑读/物理读次数，比「感觉慢」更可测
SET STATISTICS TIME ON;
SELECT [OrderId], [TotalAmount] FROM [Order] WHERE [CustomerId] = 7 AND [CreatedAt] >= '20260101';
SET STATISTICS IO OFF;
SET STATISTICS TIME OFF;

-- 5) 反例：把 RECOMPILE / NOLOCK / 强制索引当默认前缀
-- 高频小查询加 RECOMPILE → 每秒编译数十次，CPU 成为瓶颈；先查统计信息与索引设计
```

## 34. 原理：执行计划怎么读（Seek / Scan / Key Lookup / Sort / Spool）

看懂「写法为什么慢」需要能读执行计划的几个核心算子。**Index Seek**：从 B+树根按键定位到叶子范围，只触碰相关页，复杂度 O(log n + 命中行数)；**Index Scan / Table Scan**：把整个索引/堆从头读到尾，O(n)，不一定是坏事——需要全表数据时 Scan 比「逐行 Seek + 回表」更省。**Key Lookup / RID Lookup**：非聚集索引里没有查询需要的全部列时，按行定位符回聚集索引/堆取列，是**逐行随机 I/O**；`Actual Number of Executions` 显示它被执行了多少次，几十万次就是灾难，修法是 `INCLUDE` 覆盖列或改让优化器选 Scan。**Sort**：按 `ORDER BY`/`GROUP BY`/`DISTINCT`/Merge Join 输入要求排序，O(n log n)，内存不足溢出 tempdb（计划里出现警告）；**Hash Match**：哈希聚合或 Hash Join，看 `Memory Grant` 与是否 `Spill to tempdb`；**Window Spool / Table Spool**：窗口函数或某些重放逻辑的中间缓存；**Nested Loops / Merge Join** 见第 29 节。

读计划的三个高信号位置：每个算子的**Estimated vs Actual Number of Rows**（估计偏差）、**Actual Number of Executions**（回表/内层被调多少次）、以及**箭头粗细与警告图标**（内存授予不足、隐式转换 `CONVERT_IMPLICIT`、缺失索引提示）。`SET SHOWPLAN_TEXT ON` / `SET STATISTICS PROFILE ON` 返回文本计划，`sys.dm_exec_query_plan(plan_handle)` 返回缓存的 XML 计划；图形计划在 SSMS 里最直观。注意**缺失索引提示只针对当前语句**且可能建议重复/重叠索引，不能照单全建（写放大，第 31 节）。

从原理反推写法：`SELECT *` 让「覆盖」几乎不可能，是 Key Lookup 泛滥的直接来源；`ORDER BY` 与复合索引键顺序一致可省 Sort；`GROUP BY` 键与索引一致可用 Stream Aggregate 省 Sort/Hash；`SELECT DISTINCT` 与 `UNION` 会引入 Sort/Hash 去重；`INCLUDE` 列是覆盖的正规解法，`WITH (INDEX(...))` 强制索引只是绕过优化器判断的临时手段。与 C# 的差别：C# 里 `List.Find` 是 O(n) 线性扫描、`Dictionary.TryGetValue` 是 O(1) 哈希，语言层就决定了复杂度；SQL 里你写的是关系表达式，复杂度由优化器选的物理算子决定，所以「同一条 SQL 换个数据量就变慢」是常态而非异常。

```sql
-- 1) 文本执行计划：看每个算子的物理/逻辑操作与估计行数
SET SHOWPLAN_TEXT ON;
GO
SELECT [OrderId], [TotalAmount] FROM [Order] WHERE [CustomerId] = 7;
GO
SET SHOWPLAN_TEXT OFF;
GO

-- 2) 实际计划 + IO/时间统计（排查三件套）
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS PROFILE ON;
SELECT o.[OrderId], o.[OrderNo], o.[TotalAmount], o.[Status]
FROM [Order] AS o WHERE o.[CustomerId] = 7 ORDER BY o.[CreatedAt] DESC;
SET STATISTICS PROFILE OFF;
SET STATISTICS IO OFF;
SET STATISTICS TIME OFF;

-- 3) Key Lookup 的成因与覆盖解法（对照）
-- 索引 IX_Order_CustomerId_CreatedAt INCLUDE (Status, TotalAmount)，但没含 OrderNo
SELECT [CustomerId], [CreatedAt], [Status], [TotalAmount]
FROM [Order] WHERE [CustomerId] = 7;                 -- 覆盖：只有 Index Seek，无 Lookup
SELECT [CustomerId], [CreatedAt], [OrderNo]
FROM [Order] WHERE [CustomerId] = 7;                 -- OrderNo 不在索引 → Key Lookup 逐行回表
-- 修法：把 OrderNo 加进 INCLUDE，或确认行数很多时让优化器自然选 Scan
-- CREATE INDEX ... INCLUDE ([Status],[TotalAmount],[OrderNo]) ...

-- 4) 缓存计划与缺失索引 DMV（只读，提示仅供参考）
SELECT qp.[query_plan], qs.[execution_count], qs.[total_logical_reads], qs.[total_elapsed_time]
FROM sys.dm_exec_query_stats AS qs
CROSS APPLY sys.dm_exec_query_plan(qs.[plan_handle]) AS qp
ORDER BY qs.[total_logical_reads] DESC;
SELECT d.[statement], d.[equality_columns], d.[inequality_columns], d.[included_columns], s.[user_seeks]
FROM sys.dm_db_missing_index_details AS d
JOIN sys.dm_db_missing_index_groups AS g ON g.[index_handle] = d.[index_handle]
JOIN sys.dm_db_missing_index_group_stats AS s ON s.[group_handle] = g.[index_group_handle]
WHERE d.[database_id] = DB_ID()              -- DB_ID() 取当前库 id；DMV 是实例级的
ORDER BY s.[user_seeks] DESC;

-- 5) 反例：SELECT * 让覆盖失效
-- SELECT * FROM [Order] WHERE [CustomerId] = 7;   -- 需要全部列 → 必然回表或全表扫描
```

## 35. 综合：一条真实业务链路（筛选 → 分页 → 统计 → 批量更新 → 事务）逐段注释

把前面所有关键字放进公司里每天都会写的一条链路：**按可选条件筛选订单、分页返回、同时给出汇总统计、再把本页订单批量推进状态、全程一个事务并给明确结果**。这里要处理的真实问题是：可选参数怎么写才不毁掉索引（`@customerId IS NULL OR 列 = @customerId` 这种写法会因参数嗅探与 OR 导致坏计划，大表上更稳的是 `OPTION (RECOMPILE)` 或动态 `sp_executesql` 只拼实际存在的条件）；分页必须稳定排序；统计与明细要同一次扫描口径一致（用 CTE 得到同一个结果集再分别取）；批量更新用表变量传 id 清单避免长 `IN` 列表；失败时返回错误号与 0 行而不是抛异常给上层当流程控制。

逐段对应知识点：`WITH`/CTE（第 20 节）、`WHERE`/`AND`/半开区间（第 12 节）、`IS NULL` 可选参数、`ORDER BY` + tie-breaker + `OFFSET FETCH`（第 15 节）、`COUNT(*) OVER()` 窗口函数取总行数（第 21 节，省一次单独 COUNT 往返）、`CASE`/`ISNULL`（第 17 节）、表变量 + `JOIN` 批量更新（第 7 节）、`OUTPUT` 审计（第 6/7 节）、`BEGIN TRAN`/`TRY...CATCH`/`XACT_ABORT`/`XACT_STATE`（第 23 节）、`@@ROWCOUNT` 明确结果（第 7 节）、`OPTION (RECOMPILE)`（第 33 节）。

```sql
CREATE OR ALTER PROCEDURE [dbo].[usp_OrderPageAndAdvance]
    @customerId INT = NULL,                 -- 可选条件：NULL 表示不过滤
    @status     TINYINT = NULL,
    @from       DATE = '20260101',
    @to         DATE = '20260201',
    @pageSize   INT = 20,
    @pageIndex  INT = 0,
    @affected   INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    DECLARE @ids TABLE ([OrderId] INT PRIMARY KEY);
    BEGIN TRY
        BEGIN TRAN;

        ;WITH Filtered AS (                     -- WITH：把筛选口径集中，明细与统计同源
            SELECT o.[OrderId], o.[OrderNo], o.[CustomerId], o.[Status],
                   o.[TotalAmount], o.[CreatedAt]
            FROM [Order] AS o
            WHERE o.[IsDeleted] = 0                        -- 行级条件放 WHERE，早过滤
              AND o.[CreatedAt] >= @from AND o.[CreatedAt] < @to   -- 半开区间不漏末尾一天
              AND (@customerId IS NULL OR o.[CustomerId] = @customerId)  -- 可选参数
              AND (@status IS NULL OR o.[Status] = @status)
        ), Paged AS (
            SELECT f.*,
                   COUNT(*) OVER () AS TotalCount         -- 窗口函数：一次扫描同时给总行数
            FROM Filtered AS f
            ORDER BY f.[CreatedAt] DESC, f.[OrderId] DESC -- 稳定排序（唯一 tie-breaker）
            OFFSET @pageIndex * @pageSize ROWS FETCH NEXT @pageSize ROWS ONLY
        )
        SELECT [OrderId], [OrderNo], [CustomerId], [Status], [TotalAmount], [CreatedAt],
               [TotalCount],
               CASE WHEN [TotalAmount] >= 1000.00 THEN N'大单' ELSE N'常规' END AS [Level],
               ISNULL(([TotalCount] + @pageSize - 1) / NULLIF(@pageSize, 0), 0) AS [PageCount]
               -- 向上取整的页数；NULLIF 避免除零，整数除法下 (总数 + 页大小 - 1) / 页大小
        FROM Paged;

        -- 把本页 id 收进表变量，供批量更新与审计复用
        INSERT INTO @ids ([OrderId])
        SELECT [OrderId] FROM [Order]
        WHERE [IsDeleted] = 0 AND [CreatedAt] >= @from AND [CreatedAt] < @to
          AND (@customerId IS NULL OR [CustomerId] = @customerId)
          AND (@status IS NULL OR [Status] = @status)
        ORDER BY [CreatedAt] DESC, [OrderId] DESC
        OFFSET @pageIndex * @pageSize ROWS FETCH NEXT @pageSize ROWS ONLY;

        UPDATE o
        SET    o.[Status] = 2
        OUTPUT INSERTED.[OrderId], DELETED.[Status] AS OldStatus, INSERTED.[Status] AS NewStatus
        FROM   [Order] AS o JOIN @ids AS t ON t.[OrderId] = o.[OrderId]
        WHERE  o.[Status] = 1;                          -- 状态条件 = 乐观并发保护
        SET @affected = @@ROWCOUNT;                      -- 明确结果：0 表示无可推进订单
        COMMIT;
        RETURN 0;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK;
        SET @affected = 0;
        RETURN ERROR_NUMBER();                           -- 明确错误号，不用异常当流程控制
    END CATCH
END
GO

DECLARE @rc INT, @n INT = 0;
EXEC @rc = [dbo].[usp_OrderPageAndAdvance] @customerId = 7, @status = 1,
     @pageSize = 20, @pageIndex = 0, @affected = @n OUTPUT;
SELECT @rc AS ReturnCode, @n AS AdvancedRows;
```

## 36. 综合：批量导入与对账（MERGE + OUTPUT + 分批 + 失败收集 + 明确结果）

第二个综合场景是**导入一批外部订单**：源数据可能重复、可能有脏值、可能部分失败，公司里的要求是「好的落库、坏的留痕、整个批次给一份明确统计」，而不是一条语句报错就全批丢失或半批静默写入。组合的知识点：`TRY_CAST` 给脏值明确 NULL（第 18 节）、`ROW_NUMBER` 去重（第 21 节）、`MERGE` 单语句 upsert（第 9 节）、`OUTPUT $action` 审计（第 9 节）、`TRY...CATCH` + 事务（第 23 节）、`WHILE` 分批（第 8/31 节）、`@@ROWCOUNT` 与返回码（第 7 节）。

关键设计取舍：脏值不在 `MERGE` 里用 `WHERE` 悄悄丢掉，而是先落到 `@rejected` 表变量，让调用方拿到「哪些行、什么原因」的明确结果；`MERGE` 的 `ON` 列必须有唯一索引（`UQ_Order_OrderNo`），否则 8672；`OUTPUT ... INTO` 只输出到表变量，避免 OUTPUT 目标上的触发器/约束干扰；事务包住「去重 + upsert + 审计写入」三步，保证要么整批生效要么全回滚；失败时 `RETURN ERROR_NUMBER()`，同时 `@rejected` 已在事务外持久化（若需要失败也留痕，应在 CATCH 里把拒绝表写入独立日志表，注意那次写入在新事务里）。

```sql
CREATE OR ALTER PROCEDURE [dbo].[usp_ImportOrders]
    @inserted INT OUTPUT, @updated INT OUTPUT, @rejected INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    DECLARE @raw TABLE ([OrderNo] NVARCHAR(32), [CustomerText] NVARCHAR(50),
                        [AmountText] NVARCHAR(50), [SourceId] INT);
    DECLARE @clean TABLE ([OrderNo] NVARCHAR(32) PRIMARY KEY, [CustomerId] INT,
                          [TotalAmount] DECIMAL(18,2), [SourceId] INT);
    DECLARE @bad TABLE ([SourceId] INT, [Reason] NVARCHAR(100));
    DECLARE @act TABLE ([Act] NVARCHAR(10), [OrderNo] NVARCHAR(32));
    DECLARE @errNo INT = 0;                       -- 明确返回码：0 成功，非 0 为错误号
    -- 实际项目里 @raw 来自表值参数(TVP)/SqlBulkCopy 落 staging 表，此处用 VALUES 演示
    INSERT INTO @raw VALUES (N'SO-20261221-0001', N'7',  N'268.50', 1),
                            (N'SO-20261221-0002', N'8',  N'99.00',  2),
                            (N'SO-20261221-0002', N'8',  N'99.00',  3),   -- 与上一行重复
                            (N'SO-20261221-0003', N'x',  N'59.00',  4),   -- 客户号脏值
                            (N'SO-20261221-0004', N'9',  N'bad',    5);   -- 金额脏值

    -- ① 清洗：TRY_CAST 给明确 NULL，坏行进 @bad（不抛异常、不静默丢弃）
    INSERT INTO @bad ([SourceId], [Reason])
    SELECT [SourceId], N'客户号或金额无法转换'
    FROM @raw
    WHERE TRY_CAST([CustomerText] AS INT) IS NULL OR TRY_CAST([AmountText] AS DECIMAL(18,2)) IS NULL;

    -- ② 去重：ROW_NUMBER 按 OrderNo 分组取一条（写进 @clean 的主键也挡重复）
    ;WITH Dedup AS (
        SELECT [OrderNo], TRY_CAST([CustomerText] AS INT) AS [CustomerId],
               TRY_CAST([AmountText] AS DECIMAL(18,2)) AS [TotalAmount], [SourceId],
               ROW_NUMBER() OVER (PARTITION BY [OrderNo] ORDER BY [SourceId]) AS rn
        FROM @raw
        WHERE TRY_CAST([CustomerText] AS INT) IS NOT NULL
          AND TRY_CAST([AmountText] AS DECIMAL(18,2)) IS NOT NULL
    )
    INSERT INTO @clean ([OrderNo], [CustomerId], [TotalAmount], [SourceId])
    SELECT [OrderNo], [CustomerId], [TotalAmount], [SourceId] FROM Dedup WHERE rn = 1;

    BEGIN TRY
        BEGIN TRAN;
        -- ③ 单语句 upsert：ON 列有唯一索引保证一对一；OUTPUT $action 给明确统计
        MERGE [Order] AS t
        USING @clean AS s
        ON t.[OrderNo] = s.[OrderNo]
        WHEN MATCHED AND t.[TotalAmount] <> s.[TotalAmount]
            THEN UPDATE SET t.[TotalAmount] = s.[TotalAmount]
        WHEN NOT MATCHED BY TARGET
            THEN INSERT ([OrderNo], [CustomerId], [TotalAmount], [Status], [CreatedAt])
                 VALUES (s.[OrderNo], s.[CustomerId], s.[TotalAmount], 0, SYSDATETIME())
        OUTPUT $action, INSERTED.[OrderNo] INTO @act;      -- 分号：MERGE 必须写

        SELECT @inserted = COUNT(*) FROM @act WHERE [Act] = N'INSERT';
        SELECT @updated  = COUNT(*) FROM @act WHERE [Act] = N'UPDATE';
        COMMIT;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK;
        SET @inserted = 0; SET @updated = 0;
        SET @errNo = ERROR_NUMBER();                       -- 2627/2601/547/8672/1205 等
    END CATCH
    -- 统一出口：无论成败都给「坏行明细 + 三个计数 + 返回码」，不让异常外泄
    SET @rejected = (SELECT COUNT(*) FROM @bad);
    SELECT [SourceId], [Reason] FROM @bad;                 -- 坏行明细：明确失败值而非异常
    RETURN @errNo;
END
GO

DECLARE @i INT, @u INT, @r INT, @rc INT;
EXEC @rc = [dbo].[usp_ImportOrders] @i OUTPUT, @u OUTPUT, @r OUTPUT;
SELECT @rc AS ReturnCode, @i AS Inserted, @u AS Updated, @r AS Rejected;
```

## 37. 综合：从原理反推写法 —— 错误写法与正确写法逐行对照

这一节把前面所有**原理结论**倒推回具体写法，每一组都给出「现象 → 根因（对应哪一节原理）→ 正确写法」。这样遇到看不懂或跑不对的语句时，能按现象定位到是哪一层机制没对上，而不是靠试错改关键字。

第一组：别名与执行顺序（第 10/28 节）。`WHERE` 里用 `SELECT` 别名 → 207，因为别名在 SELECT 阶段才产生。第二组：聚合位置（第 13/14/28 节）。`WHERE` 里放 `COUNT(*)` → 147，因为分组还没发生。第三组：LEFT JOIN 退化（第 11 节）。右表条件写 `WHERE` → 补空行被过滤，LEFT 变 INNER。第四组：NULL 三值逻辑（第 12/32 节）。`NOT IN` 遇 NULL 空集、`= NULL` 恒 0 行、CHECK 放行 NULL。第五组：SARGable（第 30 节）。列侧函数/算术/隐式转换/前导通配 → Seek 变 Scan。第六组：分页稳定与深分页（第 15 节）。无 tie-breaker 翻页重复、`OFFSET` 深分页变慢 → keyset。第七组：索引与写放大（第 19/31 节）。`SELECT *` 破坏覆盖、`DISTINCT` 掩盖一对多。第八组：事务与失败语义（第 23/31 节）。忘 COMMIT、XACT_ABORT OFF 部分提交、嵌套 ROLLBACK 全回滚。

```sql
-- ① 别名：WHERE 看不到 SELECT 别名 → 207；ORDER BY 可以
-- 错：SELECT [OrderId], UPPER([OrderNo]) AS No FROM [Order] WHERE No = N'X';
SELECT [OrderId], UPPER([OrderNo]) AS [No] FROM [Order] WHERE [OrderNo] = N'X';

-- ② 聚合位置：WHERE 早于 GROUP BY → 147；组级条件用 HAVING
-- 错：SELECT [CustomerId], COUNT(*) FROM [Order] WHERE COUNT(*) > 1 GROUP BY [CustomerId];
SELECT [CustomerId], COUNT(*) AS Cnt FROM [Order] GROUP BY [CustomerId] HAVING COUNT(*) > 1;

-- ③ LEFT JOIN：右表条件必须写 ON，写 WHERE 会退化成 INNER JOIN
-- 错：... LEFT JOIN [Customer] c ON c.[CustomerId] = o.[CustomerId] WHERE c.[Level] >= 1;
SELECT o.[OrderId], c.[Name] FROM [Order] AS o
LEFT JOIN [Customer] AS c ON c.[CustomerId] = o.[CustomerId] AND c.[Level] >= 1
WHERE o.[IsDeleted] = 0;

-- ④ NULL：NOT IN 有 NULL 返回空集；= NULL 恒 0 行
-- 错：WHERE [CustomerId] NOT IN (SELECT [CustomerId] FROM [Blacklist]);
SELECT c.[CustomerId] FROM [Customer] AS c
WHERE NOT EXISTS (SELECT 1 FROM [Blacklist] AS b WHERE b.[CustomerId] = c.[CustomerId]);

-- ⑤ SARGable：把运算挪到参数侧，前缀 LIKE 可 Seek
-- 错：WHERE YEAR([CreatedAt]) = 2026;  WHERE LEFT([OrderNo],10)=N'SO-2026122'; WHERE [OrderNo] LIKE N'%0001';
SELECT [OrderId] FROM [Order] WHERE [CreatedAt] >= '20260101' AND [CreatedAt] < '20270101';
SELECT [OrderId] FROM [Order] WHERE [OrderNo] LIKE N'SO-2026122%';

-- ⑥ 分页：稳定排序 + keyset 代替深 OFFSET
-- 错：ORDER BY [CreatedAt] DESC OFFSET 100000 ROWS FETCH NEXT 20 ROWS ONLY;
SELECT TOP (20) [OrderId], [CreatedAt] FROM [Order]
WHERE [IsDeleted] = 0 AND ([CreatedAt] < @lastCreatedAt
      OR ([CreatedAt] = @lastCreatedAt AND [OrderId] < @lastOrderId))
ORDER BY [CreatedAt] DESC, [OrderId] DESC;

-- ⑦ 覆盖与去重：显式列清单 + 修 JOIN，而不是 SELECT * / DISTINCT 掩盖
-- 错：SELECT DISTINCT o.* FROM [Order] o JOIN [OrderDetail] od ON od.[OrderId] = o.[OrderId];
SELECT o.[OrderId], o.[OrderNo] FROM [Order] AS o
WHERE EXISTS (SELECT 1 FROM [OrderDetail] AS od WHERE od.[OrderId] = o.[OrderId]);

-- ⑧ 事务：XACT_ABORT ON + TRY/CATCH + XACT_STATE，避免部分提交与悬挂事务
-- 错：BEGIN TRAN; INSERT ...; INSERT ...(失败); COMMIT;  -- 默认 XACT_ABORT OFF 可能提交部分结果
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRAN;
    INSERT INTO [Order] ([OrderNo],[CustomerId],[TotalAmount],[Status],[CreatedAt])
    VALUES (N'SO-20261221-0200', 7, 10.00, 0, SYSDATETIME());
    COMMIT;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK;
    SELECT ERROR_NUMBER() AS ErrNo;
END CATCH
```

## 38. 综合：边界与失败结果的明确值（错误号、NULL、空集与 `@@ROWCOUNT`）

最后把「失败时长什么样」系统化。SQL 的失败有两类：**语句被拒绝（错误号 + 事务内可能回滚）** 与 **语句成功但没有命中（0 行 / NULL / 空结果集）**。公司代码要的是「明确结果」而不是把异常当流程控制，所以 `@@ROWCOUNT = 0`、`COUNT(*) = 0`、`TRY_CAST` 返回 NULL、`LAG` 默认值、`ISNULL(SUM(...), 0.00)`、`NULLIF` 避免除零、`OUTPUT` 表变量为空，都属于**可预期的明确结果**，应由 `IF`/`CASE` 分支处理；而约束冲突、类型转换失败、死锁等属于**错误号**，应在 `TRY...CATCH` 里用 `ERROR_NUMBER()` 记录并返回明确错误码。

常见错误号对照：2627（主键/唯一约束冲突，含对象名）、2601（唯一索引冲突）、547（FK 或 CHECK 冲突）、515（不能将 NULL 插入 NOT NULL 列）、8152/2628（字符串或二进制数据被截断）、8114/245（类型转换失败）、8134（除零）、207（列名无效）、147（聚合不能出现在 WHERE）、8120（列不在 GROUP BY 或聚合中）、4108（窗口函数只能出现在 SELECT/ORDER BY）、10713（MERGE 缺分号）、8672（MERGE 多次更新同一行）、4712（TRUNCATE 被外键引用）、1785（多条级联路径）、1205（死锁牺牲品）、9002（日志满）、530（递归 CTE 超过 MAXRECURSION）、11104（OFFSET/FETCH 缺 ORDER BY）、512（标量子查询返回多行）、3723（不能直接 DROP 约束自带索引）。

边界值的表现也要明确：`OFFSET` 超出总行数 → 返回**空结果集**（不是错误）；`TOP (0)` → 空结果集；对空表 `SUM`/`AVG` 返回 NULL 而 `COUNT(*)` 返回 0；`STRING_AGG` 对无行返回 NULL；`@@ROWCOUNT` 在 `SET @x = @@ROWCOUNT` 之后变成 1（要立刻存变量）；`SCOPE_IDENTITY()` 在失败插入后保留上一次成功值（不能当成功标志）；`OUTPUT` 到表变量在语句报错时**不会写入**；`TRY...CATCH` 里 `XACT_STATE() = -1` 时只能 ROLLBACK，任何 COMMIT 都会再报错。

```sql
-- 1) 预期内的「没有命中」：明确结果，不用异常
DECLARE @n INT = 0;
UPDATE [Order] SET [Status] = 2 WHERE [OrderId] = -1 AND [Status] = 1;
SET @n = @@ROWCOUNT;               -- 0：明确结果，立刻存变量
SELECT @n AS Affected,
       CASE WHEN @n = 0 THEN N'未命中' ELSE N'已更新' END AS ResultText,
       (SELECT COUNT(*) FROM [Order] WHERE [OrderId] = -1) AS EmptyCount,   -- 0
       (SELECT SUM([TotalAmount]) FROM [Order] WHERE [OrderId] = -1) AS EmptySum,  -- NULL
       ISNULL((SELECT SUM([TotalAmount]) FROM [Order] WHERE [OrderId] = -1), 0.00) AS SafeSum;  -- 0.00

-- 2) 错误号统一收集（TRY/CATCH 里返回明确值）
BEGIN TRY
    INSERT INTO [Order] ([OrderNo],[CustomerId],[TotalAmount],[Status],[CreatedAt])
    VALUES (N'SO-20261221-0001', 7, 10.00, 0, SYSDATETIME());   -- 单号可能重复 → 2627
END TRY
BEGIN CATCH
    SELECT ERROR_NUMBER() AS ErrNo, ERROR_SEVERITY() AS Sev, ERROR_STATE() AS St,
           ERROR_LINE() AS ErrLine, ERROR_MESSAGE() AS Msg;      -- 明确错误号，不吞异常也不当流程
END CATCH

-- 3) 边界：OFFSET 越界、TOP(0)、空集聚合、@@ROWCOUNT 被 SET 覆盖
SELECT [OrderId] FROM [Order] ORDER BY [OrderId] OFFSET 1000000 ROWS FETCH NEXT 20 ROWS ONLY;  -- 空结果集
SELECT TOP (0) [OrderId] FROM [Order];                          -- 空结果集，无错误
SELECT COUNT(*) AS Cnt, SUM([TotalAmount]) AS S, AVG([TotalAmount]) AS A,
       STRING_AGG([OrderNo], N',') AS Agg FROM [Order] WHERE 1 = 0;  -- 0 / NULL / NULL / NULL
DECLARE @r1 INT = 0; SELECT @r1 = COUNT(*) FROM [Order] WHERE 1 = 0;
SELECT @@ROWCOUNT AS AfterSet;            -- 1：SET/SELECT 赋值本身也是一条语句，会覆盖 @@ROWCOUNT

-- 4) 错误号速查表（讲解用，非执行语句）
-- 2627/2601 唯一冲突 | 547 FK/CHECK | 515 NOT NULL | 8152/2628 截断 | 8114/245 转换失败
-- 8134 除零 | 207 列名无效 | 147 WHERE 里有聚合 | 8120 列未分组 | 4108 窗口函数位置
-- 10713 MERGE 缺分号 | 8672 MERGE 多次更新同一行 | 4712 TRUNCATE 被引用 | 1785 多级联路径
-- 1205 死锁 | 9002 日志满 | 530 递归超限 | 11104 缺 ORDER BY | 512 标量子查询多行

-- 5) XACT_STATE = -1 时只能回滚
BEGIN TRY
    BEGIN TRAN;
    INSERT INTO [OrderDetail] ([OrderId],[ProductId],[Quantity],[UnitPrice])
    VALUES (-1, 101, 1, 10.00);           -- FK 冲突 → 547，XACT_ABORT ON 时事务进入不可提交状态
    COMMIT;
END TRY
BEGIN CATCH
    IF XACT_STATE() = -1 ROLLBACK;         -- 此时 COMMIT 会再报 3930
    SELECT ERROR_NUMBER() AS ErrNo;
END CATCH
```
