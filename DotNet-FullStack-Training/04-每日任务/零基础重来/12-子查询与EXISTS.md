# 12 · 子查询与 EXISTS：查询里套查询

> 7 块结构见 `00-课程标准与读法.md`。前置：`04`、`05`、`10`、`13`（对照 JOIN）。

## 1 是什么

**子查询（subquery）** = 把一条 `SELECT` 的结果当作另一条语句的一部分。三种常见形态：

| 形态 | 骨架 | 用在哪 |
|---|---|---|
| **标量子查询** | `WHERE [Price] > (SELECT AVG([Price]) FROM …)` | 返回**一个值**，可放在比较里 |
| **列表子查询** | `WHERE [CategoryId] IN (SELECT …)` | 返回**一列值**，配 `IN` / `NOT IN` |
| **相关子查询 / EXISTS** | `WHERE EXISTS (SELECT 1 FROM … WHERE 外层别名.列 = 内层列)` | 只关心「**有没有**」，不关心具体值 |

**派生表（derived table）** 是 `FROM (SELECT …) AS T` 里的子查询（第 16 课 CTE 是它的具名版本）。

**明确不是什么**：子查询**不是**「先跑里面再跑外面」的两条语句（那是过程式思维）；优化器常把它改写成 JOIN 一起算（第 19 课）。`EXISTS` **不是** JOIN，它做**半连接（semi-join）**：找到第一行就停，不会因一对多而放大行数。

## 2 语法规范

```sql
WHERE 列 比较运算符 ( SELECT 单个列 FROM 表 [WHERE …] )          -- 标量
WHERE 列 [ NOT ] IN ( SELECT 单个列 FROM 表 [WHERE …] )           -- 列表
WHERE [ NOT ] EXISTS ( SELECT 1 FROM 表 AS x WHERE x.列 = 外层别名.列 )  -- 相关
```

- 标量子查询**必须返回 0 行或 1 行、1 列**；返回多行报 **512**，返回 NULL 时比较结果为 UNKNOWN（第 07 课）。
- 列表子查询只能返回**一列**；多列会报错。
- `EXISTS` 里写 `SELECT 1` 是惯例：它**不关心列清单**，只判断有没有行，`SELECT *` 结果相同。
- 相关子查询**必须给外层表起别名**，并用 `外层别名.列` 引用；不写关联条件就退化成「全表有没有行」，逻辑错误但不报错。
- 子查询可以放进 `SELECT` 列表（每行算一次）、`FROM`（派生表）、`HAVING`；括号内不能有 `ORDER BY`（除非配 `TOP`/`OFFSET`）。

## 3 为什么这样设计

**① 为什么能嵌套**：闭包性 —— 查询结果是关系，关系的列值能当标量、能当集合、能当 `FROM` 的表（第 01、04 课）。

**② 为什么 `EXISTS` 不放大行数**：它是「判断存在」的谓词，对左表每一行只产生 TRUE/FALSE，右表匹配多少行都不影响输出。这正是 `NOT EXISTS` 比 `NOT IN` 安全、也比 JOIN 更适合「只判断有没有」的原因（第 13 课决策表）。

**③ 为什么 `NOT IN` 有 NULL 陷阱而 `NOT EXISTS` 没有**：`x NOT IN (1, NULL)` ≡ `x<>1 AND x<>NULL`，第二个恒 UNKNOWN；`NOT EXISTS` 只是「找不到匹配行」，没有三值逻辑的 AND 链（第 05、07 课）。

**④ 为什么优化器常把子查询改写成 JOIN**：声明式语言只描述语义，执行计划由优化器选。`IN (SELECT …)` 常被改写成半连接，`EXISTS` 与 `INNER JOIN + DISTINCT` 在合适条件下等价（第 19 课看执行计划）。

**⑤ 为什么标量子查询返回多行会报错**：比较运算符两侧必须是标量，集合不能直接和标量比。

## 4 怎么用

**决策表**：

| 需求 | 写什么 |
|---|---|
| 和「全表平均值/最大值」比较 | 标量子查询 |
| 属于某张表筛出的一组编号 | `IN (SELECT …)`，或 JOIN（第 13 课） |
| 判断「有没有对应行」 | `EXISTS` |
| 判断「没有对应行」、**列表可能含 NULL** | `NOT EXISTS`（**不要** `NOT IN`） |
| 需要右表的列显示在结果里 | **JOIN**（第 13 课），子查询做不到 |
| 把一段查询结果复用多次 | 第 16 课 CTE |

**固定步骤**：① 先问「我要的是**值**、**一组值**，还是**有没有**」→ ② 选形态 → ③ 相关子查询先写关联条件 → ④ 猜行数验证。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName], [Price]
FROM [dbo].[Product]
WHERE [Price] > (SELECT AVG([Price]) FROM [dbo].[Product]);

SELECT [ProductName]
FROM [dbo].[Product]
WHERE [CategoryId] IN (SELECT [CategoryId] FROM [dbo].[Category] WHERE [CategoryName] = N'图书');

SELECT [CategoryName]
FROM [dbo].[Category] AS c
WHERE EXISTS (SELECT 1 FROM [dbo].[Product] AS p WHERE p.[CategoryId] = c.[CategoryId]);

SELECT [ProductName]
FROM [dbo].[Product] AS p
WHERE NOT EXISTS (SELECT 1 FROM [dbo].[Category] AS c WHERE c.[CategoryId] = p.[CategoryId]);
```

**先猜**：均价多少？比均价高的几个？其余三条各返回什么？

**对答案**：均价 `4286.40 / 14 = 306.17`。

- 第一条 **4 行**：机械键盘(399)、显示器 27寸(1299)、机械键盘 Pro(599)、未上架样品(999)。
- 第二条 **4 行**：图书分类的 4 个商品。
- 第三条 **3 行**：电子产品、图书、食品（3 个分类都有商品）。
- 第四条 **1 行**：数据线。它的 `CategoryId` 是 NULL，`NULL = c.[CategoryId]` 永远不成立，所以 `NOT EXISTS` 成立 —— 正是「没分类」那条。

**`NOT IN` 的 NULL 陷阱**：如果子查询返回的列表里含 NULL，`NOT IN` 会一行都查不出来；不确定时一律 `NOT EXISTS`。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 标量子查询返回多行 | 报 **512**；加 `TOP 1` / 聚合 / 更严的 `WHERE` |
| 标量子查询返回 NULL | 比较结果 UNKNOWN，行被丢掉，**不报错** |
| `NOT IN (SELECT …)` 结果含 NULL | **0 行且不报错**；改 `NOT EXISTS` |
| 相关子查询漏写 `外层别名.列 = 内层列` | 不报错，但变成「全表有没有行」，逻辑全错 |
| `IN (SELECT 列1, 列2 …)` | 报错，列表子查询只能一列 |
| `SELECT` 列表里放相关子查询 | 每行算一次，行数多时慢；通常改 JOIN |
| `EXISTS` 里写 `SELECT *` | 与 `SELECT 1` 等价，不会更慢 |
| 子查询里写 `ORDER BY` | 语法错误（除非配 `TOP` / `OFFSET`） |
| 需要显示右表的列 | 做不到，必须 JOIN（第 13 课） |

## 7 练习与对照

**①** 统计「价格低于均价」的商品有几个：

```sql
SELECT COUNT(*) AS [低于均价的个数]
FROM [dbo].[Product]
WHERE [Price] < (SELECT AVG([Price]) FROM [dbo].[Product]);
```

答案：**10**（14 − 4 个高于均价的；没有正好等于均价的）。

**②** 不执行，说出下面两句的结果：

```sql
SELECT COUNT(*) FROM [dbo].[Product] WHERE [CategoryId] NOT IN (SELECT [CategoryId] FROM [dbo].[Category]);
SELECT COUNT(*) FROM [dbo].[Product] AS p
WHERE NOT EXISTS (SELECT 1 FROM [dbo].[Category] AS c WHERE c.[CategoryId] = p.[CategoryId]);
```

答案：第一句 **0**（`Category` 表里没有 NULL 编号，所以这里其实不触发陷阱，但 `数据线` 的 `NULL NOT IN (1,2,3)` 是 UNKNOWN，仍被丢掉）；第二句 **1**（数据线）。**这个对比说明：即使子查询不含 NULL，`NOT IN` 也会丢掉外层为 NULL 的行。**

**③** 判断：想查出「分类名 + 该分类商品数」，用 `EXISTS` 子查询够吗？答案：**不够**，因为要显示右表的列，必须 `JOIN` + `GROUP BY`（第 13 课第 7 步）。

**卡住了回头看**：`04`（闭包性、逻辑处理顺序）、`05`（`IN` / `NOT IN`）、`07`（三值逻辑与 NULL 陷阱）、`10`（聚合）、`13`（JOIN 决策表）、`16`（CTE）、`19`（执行计划里的半连接）。

**下一课**：`13-JOIN多表查询.md`
