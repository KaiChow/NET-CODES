# 08 · CASE WHEN：给每行贴一个标签

## 这课只解决一个问题

`CASE WHEN` 就是 SQL 版的 `if`：**每看一行，按条件给它算出一个新值**，不改动表里任何数据。核对脚本里的「大单 / 常规 / 小额」就是这么来的。

形状固定：`CASE WHEN 条件 THEN 值 WHEN 条件 THEN 值 ELSE 值 END`，从上往下第一个成立的就返回，后面的不再看。

## 一条能跑的 SQL

```sql
USE [EFCoreDiagnostic];
SELECT [OrderNo], [TotalAmount],
       CASE WHEN [TotalAmount] >= 1000 THEN N'大单'
            WHEN [TotalAmount] <  200  THEN N'小额'
            ELSE N'常规' END AS [分档]
FROM [dbo].[Order]
WHERE [CreatedAt] >= '2026-12-01' AND [CreatedAt] < '2027-01-01'
ORDER BY [TotalAmount] DESC;
```

阈值是业务口径，这里假设 >=1000 为大单、<200 为小额，改数字就能换口径。

**执行前先猜**：返回几行？第一行贴什么标签？「大单」一共几个？

## 答案与为什么

**40 行**（整个 12 月）。第一行 6789.00 贴「大单」。大单 **13 个**（和第 2 课 `>= 1000` 查出来的 13 行是同一批）、小额 **11 个**、常规 **16 个**，13+11+16=40。

- `AS [分档]` 是给这个算出来的列起名字，它**不是表里真实存在的列**，不能放进 `WHERE`（第 3 课讲过别名什么时候出生），但可以放进 `ORDER BY`。
- 想按档统计数量，把上面的查询包一层（加餐，看不懂可以先跳过）：

```sql
WITH T AS (
  SELECT CASE WHEN [TotalAmount] >= 1000 THEN N'大单'
              WHEN [TotalAmount] <  200  THEN N'小额'
              ELSE N'常规' END AS [分档]
  FROM [dbo].[Order]
  WHERE [CreatedAt] >= '2026-12-01' AND [CreatedAt] < '2027-01-01'
)
SELECT [分档], COUNT(*) AS [单数] FROM T GROUP BY [分档];
```

这正是第 7 课 `GROUP BY` 的用法，只是分组依据换成了算出来的标签。到这一课，「按金额降序、标出大单/常规/小额、共几单、合计金额」这整道题的所有零件你都齐了。

## 1 分钟练习

把两个阈值改成 500 和 100，先猜「大单」变成几个，再跑验证。

## 卡住了查哪

- `专题-SQL数据库操作与关键字详解.md` → CASE WHEN 对应节
- `00SQL数据库操作基础讲解.md` → 3.3 逻辑执行顺序（想搞清别名为什么不能进 WHERE 时再看）
