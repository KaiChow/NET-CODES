# 20 · 事务与 ACID：要么全成，要么全不成

## 讲一点

**事务**把几条语句绑成一个整体：中间任何一条失败，前面的也能全部撤销。

```sql
BEGIN TRAN;       -- 开始
  ... 几条语句 ...
COMMIT;           -- 提交：永久生效
-- 或
ROLLBACK;         -- 回滚：全部撤销
```

**ACID** 四个字母：

- **A 原子性**：要么全做，要么全不做（回滚靠它）
- **C 一致性**：事务前后数据都满足约束（约束是数据库检查的）
- **I 隔离性**：并发事务之间互不干扰（第 21 课）
- **D 持久性**：提交了就不会因为断电丢掉

实用写法：`SET XACT_ABORT ON` 会让语句出错时自动回滚整个事务，再配合 `TRY/CATCH` 更稳（第 23 课实战会用到）。

## 跑一条

```sql
USE [EFCoreDiagnostic];

BEGIN TRAN;
UPDATE [dbo].[Product] SET [Stock] = [Stock] - 5 WHERE [ProductId] = 1;
UPDATE [dbo].[Product] SET [Stock] = [Stock] + 5 WHERE [ProductId] = 2;
SELECT [ProductId], [Stock] FROM [dbo].[Product] WHERE [ProductId] IN (1, 2) ORDER BY [ProductId];
ROLLBACK;

SELECT [ProductId], [Stock] FROM [dbo].[Product] WHERE [ProductId] IN (1, 2) ORDER BY [ProductId];
```

## 先猜

- 事务里第一次查：商品 1、2 的库存各是多少？
- 回滚之后呢？
- 如果只执行 `BEGIN TRAN` 不写 COMMIT 也不写 ROLLBACK，会怎样？

## 对答案

- 第一次查：**1 号 15，2 号 55**（20−5、50+5）。
- 回滚后：**1 号 20，2 号 50**，跟没动过一样。
- 只开的连接在，事务一直挂着，会锁住相关的行，别人改不了。窗口关掉/连接断开时通常会回滚。

再看一句判死刑的：**`ROLLBACK` 之后，之前所有未提交的改动都没了**。所以事务里写完要先核对再 `COMMIT`。

## 1 分钟练习

下面的语句执行完后，商品 1 的库存是多少？

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Stock] = [Stock] - 5 WHERE [ProductId] = 1;
ROLLBACK;
UPDATE [dbo].[Product] SET [Stock] = [Stock] + 5 WHERE [ProductId] = 1;
```

答案：**25**。第一条减法在事务里被回滚了（回到 20），第二条的 +5 **不在事务里**，直接生效 → 20+5=25。

## 下一课

`21-隔离级别与并发.md`
