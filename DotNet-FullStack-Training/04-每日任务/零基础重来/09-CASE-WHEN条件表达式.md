# 09 · CASE WHEN：给每行贴一个标签

## 讲一点

`CASE WHEN` 就是 SQL 里的「逐行 if」：它对每一行从上往下判断，**第一个成立的条件**返回对应值，后面不再看；都不成立就走 `ELSE`（不写 `ELSE` 则返回 `NULL`）。

```sql
CASE WHEN 条件1 THEN 值1
     WHEN 条件2 THEN 值2
     ELSE 值3
END
```

它**只影响查询结果，不改表里的数据**。

## 跑一条

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName], [Price],
       CASE WHEN [Price] >= 1000 THEN N'高价'
            WHEN [Price] >= 100  THEN N'中价'
            ELSE N'低价' END AS [价位]
FROM [dbo].[Product]
ORDER BY [Price] DESC;
```

## 先猜

- 三个价位各有几个商品？
- `未上架样品`（999.00）会被贴成什么？`坚果礼盒`（168.00）呢？

## 对答案

- 高价（`>= 1000`）**1** 个：显示器 27寸 1299。注意 `未上架样品` 是 999，差 1 块，落到中价。
- 中价（`>= 100` 且 `< 1000`）**7** 个：机械键盘 399、无线鼠标 129、降噪耳机 199、算法导论 128、坚果礼盒 168、机械键盘 Pro 599、未上架样品 999。
- 低价（`< 100`）**6** 个：C# 入门书 89.5、SQL 必知必会 69、咖啡豆 98、绿茶 45、编程笔记本 39.9、数据线 25。
- 1 + 7 + 6 = 14 ✓

再试一个多列条件：

```sql
SELECT [ProductName], [Stock], [IsActive],
       CASE WHEN [IsActive] = 0          THEN N'已下架'
            WHEN [Stock] = 0             THEN N'在售缺货'
            ELSE N'正常' END AS [状态]
FROM [dbo].[Product]
ORDER BY [ProductId];
```

- 已下架：3 个（降噪耳机、绿茶、未上架样品）
- 在售缺货：1 个（机械键盘 Pro）
- 正常：10 个

## 两个提醒

- `CASE` 的别名（如 `[价位]`）不能写进同一层 `WHERE`，但可以写进 `ORDER BY`。
- 条件从上往下判，**范围大的放前面会盖住后面的**。比如把 `>= 100` 放最前面，`>= 1000` 就永远轮不到。

## 1 分钟练习

写一个查询，用 `CASE` 把 `CategoryId` 翻译成分类名（1 电子产品、2 图书、3 食品，其余 `N'未分类'`），并数一数各是几个：

```sql
SELECT CASE WHEN [CategoryId] = 1 THEN N'电子产品'
            WHEN [CategoryId] = 2 THEN N'图书'
            WHEN [CategoryId] = 3 THEN N'食品'
            ELSE N'未分类' END AS [分类],
       COUNT(*) AS [个数]
FROM [dbo].[Product]
GROUP BY CASE WHEN [CategoryId] = 1 THEN N'电子产品'
              WHEN [CategoryId] = 2 THEN N'图书'
              WHEN [CategoryId] = 3 THEN N'食品'
              ELSE N'未分类' END;
```

答案：电子产品 6、图书 4、食品 3、未分类 1。

## 下一课

`10-聚合函数与GROUP-BY.md`
