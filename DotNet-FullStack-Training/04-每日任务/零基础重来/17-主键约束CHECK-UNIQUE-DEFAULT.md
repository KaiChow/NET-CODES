# 17 · 主键与约束：数据库替你挡脏数据

## 讲一点

约束 = 给列定的规矩，**INSERT / UPDATE 时由数据库强制检查**，应用代码漏了也挡得住。

| 约束 | 作用 | 违反时报什么 |
|---|---|---|
| `PRIMARY KEY` | 唯一标识一行：不重复、不能 NULL | 2627 / 515 |
| `NOT NULL` | 这一列必须有值 | 515 |
| `UNIQUE` | 这一列不能有重复值 | 2627 |
| `CHECK` | 必须满足某个条件（如价格 > 0） | 547 |
| `DEFAULT` | 不填时给的默认值 | — |
| `FOREIGN KEY` | 外键，第 18 课讲 | 547 |

**主键**：一张表只能有一个主键，可以由多列组成（复合主键）。`IDENTITY(1,1)` 让数据库自动发号。

## 跑一条

先看表里现有的主键，再添加两个约束：

```sql
USE [EFCoreDiagnostic];

EXEC sp_helpindex N'dbo.Product';

ALTER TABLE [dbo].[Product] ADD CONSTRAINT [CK_Product_Price] CHECK ([Price] > 0);
ALTER TABLE [dbo].[Product] ADD CONSTRAINT [UQ_Product_Name] UNIQUE ([ProductName]);
```

再试一下违规（**预期报错，不会改到数据**）：

```sql
UPDATE [dbo].[Product] SET [Price] = -1 WHERE [ProductId] = 1;
INSERT INTO [dbo].[Product] ([ProductName], [CategoryId], [Price], [Stock], [IsActive], [CreatedAt])
VALUES (N'机械键盘', 1, 9.90, 1, 1, SYSDATETIME());
```

## 先猜

- 第一句 `sp_helpindex` 会显示什么？
- `UPDATE` 那句会成功吗？会报什么错？
- `INSERT` 那句呢？

## 对答案

- 第一句显示主键的索引（`PK_Product`，clustered，列 `ProductId`）—— 主键在物理上就是一个索引。
- `UPDATE` 报 **547**：与 `CK_Product_Price` 冲突，价格不能是负数，**数据没变**。
- `INSERT` 报 **2627**：与 `UQ_Product_Name` 唯一约束冲突，商品名不能重复，**没插进去**。

再看一个 `NOT NULL` 的报错（预期 515）：

```sql
INSERT INTO [dbo].[Product] ([ProductName], [CategoryId], [Price], [Stock], [IsActive], [CreatedAt])
VALUES (NULL, 1, 9.90, 1, 1, SYSDATETIME());
```

`ProductName` 不能是 NULL，直接拒绝。

`DEFAULT` 约束（了解）：

```sql
ALTER TABLE [dbo].[Product] ADD CONSTRAINT [DF_Product_CreatedAt] DEFAULT (SYSDATETIME()) FOR [CreatedAt];
```

加上后，以后 INSERT 不写 `CreatedAt` 就会自动填当前时间（已存在的行不会变）。

## 1 分钟练习

给 `Stock` 加一个 `CHECK ([Stock] >= 0)` 约束，然后试着把某个商品库存改成 -5，看报错；再删掉这个约束：

```sql
ALTER TABLE [dbo].[Product] ADD CONSTRAINT [CK_Product_Stock] CHECK ([Stock] >= 0);
UPDATE [dbo].[Product] SET [Stock] = -5 WHERE [ProductId] = 1;   -- 预期 547
ALTER TABLE [dbo].[Product] DROP CONSTRAINT [CK_Product_Stock];
```

答案：UPDATE 被拒（547）；最后一句删掉约束后，表结构恢复原样。

## 下一课

`18-外键与表关系设计.md`
