# 06 · JOIN：把编号换回姓名

## 这课只解决一个问题

`JOIN` 就是「拿这一行的编号，去另一张表查一次，把查到的内容拼到这一行上」。订单表只有 `CustomerId=1`，客户表才有姓名；`JOIN` 把两张表按编号对上，于是结果里既有订单金额，又有客户姓名。

写死的形状只有一句：`FROM 表A AS A INNER JOIN 表B AS B ON B.编号 = A.编号`。`ON` 就是「怎么对上」，`INNER` 表示两边都对得上才留下来。

## 先看真实列名（别猜）

```sql
USE [EFCoreDiagnostic];
SELECT TOP 5 * FROM [dbo].[Customer];
```

我们一直不知道 `[Customer]` 的姓名列叫什么。下面假设它叫 `[CustomerName]`；**如果刚才查出来是 `[Name]` 之类，把 SQL 里的名字替换掉再跑**。

## 一条能跑的 SQL

```sql
USE [EFCoreDiagnostic];
SELECT O.[OrderNo], O.[TotalAmount], C.[CustomerName]
FROM [dbo].[Order] AS O
INNER JOIN [dbo].[Customer] AS C ON C.[CustomerId] = O.[CustomerId]
WHERE O.[CreatedAt] >= '2026-01-01' AND O.[CreatedAt] < '2026-02-01';
```

读法：从订单表出发，按 `CustomerId` 去客户表补上姓名，只留 2026 年 1 月的行。

**执行前先猜**：返回几行？是哪个订单号、多少金额、什么姓名？

## 答案与为什么

**1 行**：`SO-20260105-0001`、268.50、姓名是客户表里 `CustomerId=1` 的那个人（核对脚本那道题里叫「张三」，以你库里的实际值为准）。

- `AS O` / `AS C` 是起短别名，纯粹为了少打字；`O.[OrderNo]` 表示「O 这张表的 OrderNo 列」。两张表都有同名列时，**必须带别名前缀**，否则数据库不知道你说的是哪个。
- `WHERE` 里的条件只作用在拼好之后的行上，和单表查询完全一样 —— 前 4 课的东西一个都没白学。
- 如果客户表里找不到 `CustomerId=1`（外键保证不会发生），这一行会被丢掉。想「订单一定保留、姓名没有就空着」，用 `LEFT JOIN`，这个以后再说。

## 1 分钟练习

把 `WHERE` 换成 `O.[CustomerId] = 1 AND O.[IsDeleted] = 0`，先猜几行再跑（答案 41 行，每行都带上同一个姓名）。**这一步就是「张三一月订单核对脚本」的前半段**：先按姓名定位客户，再筛月份。

## 卡住了查哪

- `00数据表设计基础讲解.md` → 02 通俗理解
- `专题-SQL数据库操作与关键字详解.md` → JOIN 对应节
