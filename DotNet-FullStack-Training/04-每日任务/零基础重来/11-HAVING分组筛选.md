# 11 · HAVING：筛选「组」

## 讲一点

- `WHERE` 在分组**之前**筛**行**；
- `HAVING` 在分组**之后**筛**组**，所以它可以使用 `COUNT(*)`、`SUM(…)` 这些聚合结果。

顺序：`FROM → WHERE → GROUP BY → HAVING → SELECT → ORDER BY`（第 04 课时说 `SELECT` 前面其实是最后算的，这里能看到为什么 `WHERE` 不能用 `COUNT(*)`）。

**能放进 `WHERE` 的条件就先放 `WHERE`**，HAVING 只用来做「按组统计后再筛」。

## 跑一条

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

## 先猜

- 第一条返回哪些分类？第二条呢？
- 如果把 `HAVING COUNT(*) >= 4` 挪到 `WHERE` 里写会怎样？

## 对答案

- 第一条：**分类 1（6 个）、分类 2（4 个）**。分类 3 只有 3 个、NULL 组只有 1 个，都被筛掉。
- 第二条：先只看上架的（IsActive=1），再数：分类 1 有 4 个上架（机械键盘、无线鼠标、显示器 27寸、机械键盘 Pro）、分类 2 有 4 个、分类 3 只有 2 个 → 返回 **分类 1 和分类 2** 两行。
- `WHERE COUNT(*) >= 4` 会直接报错：分组还没发生，行级筛选里不能用聚合函数。

## 1 分钟练习

找出「在售商品(the IsActive=1) 的平均价格大于 200」的分类：

```sql
SELECT [CategoryId], AVG([Price]) AS [均价], COUNT(*) AS [商品数]
FROM [dbo].[Product]
WHERE [IsActive] = 1
GROUP BY [CategoryId]
HAVING AVG([Price]) > 200;
```

答案：只有**分类 1**（均价 (399+129+1299+599)/4 = 606.50）。分类 2 上架商品均价 81.60，分类 3 是 133.00，都不够。

## 下一课

`12-子查询与EXISTS.md`
