# 14 · UPDATE 与 @@ROWCOUNT：改了要能说清改了几行

> 7 块结构见 `00-课程标准与读法.md`。前置：`04`、`07`、`20`（事务，本课先用）。

## 1 是什么

**`UPDATE`** = DML 的「改」运算：对满足 `WHERE` 谓词的**每一行**，`SET` 里的表达式求值后写回。

| 术语 | 定义 |
|---|---|
| `@@ROWCOUNT` | 会话级系统变量，保存**上一条语句**影响的行数 |
| `OUTPUT deleted.列` | UPDATE 时的临时表 `deleted`，装改**前**的值 |
| `OUTPUT inserted.列` | UPDATE 时的临时表 `inserted`，装改**后**的值 |
| **`deleted.` / `inserted.`** | 由数据库为这条 DML 语句生成的两个行集，是「确认改了哪些行」的直接证据 |

**明确不是什么**：`UPDATE` **不是**加行（`INSERT`）也不是删行（`DELETE`）；`WHERE` 条件不满足时**不报错、只是 0 行**；`@@ROWCOUNT` 不是「本次事务改了几行」，只是**紧邻上一条语句**的数字。

## 2 语法规范

```sql
UPDATE [架构].[表名]
SET    列 = 表达式 [, 列 = 表达式 ...]
[ OUTPUT deleted.列, inserted.列 [ INTO @表变量 ] ]
[ WHERE 谓词 ] ;
SELECT @@ROWCOUNT AS [改了几行];
```

- `WHERE` **语法上可选**，省略即更新全表 —— 生产事故头号来源，永远写。
- `SET` 里可以用**原值**：`SET [Price] = [Price] * 1.10`；也可以用 `CASE`、`NULL`、子查询、函数。
- `@@ROWCOUNT` **必须紧接着上一条语句读**，中间插任何语句（包括 `SELECT`、`PRINT`）都会把它冲掉；要留就先存进变量 `DECLARE @n int = @@ROWCOUNT;`。
- 多条 `UPDATE` 逐条写、`@@ROWCOUNT` 逐条核对；整段用 `BEGIN TRAN … ROLLBACK/COMMIT` 包住（第 20 课）。
- `OUTPUT … INTO @表变量` 能把改前改后值存下来做审计（第 23 课四步法）。

## 3 为什么这样设计

**① 为什么是「一次改一批」**：SQL 是集合式语言（第 01 课），`UPDATE` 对所有匹配行一次性生效，单条语句自带原子性 —— 要么全改、要么全不改，不需要自己写循环。

**② 为什么 `WHERE` 允许省略**：标准语法没禁止「更新整个关系」，这在批量调价等场景是合法需求。危险来自默认行为，所以工程规范是**显式写出 `WHERE`**，哪怕条件很宽。

**③ 为什么 `@@ROWCOUNT` 会被冲掉**：它是「上一条语句」的状态，每条语句执行完都重写它。所以它是**即时快照**，不是累加计数器。

**④ 为什么需要 `OUTPUT`**：`@@ROWCOUNT` 只给个数，不给「哪几行、旧值新值是什么」。`deleted` / `inserted` 让一条 DML 语句同时产出变更审计，不必先 `SELECT` 再猜。

**⑤ 为什么「没报错」不等于「改到了」**：0 行是合法结果。UPDATE 的失败只会以**报错**形式出现（约束冲突、类型错误），条件写错导致的 0 行必须靠 `@@ROWCOUNT` 发现。

## 4 怎么用

**决策表**：

| 需求 | 写什么 |
|---|---|
| 批量调价（按分类） | `UPDATE … SET 列=列*系数 WHERE …` |
| 只改一行 | `WHERE [主键] = 值`，并核对 `@@ROWCOUNT = 1` |
| 想知道改了哪几行 | `OUTPUT deleted.[Id], inserted.[值]` |
| 想反悔 | 包在 `BEGIN TRAN … ROLLBACK` |
| 改完确认没漏/没多 | 事务 + 预期集合 `IN` 硬约束（第 23 课） |
| 按条件给不同值 | `SET 列 = CASE WHEN … THEN … END`（第 09 课） |

**固定五步**（生产脚本都这么做）：① **先 `SELECT` 出预期要改的行** → ② `BEGIN TRAN` → ③ `UPDATE` 带 `WHERE` + `OUTPUT` → ④ 核对 `@@ROWCOUNT` 与预期条数 → ⑤ 符合才 `COMMIT`，否则 `ROLLBACK`。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

BEGIN TRAN;
UPDATE [dbo].[Product] SET [Price] = [Price] * 1.10 WHERE [CategoryId] = 1;
SELECT @@ROWCOUNT AS [改了几行];
SELECT [ProductName], [Price] FROM [dbo].[Product] WHERE [ProductId] = 1;
ROLLBACK;
```

**先猜**：`改了几行` 是几？机械键盘的 399.00 变多少？回滚后呢？

**对答案**：

- `改了几行` = **6**（分类 1 的 6 个商品：机械键盘、无线鼠标、显示器 27寸、降噪耳机、机械键盘 Pro、未上架样品）。
- 399.00 × 1.10 = **438.90**。
- `ROLLBACK` 后回到 **399.00**，整段在事务里被撤销。

再试「改不到」：

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Stock] = 999 WHERE [ProductId] = 999;
SELECT @@ROWCOUNT AS [改了几行];
ROLLBACK;
```

结果 **0**：不报错不代表改到了，**永远看 `@@ROWCOUNT`**。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 忘写 `WHERE` | **改全表**；事务里还能 `ROLLBACK`，提交后只能靠备份恢复 |
| `@@ROWCOUNT` 前插了一句 `SELECT` | 读到的是那句 `SELECT` 的行数；先存变量 |
| `WHERE` 条件写错导致 0 行 | **不报错**；靠 `@@ROWCOUNT` 和事前 `SELECT` 发现 |
| `SET` 类型/长度不匹配 | 报 **8152**（截断）或 **245**（转换失败） |
| 改完的值违反 `CHECK` / `UNIQUE` / `FK` | 报 **547** / **2627**，整条语句回滚（第 17、18 课） |
| `SET [列] = NULL` 而列是 `NOT NULL` | 报 **515** |
| `SET [列] = [列]`（值没变） | 仍能返回受影响的**行数**，数据库照样记一次更新 |
| 表上有触发器 | `@@ROWCOUNT` 可能被触发器里的语句影响（第 22 课） |
| `SET` 里用了聚合/子查询返回多行 | 报错；标量子查询必须单行（第 12 课） |
| `OUTPUT … INTO @表变量` | 表变量**不受 ROLLBACK 影响**，回滚后仍能复盘（第 23 课） |

## 7 练习与对照

**①** 把「算法导论」（ProductId=7）的库存加 10，确认只改了 1 行，然后回滚：

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Stock] = [Stock] + 10 WHERE [ProductId] = 7;
SELECT @@ROWCOUNT AS [改了几行];
SELECT [Stock] FROM [dbo].[Product] WHERE [ProductId] = 7;
ROLLBACK;
```

答案：`改了几行` = **1**，库存 3 → 13，回滚后回到 3。

**②** 不执行，说出下面这段 `改了几行` 会是多少：

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Price] = [Price] WHERE [CategoryId] = 1;
SELECT COUNT(*) FROM [dbo].[Product];
SELECT @@ROWCOUNT AS [改了几行];
ROLLBACK;
```

答案：**14**（`@@ROWCOUNT` 被中间的 `SELECT COUNT(*)` 冲掉了），不是 6。要留就写 `DECLARE @n int = @@ROWCOUNT;` 紧跟 UPDATE。

**③** 判断：`UPDATE` 只改一行时，最稳的 `WHERE` 是什么？答案：用**主键** `WHERE [ProductId] = 7`，并核对 `@@ROWCOUNT = 1`；用业务号要先确认唯一约束（第 17 课）。

**卡住了回头看**：`04`（谓词逐行求值）、`07`（NULL 与三值逻辑）、`09`（`CASE` 放进 `SET`）、`17`/`18`（约束报错）、`20`（事务）、`23`（四步法完整脚本）。

**下一课**：`15-DELETE与软删除.md`
