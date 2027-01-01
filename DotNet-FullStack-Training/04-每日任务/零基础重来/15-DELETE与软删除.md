# 15 · DELETE 与软删除：删行的两种办法

> 7 块结构见 `00-课程标准与读法.md`。前置：`14`、`17`、`18`、`20`。

## 1 是什么

| 概念 | 定义 |
|---|---|
| **`DELETE`** | DML，删掉满足 `WHERE` 的**行**，逐行记日志、可回滚、会触发 DELETE 触发器 |
| **`TRUNCATE TABLE`** | 清空整张表：释放数据页、最小日志、**不能带 `WHERE`**、把 `IDENTITY` 重置回种子 |
| **软删除（逻辑删除）** | 不删行，用一列（如 `[IsDeleted] bit` / `[IsActive] bit`）标记为失效；查询时一律加 `WHERE [IsDeleted] = 0` |

你的 `Order` 表就是软删除设计：删订单不是 `DELETE`，而是 `UPDATE [IsDeleted] = 1`。

**明确不是什么**：
- `TRUNCATE` **不是**「快一点的 `DELETE`」：语义、日志、触发器、自增种子、外键限制都不同。
- 软删除**不是**删行：行还在表里，只是被标记；忘了在查询里过滤就会读到「已删除」数据。
- `DELETE` **不重置**自增 ID；`TRUNCATE` 会。

## 2 语法规范

```sql
DELETE FROM [架构].[表名] [ WHERE 谓词 ] [ OUTPUT deleted.列 [, ...] ] ;
TRUNCATE TABLE [架构].[表名];
-- 软删除
UPDATE [dbo].[Order] SET [IsDeleted] = 1 WHERE [OrderNo] = N'...';
SELECT * FROM [dbo].[Order] WHERE [IsDeleted] = 0;
```

- `DELETE` 的 `WHERE` **语法上可选**，省略即清空全表 —— 与 `UPDATE` 同样的风险。
- `TRUNCATE TABLE` 后面**不能**跟 `WHERE`；表被外键引用时不能直接 `TRUNCATE`（报 **4712**）。
- 删完立刻读 `@@ROWCOUNT`（第 14 课）。
- `OUTPUT deleted.*` 可以拿回被删的行做备份/审计。
- 软删除列的约定要统一：要么 `IsDeleted`（1=删），要么 `IsActive`（0=下架），**别混用**。

## 3 为什么这样设计

**① 为什么 `DELETE` 逐行记日志**：每行删除都要能被事务回滚、能被触发器看到、能参与复制/变更捕获。`TRUNCATE` 只记录页释放，所以快，但也因此不触发 DELETE 触发器、不能带条件。

**② 为什么 `TRUNCATE` 重置自增而 `DELETE` 不重置**：`IDENTITY` 的种子是独立维护的计数器；`TRUNCATE` 相当于「表重新变空」，种子回到初始值；`DELETE` 只是删行，计数器继续往前走。

**③ 为什么业务系统偏爱软删除**：可恢复（改回标记即可）、留痕（审计/对账需要）、不破坏外键引用（删父行会被 547 拦，第 18 课）、避免自增 ID 出现空洞。代价是**每张查询都要带过滤条件**，且表会一直变大。

**④ 为什么软删除会和唯一约束打架**：行还在，`UNIQUE` 列仍占位。删掉 `OrderNo='X'` 后再插一条同名订单会被 2627 拒绝；要么把唯一约束改成「带 `IsDeleted` 的过滤唯一索引」，要么用物理删除。

**⑤ 为什么 `WHERE` 允许省略**：同 `UPDATE` —— 标准允许清空整个关系，风险由书写规范兜住。

## 4 怎么用

**决策表**：

| 需求 | 写什么 |
|---|---|
| 删指定的几行 | `DELETE … WHERE 主键/明确条件`，看 `@@ROWCOUNT` |
| 清空练习表、重建数据 | `TRUNCATE TABLE`（注意外键与自增种子） |
| 业务单据「删除」 | 软删除 `UPDATE SET [IsDeleted] = 1` |
| 查询业务数据 | 永远带 `WHERE [IsDeleted] = 0` |
| 想反悔 | 事务 `BEGIN TRAN … ROLLBACK` |
| 删之前想留底 | `OUTPUT deleted.* INTO` 备份表 |

**固定步骤**：① 先 `SELECT` 出要删的行（或软删的预期集合）→ ② `BEGIN TRAN` → ③ `DELETE` / `UPDATE` 带 `WHERE` → ④ 核对 `@@ROWCOUNT` → ⑤ `COMMIT` 或 `ROLLBACK`。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

BEGIN TRAN;
DELETE FROM [dbo].[Product] WHERE [ProductId] = 14;
SELECT @@ROWCOUNT AS [删了几行];
SELECT COUNT(*) AS [剩余行数] FROM [dbo].[Product];
ROLLBACK;

SELECT COUNT(*) AS [回滚后的行数] FROM [dbo].[Product];
```

**先猜**：删了几行？删完剩几行？回滚后剩几行？

**对答案**：`删了几行` = **1**，删完剩 **13**，回滚后回到 **14**。

再体会「删不到」：

```sql
BEGIN TRAN;
DELETE FROM [dbo].[Product] WHERE [Price] < 0;
SELECT @@ROWCOUNT AS [删了几行];
ROLLBACK;
```

结果 **0**（价格都不小于 0，且第 17 课的 `CHECK` 也保证不会有负价）。

**软删除三句对照**（拿 `Order` 表举例，演示用，别在基线数据上提交）：

```sql
-- 物理删除（不建议）
DELETE FROM [dbo].[Order] WHERE [OrderNo] = N'SO-20261220-0040';
-- 软删除（推荐）
UPDATE [dbo].[Order] SET [IsDeleted] = 1 WHERE [OrderNo] = N'SO-20261220-0040';
-- 查询时永远带上
SELECT * FROM [dbo].[Order] WHERE [IsDeleted] = 0;
```

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `DELETE` 忘写 `WHERE` | 清空整张表；事务里还能回滚 |
| 删被外键引用的父行 | 报 **547**（第 18 课）；先删/改子行 |
| `TRUNCATE` 被外键引用的表 | 报 **4712**；先删外键或改用 `DELETE` |
| `TRUNCATE` 带 `WHERE` | 语法错误 |
| `TRUNCATE` 后 `IDENTITY` | 回到种子（1）；`DELETE` 后下一个 ID 继续递增 |
| `TRUNCATE` 在显式事务里 | SQL Server **可以回滚**，但它不触发 DELETE 触发器 |
| 软删除后忘加 `WHERE [IsDeleted] = 0` | 查到「已删除」数据，**不报错**，报表/对账全错 |
| 软删除 + `UNIQUE` 列重用 | 报 **2627**；用过滤唯一索引或物理删除 |
| `DELETE` 后想拿回被删行 | 用 `OUTPUT deleted.* INTO` 备份表 |
| 表上有 DELETE 触发器而用 `TRUNCATE` | 触发器**不会**执行（第 22 课） |

## 7 练习与对照

**①** 在一个事务里删除所有 `IsActive = 0` 的商品，看删了几行，再回滚：

```sql
BEGIN TRAN;
DELETE FROM [dbo].[Product] WHERE [IsActive] = 0;
SELECT @@ROWCOUNT AS [删了几行];
ROLLBACK;
```

答案：**3 行**（降噪耳机、绿茶、未上架样品）。

**②** 不执行，说出下面两句的区别：

```sql
DELETE FROM [dbo].[Product] WHERE [ProductId] = 14;
TRUNCATE TABLE [dbo].[Product];
```

答案：前者删 1 行、不重置 ID、可带条件、触发触发器；后者清空 14 行、重置 ID 到 1、不能带条件、不触发 DELETE 触发器，且本课数据里 `Product` 还没被外键引用（第 18 课加了 `FK_Product_Category` 后它是**子表**，可被 TRUNCATE；被引用的是 `Category`）。

**③** 判断：`[Order]` 表用软删除，写对账脚本时漏了 `WHERE [IsDeleted] = 0` 会怎样？答案：把已作废订单算进金额和单数，**不报错但结果错** —— 第 23 课脚本的 `WHERE` 里明确写了这一条。

**卡住了回头看**：`14`（`@@ROWCOUNT`、事务、`OUTPUT`）、`17`（`UNIQUE` 冲突）、`18`（外键 547）、`20`（ACID）、`22`（触发器）、`23`（实战脚本里的 `IsDeleted = 0`）、`附录-环境自检.md`（41 行基线别被改动）。

**下一课**：`16-UNION-INTERSECT-EXCEPT与CTE.md`
