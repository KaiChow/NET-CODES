# 07 · NULL 与三值逻辑

## 讲一点

`NULL` 不是 0、不是空字符串、也不是「空」——**它是「没有值 / 不知道」**。

所以：

| 你想问 | 错误写法 | 正确写法 |
|---|---|---|
| 是不是空 | `WHERE Remark = NULL` | `WHERE Remark IS NULL` |
| 是不是非空 | `WHERE Remark <> NULL` | `WHERE Remark IS NOT NULL` |

因为 `NULL = NULL` 的结果不是 TRUE，而是 **UNKNOWN（不知道）**。SQL 的条件只有三种结果：**TRUE / FALSE / UNKNOWN**，只有 TRUE 的行会被 `WHERE` 留下。

其他规则：

- 任何值和 `NULL` 做算术（`+ - * /`）结果还是 `NULL`
- `COUNT(*)` 数所有行；`COUNT(列)` **只数该列非 NULL 的行**
- `SUM` / `AVG` / `MIN` / `MAX` 自动忽略 NULL，`AVG` 的分母不含 NULL 行
- 排序时 SQL Server 把 NULL 排在最前（升序）
- 想给 NULL 一个默认显示值：`ISNULL(列, 替代值)` 或 `COALESCE(列, 替代值)`

## 跑一条

```sql
USE [EFCoreDiagnostic];

SELECT COUNT(*) AS [行数], COUNT([CategoryId]) AS [有分类], COUNT([Remark]) AS [有备注]
FROM [dbo].[Product];

SELECT [ProductName] FROM [dbo].[Product] WHERE [Remark] <> N'样品，待上架';
SELECT [ProductName] FROM [dbo].[Product] WHERE [Remark] IS NULL;
SELECT [ProductName], ISNULL([Remark], N'无备注') AS [备注] FROM [dbo].[Product];
```

## 先猜

- 第一句三个数字分别是几？
- 第二句返回几行？是 13 行吗？
- 第三句几行？

## 对答案

- `行数` **14**、`有分类` **13**（数据线的 CategoryId 是 NULL）、`有备注` **2**（降噪耳机、未上架样品）。
- 第二句只有 **1 行**：降噪耳机。其余 12 行 `Remark` 是 NULL，`NULL <> '…'` 的结果是 UNKNOWN，被过滤掉了。想让 NULL 也回来，要写 `WHERE [Remark] <> N'样品，待上架' OR [Remark] IS NULL`（13 行）。
- 第三句 **12 行**（除了有备注的那 2 行）。

试一下算术：

```sql
SELECT [ProductName], [Price] + NULL AS [加NULL] FROM [dbo].[Product] WHERE [ProductId] = 1;
```

结果是 NULL（不是 0）。

## 1 分钟练习

查「分类不是 1」的商品有几个？先自己写，再看答案。

```sql
SELECT COUNT(*) FROM [dbo].[Product] WHERE [CategoryId] <> 1;
```

答案：**7**（分类 2 的 4 个 + 分类 3 的 3 个）。数据线（CategoryId 为 NULL）不会算进去 —— 因为 `NULL <> 1` 是 UNKNOWN。

## 下一课

`08-内置函数.md`
