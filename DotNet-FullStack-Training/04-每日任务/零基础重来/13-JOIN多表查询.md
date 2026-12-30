# 13 · JOIN：拿编号去另一张表查

## 讲一点

`Product` 里只存了 `CategoryId`（编号），`Category` 里才有分类名。**JOIN 就是把两行按条件拼成一行**。

最常见两种：

| 写法 | 意思 |
|---|---|
| `INNER JOIN` | 两边都对得上才保留 |
| `LEFT JOIN` | 左边全保留，右边对不上就填 NULL |

写法固定：`FROM A AS a INNER JOIN B AS b ON b.编号 = a.编号`。`ON` 后面是「怎么对上」。

## 跑一条

```sql
USE [EFCoreDiagnostic];

SELECT p.[ProductName], c.[CategoryName], p.[Price]
FROM [dbo].[Product] AS p
INNER JOIN [dbo].[Category] AS c ON c.[CategoryId] = p.[CategoryId]
ORDER BY p.[Price] DESC;

SELECT p.[ProductName], ISNULL(c.[CategoryName], N'未分类') AS [分类名]
FROM [dbo].[Product] AS p
LEFT JOIN [dbo].[Category] AS c ON c.[CategoryId] = p.[CategoryId]
ORDER BY p.[ProductId];
```

## 先猜

- 第一条返回几行？是 14 行还是 13 行？
- 第二条返回几行？数据线那行分类显示什么？
- 第一条最贵的一行是哪三列？

## 对答案

- 第一条 **13 行**。因为数据线 `CategoryId` 是 NULL，对不上任何分类，被 `INNER JOIN` 丢掉了。第一行：显示器 27寸 / 电子产品 / 1299.00。
- 第二条 **14 行**，最后一行是 数据线 / **未分类**。`LEFT JOIN` 保住了左表的所有行。

## 两个小提醒

1. 两张表有同名列时（比如都叫 `CategoryId`），**前面必须带别名**：`p.[CategoryId]`，不然数据库不知道你说的是哪张表的。
2. 给 `LEFT JOIN` 的右表加过滤条件，写 `ON` 里和写 `WHERE` 里结果不一样：写 `WHERE c.[CategoryId] = 1` 会把没分类的行也筛掉（等于变成了 INNER JOIN）。想保留左表，就写 `WHERE p.[ProductId] = …` 或 `AND` 时写 `p.…`。

## 1 分钟练习

按分类统计商品数，要求**显示分类名**（没有商品的分类也要出现，商品数为 0）：

```sql
SELECT c.[CategoryName], COUNT(p.[ProductId]) AS [商品数]
FROM [dbo].[Category] AS c
LEFT JOIN [dbo].[Product] AS p ON p.[CategoryId] = c.[CategoryId]
GROUP BY c.[CategoryName]
ORDER BY c.[CategoryName];
```

答案：电子产品 6、图书 4、食品 3。（数据线没有分类，不算在任何分类里，所以总和是 13 而不是 14。）

## 下一课

`14-UPDATE与ROWCOUNT.md`
