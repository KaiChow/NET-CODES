# Day 9 知识点：JOIN、GROUP BY、聚合、HAVING

## 1. JOIN 类型分工与一对多的行数放大

`INNER JOIN` 只保留两边都匹配的行；`LEFT JOIN` 保留左表全部行，右表没匹配时列全是 NULL；`RIGHT JOIN` 反过来，公司里基本统一用 `LEFT JOIN`（把主表放左边）以免读代码的人反复换脑子；`FULL JOIN` 和 `CROSS JOIN` 在业务查询里极少用，后者会生成笛卡尔积。多表 JOIN 一律写别名（`w`、`u`、`c`），列名带别名前缀，避免同名列歧义。

最关键的是**一对多会让结果行数变多**：一个 `WorkItem` 有 3 条 `Comment`，JOIN 后这个任务就出现 3 行。此时 `COUNT(*)` 数的是 JOIN 后的行数（评论数），要数任务数必须用 `COUNT(DISTINCT w.Id)`。左表列没匹配到右表时用 `COALESCE` 兜底（Day 7 已学，这里只做组合，不重复讲三值逻辑）。

```sql
-- 每个任务及其评论（一对多，任务行会重复出现）
SELECT w.Id, w.Title, c.Id AS CommentId, c.Content
FROM dbo.WorkItem AS w
LEFT JOIN dbo.Comment AS c ON c.WorkItemId = w.Id
ORDER BY w.Id, c.Id;

-- 数任务数 vs 数评论数：同一条 JOIN 结果，两个口径
SELECT COUNT(DISTINCT w.Id) AS WorkItemCount,   -- 任务数，去重
       COUNT(c.Id)          AS CommentCount     -- 评论数（NULL 不计）
FROM dbo.WorkItem AS w
LEFT JOIN dbo.Comment AS c ON c.WorkItemId = w.Id;

-- 左表行保留、右表列兜底
SELECT w.Id, COALESCE(c.Content, N'（暂无评论）') AS LatestCommentText
FROM dbo.WorkItem AS w
LEFT JOIN dbo.Comment AS c ON c.WorkItemId = w.Id;
```

## 2. `ON` 与 `WHERE` 的过滤位置

`ON` 决定「怎么配对」，`WHERE` 决定「最终留下哪些行」。对 `LEFT JOIN` 来说，**右表条件写在 `WHERE` 会把没匹配的左表行全部过滤掉，等价于退化成 `INNER JOIN`**，这是统计口径出错的高频原因；要保留左表全部行，右表条件必须写在 `ON` 里。左表（主表）自身的条件放 `WHERE`，语义清晰且能先用索引缩小范围。

```sql
DECLARE @From datetime2(0) = '2026-12-01T00:00:00';

-- 正确：只关联指定时间之后的评论，但保留所有任务（含 0 条评论的）
SELECT w.Id, w.Title, COUNT(c.Id) AS RecentCommentCount
FROM dbo.WorkItem AS w
LEFT JOIN dbo.Comment AS c
       ON c.WorkItemId = w.Id
      AND c.CreatedAt >= @From        -- 右表条件放 ON
WHERE w.EstimateHours > 0             -- 主表条件放 WHERE
GROUP BY w.Id, w.Title;

-- 反例：同样的条件放 WHERE，0 条近期评论的任务直接消失
SELECT w.Id, w.Title
FROM dbo.WorkItem AS w
LEFT JOIN dbo.Comment AS c ON c.WorkItemId = w.Id
WHERE c.CreatedAt >= @From;
```

## 3. 聚合函数与 NULL

`COUNT(*)` 数行数，`COUNT(列)` 只数该列非 NULL 的行，`COUNT(DISTINCT 列)` 去重计数；`SUM` / `AVG` / `MIN` / `MAX` 都**忽略 NULL**。所以 `AVG(x)` 的分母是非 NULL 行数，不等于 `SUM(x) / COUNT(*)`，可空列上这两个结果会不一样，报表口径必须写清楚。

空表或无匹配行时：`COUNT` 返回 0，而 `SUM` / `AVG` / `MIN` / `MAX` 返回 NULL，直接给前端会变成 null，公司里统一用 `COALESCE` 兜成 0 或默认值。`SUM(decimal(18,2))` 结果类型是 `decimal(38,2)`，累加大量金额时留意精度与溢出，必要时先 `CAST` 收窄。

```sql
SELECT COUNT(*)                        AS TotalRows,
       COUNT(w.Description)             AS WithDescription,     -- NULL 不计
       COUNT(DISTINCT w.AssigneeId)     AS AssigneeCount,       -- NULL 不计
       COALESCE(SUM(w.EstimateHours), 0) AS TotalHours,
       COALESCE(AVG(w.EstimateHours), 0) AS AvgHours,          -- 分母是 EstimateHours 非 NULL 的行数
       MIN(w.CreatedAt)                 AS FirstCreatedAt,     -- 空表时 NULL
       MAX(w.CreatedAt)                 AS LastCreatedAt
FROM dbo.WorkItem AS w;

-- 手工平均与 AVG 的差异（Description 可空，用它演示分母）
SELECT SUM(w.EstimateHours) / NULLIF(COUNT(*), 0) AS ManualAvg,
       AVG(w.EstimateHours)                       AS BuiltInAvg
FROM dbo.WorkItem AS w;
```

## 4. `GROUP BY` 与 `HAVING` 的分工

`WHERE` 在分组**前**过滤行，能用索引、代价低；`HAVING` 在分组**后**过滤分组，只能引用分组列或聚合结果。能用 `WHERE` 提前缩小的条件不要留到 `HAVING`。`SELECT` 里的非聚合列必须出现在 `GROUP BY` 中，否则 SQL Server 直接报错；分组键为 NULL 时所有 NULL 会归为一组，配合 `COALESCE` 才能在报表上显示成「未分配」。`HAVING COUNT(*) > 1` 是查重复数据的常用写法。

```sql
-- 按状态统计：WHERE 先过滤、HAVING 再筛分组
SELECT w.Status,
       COUNT(*)                 AS Total,
       COALESCE(SUM(w.EstimateHours), 0) AS Hours
FROM dbo.WorkItem AS w
WHERE w.CreatedAt >= '2026-01-01T00:00:00'      -- 分组前过滤，可走索引
GROUP BY w.Status
HAVING COUNT(*) >= 2                             -- 分组后过滤，只保留数量达标的组
ORDER BY Total DESC;

-- 分组键为 NULL 归为一组，兜底成可读文案
SELECT COALESCE(u.DisplayName, N'未分配') AS AssigneeName,
       COUNT(*) AS TaskCount
FROM dbo.WorkItem AS w
LEFT JOIN dbo.[User] AS u ON u.Id = w.AssigneeId
GROUP BY COALESCE(u.DisplayName, N'未分配')
ORDER BY TaskCount DESC;
```

## 5. 条件聚合：一次扫描出多个口径

报表常要「总数、已确认数、已完成数、最近日期」多个指标。用 `SUM(CASE WHEN 条件 THEN 1 ELSE 0 END)` 或 `COUNT(CASE WHEN 条件 THEN 1 END)` 做条件聚合，**一次表扫描出所有列**，比写多个子查询或多次往返数据库高效得多。注意 `CASE` 里不满足时写 `ELSE 0`（配 `SUM`）或不写 `ELSE`（配 `COUNT`，NULL 不计），两者别混用导致口径偏差。分组后要取每组最近日期，用 `MAX(日期)` 即可，不需要额外的窗口函数。

```sql
SELECT w.Status,
       COUNT(*)                                                     AS Total,
       SUM(CASE WHEN w.EstimateHours > 8 THEN 1 ELSE 0 END)          AS BigTaskCount,
       SUM(CASE WHEN w.DueDate IS NULL THEN 1 ELSE 0 END)             AS NoDueDateCount,
       COUNT(CASE WHEN w.Description IS NOT NULL THEN 1 END)           AS WithDescCount,
       MAX(w.CreatedAt)                                               AS LastCreatedAt
FROM dbo.WorkItem AS w
GROUP BY w.Status;

-- 找重复标题（分组后再过滤）
SELECT w.Title, COUNT(*) AS Cnt
FROM dbo.WorkItem AS w
GROUP BY w.Title
HAVING COUNT(*) > 1;
```

## 6. 综合：任务统计查询

把 JOIN、一对多、`ON`/`WHERE` 分工、聚合、条件聚合、`HAVING` 合成公司里常见的两种统计：明细级「每个任务及评论数」，和汇总级「按负责人的多口径报表」。所有兜底都给明确值，不把 NULL 丢给调用方；`Status` 取值规则由需求另行确定，这里只按列值分组，不定义枚举。

```sql
-- 明细级：每个任务的评论数、最近评论时间（含 0 条评论的任务）
SELECT w.Id,
       w.Title,
       w.Status,
       COALESCE(u.DisplayName, N'未分配') AS AssigneeName,
       COUNT(c.Id)                       AS CommentCount,
       MAX(c.CreatedAt)                  AS LastCommentAt       -- 无评论时 NULL，调用方按需兜底
FROM dbo.WorkItem AS w
LEFT JOIN dbo.[User] AS u ON u.Id = w.AssigneeId
LEFT JOIN dbo.Comment AS c ON c.WorkItemId = w.Id
GROUP BY w.Id, w.Title, w.Status, COALESCE(u.DisplayName, N'未分配')
ORDER BY CommentCount DESC, w.Id;

-- 汇总级：按负责人的多口径报表，一次扫描出全部指标
SELECT COALESCE(u.DisplayName, N'未分配') AS AssigneeName,
       COUNT(DISTINCT w.Id)                AS TaskCount,       -- 有 JOIN 时必须 DISTINCT
       SUM(CASE WHEN w.DueDate IS NULL THEN 1 ELSE 0 END) AS NoDueDateCount,
       COALESCE(SUM(w.EstimateHours), 0)   AS TotalHours,
       MAX(w.CreatedAt)                    AS LastCreatedAt
FROM dbo.WorkItem AS w
LEFT JOIN dbo.[User] AS u ON u.Id = w.AssigneeId
WHERE w.CreatedAt >= '2026-01-01T00:00:00'
GROUP BY COALESCE(u.DisplayName, N'未分配')
HAVING COUNT(DISTINCT w.Id) > 0
ORDER BY TotalHours DESC;
```

## 7. JOIN 的执行原理：三种物理联接

SQL 写的 `INNER JOIN` / `LEFT JOIN` 只是**逻辑语义**，引擎实际执行时会在三种物理联接里按成本选：

- **嵌套循环（Nested Loops）**：对外表每一行，用内表的索引查匹配行。外表小、内表联接列有索引时最快；外表一大就变成 O(外行数) 次索引查找。
- **哈希联接（Hash Join）**：先把小表的联接键在内存里建哈希表，再扫描大表逐行探测。适合两边都大、没有可用索引的场景，代价是要一次性建哈希表（可能吃内存、溢出到 tempdb）。
- **合并联接（Merge Join）**：两边都按联接键有序（通常已有索引）时，像拉链一样各扫一遍即可，不需要额外内存，但要求输入有序，否则要先排序。

选哪种由优化器基于**统计信息**（行数、值分布）估算成本决定，所以索引与统计信息过期会直接导致 JOIN 计划变差。这也是第 1 节强调「外键列建索引」的深层原因，以及为什么数据分布变化后同一条 SQL 可能突然变慢。实际排查时看的是**执行计划**而不是猜：先确认 JOIN 顺序、有没有出现意料之外的表扫描、估算行数与实际行数差多少。数据量不足时执行计划差异不稳定，教材也提醒不要据此夸大性能结论。

```sql
-- 支撑嵌套循环：从表外键列上的索引让「按任务查评论」变成索引查找
CREATE INDEX IX_Comment_WorkItemId_Inc
    ON dbo.Comment (WorkItemId) INCLUDE (CreatedAt);
GO

-- 典型的「小表驱动 + 索引查找」形态
SELECT w.Id, w.Title, c.Content
FROM dbo.WorkItem AS w
INNER JOIN dbo.Comment AS c ON c.WorkItemId = w.Id
WHERE w.Id = 7;              -- 外表先被 WHERE 缩到 1 行，内表按索引查
```

## 8. 分组聚合的执行顺序与代价

逻辑顺序是 `FROM/JOIN → WHERE → GROUP BY → HAVING → SELECT → ORDER BY`。`WHERE` 在分组前减少行数，`GROUP BY` 把剩余行按键归组（引擎通常用**哈希聚合**或**流聚合**，后者要求输入已按分组键有序），`HAVING` 再对分组结果过滤，`SELECT` 才算聚合列和别名。所以能在 `WHERE` 里先筛掉的绝不放到 `HAVING`：前者少处理行，后者要把所有分组都算完再丢掉。

`DISTINCT` 与 `GROUP BY` 在只去重、不聚合时基本等价，引擎常生成相同计划，不要写成「先 DISTINCT 再 GROUP BY」两层。`COUNT(DISTINCT 列)` 需要对键做去重（排序或哈希），明显比 `COUNT(*)` 贵；多表 JOIN 后必须靠它纠正重复计数，但如果只是想数主表行，更好的办法是**先聚合从表再 JOIN**，从源头避免行数放大。聚合列上有 NULL 时不参与计算，`SUM(decimal(18,2))` 内部用 `decimal(38,2)` 累加，结果类型变了，接报表时要留意。

```sql
-- 先聚合从表再 JOIN：一行任务对一行统计，从源头避免一对多放大
WITH CommentStats AS
(
    SELECT WorkItemId,
           COUNT(*)        AS CommentCount,
           MAX(CreatedAt)  AS LastCommentAt
    FROM dbo.Comment
    GROUP BY WorkItemId
)
SELECT w.Id, w.Title,
       COALESCE(cs.CommentCount, 0) AS CommentCount,   -- 无评论兜底成 0
       cs.LastCommentAt                                -- 无评论为 NULL，调用方按需处理
FROM dbo.WorkItem AS w
LEFT JOIN CommentStats AS cs ON cs.WorkItemId = w.Id
ORDER BY CommentCount DESC, w.Id;

-- DISTINCT 与 GROUP BY 等价形态（只去重时）
SELECT DISTINCT w.Status FROM dbo.WorkItem AS w;
SELECT w.Status FROM dbo.WorkItem AS w GROUP BY w.Status;
```

## 9. 统计口径的常见偏差

公司里报表对不上，绝大多数不是 SQL 写错，而是口径没定清楚：一对多 JOIN 后用 `COUNT(*)` 把主表行数放大成从表行数；`LEFT JOIN` 的右表条件误放 `WHERE` 导致 0 条从表记录的主表行整组消失；分组键为 NULL 时所有 NULL 归并成一组，报表上显示为空而不是「未分配」；`AVG` 的分母是非 NULL 行数，与 `SUM / COUNT(*)` 手工平均不同；空组下 `SUM` / `MAX` 返回 NULL 而 `COUNT` 返回 0，前端一个显示 null 一个显示 0；条件聚合里 `SUM(CASE ... ELSE 0 END)` 与 `COUNT(CASE ... END)` 混用导致分母不一致；最后，分组统计再叠加分页时，`OFFSET` 切的是**分组后的行数**，总数也要用 `COUNT(DISTINCT 分组键)` 而不是 `COUNT(*)` 来算。写报表前先把「这一列数的是什么」写成注释，比事后对数便宜得多。

```sql
-- 分组结果分页：总数按分组数算，分页按分组后的行切
DECLARE @PageIndex int = 1, @PageSize int = 20;

SELECT COUNT(DISTINCT w.Status) AS GroupCount
FROM dbo.WorkItem AS w
WHERE w.CreatedAt >= '2026-01-01T00:00:00';

SELECT w.Status,
       COUNT(*)                        AS TaskCount,
       COALESCE(SUM(w.EstimateHours), 0) AS TotalHours,
       MAX(w.CreatedAt)                AS LastCreatedAt
FROM dbo.WorkItem AS w
WHERE w.CreatedAt >= '2026-01-01T00:00:00'
GROUP BY w.Status
ORDER BY TotalHours DESC, w.Status
OFFSET ((@PageIndex - 1) * @PageSize) ROWS
FETCH NEXT @PageSize ROWS ONLY;
```

## 10. 综合：多表报表查询

把 JOIN、先聚合再 JOIN、条件聚合、`HAVING`、`COALESCE` 兜底、稳定排序合成一段可直接用于报表的查询：每个负责人 + 状态组合的任务数、评论总数、超时任务数、最近创建时间，只保留有数据的分组，无负责人显示「未分配」。所有口径都在注释里写明；`Status` 取值规则由需求另行确定，这里只按列值分组，不定义枚举。

```sql
WITH CommentStats AS
(
    SELECT WorkItemId, COUNT(*) AS CommentCount
    FROM dbo.Comment
    GROUP BY WorkItemId
)
SELECT COALESCE(u.DisplayName, N'未分配')  AS AssigneeName,
       w.Status,
       COUNT(*)                                       AS TaskCount,        -- 任务数（已先聚合，无放大）
       COALESCE(SUM(cs.CommentCount), 0)               AS CommentCount,    -- 评论总数
       SUM(CASE WHEN w.DueDate IS NULL THEN 1 ELSE 0 END) AS NoDueDateCount,
       COALESCE(SUM(w.EstimateHours), 0)               AS TotalHours,
       MAX(w.CreatedAt)                                AS LastCreatedAt
FROM dbo.WorkItem AS w
LEFT JOIN dbo.[User] AS u ON u.Id = w.AssigneeId
LEFT JOIN CommentStats AS cs ON cs.WorkItemId = w.Id
WHERE w.CreatedAt >= '2026-01-01T00:00:00'
GROUP BY COALESCE(u.DisplayName, N'未分配'), w.Status
HAVING COUNT(*) > 0
ORDER BY TotalHours DESC, AssigneeName, w.Status;

-- 教材独立验收题的等价形态：每个客户的询价数、已确认报价数、最近询价日期
-- 用现有表模拟：按负责人分组，统计任务数、带描述的任务数、最近创建时间
SELECT COALESCE(u.DisplayName, N'未分配') AS CustomerName,
       COUNT(*)                            AS InquiryCount,
       SUM(CASE WHEN w.Description IS NOT NULL THEN 1 ELSE 0 END) AS ConfirmedCount,
       MAX(w.CreatedAt)                     AS LastInquiryAt
FROM dbo.WorkItem AS w
LEFT JOIN dbo.[User] AS u ON u.Id = w.AssigneeId
GROUP BY COALESCE(u.DisplayName, N'未分配')
ORDER BY InquiryCount DESC;
```
