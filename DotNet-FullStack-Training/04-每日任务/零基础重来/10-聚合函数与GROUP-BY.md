# 10 · 聚合函数与 GROUP BY：从「每行」到「每组一行」

> 7 块结构见 `00-课程标准与读法.md`。前置：`04`、`07`、`09`。

## 1 是什么

**聚合函数（aggregate）** = 把**多行**压成**一个值**的函数。**`GROUP BY`** = 先按列把行分成若干**组（group）**，**每组算一行结果**。

| 函数 | 定义 |
|---|---|
| `COUNT(*)` | 行数（含 NULL 行） |
| `COUNT(列)` | 该列**非 NULL** 的行数 |
| `SUM(列)` | 合计（忽略 NULL） |
| `AVG(列)` | 平均（忽略 NULL，分母不含 NULL 行） |
| `MIN(列)` / `MAX(列)` | 最小 / 最大（忽略 NULL） |

**明确不是什么**：
- `GROUP BY` **不是** `DISTINCT`（第 06 课）：去重是「删掉重复行」，分组是「把行分堆后每堆算一行」。
- `GROUP BY` **不是**排序，不保证结果顺序；要顺序仍要 `ORDER BY`。
- 聚合**不是**逐行计算：`SUM([Price])` 在 `SELECT` 里不是给每行加一列，而是把整个结果压成一行。
- `HAVING` 才是筛组的（第 11 课），`WHERE` 筛的是分组**之前**的行。

## 2 语法规范

```sql
SELECT 分组列 [, ...], 聚合函数(列) [AS 别名] [, ...]
FROM   表名
[ WHERE   行级谓词 ]
GROUP BY 分组列 [, ...]
[ HAVING  组级谓词 ]
[ ORDER BY 列 | 别名 ] ;
```

- **硬规则**：`SELECT` 里除了聚合函数，**只能出现 `GROUP BY` 中写过的列**（或其表达式）。
- `GROUP BY` 可跟多个列：`GROUP BY [CategoryId], [IsActive]` = 「分类 + 是否上架」组合分组。
- `GROUP BY` 里可以用表达式/`CASE`，但**不能用 `SELECT` 别名**（第 09 课）。
- 不加 `GROUP BY` 而写聚合函数 → **整个结果集当作一组**，返回 1 行。
- `COUNT(*)`、`COUNT(列)`、`COUNT(DISTINCT 列)` 语义不同（第 3、6 块）。
- 完整逻辑处理顺序：`FROM` → `WHERE` → `GROUP BY` → `HAVING` → `SELECT` → `ORDER BY`。

## 3 为什么这样设计

**① 为什么 `SELECT` 里只能出现分组列或聚合**：一组有 6 行，`[ProductName]` 有 6 个不同值，数据库不知道该显示哪一个；聚合函数恰好把 6 个值压成 1 个，才符合「一行一个值」。违反就报 **8120**。

**② 为什么分组结果仍是一张表**：闭包性（第 01、04 课）。所以能对分组结果再 `HAVING`、`ORDER BY`，也能把它包进子查询/CTE 继续用。

**③ 为什么聚合忽略 NULL**：NULL 是「未知」（第 07 课），当 0 会污染 `AVG`。所以 `AVG(列)` ≠ `SUM(列)/COUNT(*)`，而是 `SUM(列)/COUNT(列)`。

**④ 为什么 NULL 也算一组**：`GROUP BY` 按「值相同」分堆，SQL 约定所有 NULL 归为同一组（这是分组的约定，**不是** `NULL = NULL` 为 TRUE）。SQL Server 升序时它排最前。

**⑤ 为什么先 `WHERE` 再 `GROUP BY`**：`WHERE` 先减少输入行数，分组的代价更小；语义上「先筛行再统计」也是绝大多数报表需求的自然顺序。

## 4 怎么用

**决策表**：

| 需求 | 写什么 |
|---|---|
| 全表一共几行、合计多少 | 聚合函数，不写 `GROUP BY` |
| 每个分类/状态各几个、各多少钱 | `GROUP BY 列` + `COUNT` / `SUM` |
| 多维交叉统计 | `GROUP BY 列1, 列2` |
| 先排除一部分行再统计 | `WHERE`（分组前） |
| 按「统计结果」筛组 | `HAVING`（第 11 课） |
| 按自定义分档统计 | `GROUP BY CASE …`（第 09 课） |
| 只要去重后的取值列表 | `DISTINCT`（第 06 课），不是 `GROUP BY` |

**固定步骤**：① 定 `FROM` 和 `WHERE` → ② 定按什么列分组 → ③ 选聚合函数（问「要数行还是数非 NULL 值」）→ ④ 猜组数与各组数，验证总和等于 `WHERE` 后的行数。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

SELECT COUNT(*) AS [商品数], SUM([Price]) AS [价格合计], AVG([Price]) AS [均价],
       MIN([Price]) AS [最低], MAX([Price]) AS [最高]
FROM [dbo].[Product];

SELECT [CategoryId], COUNT(*) AS [商品数], SUM([Price]) AS [价格合计]
FROM [dbo].[Product]
GROUP BY [CategoryId]
ORDER BY [CategoryId];
```

**先猜**：14 个商品的价格合计、均价？第二句几行？`CategoryId=1` 那行几个、合计多少？

**对答案**：

第一句：**14** / **4286.40** / **306.17**（4286.40 ÷ 14 = 306.171428…）/ **25.00** / **1299.00**。

第二句 **4 行**（NULL 也算一组，SQL Server 升序排最前）：

| CategoryId | 商品数 | 价格合计 |
|---|---|---|
| NULL | 1 | 25.00 |
| 1 | 6 | 3624.00 |
| 2 | 4 | 326.40 |
| 3 | 3 | 311.00 |

自检：1+6+4+3 = 14；25.00+3624.00+326.40+311.00 = 4286.40，与第一句对得上。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `SELECT [CategoryId], [ProductName], COUNT(*) … GROUP BY [CategoryId]` | 报 **8120**：`ProductName` 既不在 `GROUP BY` 里也不是聚合 |
| `WHERE COUNT(*) >= 4` | 报错：聚合在分组前不存在；改用 `HAVING`（第 11 课） |
| `GROUP BY [分类]`（用了 `SELECT` 别名） | 报 **207**；把整段表达式原样写进 `GROUP BY` |
| `COUNT(列)` 当行数用 | 少算 NULL 行（本课 `COUNT([CategoryId])` = 13，`COUNT(*)` = 14） |
| 空表做 `COUNT(*)` / `SUM(列)` | `COUNT` 返回 **0**，`SUM` 返回 **NULL** —— 不一样 |
| `SUM` 结果超出列类型 | 算术溢出；`SUM(decimal)` 结果类型会提升，但 `int` 列求和可能溢出 |
| `AVG` 与 `SUM/COUNT(*)` 在有 NULL 时 | 不相等；分母是 `COUNT(列)` |
| `GROUP BY` 后不写 `ORDER BY` | 组顺序不保证；本例显式写了 `ORDER BY [CategoryId]` |
| 分组列包含 NULL | 单独一组；别以为会被丢掉 |

## 7 练习与对照

**①** 按 `IsActive` 分组数各有几个商品：

```sql
SELECT [IsActive], COUNT(*) AS [商品数] FROM [dbo].[Product] GROUP BY [IsActive] ORDER BY [IsActive];
```

答案：`0` → 3 个，`1` → 11 个（合计 14）。

**②** 不执行，说出下面这句返回几行、每行是什么：

```sql
SELECT COUNT(*) AS [行数] FROM [dbo].[Product] WHERE [CategoryId] IS NULL;
SELECT COUNT([CategoryId]) AS [有分类] FROM [dbo].[Product];
```

答案：第一句 **1 行，值 1**（数据线）；第二句 **1 行，值 13**。「没有 `GROUP BY` 的聚合永远返回 1 行」。

**③** 判断：`SELECT [CategoryId], COUNT(*) FROM [dbo].[Product];` 能跑吗？答案：**不能**，报 8120；`[CategoryId]` 不是聚合也没分组。

**卡住了回头看**：`04`（投影/选择与逻辑处理顺序）、`07`（NULL 与 `COUNT(列)`）、`09`（`GROUP BY CASE`）、`06`（`DISTINCT` 对比）、`11`（`HAVING`）。

**下一课**：`11-HAVING分组筛选.md`
