# Day 7 知识点：数据库、表、主键、外键、NULL、数据类型

## 1. 数据库与表

`CREATE DATABASE` 建库，`USE` 切换当前库，`CREATE TABLE` 建表。SQL Server 用 `dbo` 架构名做前缀，写全名 `dbo.WorkItem` 避免歧义；`[User]` 这类与关键字冲突的名字要用方括号括起来。表由列组成，每列都要有名字和数据类型。

```sql
CREATE DATABASE WorkTrackerPro_Training;
GO
USE WorkTrackerPro_Training;
GO

CREATE TABLE dbo.WorkItem
(
    Id          int           NOT NULL,
    Title       nvarchar(200) NOT NULL,
    CreatedAt   datetime2(0)  NOT NULL
);
GO
```

## 2. 数据类型

整数用 `int` / `bigint`；文本用 `nvarchar(n)`（Unicode，按字符计长度）或 `nvarchar(max)`，写中文字面量要加 `N` 前缀；精确金额一律 `decimal(p, s)`，不要用 `float` / `real`（会有精度误差，对应 C# 里金额用 `decimal`）；时间用 `datetime2`；布尔用 `bit`；全局标识用 `uniqueidentifier`。`nvarchar(n)` 的 n 要与 C# 侧长度校验保持一致。

```sql
CREATE TABLE dbo.Quote
(
    Id          int             NOT NULL,
    QuoteNo     nvarchar(50)    NOT NULL,
    CustomerName nvarchar(100)  NOT NULL,
    Amount      decimal(18, 2)  NOT NULL,   -- 精确金额，p=总位数, s=小数位
    IsConfirmed bit             NOT NULL,
    CreatedAt   datetime2(0)    NOT NULL
);
GO

SELECT N'已确认' AS Label;      -- N 前缀表示 Unicode 字符串
```

## 3. 主键与约束

`PRIMARY KEY` 唯一标识一行且不允许 NULL；`IDENTITY(1,1)` 让数据库自动生成递增 Id；`UNIQUE` 保证列值不重复；`DEFAULT` 给缺省值；`CHECK` 限制取值范围。约束写在数据库层，比只靠应用代码校验更可靠。

```sql
CREATE TABLE dbo.WorkItem
(
    Id          int IDENTITY(1,1) NOT NULL,
    Title       nvarchar(200)     NOT NULL,
    EstimateHours decimal(9, 2)   NOT NULL CONSTRAINT DF_WorkItem_Hours DEFAULT (0),
    CreatedAt   datetime2(0)      NOT NULL CONSTRAINT DF_WorkItem_Created DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_WorkItem PRIMARY KEY (Id),
    CONSTRAINT UQ_WorkItem_Title UNIQUE (Title),
    CONSTRAINT CK_WorkItem_Hours CHECK (EstimateHours >= 0)
);
GO
```

## 4. 外键与一对多

`FOREIGN KEY ... REFERENCES` 建立主从关系：从表的列值必须在主表存在，或为 NULL。一对多 JOIN 时，主表一行可能对应从表多行，结果行数会变多，可用 `COUNT` / `GROUP BY` 聚合。`ON DELETE CASCADE` 会连同从表行一起删，业务上要谨慎选择；不写时默认阻止删除被引用的行。

```sql
CREATE TABLE dbo.Comment
(
    Id          int IDENTITY(1,1) NOT NULL,
    WorkItemId  int               NOT NULL,
    Content     nvarchar(max)     NOT NULL,
    CreatedAt   datetime2(0)      NOT NULL,
    CONSTRAINT PK_Comment PRIMARY KEY (Id),
    CONSTRAINT FK_Comment_WorkItem FOREIGN KEY (WorkItemId)
        REFERENCES dbo.WorkItem (Id)
);
GO

CREATE INDEX IX_Comment_WorkItemId ON dbo.Comment (WorkItemId);
GO
```

## 5. NULL 与三值逻辑

NULL 表示「没有值 / 未知」，不是空字符串也不是 0。判断必须用 `IS NULL` / `IS NOT NULL`，`= NULL` 永远不成立。SQL 是三值逻辑（TRUE / FALSE / UNKNOWN），`NOT IN` 的子查询里若含 NULL 会让结果为空集，这是常见陷阱。`COALESCE` 可给 NULL 兜底值，对标 C# 的 `??`。`LEFT JOIN` 没匹配到时，右表列全是 NULL。

```sql
SELECT Id, Title, Description
FROM dbo.WorkItem
WHERE Description IS NULL;                  -- 正确

SELECT Id, COALESCE(Description, N'（无描述）') AS DescriptionText,
       COALESCE(EstimateHours, 0) AS Hours
FROM dbo.WorkItem;

SELECT Id FROM dbo.WorkItem
WHERE Id NOT IN (SELECT WorkItemId FROM dbo.Comment);  -- 子查询含 NULL 时结果为空，需排除 NULL
```

## 6. 设计任务表

把前面几点合成一组教学用表：主表 `WorkItem`、从表 `Comment`、训练数据表 `[User]`。列定义对齐需求里的核心字段（Id、Title、Description、AssigneeId、DueDate、CreatedAt、UpdatedAt），`Status` / `Priority` 的具体取值规则不在本讲定义，只演示列类型与可空性。可空列用 `NULL`，必填列用 `NOT NULL` 配合 `DEFAULT`。

```sql
CREATE TABLE dbo.[User]
(
    Id          int IDENTITY(1,1) NOT NULL,
    DisplayName nvarchar(100)     NOT NULL,
    IsActive    bit               NOT NULL CONSTRAINT DF_User_Active DEFAULT (1),
    CONSTRAINT PK_User PRIMARY KEY (Id)
);
GO

CREATE TABLE dbo.WorkItem
(
    Id          int IDENTITY(1,1) NOT NULL,
    Title       nvarchar(200)     NOT NULL,
    Description nvarchar(max)     NULL,        -- 可空
    Status      nvarchar(20)      NOT NULL,    -- 取值规则由需求另行确定
    Priority    nvarchar(20)      NOT NULL,
    AssigneeId  int               NULL,        -- 负责人可空
    DueDate     datetime2(0)      NULL,
    CreatedAt   datetime2(0)      NOT NULL CONSTRAINT DF_WorkItem_Created DEFAULT (SYSDATETIME()),
    UpdatedAt   datetime2(0)      NULL,
    CONSTRAINT PK_WorkItem PRIMARY KEY (Id),
    CONSTRAINT CK_WorkItem_Title CHECK (LEN(LTRIM(RTRIM(Title))) > 0),
    CONSTRAINT FK_WorkItem_User FOREIGN KEY (AssigneeId) REFERENCES dbo.[User] (Id)
);
GO

CREATE TABLE dbo.Comment
(
    Id          int IDENTITY(1,1) NOT NULL,
    WorkItemId  int               NOT NULL,
    Content     nvarchar(max)     NOT NULL,
    CreatedBy   int               NULL,
    CreatedAt   datetime2(0)      NOT NULL CONSTRAINT DF_Comment_Created DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_Comment PRIMARY KEY (Id),
    CONSTRAINT FK_Comment_WorkItem FOREIGN KEY (WorkItemId) REFERENCES dbo.WorkItem (Id)
);
GO
```
