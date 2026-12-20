# Day 8 知识点：SELECT、WHERE、ORDER BY、LIKE、IN、日期过滤

## 1. `SELECT` 列清单与别名

`SELECT` 后面写明确的列清单，不用 `SELECT *`：表加列时前端字段会莫名变化，多余列还增加网络传输，且让覆盖索引失效。列可以用 `AS` 起别名，公司里别名一般对齐接口返回的字段名（如 `AssigneeName`），让 SQL 结果直接可用。表达式也能当列，但别在列上套函数做过滤（详见第 5 节）。

```sql
SELECT w.Id,
       w.Title,
       w.CreatedAt                       AS CreatedOn,
       COALESCE(w.Description, N'')      AS DescriptionText,
       w.EstimateHours * 40.00          AS EstimatedCost   -- 表达式列，金额口径由业务另行确定
FROM dbo.WorkItem AS w;
```

## 2. `WHERE` 组合条件、可选参数与 NULL

多个条件用 `AND` / `OR`，**`AND` 优先级高于 `OR`**，混合时必须加括号，否则筛选范围会悄悄扩大。公司里列表接口常用「参数为空就不过滤」的写法 `@Status IS NULL OR w.Status = @Status`，代价是这个 `OR` 会让优化器难以精确使用索引，数据量大时要么改成动态 SQL + 参数化，要么拆成两个查询分支。

所有外部输入一律用 `@参数`，不拼接字符串（防止 SQL 注入，也是仓库规范）。NULL 判断只能用 `IS NULL` / `IS NOT NULL`（Day 7 三值逻辑）；`<>` 和 `!=` 会把 NULL 行一起排除，想保留可空列要显式补 `OR ... IS NULL`。

```sql
DECLARE @Status   nvarchar(20)  = NULL;   -- NULL 表示不按状态过滤
DECLARE @Assignee int           = 3;
DECLARE @MinHours decimal(9, 2) = 1.00;

-- 混合 OR 必须加括号，否则 AND 先结合，筛选范围会扩大
SELECT w.Id, w.Title, w.AssigneeId, w.DueDate
FROM dbo.WorkItem AS w
WHERE (@Status IS NULL OR w.Status = @Status)
  AND w.EstimateHours >= @MinHours
  AND (w.AssigneeId = @Assignee OR w.DueDate IS NULL);   -- 括号内是一个整体条件

-- 反例：<> 会把 Description 为 NULL 的行一起排除
SELECT w.Id FROM dbo.WorkItem AS w WHERE w.Description <> N'';

-- 正确：要保留「未填描述」的行，显式补 IS NULL 分支
SELECT w.Id, w.Title
FROM dbo.WorkItem AS w
WHERE w.Description IS NULL OR w.Description <> N'';
```

## 3. `LIKE` 与 `IN` 的分工和选型

`LIKE` 做模糊匹配：`%` 任意长度、`_` 单个字符、`[]` 字符集合；中文/Unicode 字面量加 `N` 前缀。`N'关键字%'` 这种**前缀匹配能用索引**，`N'%关键字%'` 前后都有通配符时索引失效，表里数据一多就是全表扫描；公司里如果确实要中间包含搜索，通常上全文索引或搜索引擎，而不是硬扛 `LIKE '%...%'`。关键字本身带 `%` / `_` 时用 `ESCAPE` 转义，否则用户随手输入一个 `%` 就把全表查出来。

`IN` 等价于多个 `OR`，适合**固定且数量有限**的离散值（状态集合、指定 Id 集合）。`NOT IN` 遇列表含 NULL 会返回空集（Day 7 已讲三值逻辑，这里最容易踩），改用 `NOT EXISTS` 或先排除 NULL。可选集合为空时，用 `@HasFilter = 0 OR ...` 之类的守卫避免 `IN ()` 语法错误。

```sql
DECLARE @Keyword nvarchar(100) = N'报表\%';  -- \% 表示字面量 %，不做通配符
DECLARE @Ids TABLE (Id int NOT NULL);        -- 用表变量承接批量 Id，比拼长 IN 列表更可控
INSERT INTO @Ids (Id) VALUES (1), (2), (7);

SELECT w.Id, w.Title
FROM dbo.WorkItem AS w
WHERE w.Title LIKE @Keyword + N'%' ESCAPE N'\';  -- 前缀匹配，可走索引

SELECT w.Id, w.Title, w.Status
FROM dbo.WorkItem AS w
WHERE w.Id IN (SELECT Id FROM @Ids)
  AND w.Status IN (N'Open', N'Done');     -- 取值规则由需求另行确定，这里只演示集合过滤

SELECT w.Id FROM dbo.WorkItem AS w
WHERE w.Id NOT IN (SELECT Id FROM @Ids);  -- @Ids 无 NULL，结果正常；若含 NULL 则空集
```

## 4. `ORDER BY` 与分页

`ORDER BY` 支持多列、每列单独 `ASC` / `DESC`；SQL Server 里 NULL 排在最前（ASC 时），需要放到最后时用 `CASE WHEN ... IS NULL THEN 1 ELSE 0 END` 作为首排序列。分页用 `OFFSET ... ROWS FETCH NEXT ... ROWS ONLY`，**必须与 `ORDER BY` 一起用**，且排序必须唯一确定：只按 `CreatedAt DESC` 排序时，同一秒的多行顺序不稳定，翻页会出现重复或漏行，公司里一律补主键作最终 tie-breaker（`ORDER BY CreatedAt DESC, Id DESC`）。

总数要单独查一次不带 `OFFSET` 的 `COUNT(*)`，和当前页数据一起返回给前端；`TOP` 只是取前 N 行，不能翻页。页码与每页条数来自外部参数，必须先钳制边界（负数、超大页大小），否则一次请求就能把库拖垮。

```sql
DECLARE @PageIndex int = 2;   -- 从 1 开始
DECLARE @PageSize  int = 20;
IF @PageIndex < 1 SET @PageIndex = 1;
IF @PageSize < 1 OR @PageSize > 100 SET @PageSize = 20;

-- 总数：不带分页、不带 ORDER BY
SELECT COUNT(*) AS Total FROM dbo.WorkItem AS w WHERE w.EstimateHours > 0;

-- 当前页：排序唯一确定 + 稳定分页
SELECT w.Id, w.Title, w.CreatedAt
FROM dbo.WorkItem AS w
WHERE w.EstimateHours > 0
ORDER BY CASE WHEN w.DueDate IS NULL THEN 1 ELSE 0 END,  -- 未设截止日的排最后
         w.CreatedAt DESC,
         w.Id DESC                                       -- tie-breaker，保证翻页稳定
OFFSET ((@PageIndex - 1) * @PageSize) ROWS
FETCH NEXT @PageSize ROWS ONLY;
```

## 5. 日期过滤与可搜索条件（SARGable）

日期范围一律用**半开区间** `>= @Start AND < @End`：不要用 `BETWEEN @Start AND '23:59:59'`，`datetime2` 精度更高，末尾那几毫秒的数据会漏掉；也不要写 `CONVERT(date, w.CreatedAt) = @Day`，在**列上套函数**会让该列的索引完全用不上（不可搜索条件 / 非 SARGable）。正确做法是把函数用在参数侧，让列保持「裸露」。

相对时间用 `DATEADD` / `SYSDATETIME()` 算出边界参数，再套半开区间。可空日期列做「未填写」筛选时单独走 `IS NULL` 分支，不要和范围条件混在一个 `OR` 里。

```sql
DECLARE @Day  date = '2026-12-20';
DECLARE @From datetime2(0) = CAST(@Day AS datetime2(0));
DECLARE @To   datetime2(0) = DATEADD(day, 1, @From);
DECLARE @Recent datetime2(0) = DATEADD(day, -7, SYSDATETIME());

-- 某一天：半开区间，CreatedAt 索引可用
SELECT w.Id, w.Title, w.CreatedAt
FROM dbo.WorkItem AS w
WHERE w.CreatedAt >= @From AND w.CreatedAt < @To;

-- 最近 7 天 + 截止日期未填的单独分支
SELECT w.Id, w.Title, w.DueDate
FROM dbo.WorkItem AS w
WHERE w.CreatedAt >= @Recent
  AND (w.DueDate IS NULL OR w.DueDate >= SYSDATETIME());

-- 反例（不要写）：列上套函数，索引失效
-- WHERE CONVERT(date, w.CreatedAt) = @Day;
```

## 6. 综合：一个真实的列表查询

把列清单、可选条件、模糊匹配、集合匹配、日期范围、稳定排序、分页和总数统计合成一段可直接放进脚本的查询。所有外部值都是参数；`Status` 的具体取值规则由需求另行确定，这里只用参数承接，不在讲义里定义业务枚举。

```sql
DECLARE @Keyword   nvarchar(100) = N'接口';
DECLARE @Status    nvarchar(20)  = N'Open';       -- 传 NULL 表示不过滤
DECLARE @Assignee  int           = NULL;
DECLARE @From      datetime2(0)  = '2026-12-01T00:00:00';
DECLARE @To        datetime2(0)  = '2027-01-01T00:00:00';
DECLARE @PageIndex int           = 1;
DECLARE @PageSize  int           = 20;

-- 1) 总数
SELECT COUNT(*) AS Total
FROM dbo.WorkItem AS w
WHERE (@Keyword  IS NULL OR w.Title LIKE @Keyword + N'%')
  AND (@Status   IS NULL OR w.Status = @Status)
  AND (@Assignee IS NULL OR w.AssigneeId = @Assignee)
  AND w.CreatedAt >= @From AND w.CreatedAt < @To;

-- 2) 当前页
SELECT w.Id,
       w.Title,
       w.Status,
       w.AssigneeId,
       COALESCE(w.Description, N'（无描述）') AS DescriptionText,
       w.CreatedAt
FROM dbo.WorkItem AS w
WHERE (@Keyword  IS NULL OR w.Title LIKE @Keyword + N'%')
  AND (@Status   IS NULL OR w.Status = @Status)
  AND (@Assignee IS NULL OR w.AssigneeId = @Assignee)
  AND w.CreatedAt >= @From AND w.CreatedAt < @To
ORDER BY w.CreatedAt DESC, w.Id DESC
OFFSET ((@PageIndex - 1) * @PageSize) ROWS
FETCH NEXT @PageSize ROWS ONLY;
```

## 7. 逻辑执行顺序：为什么 `WHERE` 里不能用列别名

SQL 是**声明式**语言，写的是「要什么结果」而不是「怎么一步步算」，但理解逻辑处理顺序能解释很多语法限制。单条查询的逻辑顺序是：`FROM`（含 JOIN）→ `WHERE` → `GROUP BY` → `HAVING` → `SELECT`（计算列与别名、DISTINCT）→ `ORDER BY` → `OFFSET/FETCH`。

所以：`WHERE` 发生在 `SELECT` 之前，**不能在 `WHERE` 里用 `SELECT` 定义的别名**（`WHERE DescriptionText <> N''` 直接报「列名无效」），要么重复写原表达式，要么套一层子查询/CTE；而 `ORDER BY` 在 `SELECT` 之后，可以用别名、可以用表达式、可以用不在 SELECT 列表里的列（除非用了 DISTINCT）。`OFFSET/FETCH` 排在最后，说明**分页是在排序与筛选都完成后才切**，也解释了为什么总数必须另查一次。

这是逻辑模型，优化器实际执行时会按成本重排（例如先把 `WHERE` 条件下推到 JOIN 之前、用索引直接定位），但必须保证与逻辑顺序等价；理解这一点才不会把「SQL 按书写顺序执行」当成事实。

```sql
-- 反例：WHERE 早于 SELECT，别名不可见
-- SELECT w.Title AS TaskTitle FROM dbo.WorkItem AS w WHERE TaskTitle = N'写讲义';

-- 正确：重复原表达式
SELECT w.Title AS TaskTitle
FROM dbo.WorkItem AS w
WHERE w.Title = N'写讲义'
ORDER BY TaskTitle;            -- ORDER BY 在 SELECT 之后，别名可用

-- 表达式复杂时用 CTE 先算一层，避免在 WHERE 里重复长表达式
WITH Shaped AS
(
    SELECT w.Id,
           COALESCE(w.Description, N'') AS DescriptionText,
           w.EstimateHours * 40.00      AS EstimatedCost
    FROM dbo.WorkItem AS w
)
SELECT Id, DescriptionText, EstimatedCost
FROM Shaped
WHERE EstimatedCost > 100.00
ORDER BY EstimatedCost DESC, Id;
```

## 8. 索引原理：为什么前缀 `LIKE` 能用、函数包裹列不能

聚集索引的 B 树**叶节点就是数据行**，按聚集键有序；非聚集索引的叶节点存的是索引键 + 行定位符（聚集键或 RID），找到键后还要回表取其他列，这一步叫**键查找 / 书签查找**。若索引里已经包含查询需要的全部列（键列 + `INCLUDE` 列），就不必回表，叫**覆盖索引**——这正是第 1 节「不写 `SELECT *`」的物理原因：多取一列可能就让一次索引扫描变成成千上万次键查找。

B 树能加速的前提是**列值有序且可直接比较**。`LIKE N'关键字%'` 可以转成「>= 关键字 且 < 关键字的下一个值」的区间扫描；`LIKE N'%关键字%'` 没有起点，只能逐行扫；`CONVERT(date, CreatedAt) = @Day` 在列上套了函数，B 树里存的是原始 `CreatedAt`，函数结果的顺序无从查起，优化器只能全表扫描。这类「列裸露在比较运算符一侧」的条件叫**可搜索条件（SARGable）**，是索引设计之外最影响查询性能的一条规则。

优化器还会按**选择性**（条件能筛掉多少比例的行）和统计信息估算成本：选择性差（例如 `IsActive = 1` 命中 95% 的行），即便列上有索引，优化器也会选择直接表扫描，因为回表成本更高。所以「建了索引就一定快」是错的，要看真实查询条件与数据分布。

```sql
-- 覆盖索引：键列支撑 WHERE 与 ORDER BY，INCLUDE 补齐 SELECT 需要的列
CREATE INDEX IX_WorkItem_CreatedAt_Cover
    ON dbo.WorkItem (CreatedAt DESC, Id DESC)
    INCLUDE (Title, Status, AssigneeId, Description);
GO

-- 可搜索：列裸露、区间可定位
SELECT w.Id, w.Title FROM dbo.WorkItem AS w
WHERE w.CreatedAt >= '2026-12-01T00:00:00'
  AND w.CreatedAt <  '2027-01-01T00:00:00'
ORDER BY w.CreatedAt DESC, w.Id DESC;

-- 不可搜索：列上套函数，索引失效
-- WHERE YEAR(w.CreatedAt) = 2026;
-- 正确：把函数用在参数侧，改写成半开区间（见第 5 节）
```

## 9. 参数化、执行计划缓存与参数嗅探

参数化的价值不只是防 SQL 注入：SQL Server 会按**查询文本**缓存编译好的执行计划，拼接 SQL 会让每个不同关键字/Id 都是一份新文本，导致计划缓存膨胀、每次都重新编译；用 `@参数` 则文本一致、计划可复用。仓库规范里「不允许拼接用户输入形成 SQL」同时保证了安全与性能。

代价是**参数嗅探**：计划第一次编译时按当时的参数值估算行数并固定下来，之后传入选择性差异很大的值（有时查 1 行、有时查 50 万行）会复用不合适的计划，表现为「同一个接口偶尔突然变慢」。`@Status IS NULL OR w.Status = @Status` 这类可选条件让估算更不稳定，因为它把多种过滤形态压在一条 SQL 里。公司里的常见处置：对这种多形态列表查询加 `OPTION (RECOMPILE)`（每次按当前值重编译，牺牲一点编译开销换稳定计划）；按是否有关键条件拆成两个查询分支；或用 `sp_executesql` 动态拼**条件结构**但值仍然参数化（拼的是 SQL 结构，绝不拼值）。

```sql
DECLARE @Keyword nvarchar(100) = N'接口';
DECLARE @Status  nvarchar(20)  = N'Open';

SELECT w.Id, w.Title
FROM dbo.WorkItem AS w
WHERE (@Keyword IS NULL OR w.Title LIKE @Keyword + N'%')
  AND (@Status  IS NULL OR w.Status = @Status)
OPTION (RECOMPILE);        -- 多形态查询按当前参数值编译，避免复用错误计划

-- 动态拼结构 + 值仍参数化：条件组合固定时才这么写
DECLARE @Sql nvarchar(max) = N'SELECT w.Id, w.Title FROM dbo.WorkItem AS w WHERE 1 = 1';
IF @Status IS NOT NULL SET @Sql += N' AND w.Status = @Status';   -- 只拼结构
EXEC sys.sp_executesql @Sql, N'@Status nvarchar(20)', @Status = @Status;  -- 值走参数
```

## 10. 综合：列表查询的边界与失败结果

真实接口的入参来自前端，必须在 SQL 侧把边界钳住：空关键字（等价不过滤）、空 Id 集合、时间区间反转、页码越界、页大小过大。失败与「无数据」要给**明确结果**：总数返回 0、当前页返回空结果集，而不是抛异常或返回 NULL 让调用方自己猜。批量 Id 用表变量承接（比拼长 `IN` 列表可控），`IN` 子查询里的 NULL 要先排除（Day 7 三值逻辑）。

```sql
DECLARE @Keyword   nvarchar(100) = N'  ';
DECLARE @Status    nvarchar(20)  = NULL;
DECLARE @From      datetime2(0)  = '2026-12-01T00:00:00';
DECLARE @To        datetime2(0)  = '2027-01-01T00:00:00';
DECLARE @PageIndex int           = 0;
DECLARE @PageSize  int           = 1000;
DECLARE @Ids TABLE (Id int NOT NULL);

-- 边界钳制：全部在 SQL 侧收敛成合法值
IF LEN(LTRIM(RTRIM(@Keyword))) = 0 SET @Keyword = NULL;
IF @From >= @To SET @From = DATEADD(month, -1, @To);   -- 区间反转的兜底
IF @PageIndex < 1 SET @PageIndex = 1;
IF @PageSize < 1 OR @PageSize > 100 SET @PageSize = 20;
IF @Status = N'' SET @Status = NULL;

-- 无数据也返回明确的 0，不会是 NULL
SELECT COUNT(*) AS Total
FROM dbo.WorkItem AS w
WHERE (@Keyword IS NULL OR w.Title LIKE @Keyword + N'%')
  AND (@Status  IS NULL OR w.Status = @Status)
  AND (@From IS NULL OR w.CreatedAt >= @From)
  AND (@To   IS NULL OR w.CreatedAt <  @To)
  AND (NOT EXISTS (SELECT 1 FROM @Ids) OR w.Id IN (SELECT Id FROM @Ids));

-- 当前页：无匹配时返回空结果集，调用方直接得到空数组
SELECT w.Id, w.Title, w.Status, w.CreatedAt
FROM dbo.WorkItem AS w
WHERE (@Keyword IS NULL OR w.Title LIKE @Keyword + N'%')
  AND (@Status  IS NULL OR w.Status = @Status)
  AND (@From IS NULL OR w.CreatedAt >= @From)
  AND (@To   IS NULL OR w.CreatedAt <  @To)
  AND (NOT EXISTS (SELECT 1 FROM @Ids) OR w.Id IN (SELECT Id FROM @Ids))
ORDER BY w.CreatedAt DESC, w.Id DESC
OFFSET ((@PageIndex - 1) * @PageSize) ROWS
FETCH NEXT @PageSize ROWS ONLY;
```
