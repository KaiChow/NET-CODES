# 07 · NULL 与三值逻辑：未知值怎么参与判断

> 7 块结构见 `00-课程标准与读法.md`。前置：`04`、`05`、`06`。

## 1 是什么

**`NULL`** = 「没有值 / 值未知 / 不适用」。它**不是 0、不是空字符串、不是空格**，也不是「空」。

**三值逻辑**：SQL 的谓词结果不是两种而是三种 —— **TRUE / FALSE / UNKNOWN**。`WHERE` **只保留 TRUE 的行**，FALSE 和 UNKNOWN 都丢掉。

| 术语 | 定义 |
|---|---|
| `IS NULL` / `IS NOT NULL` | 唯一能判断 NULL 的谓词（不是比较运算符） |
| `ISNULL(列, 替代值)` | SQL Server 的「NULL 换成别的值」，只看两个参数 |
| `COALESCE(列1, 列2, …)` | SQL 标准的「取第一个非 NULL」，可多个参数 |
| **空值传播** | 任何值与 NULL 做算术/字符串 `+`，结果还是 NULL（除 `CONCAT`） |
| `COUNT(*)` / `COUNT(列)` | 前者数所有行；后者**只数该列非 NULL 的行** |

**明确不是什么**：`NULL` 不是「等于它自己」—— `NULL = NULL` 的结果是 **UNKNOWN**，不是 TRUE。所以「两个 NULL 是否相同」这个问题在 SQL 里没有意义；`GROUP BY` / `DISTINCT` 会把多个 NULL 归为一组，那是运算的约定，不是相等比较。

## 2 语法规范

```sql
WHERE 列 IS [ NOT ] NULL
SELECT ISNULL(列, 替代值), COALESCE(列1, 列2, ...), COUNT(列), COUNT(*)
```

三值逻辑真值表（**`AND` 看有没有 FALSE，`OR` 看有没有 TRUE**）：

| A | B | `A AND B` | `A OR B` |
|---|---|---|---|
| TRUE | UNKNOWN | UNKNOWN | TRUE |
| FALSE | UNKNOWN | FALSE | UNKNOWN |
| UNKNOWN | UNKNOWN | UNKNOWN | UNKNOWN |

`NOT UNKNOWN = UNKNOWN`。其他规则：

- `SUM` / `AVG` / `MIN` / `MAX` **自动忽略 NULL**；`AVG` 的分母不含 NULL 行。
- `COUNT(*)` 含所有行；`COUNT(列)` 不含 NULL 行。
- 排序时 SQL Server 把 NULL 排在最前（升序，第 06 课）。
- SQL Server 里 `ANSI_NULLS` 恒为 ON，`= NULL` 永远不是「判断空值」的写法。

## 3 为什么这样设计

**① 为什么要有「未知」这第三个值**：现实里「不知道」和「是 0」「是空」是不同的信息。若把 NULL 当 0，统计均价会把没填的数据算成 0 拉低结果；若把 NULL 当空串，`<>` 比较会出现逻辑矛盾。三值逻辑让「未知」在运算中如实传播。

**② 为什么 `WHERE` 只留 TRUE**：谓词是对事实的断言，UNKNOWN 不构成「断言成立」，所以不能留下。这条解释了第 04 课所有 NULL 相关反例。

**③ 为什么需要 `IS NULL` 这个专用谓词**：比较运算符遇到 UNKNOWN 操作数只能返回 UNKNOWN，因此 SQL 必须另设一个「元谓词」来问「这个值是不是未知」。

**④ 为什么 `NOT IN` 碰到 NULL 会全空**：`x NOT IN (1, NULL)` ≡ `x<>1 AND x<>NULL`，第二个恒为 UNKNOWN，AND 链不可能为 TRUE（第 05、12 课）。

**⑤ 为什么聚合忽略 NULL**：`SUM` 把 NULL 当 0 会改变语义（「未知」不是 0）；直接跳过是关系模型对缺失值的约定。**但 `COUNT(*)` 例外**，它数的是行不是值。

## 4 怎么用

**决策表**：

| 需求 | 写什么 |
|---|---|
| 找空值 / 非空值 | `IS NULL` / `IS NOT NULL`，**永远不要** `= NULL`、`<> NULL` |
| 排除某个值、但保留 NULL 行 | `WHERE 列 <> 值 OR 列 IS NULL` |
| 显示时给 NULL 一个文字 | `ISNULL(列, N'无')` |
| 数有多少行 | `COUNT(*)` |
| 数某列填了值的有几行 | `COUNT(列)` |
| 左连接没配上的行 | `LEFT JOIN` 后右侧列全是 NULL（第 13 课） |
| 判断「不存在对应行」 | `NOT EXISTS`（第 12 课），**不是** `NOT IN` |

**固定步骤**：① 先看这一列能不能为 NULL（`INFORMATION_SCHEMA.COLUMNS` 的 `IS_NULLABLE`）→ ② 写谓词时问「NULL 行该不该出现」→ ③ 跑 `COUNT(*)` 和 `COUNT(列)` 对比，差额就是 NULL 行数。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

SELECT COUNT(*) AS [行数], COUNT([CategoryId]) AS [有分类], COUNT([Remark]) AS [有备注]
FROM [dbo].[Product];

SELECT [ProductName] FROM [dbo].[Product] WHERE [Remark] <> N'样品，待上架';
SELECT [ProductName] FROM [dbo].[Product] WHERE [Remark] IS NULL;
SELECT [ProductName], ISNULL([Remark], N'无备注') AS [备注] FROM [dbo].[Product];
```

**先猜**：第一句三个数字？第二句几行（是 13 吗）？第三句几行？

**对答案**：

- `行数` **14**、`有分类` **13**（数据线 NULL）、`有备注` **2**（降噪耳机、未上架样品）。
- 第二句只有 **1 行**：降噪耳机。其余 12 行 `Remark` 是 NULL，`NULL <> '…'` 是 UNKNOWN，被过滤掉。想让 NULL 也回来要写 `WHERE [Remark] <> N'样品，待上架' OR [Remark] IS NULL`（13 行）。
- 第三句 **12 行**（除了有备注的那 2 行）。

再看空值传播：

```sql
SELECT [ProductName], [Price] + NULL AS [加NULL] FROM [dbo].[Product] WHERE [ProductId] = 1;
SELECT CONCAT(N'A', NULL, N'B') AS [拼接];
```

前者结果是 **NULL**（不是 0）；后者是 **`AB`**（`CONCAT` 特意把 NULL 当空串，是例外）。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `WHERE [Remark] = NULL` | **0 行且不报错**；用 `IS NULL` |
| `WHERE [Remark] <> N'…'` 想「排除这一个」 | 会连带丢掉 12 个 NULL 行；补 `OR [Remark] IS NULL` |
| `NOT IN (…, NULL)` 或子查询返回 NULL | **0 行且不报错**；改 `NOT EXISTS` |
| `COUNT(列)` 当行数用 | 少算 NULL 行；要行数用 `COUNT(*)` |
| `AVG(列)` 与 `SUM(列)/COUNT(*)` | 不相等：分母不同 |
| `ISNULL(列, 替代值)` 替代值类型更窄 | 结果被截断成列的类型；`COALESCE` 按类型优先级推断，也要注意 |
| `SUM` 全是 NULL 的一组 | 返回 **NULL**，不是 0 |
| `UNIQUE` 列插第二个 NULL | SQL Server 的 `UNIQUE` 只允许**一个** NULL，报 **2627**（第 17 课） |
| `ORDER BY 列` 升序 | NULL 排最前（第 06 课） |
| `+` 拼接字符串遇 NULL | 整串变 NULL；用 `CONCAT` |

## 7 练习与对照

**①** 查「分类不是 1」的商品有几个：

```sql
SELECT COUNT(*) FROM [dbo].[Product] WHERE [CategoryId] <> 1;
```

答案：**7**（分类 2 的 4 个 + 分类 3 的 3 个）。数据线（NULL）不算 —— `NULL <> 1` 是 UNKNOWN。想把它也算进去，写 `OR [CategoryId] IS NULL`（8 个）。

**②** 不执行，说出下面两句的结果：

```sql
SELECT COUNT(*) FROM [dbo].[Product] WHERE [Remark] IS NOT NULL;
SELECT AVG([Remark]) FROM [dbo].[Product];
```

答案：第一句 **2**；第二句会报类型转换错误（`Remark` 是 `nvarchar`，不能 AVG）——「不报错」不等于「有意义」，先确认列类型。

**③** 判断：`SUM([Price]) / COUNT(*)` 与 `AVG([Price])` 在本课数据里一样吗？答案：**一样**（14 行 Price 全部非 NULL，都是 `4286.40/14 = 306.17`）；一旦有 NULL 就会不一样。

**卡住了回头看**：`04`（`WHERE` 只留 TRUE）、`05`（`IS NULL` / `NOT IN`）、`06`（NULL 排序）、`02`（`NULL` 列约束）、`10`（聚合忽略 NULL）。

**下一课**：`08-内置函数.md`
