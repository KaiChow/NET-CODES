# Day 10 知识点：INSERT、UPDATE、DELETE、事务、索引基础

## 1. `INSERT`：单行、批量与 `INSERT ... SELECT`

`INSERT INTO 表 (列清单) VALUES (...)` 必须显式写列清单：表加列、列顺序变化、有 `DEFAULT` 的列时，不写列清单的脚本会悄悄错位或报错。SQL Server 支持一次 `VALUES` 多行（最多 1000 行），一次往返写多行比循环单行快得多（每句都有网络往返、日志写入与语句编译开销）。从别的表批量导入用 `INSERT ... SELECT`，是集合式写入，不逐行。

原理上每次插入都要写**事务日志**再改数据页，并维护该表所有索引；`IDENTITY` 由数据库在插入时分配，事务回滚后号段不归还（Day 7 已讲不保证连续）。`OUTPUT INSERTED.列` 基于 `inserted` 虚拟表把实际写入的行（含数据库生成的默认值与自增值）返回给调用方，比插入后再查一次可靠，尤其批量时能拿到「每一行对应的新 Id」。

```sql
-- 单行：显式列清单，未列出的列走 DEFAULT / NULL
INSERT INTO dbo.WorkItem (Title, Status, Priority, EstimateHours)
VALUES (N'写讲义', N'Open', N'Normal', 3.00);

-- 批量：一次语句写多行
INSERT INTO dbo.WorkItem (Title, Status, Priority, EstimateHours)
VALUES (N'跑验证', N'Open', N'Normal', 10.00),
       (N'写报表', N'Open', N'High',   5.50);

-- 从查询结果批量写入（集合式，不逐行）
INSERT INTO dbo.WorkItem (Title, Status, Priority, EstimateHours)
SELECT w.Title + N'（副本）', w.Status, w.Priority, w.EstimateHours
FROM dbo.WorkItem AS w
WHERE w.EstimateHours > 8;

-- OUTPUT：拿回数据库生成的值
DECLARE @NewIds TABLE (Id int NOT NULL, Title nvarchar(200) NOT NULL);
INSERT INTO dbo.WorkItem (Title, Status, Priority, EstimateHours)
OUTPUT INSERTED.Id, INSERTED.Title INTO @NewIds
VALUES (N'带 OUTPUT 的任务', N'Open', N'Normal', 1.00);

SELECT Id, Title FROM @NewIds;    -- 调用方直接得到新 Id，无需再查
```

## 2. 取回自增 Id 的几种方式与副作用

`SCOPE_IDENTITY()` 返回**当前作用域**最后生成的自增值，最常用；`@@IDENTITY` 是**当前会话**跨作用域（含触发器里插入别的表）的最后值，一旦表上有触发器就会拿到错误的 Id；`IDENT_CURRENT('表名')` 跨会话返回指定表的最后值，并发下更不可靠。`OUTPUT INSERTED.Id` 是批量场景的首选：它按行返回，不受作用域和并发影响，还能同时拿 `DEFAULT` 生成的 `CreatedAt`。

公司里主从表写入正是靠它：先插主表拿 Id，再拿这个 Id 插明细，整个过程放在一个事务里（第 7 节）。

```sql
DECLARE @NewId int;

INSERT INTO dbo.WorkItem (Title, Status, Priority, EstimateHours)
VALUES (N'主表任务', N'Open', N'Normal', 2.00);

SET @NewId = CONVERT(int, SCOPE_IDENTITY());     -- 当前作用域，不受触发器干扰
-- SET @NewId = @@IDENTITY;                     -- 反例：有触发器时可能拿到别的表的值

INSERT INTO dbo.Comment (WorkItemId, Content)
VALUES (@NewId, N'自动创建的第一条评论');

SELECT @NewId AS WorkItemId;
```

## 3. `UPDATE`：影响行数、条件更新与批量写法

`UPDATE` 一定要带 `WHERE`，漏掉就是全表更新（公司事故高频来源）。`@@ROWCOUNT` 返回上一条语句影响的行数，用来判断「是否真的改到了」：找不到目标行时 `UPDATE` **不报错**，只是影响 0 行，这就是必须检查行数的原因。

条件更新把业务前提写进 `WHERE`（`AND Status = N'原状态'`），数据库在写入瞬间重新判断，避免「先查后改」之间被别人改掉（乐观并发的 SQL 形态）；配合 `@@ROWCOUNT = 0` 给出明确失败结果，而不是抛异常。`UPDATE ... FROM` 能用 JOIN 的结果更新，但**同一行被多条匹配行命中时 SQL Server 只取其中一条且不保证是哪条**，容易写出不确定结果，公司里更推荐用 `MERGE` 或先聚合到每行唯一再更新。大批量更新要分批（`TOP (N)` 循环），否则一次事务持有大量锁、日志暴涨、阻塞在线请求。

```sql
DECLARE @Id int = 1;
DECLARE @Expected nvarchar(20) = N'Open';   -- 业务前提：只有当前状态符合才更新

UPDATE dbo.WorkItem
SET    EstimateHours = 4.00,
       UpdatedAt = SYSDATETIME()
WHERE  Id = @Id AND Status = @Expected;     -- 条件更新，防覆盖

IF @@ROWCOUNT = 0
    SELECT N'未更新：任务不存在或状态已变化' AS Result;   -- 明确失败结果
ELSE
    SELECT N'更新成功' AS Result;

-- 批量更新：按条件一次改多行
UPDATE dbo.WorkItem
SET    Priority = N'High'
WHERE  EstimateHours > 8 AND Priority = N'Normal';
SELECT @@ROWCOUNT AS AffectedRows;

-- 分批更新（大表避免长事务）：每次只处理一批
WHILE 1 = 1
BEGIN
    UPDATE TOP (500) dbo.WorkItem
    SET    UpdatedAt = SYSDATETIME()
    WHERE  UpdatedAt IS NULL;
    IF @@ROWCOUNT < 500 BREAK;             -- 不足一批说明处理完了
END
```

## 4. `DELETE`、`TRUNCATE` 与软删除

`DELETE` 逐行删除、每行写日志、可被 `WHERE` 过滤、会触发触发器、不重置 `IDENTITY`；`TRUNCATE TABLE` 直接释放数据页、日志量极小、速度极快，但**不能带 WHERE、不能用于被外键引用的表、会重置 IDENTITY、不触发 DELETE 触发器**。所以 `TRUNCATE` 只用于清空临时/ staging 表，业务表清理一律 `DELETE` + 明确条件，且按仓库规范执行前必须确认目标库、未经授权不做破坏性操作。

大批量删除同样分批，避免长事务与锁升级。外键约束会阻止删除被引用的主表行（Day 7 的 `NO ACTION`），此时要么先删从表，要么业务上改用**软删除**（加 `IsDeleted bit NOT NULL DEFAULT (0)`，查询统一带 `IsDeleted = 0`）：好处是可恢复、可审计、不破坏引用；代价是表持续变大、所有查询都要带条件、唯一索引要重新设计（否则「已删除」的行仍占用唯一键）。是否软删除属于业务规则，由需求确定，不在本讲定义。

```sql
-- 条件删除 + 影响行数检查
DECLARE @TargetId int = 99;
DELETE FROM dbo.WorkItem WHERE Id = @TargetId;
IF @@ROWCOUNT = 0
    SELECT N'无需删除：任务本来就不存在' AS Result;

-- 批量删除：先删从表再删主表（外键 NO ACTION 的顺序要求）
DELETE FROM dbo.Comment WHERE WorkItemId = @TargetId;
DELETE FROM dbo.WorkItem WHERE Id = @TargetId;

-- 分批删除大表
WHILE 1 = 1
BEGIN
    DELETE TOP (500) FROM dbo.Comment WHERE CreatedAt < '2020-01-01T00:00:00';
    IF @@ROWCOUNT < 500 BREAK;
END

-- staging 表才可 TRUNCATE：会重置 IDENTITY，业务表禁用
-- TRUNCATE TABLE dbo.StageImport;
```

## 5. 事务原理：ACID、日志与锁

事务是一组**要么全做、要么全不做**的操作（原子性），并保证一致性、隔离性、持久性。SQL Server 靠**预写日志（WAL）**实现：先写日志再改数据页，提交时日志落盘，崩溃后靠日志重做/撤销。为了隔离，写入会对涉及的行/页/表加锁，锁一直持有到事务结束——所以**事务必须短**，事务里不要做远程调用、等待用户输入、大批量无索引扫描，否则会长时间阻塞其他请求；锁数量过多时引擎还会把行锁**升级**为表锁，影响面更大。

`BEGIN TRANSACTION` 开始、`COMMIT TRANSACTION` 提交、`ROLLBACK TRANSACTION` 回滚；`@@TRANCOUNT` 表示当前嵌套层数（内层 COMMIT 只减计数，只有最外层真正提交）。`SET XACT_ABORT ON` 让运行时错误自动回滚整个事务，避免「错误被 TRY/CATCH 吃掉、事务却还挂着」的经典坑，公司脚本里通常默认打开。

```sql
SET XACT_ABORT ON;

BEGIN TRANSACTION;
    INSERT INTO dbo.WorkItem (Title, Status, Priority, EstimateHours)
    VALUES (N'事务内任务', N'Open', N'Normal', 1.00);
    SELECT @@TRANCOUNT AS NestedLevel;   -- 1
COMMIT TRANSACTION;
SELECT @@TRANCOUNT AS AfterCommit;       -- 0
```

## 6. 事务中的失败分支：`TRY/CATCH` + `XACT_STATE`

真实业务里「语句没报错但影响行数为 0」也要回滚（例如主表插入成功、明细条件不满足），所以除了捕获异常，还要用 `@@ROWCOUNT` 主动判断并 `ROLLBACK`。`TRY/CATCH` 里用 `XACT_STATE()` 判断事务状态：`1` 表示可提交、`-1` 表示**注定要回滚**（不可提交事务，只能 ROLLBACK）、`0` 表示没有活动事务。失败时给调用方明确结果（`SELECT` 一段错误信息或输出参数），不要把异常当流程控制，也不要让事务在异常路径上悬空——连接归还池后会带着未提交事务污染下一个请求。

```sql
SET XACT_ABORT ON;
DECLARE @Result nvarchar(100) = N'成功';

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @Id int;
    INSERT INTO dbo.WorkItem (Title, Status, Priority, EstimateHours)
    VALUES (N'主表', N'Open', N'Normal', 2.00);
    SET @Id = CONVERT(int, SCOPE_IDENTITY());

    INSERT INTO dbo.Comment (WorkItemId, Content)
    VALUES (@Id, N'明细 1'), (@Id, N'明细 2');

    IF @@ROWCOUNT <> 2                    -- 明细数量不符合预期，主动失败
        RAISERROR(N'明细写入数量异常', 16, 1);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;   -- 只在有活动事务时回滚
    SET @Result = N'失败：' + ERROR_MESSAGE();    -- 明确结果，不吞异常细节
END CATCH

SELECT @Result AS Result;
```

## 7. 索引基础：结构、设计与维护成本

**聚集索引**决定数据行的物理顺序，一张表只能有一个（通常是主键）；**非聚集索引**是独立的 B 树，叶节点存索引键 + 行定位符，一张表可以有多个。复合索引按**最左前缀**生效：索引 `(Status, CreatedAt)` 能支撑 `WHERE Status = ...` 和 `WHERE Status = ... AND CreatedAt ...`，但支撑不了单独的 `CreatedAt` 条件；排序列方向与 `ORDER BY` 一致时还能省掉一次排序。`INCLUDE` 把非键列附在叶节点上做成覆盖索引（不参与排序、不占键长上限）；**筛选索引**（`WHERE IsDeleted = 0`）只对部分行建索引，适合软删除或热点子集。

索引不是越多越好：每个索引都要在 `INSERT` / `UPDATE` / `DELETE` 时同步维护，占用磁盘、拉长写入事务、增加日志量；数据变更还会产生**碎片**，需要定期重组/重建。设计顺序是「先看真实查询的 `WHERE` / `JOIN` / `ORDER BY` 列 → 按选择性排键顺序 → 用 `INCLUDE` 补齐 SELECT 列 → 看执行计划验证」，绝不给每一列都加索引。列上套函数会让有序性失效（Day 8 的 SARGable 规则），这点在写操作时同样适用——`UPDATE ... WHERE YEAR(CreatedAt) = 2026` 也会全表扫描。

```sql
-- 复合索引：最左前缀支撑状态过滤 + 时间排序，INCLUDE 补齐列表列
CREATE INDEX IX_WorkItem_Status_CreatedAt
    ON dbo.WorkItem (Status, CreatedAt DESC)
    INCLUDE (Title, AssigneeId)
    WHERE Status = N'Open';              -- 筛选索引：只索引热点状态的行
GO

-- 查看表上已有索引，避免重复建
SELECT i.name AS IndexName, i.type_desc,
       c.name AS ColumnName, ic.is_included_column
FROM sys.indexes AS i
JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.object_id = OBJECT_ID(N'dbo.WorkItem')
ORDER BY i.name, ic.key_ordinal;
GO
```

## 8. 综合：主表 + 明细的原子写入

把 `OUTPUT`、`SCOPE_IDENTITY`、事务、`@@ROWCOUNT` 校验、`XACT_STATE` 合起来，完成教材要求的主从表原子写入：要么主表和两条明细都写入，要么全部回滚。失败路径给出明确结果，不抛未处理异常、不留悬挂事务；参数全部 `@` 化，不拼接用户输入。

```sql
SET XACT_ABORT ON;
DECLARE @Title    nvarchar(200) = N'带明细的任务';
DECLARE @Contents TABLE (Seq int NOT NULL, Content nvarchar(max) NOT NULL);
INSERT INTO @Contents (Seq, Content) VALUES (1, N'第一条评论'), (2, N'第二条评论');

DECLARE @Result   nvarchar(200) = N'成功';
DECLARE @NewId    int = NULL;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @Created TABLE (Id int NOT NULL);
    INSERT INTO dbo.WorkItem (Title, Status, Priority, EstimateHours)
    OUTPUT INSERTED.Id INTO @Created
    VALUES (@Title, N'Open', N'Normal', 2.00);
    SELECT @NewId = Id FROM @Created;          -- OUTPUT 拿到新 Id，批量也安全

    INSERT INTO dbo.Comment (WorkItemId, Content)
    SELECT @NewId, Content FROM @Contents ORDER BY Seq;

    IF @@ROWCOUNT <> (SELECT COUNT(*) FROM @Contents)
        RAISERROR(N'明细条数不一致，回滚', 16, 1);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    SET @NewId = NULL;
    SET @Result = N'失败已回滚：' + ERROR_MESSAGE();
END CATCH

SELECT @Result AS Result, @NewId AS WorkItemId;
```

## 9. 综合：条件状态流转与回滚判定

教材里的状态流转写法（把业务前提写进 `WHERE`）在企业代码里非常常见：先在事务内做条件更新，用 `@@ROWCOUNT` 判断是否真的发生了流转，不满足就回滚并给出可读结果。`Status` 具体取值规则由需求另行确定，这里只用参数承接，不定义枚举。

```sql
SET XACT_ABORT ON;
DECLARE @QuoteId int = 1;
DECLARE @From    nvarchar(20) = N'Submitted';
DECLARE @To      nvarchar(20) = N'Confirmed';
DECLARE @Result  nvarchar(100);

BEGIN TRY
    BEGIN TRANSACTION;

    UPDATE dbo.Quote
    SET    Status = @To
    WHERE  Id = @QuoteId AND Status = @From;   -- 条件更新，防并发覆盖

    IF @@ROWCOUNT = 0
    BEGIN
        ROLLBACK TRANSACTION;
        SET @Result = N'未流转：不存在或状态已变化';
    END
    ELSE
    BEGIN
        -- 同一事务里可继续做后续写入（如记录日志），保证一起提交
        COMMIT TRANSACTION;
        SET @Result = N'流转成功';
    END
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    SET @Result = N'失败已回滚：' + ERROR_MESSAGE();
END CATCH

SELECT @Result AS Result;
```
