# 07 · GROUP BY：从「每行」到「一共」

## 这课只解决一个问题

前面所有查询都是「一行进、一行出」。`GROUP BY` 是第一次把**一堆行压成一行**：按某个值分组，每组算一个总数。

配合的函数就五个：`COUNT(*)` 几行、`SUM(列)` 合计、`AVG` 平均、`MIN` / `MAX` 最小最大。

一句口诀：**`WHERE` 管「留哪些行」，`GROUP BY` 管「怎么分组」，`HAVING` 管「留哪些组」**。入门阶段只用前两个就够。

## 一条能跑的 SQL

```sql
USE [EFCoreDiagnostic];
SELECT [Status], COUNT(*) AS [单数], SUM([TotalAmount]) AS [金额合计]
FROM [dbo].[Order]
WHERE [IsDeleted] = 0
GROUP BY [Status]
ORDER BY [Status];
```

读法：先把没删除的行留下来，按状态分成几堆，每堆数一数有几单、金额加起来多少。

**执行前先猜**：返回几行？`Status=1` 那行的单数是多少？所有单数加起来是多少？

## 答案与为什么

**5 行**（状态 1~5）：`Status=1` 有 **25 单**，2~5 各 **4 单**，加起来 **41**，正好等于整表行数。

为什么 1 这么多：第一批 20 行状态全是 1，第二批 20 行里 1~5 循环所以状态 1 有 4 单，再加上原有 1 月那单也是 1 —— 20+4+1=25。

- `SELECT` 里除了 `Status`，只能写聚合函数；写 `[OrderNo]` 会报错，因为一组有 25 行，数据库不知道该给哪个订单号。
- `ORDER BY` 在这里排的是「组」的顺序，不是行的顺序。
- `COUNT(*)` 数的是行数，`SUM` 加的是金额，两者可以同时出现在一条语句里 —— 核对脚本里「共几单、合计金额」就是这么来的。

## 1 分钟练习

按月份统计单数，先猜再跑：

```sql
SELECT YEAR([CreatedAt]) AS [年], MONTH([CreatedAt]) AS [月], COUNT(*) AS [单数]
FROM [dbo].[Order] GROUP BY YEAR([CreatedAt]), MONTH([CreatedAt]) ORDER BY [年], [月];
```

答案：2026 年 1 月 **1 单**，12 月 **40 单**。这就直观印证了整门课的数据基线。

## 卡住了查哪

- `专题-SQL数据库操作与关键字详解.md` → GROUP BY / HAVING / 聚合函数对应节
- 报错「列 'xxx' 在选择列表中无效」：说明 `SELECT` 里放了没分组也没聚合的列
