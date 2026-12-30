# 19 · ALTER、索引与执行计划

## 讲一点

**ALTER TABLE** 用来改表结构：加列、删列、改类型、加约束（前两课加 CHECK/UNIQUE/FK 用的就是它）。

**索引**：给某一列建一本「目录」，查的时候不用翻整张表。

- **聚集索引**（clustered）：决定数据在磁盘上的物理顺序。主键默认就是聚集索引，**一张表只能有一个**。
- **非聚集索引**（nonclustered）：另起的目录，可以有很多个。适合放在经常出现在 `WHERE`、`JOIN`、`ORDER BY` 里的列上。
- 索引不是越多越好：**每个索引都会让 INSERT / UPDATE / DELETE 变慢**（要维护目录），也占空间。

**执行计划**：数据库「打算怎么查」。SSMS 里按 `Ctrl+M` 打开「包含实际执行计划」再执行查询，结果旁边会多一个标签页，告诉你走了索引查找（Seek）还是全表扫描（Scan）。

## 跑一条

```sql
USE [EFCoreDiagnostic];

ALTER TABLE [dbo].[Product] ADD [Supplier] nvarchar(50) NULL;
SELECT [COLUMN_NAME] FROM INFORMATION_SCHEMA.COLUMNS
WHERE [TABLE_NAME] = N'Product' AND [COLUMN_NAME] = N'Supplier';
ALTER TABLE [dbo].[Product] DROP COLUMN [Supplier];

CREATE INDEX [IX_Product_CategoryId] ON [dbo].[Product] ([CategoryId]);
SELECT [name], [type_desc] FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'dbo.Product');
```

## 先猜

- 加列之后 `SELECT` 里能查到 `Supplier` 吗？
- `sys.indexes` 里一共有几个索引？分别叫什么？

## 对答案

- 能，但 14 行的 `Supplier` 都是 NULL（新加的列，旧行拿不到值）。
- 至少 2 个：主键的 `PK_Product`（`CLUSTERED`）+ 新建的 `IX_Product_CategoryId`（`NONCLUSTERED`）。如果第 17 课加过 `UNIQUE` 约束，还会多一个 `UQ_Product_Name` 的非聚集索引。同名索引已存在时再 `CREATE INDEX` 会报错，重复跑前先 `DROP INDEX IX_Product_CategoryId ON Product;`。

## 试着看执行计划

```sql
SET STATISTICS IO ON;
SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] = 2;
SET STATISTICS IO OFF;
```

消息里会打印「表 'Product'。扫描计数 1，逻辑读取 xx 页」。表只有 14 行，差别看不出来；数据到几十万行时，走索引的查询读的页数会少得多。

## 1 分钟练习

给 `Price` 建一个非聚集索引，确认它出现在 `sys.indexes` 里：

```sql
CREATE INDEX [IX_Product_Price] ON [dbo].[Product] ([Price]);
SELECT [name], [type_desc] FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'dbo.Product');
```

答案：多出一个 `IX_Product_Price`（NONCLUSTERED）。

## 下一课

`20-事务与ACID.md`
