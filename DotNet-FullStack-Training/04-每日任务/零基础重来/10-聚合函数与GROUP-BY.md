# 10 · 聚合函数与 GROUP BY：从「每行」到「一共」

## 讲一点

前面都是「一行进一行出」。**聚合函数**把**多行压成一行**：

| 函数 | 含义 |
|---|---|
| `COUNT(*)` | 行数 |
| `COUNT(列)` | 该列非 NULL 的行数 |
| `SUM(列)` | 合计 |
| `AVG(列)` | 平均 |
| `MIN(列)` / `MAX(列)` | 最小 / 最大 |

`GROUP BY 列` = 先按这列把行分成几堆，**每一堆算一行结果**。

## 跑一条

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

## 先猜

- 第一句：14 个商品的价格合计是多少？均价大概多少？
- 第二句返回几行？`CategoryId = 1` 那一行是几个商品、合计多少？

## 对答案

第一句：商品数 **14**，合计 **4286.40**，均价 **306.17**（4286.40 ÷ 14，实际值 306.171428…），最低 **25.00**，最高 **1299.00**。

第二句 **4 行**（NULL 也算一组，排在 SQL Server 升序最前）：

| CategoryId | 商品数 | 价格合计 |
|---|---|---|
| NULL | 1 | 25.00 |
| 1 | 6 | 3624.00 |
| 2 | 4 | 326.40 |
| 3 | 3 | 311.00 |

## 两条硬规则

1. `SELECT` 里**除了聚合函数，只能出现 `GROUP BY` 里写过的列**。写 `SELECT [CategoryId], [ProductName], COUNT(*) … GROUP BY [CategoryId]` 会报错，因为一组有 6 行，数据库不知道该显示哪个商品名。
2. `GROUP BY` 可以跟多个列：`GROUP BY [CategoryId], [IsActive]`，就是「分类 + 是否上架」一起分组。

## 1 分钟练习

按 `IsActive` 分组，数各有几个商品：

```sql
SELECT [IsActive], COUNT(*) AS [商品数] FROM [dbo].[Product] GROUP BY [IsActive] ORDER BY [IsActive];
```

答案：`0` → 3 个，`1` → 11 个。

## 下一课

`11-HAVING分组筛选.md`
