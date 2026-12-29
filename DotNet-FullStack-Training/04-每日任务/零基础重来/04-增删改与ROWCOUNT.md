# 04 · 增删改与「到底改了几行」

## 这课只解决一个问题

查询之外只有三种动作：`INSERT` 加一行、`UPDATE` 改已有的行、`DELETE` 删行。`@@ROWCOUNT` 告诉你上一条语句影响了几行，是写完操作后必须看的第一眼。

三条保命规则：

1. `OrderId` 是 `IDENTITY` 自增，**INSERT 时不要写这一列**，数据库自己填。
2. **UPDATE / DELETE 一定带 WHERE**，否则整张表遭殃。
3. `@@ROWCOUNT` 要**紧接着上一条语句读**，中间插任何语句都会把它冲掉。

## 一条能跑的 SQL（试完不留痕）

```sql
USE [EFCoreDiagnostic];
BEGIN TRAN;
INSERT INTO [dbo].[Order]
    ([OrderNo], [CustomerId], [TotalAmount], [Status], [IsDeleted], [Remark], [CreatedAt])
OUTPUT inserted.[OrderId], inserted.[OrderNo]
VALUES (N'SO-20261221-9999', 1, 1.00, 1, 0, N'第4课试手', '2026-12-21 10:00:00.000');
SELECT @@ROWCOUNT AS [刚插入几行];
ROLLBACK;
SELECT COUNT(*) AS [回滚后总行数] FROM [dbo].[Order];
```

**执行前先猜**：`刚插入几行` 是几？`回滚后总行数` 是几？

## 答案与为什么

- `刚插入几行` = **1**；`OUTPUT` 会回显新生成的 OrderId（42）和订单号，方便核对，但不改变 `@@ROWCOUNT`。
- `回滚后总行数` = **41**。因为整段包在 `BEGIN TRAN ... ROLLBACK` 里，试手那行被撤销了 —— 课程后面所有答案都基于 41 行基线，所以这一课故意「试完不留痕」。
- 把 `ROLLBACK` 换成 `COMMIT` 就是真插入。第 9 课会正式讲事务怎么保证「只改预期的行」。

## 1 分钟练习

在同一段事务里，把试手那行的金额改成 999.00，用 `@@ROWCOUNT` 确认改了 1 行，再 `ROLLBACK`。

```sql
BEGIN TRAN;
UPDATE [dbo].[Order] SET [TotalAmount] = 999.00 WHERE [OrderNo] = N'SO-20261221-9999';
SELECT @@ROWCOUNT AS [改了几行];
ROLLBACK;
```

因为试手行已经回滚不存在了，答案是 **0 行** —— 这正好说明：UPDATE 没报错 ≠ 改到了东西，必须看 `@@ROWCOUNT`。想看到 1，就把上面那段 INSERT 和这段 UPDATE 放进同一个事务里再跑。

## 卡住了查哪

- `00SQL数据库操作基础讲解.md` → 6.5 顺带闭合「增删改」最小形状、9.2 基础写法 vs 生产写法
- `专题-SQL数据库操作与关键字详解.md` → INSERT / UPDATE / DELETE 对应节
