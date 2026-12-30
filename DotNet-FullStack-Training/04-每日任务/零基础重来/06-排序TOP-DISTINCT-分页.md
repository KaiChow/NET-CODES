# 06 · 排序、去重、分页：ORDER BY / TOP / DISTINCT / OFFSET FETCH

## 讲一点

- **表里的行没有顺序**。想要顺序，必须写 `ORDER BY`。
- `ASC` 从小到大（默认写不写都行）、`DESC` 从大到小，可以跟多个列，逗号隔开。
- `TOP n` 取前 n 行（要配 `ORDER BY` 才有意义）。
- `DISTINCT` 去掉重复值，更准确说是「重复行只留一行」。
- 分页：`ORDER BY … OFFSET 跳过行数 ROWS FETCH NEXT 每页行数 ROWS ONLY`。

## 跑一条

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName], [Price] FROM [dbo].[Product] ORDER BY [Price] DESC;
SELECT TOP 3 [ProductName], [Price] FROM [dbo].[Product] ORDER BY [Price] DESC;
SELECT DISTINCT [CategoryId] FROM [dbo].[Product];
SELECT [ProductName], [Price] FROM [dbo].[Product] ORDER BY [ProductId]
OFFSET 3 ROWS FETCH NEXT 3 ROWS ONLY;
```

## 先猜

- 第一条最贵的是什么？最便宜的是什么？
- 第二条是哪 3 个？
- 第三条返回几个值？会有 4 个吗？
- 最后一条，跳过前 3 行（ProductId 1、2、3）后取 3 行，是哪些？

## 对答案

- 第一条 14 行：最贵 `显示器 27寸` 1299.00，最便宜 `数据线` 25.00。
- 第二条：**显示器 27寸(1299.00)、未上架样品(999.00)、机械键盘 Pro(599.00)**。
- 第三条：**4 个值**：`1`、`2`、`3`、`NULL`。`DISTINCT` 会把 NULL 也当成一个值保留。
- 第四条：**降噪耳机、C# 入门书、SQL 必知必会**（ProductId 4、5、6）。

两个额外提醒：

```sql
SELECT [CategoryId], [ProductName] FROM [dbo].[Product] ORDER BY [CategoryId];
```

在 SQL Server 里 **NULL 排在最前面**（升序时）。不想让 NULL 冒头，先 `WHERE [CategoryId] IS NOT NULL` 或者按别的列排。

`ORDER BY` 里可以用 `SELECT` 刚起的别名（`SELECT [Price] AS [价格] … ORDER BY [价格] DESC`），因为排序发生在挑列之后；`WHERE` 里不行，因为筛行发生在挑列之前。

## 1 分钟练习

查价格最低的 3 个商品名和价格：

```sql
SELECT TOP 3 [ProductName], [Price] FROM [dbo].[Product] ORDER BY [Price] ASC;
```

答案：**数据线(25.00)、编程笔记本(39.90)、绿茶(45.00)**。

## 下一课

`07-NULL与三值逻辑.md`
