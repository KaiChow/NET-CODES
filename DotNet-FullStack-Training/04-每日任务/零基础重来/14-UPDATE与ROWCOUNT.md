# 14 · UPDATE 与 @@ROWCOUNT：改了要能说清改了几行

## 讲一点

`UPDATE 表 SET 列 = 新值 WHERE 条件`：把满足条件的行改成新值。

- **不写 `WHERE` 就是改全表**，这是新手最常见的生产事故。
- `SET` 里可以用原值算新值：`SET [Price] = [Price] * 1.10`。
- 改完立刻读 `@@ROWCOUNT`：它存着上一条语句影响的行数。**中间不要插别的语句**，会被冲掉。
- 改完想反悔，靠事务 `BEGIN TRAN … ROLLBACK`（第 20 课细讲）。下面演示都包了事务。

## 跑一条

```sql
USE [EFCoreDiagnostic];

BEGIN TRAN;
UPDATE [dbo].[Product] SET [Price] = [Price] * 1.10 WHERE [CategoryId] = 1;
SELECT @@ROWCOUNT AS [改了几行];
SELECT [ProductName], [Price] FROM [dbo].[Product] WHERE [ProductId] = 1;
ROLLBACK;
```

## 先猜

- `改了几行` 是几？（分类 1 有几个商品？）
- 机械键盘的 399.00 变成多少？
- `ROLLBACK` 之后它又变回多少？

## 对答案

- `改了几行` = **6**（分类 1 的 6 个商品：机械键盘、无线鼠标、显示器 27寸、降噪耳机、机械键盘 Pro、未上架样品）
- 399.00 × 1.10 = **438.90**
- `ROLLBACK` 后回到 **399.00**，因为整段在一个事务里被撤销了。

再试一个「改不到」的情况：

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Stock] = 999 WHERE [ProductId] = 999;
SELECT @@ROWCOUNT AS [改了几行];
ROLLBACK;
```

结果是 **0**：不报错不代表改到了，**永远看 `@@ROWCOUNT`**。

## 1 分钟练习

把「算法导论」（ProductId = 7）的库存加 10，确认只改了 1 行，然后回滚：

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Stock] = [Stock] + 10 WHERE [ProductId] = 7;
SELECT @@ROWCOUNT AS [改了几行];
SELECT [Stock] FROM [dbo].[Product] WHERE [ProductId] = 7;
ROLLBACK;
```

答案：`改了几行` = 1，库存从 3 变成 13，回滚后回到 3。

## 下一课

`15-DELETE与软删除.md`
