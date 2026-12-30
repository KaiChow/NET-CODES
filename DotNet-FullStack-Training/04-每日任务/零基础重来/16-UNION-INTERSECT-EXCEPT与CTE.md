# 16 · UNION / INTERSECT / EXCEPT 与 CTE

## 讲一点

两条 `SELECT` 的结果可以上下拼起来：

| 关键字 | 含义 |
|---|---|
| `UNION` | 合并两个结果，**去掉重复行** |
| `UNION ALL` | 合并，**不去重**（更快，通常用这个） |
| `INTERSECT` | 两个结果都有的行（交集） |
| `EXCEPT` | 在第一个结果里、不在第二个结果里（差集） |

参与合并的两条 `SELECT` 列数要一样、类型要兼容。

**CTE**（`WITH`）是给子查询起个名字，写在最前面，后面可以当表用：

```sql
WITH T AS (SELECT …)
SELECT … FROM T WHERE …;
```

## 跑一条

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] = 3
UNION
SELECT [ProductName] FROM [dbo].[Product] WHERE [Price] < 100;

SELECT [ProductName] FROM [dbo].[Product] WHERE [Price] >= 500
INTERSECT
SELECT [ProductName] FROM [dbo].[Product] WHERE [Stock] < 5;

SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] = 2
EXCEPT
SELECT [ProductName] FROM [dbo].[Product] WHERE [Price] < 100;

WITH T AS (
    SELECT [CategoryId], COUNT(*) AS [商品数], SUM([Price]) AS [合计]
    FROM [dbo].[Product]
    GROUP BY [CategoryId]
)
SELECT * FROM T WHERE [商品数] >= 4;
```

## 先猜

- 第一条：分类 3 有 3 个，价格 < 100 有 6 个，UNION 之后是 9 个还是 7 个？
- 第二条：交集里有几个？
- 第三条：图书分类里，价格不小于 100 的是哪些？
- 第四条：CTE 最后返回几行？

## 对答案

- 第一条：**7 行**（分类 3：坚果礼盒、咖啡豆、绿茶；价格<100：C# 入门书、SQL 必知必会、咖啡豆、绿茶、编程笔记本、数据线；咖啡豆、绿茶重复，去重后 7 个；写成 `UNION ALL` 就是 9 行）。
- 第二条：**2 行** —— 机械键盘 Pro、未上架样品（既 ≥500 又库存 <5）。
- 第三条：**1 行** —— 算法导论（图书里唯一 ≥100 的）。
- 第四条：**2 行** —— 分类 1（6, 3624.00）和分类 2（4, 326.40）。

## 1 分钟练习

把第一条的 `UNION` 改成 `UNION ALL`，数数几行；再思考 `UNION` 为什么少 2 行。

答案：**9 行**；UNION 把重复的「咖啡豆」「绿茶」各留了一份。

## 下一课

`17-主键约束CHECK-UNIQUE-DEFAULT.md`
