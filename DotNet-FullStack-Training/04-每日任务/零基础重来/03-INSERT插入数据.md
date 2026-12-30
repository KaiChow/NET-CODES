# 03 · INSERT 插入数据

## 讲一点

`INSERT INTO 表 (列, 列, ...) VALUES (值, 值, ...)`：往表里加一行。

- 自增列（`ProductId`、`CategoryId`）**不要写进去**，数据库自己填。
- 多行可以写在一条 `VALUES` 里，用逗号隔开。
- 列的顺序要和值的顺序对上；没写到的列如果是 `NULL` 且允许为空，就是 `NULL`。

## 跑一条

```sql
USE [EFCoreDiagnostic];

INSERT INTO [dbo].[Category] ([CategoryName]) VALUES
(N'电子产品'), (N'图书'), (N'食品');

INSERT INTO [dbo].[Product]
    ([ProductName], [CategoryId], [Price], [Stock], [IsActive], [Remark], [CreatedAt])
VALUES
 (N'机械键盘',      1,  399.00,  20, 1, NULL,            '2026-01-05 09:00:00'),
 (N'无线鼠标',      1,  129.00,  50, 1, NULL,            '2026-01-06 10:30:00'),
 (N'显示器 27寸',   1, 1299.00,   8, 1, NULL,            '2026-01-07 14:20:00'),
 (N'降噪耳机',      1,  199.00,   0, 0, N'已停售待补货', '2026-01-08 16:45:00'),
 (N'C# 入门书',     2,   89.50,  30, 1, NULL,            '2026-01-09 11:00:00'),
 (N'SQL 必知必会',  2,   69.00,  12, 1, NULL,            '2026-01-10 09:15:00'),
 (N'算法导论',      2,  128.00,   3, 1, NULL,            '2026-01-11 13:30:00'),
 (N'坚果礼盒',      3,  168.00,  15, 1, NULL,            '2026-01-12 15:00:00'),
 (N'咖啡豆',        3,   98.00,  40, 1, NULL,            '2026-01-13 08:30:00'),
 (N'绿茶',          3,   45.00,   0, 0, NULL,            '2026-01-14 17:20:00'),
 (N'机械键盘 Pro',  1,  599.00,   0, 1, NULL,            '2026-01-15 10:00:00'),
 (N'编程笔记本',    2,   39.90, 100, 1, NULL,            '2026-01-16 09:45:00'),
 (N'数据线',       NULL,  25.00, 200, 1, NULL,            '2026-01-17 14:10:00'),
 (N'未上架样品',    1,  999.00,   1, 0, N'样品，待上架', '2026-01-18 11:11:11');
```

注意几条数据是故意设计的，后面每课都会用到：
`数据线` 的 `CategoryId` 是 `NULL`；`降噪耳机`、`绿茶`、`未上架样品` 的 `IsActive = 0`；`机械键盘 Pro` 库存为 0。

## 先猜

执行完，`Product` 表共几行？`Category` 表共几行？第一条商品拿到的 `ProductId` 是几？

## 对答案

`Product` **14 行**，`Category` **3 行**，第一条商品 `ProductId = 1`（因为 `IDENTITY(1,1)` 从 1 开始）。

```sql
SELECT COUNT(*) AS [商品数] FROM [dbo].[Product];
SELECT * FROM [dbo].[Category];
```

想拿到刚插入那一行的自增 ID，用 `SELECT SCOPE_IDENTITY()`。

## 1 分钟练习

在一个事务里插入一条分类 `N'办公用品'`，看 `SCOPE_IDENTITY()` 是几，然后回滚：

```sql
BEGIN TRAN;
INSERT INTO [dbo].[Category] ([CategoryName]) VALUES (N'办公用品');
SELECT SCOPE_IDENTITY() AS [新分类ID];
ROLLBACK;
```

答案：**4**（回滚后表里仍是 3 行，第 20 课讲事务）。注意自增种子不会因为回滚而倒退。

## 下一课

`04-SELECT与WHERE筛选.md`
