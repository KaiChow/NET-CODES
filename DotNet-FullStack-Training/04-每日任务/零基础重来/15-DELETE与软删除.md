# 15 · DELETE 与软删除

## 讲一点

`DELETE FROM 表 WHERE 条件`：删掉满足条件的行。

- **同样：不写 WHERE 就是清空整张表。**
- 删完看 `@@ROWCOUNT`，确认删了几行。
- `TRUNCATE TABLE 表`：一次清空整张表，不能带 `WHERE`，还会把自增 ID 重置回 1。**练习、生产都别随手敲。**
- **软删除**：不真的 `DELETE`，而是把某一列标成「已删除」（`IsDeleted = 1` 或 `IsActive = 0`）。查的时候永远加 `WHERE IsDeleted = 0`。好处是能恢复、能留痕。

你的 `Order` 表就是软删除设计：`[IsDeleted] bit`。删订单不是删行，而是改标记。

## 跑一条

```sql
USE [EFCoreDiagnostic];

BEGIN TRAN;
DELETE FROM [dbo].[Product] WHERE [ProductId] = 14;
SELECT @@ROWCOUNT AS [删了几行];
SELECT COUNT(*) AS [剩余行数] FROM [dbo].[Product];
ROLLBACK;

SELECT COUNT(*) AS [回滚后的行数] FROM [dbo].[Product];
```

## 先猜

- 删了几行？删完表里剩几行？回滚后又剩几行？

## 对答案

- `删了几行` = **1**
- 删完剩 **13**
- 回滚后回到 **14**

再体会一下「删不到」：

```sql
BEGIN TRAN;
DELETE FROM [dbo].[Product] WHERE [Price] < 0;
SELECT @@ROWCOUNT AS [删了几行];
ROLLBACK;
```

结果是 **0**。

## 软删除怎么写

拿 `Order` 表举例：

```sql
-- 物理删除（不建议）
DELETE FROM [dbo].[Order] WHERE [OrderNo] = N'SO-20261220-0040';

-- 软删除（推荐）
UPDATE [dbo].[Order] SET [IsDeleted] = 1 WHERE [OrderNo] = N'SO-20261220-0040';

-- 查询时永远带上
SELECT * FROM [dbo].[Order] WHERE [IsDeleted] = 0;
```

## 1 分钟练习

在一个事务里删除所有 `IsActive = 0` 的商品，看删了几行，再回滚：

```sql
BEGIN TRAN;
DELETE FROM [dbo].[Product] WHERE [IsActive] = 0;
SELECT @@ROWCOUNT AS [删了几行];
ROLLBACK;
```

答案：**3 行**（降噪耳机、绿茶、未上架样品）。

## 下一课

`16-UNION-INTERSECT-EXCEPT与CTE.md`
