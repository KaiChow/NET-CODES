# 12 · 子查询与 EXISTS：查询里套查询

## 讲一点

子查询就是**把一条 `SELECT` 的结果，当作另一条语句的一部分**。三种常见形态：

| 形态 | 例子 | 用在哪 |
|---|---|---|
| 标量子查询 | `(SELECT AVG(Price) FROM Product)` | 返回一个值，可放在比较里 |
| 列表子查询 | `WHERE CategoryId IN (SELECT …)` | 返回一列值，配 `IN` / `NOT IN` |
| EXISTS 子查询 | `WHERE EXISTS (SELECT 1 FROM …)` | 只关心「有没有」，不关心具体值 |

## 跑一条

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

## 先猜

- 第一条：均价是多少？比均价高的有几个商品？
- 第二条几个？
- 第三条、第四条各返回什么？

## 对答案

均价 `4286.40 / 14 = 306.17`。

- 第一条 **4 行**：机械键盘(399)、显示器 27寸(1299)、机械键盘 Pro(599)、未上架样品(999)。
- 第二条 **4 行**：图书分类的 4 个商品。
- 第三条 **3 行**：电子产品、图书、食品（3 个分类都有商品）。
- 第四条 **1 行**：数据线。它的 `CategoryId` 是 NULL，`NULL = c.CategoryId` 永远不成立，所以 `NOT EXISTS` 成立 —— 也正是「没分类」那个。

**注意 `NOT IN` 有 NULL 陷阱**：如果子查询返回的列表里含 NULL，`NOT IN` 会一行都查不出来。不确定时优先用 `NOT EXISTS`。

## 1 分钟练习

统计「价格低于均价」的商品有几个：

```sql
SELECT COUNT(*) AS [低于均价的个数]
FROM [dbo].[Product]
WHERE [Price] < (SELECT AVG([Price]) FROM [dbo].[Product]);
```

答案：**10**（14 − 4 个高于均价的；没有正好等于均价的）。

## 下一课

`13-JOIN多表查询.md`
