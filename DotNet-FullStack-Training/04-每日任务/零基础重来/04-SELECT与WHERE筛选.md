# 04 · SELECT 与 WHERE：挑列、筛行

## 讲一点

- `SELECT` 决定**看哪些列**（结果长什么样）
- `WHERE` 决定**留哪些行**（逐行判断，条件为真才留下）

两件事互不影响：列挑得再少，行不会变少；行筛得再狠，列还是那些列。

## 跑一条

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName], [Price] FROM [dbo].[Product];
SELECT [ProductName], [Price] FROM [dbo].[Product] WHERE [Price] >= 100;
SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] = 2;
SELECT [ProductName], [IsActive] FROM [dbo].[Product] WHERE [IsActive] = 0;
```

## 先猜

四条分别返回几行？第一条和第二条行数一样吗？第三条是哪几个商品？

## 对答案

- 第一条 **14 行**（整张表，只显示两列）
- 第二条 **8 行**：机械键盘、无线鼠标、显示器 27寸、降噪耳机、算法导论、坚果礼盒、机械键盘 Pro、未上架样品（`>= 100` 含 100）
- 第三条 **4 行**：C# 入门书、SQL 必知必会、算法导论、编程笔记本
- 第四条 **3 行**：降噪耳机、绿茶、未上架样品

几个容易忘的点：

- 文字要加引号：`N'机械键盘'`；数字不加：`Price >= 100`
- 相等是 `=` 不是 `==`
- 不等是 `<>`（也可以写 `!=`，但 `<>` 更通用）
- `bit` 列可以直接写 `WHERE [IsActive] = 0`，也可以 `WHERE [IsActive] = 'false'`，推荐前者

## 1 分钟练习

查库存小于 10 的商品名和库存，先猜几行：

```sql
SELECT [ProductName], [Stock] FROM [dbo].[Product] WHERE [Stock] < 10;
```

答案：**6 行** —— 显示器 27寸(8)、降噪耳机(0)、算法导论(3)、绿茶(0)、机械键盘 Pro(0)、未上架样品(1)。注意库存为 0 的也算「小于 10」。

## 下一课

`05-运算符IN-BETWEEN-LIKE-NULL.md`
