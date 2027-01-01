# 01 · 数据库、表、行、列 —— 第一条 SQL

> 本课按 `00-课程标准与读法.md` 的 7 块写。前置：`00-课程标准与读法.md`、`附录-环境自检.md`。

## 1 是什么

| 术语 | 定义 |
|---|---|
| **SQL Server 实例** | 装在电脑上、真正干活的数据库服务进程 |
| **数据库（database）** | 实例里的一个逻辑容器，你用的是 `EFCoreDiagnostic` |
| **架构（schema）** | 数据库内的一层命名空间，`dbo` 是默认架构 |
| **表（table / 关系 relation）** | 行的集合；行无序、行不重复 |
| **行（row / tuple）** | 一条记录，对应现实中的一个对象（一张订单） |
| **列（column / attribute）** | 有名字、有**数据类型**，取值来自该类型的**域（domain）** |
| **SQL** | 结构化查询语言，**声明式**：描述「要什么」，不描述「怎么算」 |

**明确不是什么**：
- `USE` 不是「打开数据库文件」，只是切换当前会话的默认数据库，不搬数据。
- `SELECT` **不是**改数据，只读；`*` 不是「全部数据」，只是「全部列」。
- 表**不是** Excel 表：没有行号概念，没有天然顺序，没有合并单元格；每一格只能放一个值。

## 2 语法规范

```sql
USE [数据库名];
SELECT [ TOP n ] { * | 列 [ [AS] 别名 ] [, ...] }
FROM   [架构].[表名] [ [AS] 别名 ] ;
```

- **必选**：`SELECT` 列表 + `FROM`。**可选**：`USE`（会话已切到该库时）、`TOP`、`AS`、`别名`。
- `USE` 是**批处理级**语句，切换后对当前窗口后续语句生效。
- `[dbo].[Order]` 是「架构.表名」两段式；`dbo` 可省略写成 `[Order]`，但 `[Order]` 是 SQL 关键字，**方括号不能省**。
- 关键字大写；标识符带方括号；中文字符串 `N'...'`；语句以分号结尾。
- `AS [总行数]` 是**结果列别名**，只影响显示，不改数据，也不能用在 `WHERE` 里（第 04 课）。
- `COUNT(*)` 是聚合函数（第 10 课），这里先照用：返回行数。

## 3 为什么这样设计

**① 为什么是声明式**：你说 `SELECT ... FROM ... WHERE ...`，数据库自己决定读哪些页、用不用索引、怎么连接（第 19 课执行计划）。所以同一句 SQL 在不同数据量下走不同路径，但结果一样。代价是**你不能靠「书写顺序」推执行顺序** —— 逻辑处理顺序是 `FROM` → `WHERE` → `SELECT` → `ORDER BY`（第 04 课）。

**② 为什么要分层（实例 → 库 → 架构 → 表）**：命名空间避免重名，权限能按库/架构授予，备份与恢复也以库为单位。写全 `[dbo].[表名]` 能避免解析到别的架构。

**③ 为什么表无序**：关系模型里表是**集合**。所以「上次查出来第一行是它」不构成任何保证；想要顺序必须 `ORDER BY`（第 06 课）。

**④ 为什么中文要加 `N`**：`N'...'` 是 Unicode 字面量（`nvarchar`），不加 `N` 会按数据库的非 Unicode 代码页解释，中文可能变问号，还可能触发隐式转换影响索引。

**⑤ 为什么 `*` 学习可用、业务别用**：表加列后程序可能崩；JOIN 时同名列会歧义；还会传输用不上的数据。探查结构时用 `SELECT TOP 5 *`，写业务代码一律写明确列名。

## 4 怎么用

**探查一个陌生库的三步**（以后每遇到没见过的表都这么做，不猜列名）：

```sql
-- ① 有哪些表
SELECT [name] FROM sys.tables ORDER BY [name];
-- ② 某张表有哪些列、什么类型、能不能为空
SELECT [COLUMN_NAME], [DATA_TYPE], [IS_NULLABLE], [CHARACTER_MAXIMUM_LENGTH]
FROM INFORMATION_SCHEMA.COLUMNS
WHERE [TABLE_NAME] = N'Product'
ORDER BY [ORDINAL_POSITION];
-- ③ 看几行真实数据
SELECT TOP 5 * FROM [dbo].[Product];
```

**决策表**：

| 需求 | 写什么 |
|---|---|
| 切换当前库 | `USE [EFCoreDiagnostic];` |
| 看表长什么样 | `SELECT TOP 5 * FROM 表;` |
| 只看某几列 | `SELECT 列1, 列2 FROM 表;`（第 04 课） |
| 数一共几行 | `SELECT COUNT(*) FROM 表;`（第 10 课） |
| 要稳定顺序 | `ORDER BY`（第 06 课），不是「多查几次」 |

**固定步骤**：先 `USE` → 再确认表名和列名 → 最后写 `SELECT`。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];
SELECT TOP 5 * FROM [dbo].[Order];
SELECT COUNT(*) AS [总行数] FROM [dbo].[Order];
```

**先猜**：`[dbo].[Order]` 共几行？`TOP 5` 的第一行是哪张订单？

**对答案**：整表 **41 行**；前 5 行 OrderId 1~5：`SO-20260105-0001`、`SO-20261201-0001`、`SO-20261202-0002`、`SO-20261203-0003`、`SO-20261204-0004`。`COUNT(*)` 结果是 **41**。

`[Order]` 的列：`OrderId`（自增编号）、`OrderNo`（订单号）、`CustomerId`（客户编号）、`TotalAmount`（金额）、`Status`（状态码）、`IsDeleted`（是否删除）、`Remark`（备注，可为 NULL）、`CreatedAt`（下单时间，精确到毫秒）。`AS [总行数]` 只是给结果列起名字。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 忘写 `USE`，或写成别的库 | 报 **208**「对象名 'dbo.Order' 无效」，或查到另一个库同名表的数据 —— **查错库不报错，更危险** |
| `SELECT * FROM Order;`（`Order` 不加方括号） | 语法错误，`Order` 是关键字 |
| `SELECT TOP 5 * FROM [dbo].[Order]` 不写 `ORDER BY` | 能跑，但**这 5 行不保证是「最早 5 张订单」**，只是这次恰好这么返回 |
| 中文写成 `'张三'` 不带 `N` | 可能变乱码、可能隐式转换；统一写 `N'张三'` |
| `SELECT [总行数]` 想引用上一条的别名 | 报 **207**；别名只在**本条语句**的 `ORDER BY` 及之后可用 |
| `COUNT(*)` 对空表 | 返回 **0**，不是错误、也不是 NULL |
| `SELECT *` 用在业务代码 | 表结构变更、JOIN 歧义、多余传输；写明确列名 |

## 7 练习与对照

**①** 查 `Order` 表的前 3 行，只要 `OrderNo` 和 `TotalAmount` 两列，按 `OrderId` 从小到大排。

```sql
SELECT TOP 3 [OrderNo], [TotalAmount]
FROM [dbo].[Order]
ORDER BY [OrderId];
```

答案：`SO-20260105-0001` / 268.50，`SO-20261201-0001` / 268.50，`SO-20261202-0002` / 399.00。

**②** 不执行，说出下面两句各错在哪：

```sql
SELECT TOP 3 * FROM Order;
SELECT [OrderNo] FROM [dbo].[Order] ORDER BY [总行数];
```

答案：第一句 `Order` 关键字没加方括号；第二句 `[总行数]` 不是这张表的列（207）。

**③** 判断：想知道 `[Customer]` 表姓名列到底叫什么，该写哪条 SQL？答案：上面第 4 块第 ② 步的 `INFORMATION_SCHEMA.COLUMNS` 查询（把表名换成 `Customer`），或用 `SELECT TOP 5 * FROM [dbo].[Customer];` 看列头。

**卡住了回头看**：`附录-环境自检.md`（41 行基线）、`00-课程标准与读法.md`（书写规范）。

**下一课**：`02-建表与数据类型.md`
