# C02：SQL Server 基础

## 核心目标

能独立读写常见业务 SQL，理解主外键、查询过滤、JOIN、聚合、事务和索引。

## 1. 基础查询

```sql
SELECT Id, Title, Status, CreatedAt
FROM dbo.WorkItem
WHERE Status = N'Open'
ORDER BY CreatedAt DESC;
```

## 2. JOIN

```sql
SELECT w.Id, w.Title, u.DisplayName AS AssigneeName
FROM dbo.WorkItem AS w
LEFT JOIN dbo.[User] AS u ON u.Id = w.AssigneeId;
```

`INNER JOIN` 只返回匹配行；`LEFT JOIN` 保留左表全部行。要能解释一对多 JOIN 为什么可能让结果行数增加。

## 3. 聚合

```sql
SELECT Status, COUNT(*) AS Total
FROM dbo.WorkItem
GROUP BY Status;
```

理解 `COUNT`、`SUM`、`AVG`、`MIN`、`MAX`、`HAVING`。

## 4. 事务

```sql
BEGIN TRANSACTION;

UPDATE dbo.Quote
SET Status = N'Confirmed'
WHERE Id = @QuoteId AND Status = N'Submitted';

-- 检查影响行数；不满足业务条件时应回滚
COMMIT TRANSACTION;
```

真实代码应使用参数化查询 / ORM 参数绑定，不能拼接用户输入形成 SQL。

## 5. 索引基础

索引帮助数据库更快定位数据，但会增加写入和维护成本。应基于真实查询条件、排序和执行计划设计，不能给每列都加索引。

## 练习

- 建立 Customer、WorkItem、Comment 三张表。
- 写分页查询、条件筛选、按状态分组统计。
- 写出查询“每个任务及评论数量”的 SQL。
- 使用事务完成一个主表和明细表的原子写入。
- 对比有无合适索引时的执行计划（数据量不足时只理解原理，不夸大性能结论）。

## 独立验收题

给定客户表、询价表和报价表，写出每个客户的询价数量、已确认报价数量和最近询价日期。解释 LEFT JOIN、聚合和 NULL 处理。
