# 11 · HAVING：筛选「组」

> 7 块结构见 `00-课程标准与读法.md`。前置：`10`。

## 1 是什么

**`HAVING`** = 在**分组之后**对**组**做筛选的谓词，因此它能使用 `COUNT(*)`、`SUM(…)`、`AVG(…)` 这些聚合结果。

| 子句 | 作用对象 | 生效时机 | 能不能用聚合 |
|---|---|---|---|
| `WHERE` | **行** | 分组**之前** | 不能 |
| `HAVING` | **组** | 分组**之后** | 能 |

**明确不是什么**：`HAVING` **不是** `WHERE` 的替代品。把行级条件都塞进 `HAVING` 虽然有时结果一样，但会让分组处理更多行，也更难读。它也不是「分组后再来一次 `WHERE`」——分组后已经没有「行」，只有「组」。

## 2 语法规范

```sql
SELECT 分组列, 聚合函数(列) [AS 别名]
FROM   表名
[ WHERE   行级谓词 ]
GROUP BY 分组列 [, ...]
[ HAVING  组级谓词 ]        -- 可用聚合函数、分组列、常量
[ ORDER BY 列 | 别名 ] ;
```

完整逻辑处理顺序（本课把它补全）：

```
FROM → WHERE → GROUP BY → HAVING → SELECT → ORDER BY
```

- `HAVING` 里**不能用 `SELECT` 别名**（`SELECT` 还没执行），要原样重写聚合表达式。
- `HAVING` 里可以出现 `GROUP BY` 的列（如 `HAVING [CategoryId] > 1`），但那是行级条件，**应该放 `WHERE`**。
- 不写 `GROUP BY` 也能写 `HAVING`：整个结果集当一组，此时 `HAVING COUNT(*) > 10` 合法。
- `HAVING` 后跟 `ORDER BY` 时可以用 `SELECT` 别名（第 06 课）。

## 3 为什么这样设计

**① 为什么必须单设一个子句**：聚合值是分组**之后**才存在的。逻辑顺序里 `WHERE` 在 `GROUP BY` 之前，此时「这一组的 COUNT」还没有值，所以 SQL 标准必须给「分组后筛选」另设 `HAVING`。

**② 为什么「能放 `WHERE` 就先放 `WHERE`」**：`WHERE` 减少进入分组的行数，分组/聚合的代价随之下降；`HAVING` 只能在分组完成后把组丢掉，被丢掉的组依然被算过。语义上二者不等价（第 5 块两条 SQL 结果相同是巧合，条件不同就会不同）。

**③ 为什么 `HAVING` 不能用别名**：别名在 `SELECT` 阶段产生，晚于 `HAVING`。这与 `WHERE` 不能用别名（第 04 课）是同一条规则的延伸，而 `ORDER BY` 在 `SELECT` 之后，所以能用。

**④ 为什么 `NULL` 组也参与 `HAVING`**：NULL 是合法的组（第 10 课），`HAVING COUNT(*) >= 4` 会照常把它算进去再决定丢弃。

## 4 怎么用

**决策表**：

| 需求 | 写哪里 |
|---|---|
| 「只看上架的商品」 | `WHERE [IsActive] = 1` |
| 「只看商品数 ≥ 4 的分类」 | `HAVING COUNT(*) >= 4` |
| 「在售商品均价 > 200 的分类」 | `WHERE [IsActive] = 1` + `HAVING AVG([Price]) > 200` |
| 「按分档结果筛档」 | 用第 16 课 CTE 包一层，别在 `HAVING` 里重复长 `CASE` |
| 筛行后再排序 | `WHERE` + `ORDER BY`，与 `HAVING` 无关 |

**固定步骤**：① 把条件逐条问「这是针对**行**还是针对**一组统计结果**」→ ② 行条件放 `WHERE`，组条件放 `HAVING` → ③ 写 `GROUP BY` → ④ 猜组数，验证 `WHERE` 生效前后行数变化。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

SELECT [CategoryId], COUNT(*) AS [商品数]
FROM [dbo].[Product]
GROUP BY [CategoryId]
HAVING COUNT(*) >= 4;

SELECT [CategoryId], COUNT(*) AS [商品数]
FROM [dbo].[Product]
WHERE [IsActive] = 1
GROUP BY [CategoryId]
HAVING COUNT(*) >= 4;
```

**先猜**：第一条返回哪些分类？第二条呢？把 `HAVING COUNT(*) >= 4` 挪到 `WHERE` 会怎样？

**对答案**：

- 第一条：**分类 1（6 个）、分类 2（4 个）**。分类 3 只有 3 个、NULL 组 1 个，被筛掉。
- 第二条：先只看上架的（`IsActive=1`），再数：分类 1 有 4 个上架（机械键盘、无线鼠标、显示器 27寸、机械键盘 Pro）、分类 2 有 4 个、分类 3 只有 2 个 → 仍是 **分类 1 和分类 2 两行**。
- `WHERE COUNT(*) >= 4` **直接报错**：分组还没发生，行级筛选里不能用聚合函数。

注意第二条与第一条结果一样，但**含义完全不同**：第一条数的是全部商品，第二条数的是上架商品。把 `HAVING` 改成 `>= 3`，两条就会分开。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `WHERE COUNT(*) >= 4` | 报错；改 `HAVING` |
| `HAVING [商品数] >= 4`（用 `SELECT` 别名） | 报 **207**；原样写 `HAVING COUNT(*) >= 4` |
| `HAVING [CategoryId] > 1`（行级条件放 HAVING） | **能跑**，但语义绕、性能差；放 `WHERE` |
| `HAVING COUNT(列) >= 4` 与 `COUNT(*)` | 有 NULL 时结果不同（第 07、10 课） |
| 忘记 `GROUP BY` 却写 `HAVING` | 合法：整个结果当一组；通常不是你想要的 |
| `HAVING` 里写子查询 | 合法，但可读性差；优先用 CTE（第 16 课） |
| `SELECT` 别名想用于排序 | `ORDER BY [商品数]` **可以**（在 `SELECT` 之后） |
| `WHERE` 与 `HAVING` 顺序写反 | 语法错误；顺序由逻辑处理阶段固定 |

## 7 练习与对照

**①** 找出「在售商品（`IsActive=1`）的平均价格大于 200」的分类：

```sql
SELECT [CategoryId], AVG([Price]) AS [均价], COUNT(*) AS [商品数]
FROM [dbo].[Product]
WHERE [IsActive] = 1
GROUP BY [CategoryId]
HAVING AVG([Price]) > 200;
```

答案：只有**分类 1**（均价 (399+129+1299+599)/4 = **606.50**）。分类 2 上架商品均价 81.60，分类 3 是 133.00，都不够。

**②** 不执行，说出下面两句的差异：

```sql
SELECT [CategoryId], COUNT(*) FROM [dbo].[Product] WHERE [IsActive] = 1 GROUP BY [CategoryId] HAVING COUNT(*) >= 3;
SELECT [CategoryId], COUNT(*) FROM [dbo].[Product] GROUP BY [CategoryId] HAVING COUNT(*) >= 3 AND [IsActive] = 1;
```

答案：第一句返回分类 1、2（各 4 个上架商品）；第二句**报错** —— `[IsActive]` 不在 `GROUP BY` 里也不是聚合（8120）。`HAVING` 里只能放组级条件。

**③** 判断：`ORDER BY [商品数] DESC` 能不能接在 `HAVING` 后面？答案：**能**，`ORDER BY` 在 `SELECT` 之后，别名可用。

**卡住了回头看**：`04`（逻辑处理顺序、别名 207）、`07`（`COUNT(列)`）、`09`（`CASE` 分组）、`10`（聚合与分组硬规则）、`12`（子查询）、`16`（CTE）。

**下一课**：`12-子查询与EXISTS.md`
