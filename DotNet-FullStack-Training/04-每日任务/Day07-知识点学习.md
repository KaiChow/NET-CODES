# Day 7 知识点：数据库、表、主键、外键、NULL、数据类型

## 1. 数据库、架构与表：物理层发生了什么

`CREATE DATABASE` 建库时 SQL Server 生成数据文件（`.mdf`）与日志文件（`.ldf`）；数据按 **8KB 页** 存放，8 个连续页组成一个区，行就存在页里。`dbo` 是默认架构（schema），写全名 `dbo.WorkItem` 避免同名对象歧义；`[User]` 这类与关键字冲突的名字必须用方括号括起来。`GO` **不是 SQL 语句**，是客户端工具（SSMS / sqlcmd）的批处理分隔符：遇到 `GO` 就把前面整批发给服务器，所以 `CREATE TABLE` 后必须 `GO` 才能在同一脚本里 `ALTER`/`INSERT` 它，而脚本里的变量不会跨 `GO` 存活。

一张表没有聚集索引时叫**堆**（heap），行物理上无序，查找靠全表扫描或行号；建了聚集索引后变成 B 树，叶节点就是数据行本身，按聚集键有序。这是后面「主键、索引」所有性能讨论的物理基础。

```sql
CREATE DATABASE WorkTrackerPro_Training;
GO
USE WorkTrackerPro_Training;
GO

-- 架构与表：列必须有名字和数据类型
CREATE TABLE dbo.WorkItem
(
    Id          int           NOT NULL,
    Title       nvarchar(200) NOT NULL,
    CreatedAt   datetime2(0)  NOT NULL
);
GO

-- 只读元数据检查：确认表与列确实建成了
SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME, DATA_TYPE, IS_NULLABLE
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_NAME = N'WorkItem'
ORDER BY ORDINAL_POSITION;
GO
```

## 2. 数据类型：精度、存储代价与选型

整数用 `int`（4 字节，约 ±21 亿）/ `bigint`（8 字节）；`nvarchar(n)` 是 Unicode，n 指**字节对数量即字符数**，最多占 2n 字节，中文按 1 字符计，写中文字面量必须加 `N` 前缀（不加会按当前代码页转成 `varchar`，中文可能变 `?`）；`nvarchar(max)` 超过约 8000 字节时把内容移到行外存储，行里只留指针，适合长文本但不宜放进频繁扫描的列表列。

**金额一律 `decimal(p, s)`**：p 是总位数、s 是小数位，`decimal(18,2)` 精确表示到分，对应 C# 的 `decimal`（字面量带 `m`）；`float` / `real` 是二进制近似值，`0.1 + 0.2 != 0.3`，金额和任何要精确比较的汇总都不能用。时间用 `datetime2(p)`，p 是小数秒精度，`datetime2(0)` 精确到秒；布尔用 `bit`（0/1，可空时占额外位图）；全局标识用 `uniqueidentifier`（GUID，16 字节，比 int 大 4 倍，做聚集键会导致页分裂与碎片，通常只当业务编号而非主键）。

列长度不是随便填的：它决定页里能放多少行、索引键允许的最大长度（非聚集索引键有字节上限），也要与 C# 侧的长度校验保持一致，否则应用放过了超长数据，写库时才报错。

```sql
CREATE TABLE dbo.Quote
(
    Id            int             NOT NULL,
    QuoteNo       nvarchar(50)    NOT NULL,
    CustomerName  nvarchar(100)   NOT NULL,
    Amount        decimal(18, 2)  NOT NULL,   -- 精确金额
    Remark        nvarchar(max)   NULL,       -- 长文本，超出则行外存储
    IsConfirmed   bit             NOT NULL,
    ExternalKey   uniqueidentifier NULL,
    CreatedAt     datetime2(0)    NOT NULL
);
GO

SELECT N'已确认' AS Label;       -- N 前缀：Unicode 字面量
```

## 3. 主键、IDENTITY 与约束：不只是「不重复」

`PRIMARY KEY` = 唯一 + 非空，且**默认创建聚集索引**，因此主键的选择直接决定表的物理排序：用递增 `int IDENTITY(1,1)` 时新行总追加到 B 树右端，页分裂少；用随机 GUID 做聚集主键会在中间频繁插入，产生碎片。主键不是「业务编号」，业务编号会变、可能重复，主键应当是稳定、窄、递增的代理键。

`IDENTITY` 由数据库自动生成值，但**不保证连续**：事务回滚、批量插入失败都会烧掉号段，别拿它当「无缺号的单据号」。`UNIQUE` 保证列值不重复并隐式创建非聚集索引；`DEFAULT` 给缺省值（常用于创建时间、状态初值）；`CHECK` 限制取值范围，约束写在数据库层比只靠应用校验可靠——多个写入方（脚本、批处理、别的系统）都绕不过去，且优化器会信任 `CHECK` 做逻辑简化。给约束显式命名（`PK_` / `UQ_` / `DF_` / `CK_` / `FK_` 前缀）是为了日后 `ALTER TABLE DROP CONSTRAINT` 时能定位，自动生成的名字在不同环境不一致。

```sql
CREATE TABLE dbo.WorkItem
(
    Id             int IDENTITY(1,1) NOT NULL,
    Title          nvarchar(200)     NOT NULL,
    EstimateHours  decimal(9, 2)     NOT NULL CONSTRAINT DF_WorkItem_Hours DEFAULT (0),
    CreatedAt      datetime2(0)      NOT NULL CONSTRAINT DF_WorkItem_Created DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_WorkItem PRIMARY KEY (Id),                       -- 默认聚集索引
    CONSTRAINT UQ_WorkItem_Title UNIQUE (Title),                   -- 隐式非聚集索引
    CONSTRAINT CK_WorkItem_Hours CHECK (EstimateHours >= 0),
    CONSTRAINT CK_WorkItem_Title CHECK (LEN(LTRIM(RTRIM(Title))) > 0)
);
GO
```

## 4. 外键、引用完整性与级联行为

`FOREIGN KEY ... REFERENCES` 让从表的列值必须在主表存在（或为 NULL），由数据库在**每次写入时**做检查：插从表要查主表、删/改主表要查从表，因此外键列几乎总该配一个非聚集索引——没有索引时这些检查会退化成全表扫描，还容易在并发下升级锁、造成阻塞。

`ON DELETE` / `ON UPDATE` 决定主表行变动时从表怎么办：不写默认 `NO ACTION`（阻止删除被引用的行，最安全）；`CASCADE` 自动连带删除从表行，方便但一次 DELETE 可能悄悄删掉大量数据，业务上通常只在「从表离了主表毫无意义」时用；`SET NULL` / `SET DEFAULT` 把从表列置空或置默认值，要求该列可空。一对多 JOIN 时主表一行对应从表多行，结果行数会变多（Day 9 会展开聚合口径）。

```sql
CREATE TABLE dbo.Comment
(
    Id          int IDENTITY(1,1) NOT NULL,
    WorkItemId  int               NOT NULL,
    Content     nvarchar(max)     NOT NULL,
    CreatedAt   datetime2(0)      NOT NULL CONSTRAINT DF_Comment_Created DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_Comment PRIMARY KEY (Id),
    CONSTRAINT FK_Comment_WorkItem FOREIGN KEY (WorkItemId)
        REFERENCES dbo.WorkItem (Id)
        ON DELETE NO ACTION        -- 阻止删除还有评论的任务；需要级联时再显式改 CASCADE
        ON UPDATE NO ACTION
);
GO

-- 外键列建索引：支撑引用完整性检查与按任务查评论
CREATE INDEX IX_Comment_WorkItemId ON dbo.Comment (WorkItemId);
GO
```

## 5. NULL 与三值逻辑：存储、判断、聚合

NULL 表示「没有值 / 未知」，不是空字符串、不是 0。行内有一张**空值位图**记录每列是否为 NULL，NULL 列不存实际数据（但占位），所以「允许 NULL」不仅是语义选择，也影响行大小与索引：可空列上的 `WHERE col = @x` 永远不匹配 NULL 行，`IS NULL` 判断本身可以被索引支持。SQL 是**三值逻辑**（TRUE / FALSE / UNKNOWN），`WHERE` 只保留 TRUE，UNKNOWN 与 FALSE 一样被丢弃；`NOT` 作用于 UNKNOWN 仍是 UNKNOWN。

`= NULL` 永远不成立，必须用 `IS NULL` / `IS NOT NULL`。`NOT IN` 子查询里只要含一个 NULL，整个结果就是空集（因为 `x NOT IN (..., NULL)` 恒为 UNKNOWN），要先排除 NULL 或改用 `NOT EXISTS`。`COALESCE` 给 NULL 兜底值（对标 C# 的 `??`，可接多个参数，返回类型按数据类型优先级决定）；`ISNULL` 只接两个参数且结果类型被第一个参数固定，容易截断，跨库脚本优先 `COALESCE`。聚合函数大多忽略 NULL（Day 9 展开），`LEFT JOIN` 没匹配到时右表列全是 NULL。

```sql
SELECT Id, Title, Description
FROM dbo.WorkItem
WHERE Description IS NULL;                  -- 正确

SELECT Id,
       COALESCE(Description, N'（无描述）') AS DescriptionText,
       COALESCE(EstimateHours, 0)          AS Hours
FROM dbo.WorkItem;

SELECT Id FROM dbo.WorkItem
WHERE Id NOT IN (SELECT WorkItemId FROM dbo.Comment);   -- 子查询含 NULL 时结果为空

-- 稳妥写法：显式排除 NULL
SELECT Id FROM dbo.WorkItem
WHERE Id NOT IN (SELECT WorkItemId FROM dbo.Comment WHERE WorkItemId IS NOT NULL);
```

## 6. 建表取舍：可空性、默认值、命名与对齐

**能 `NOT NULL` 就别 `NULL`**：可空列让每个消费方都要写兜底分支，也让 `=`/`<>`/`NOT IN`/聚合处处有坑。真正的「尚未填写」（描述、截止日期、负责人）才用 `NULL`，并配 `COALESCE` 给前端可读文案。时间列用 `DEFAULT (SYSDATETIME())` 让数据库统一生成，避免各写入方时钟/时区不一致；`bit` 状态列给 `DEFAULT (0/1)`，避免插入时必须显式列出所有列。

表名用单数或复数全项目统一，列名不自带类型后缀（不写 `TitleStr`）；约束、索引显式命名；金额统一 `decimal(18,2)`、工时 `decimal(9,2)`；`nvarchar(n)` 的 n 与 C# 侧校验长度一致。这样应用、脚本、报表三方的口径才对得上，后面接 EF Core 映射（Day 14）时也不用回头改表。

```sql
CREATE TABLE dbo.[User]
(
    Id          int IDENTITY(1,1) NOT NULL,
    DisplayName nvarchar(100)     NOT NULL,
    IsActive    bit               NOT NULL CONSTRAINT DF_User_Active DEFAULT (1),
    CONSTRAINT PK_User PRIMARY KEY (Id)
);
GO
```

## 7. 综合：设计任务表

把前面几点合成一组教学用表：主表 `WorkItem`、从表 `Comment`、训练数据表 `[User]`。列定义对齐需求里的核心字段（Id、Title、Description、AssigneeId、DueDate、CreatedAt、UpdatedAt）；`Status` / `Priority` 的**具体取值规则不在本讲定义**，只演示列类型与可空性。必填列 `NOT NULL` 配 `DEFAULT`，可选列 `NULL`；外键列单独建索引；约束全部显式命名。

```sql
CREATE TABLE dbo.WorkItem
(
    Id          int IDENTITY(1,1) NOT NULL,
    Title       nvarchar(200)     NOT NULL,
    Description nvarchar(max)     NULL,        -- 可空：尚未填写
    Status      nvarchar(20)      NOT NULL,    -- 取值规则由需求另行确定
    Priority    nvarchar(20)      NOT NULL,
    EstimateHours decimal(9, 2)   NOT NULL CONSTRAINT DF_WorkItem_Hours DEFAULT (0),
    AssigneeId  int               NULL,        -- 负责人可空
    DueDate     datetime2(0)      NULL,
    CreatedAt   datetime2(0)      NOT NULL CONSTRAINT DF_WorkItem_Created DEFAULT (SYSDATETIME()),
    UpdatedAt   datetime2(0)      NULL,
    CONSTRAINT PK_WorkItem PRIMARY KEY (Id),
    CONSTRAINT CK_WorkItem_Title CHECK (LEN(LTRIM(RTRIM(Title))) > 0),
    CONSTRAINT CK_WorkItem_Hours CHECK (EstimateHours >= 0),
    CONSTRAINT FK_WorkItem_User FOREIGN KEY (AssigneeId)
        REFERENCES dbo.[User] (Id) ON DELETE SET NULL
);
GO

CREATE INDEX IX_WorkItem_AssigneeId ON dbo.WorkItem (AssigneeId);
CREATE INDEX IX_WorkItem_CreatedAt  ON dbo.WorkItem (CreatedAt);
GO

CREATE TABLE dbo.Comment
(
    Id          int IDENTITY(1,1) NOT NULL,
    WorkItemId  int               NOT NULL,
    Content     nvarchar(max)     NOT NULL,
    CreatedBy   int               NULL,
    CreatedAt   datetime2(0)      NOT NULL CONSTRAINT DF_Comment_Created DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_Comment PRIMARY KEY (Id),
    CONSTRAINT FK_Comment_WorkItem FOREIGN KEY (WorkItemId)
        REFERENCES dbo.WorkItem (Id)
);
GO

CREATE INDEX IX_Comment_WorkItemId ON dbo.Comment (WorkItemId);
GO
```
