# 20 · 事务与 ACID（细化版）：要么全成、要么全不成

> 7 块结构见 `00-课程标准与读法.md`；19 课起按「先看见现象、再给术语」讲。前置：`14`（UPDATE / `@@ROWCOUNT`）、`17`（约束）。

## 这一课只要记住一句话

**`BEGIN TRAN` 之后你做的改动只有自己看得见，`COMMIT` 才让别人看见，`ROLLBACK` 让一切当没发生过。**

## 0 先跑这条（30 秒，看见现象）

```sql
USE [EFCoreDiagnostic];

SELECT [ProductId], [Stock] FROM [dbo].[Product] WHERE [ProductId] = 1;   -- ①
BEGIN TRAN;
    UPDATE [dbo].[Product] SET [Stock] = [Stock] - 5 WHERE [ProductId] = 1;
    SELECT [ProductId], [Stock] FROM [dbo].[Product] WHERE [ProductId] = 1;   -- ②
ROLLBACK;
SELECT [ProductId], [Stock] FROM [dbo].[Product] WHERE [ProductId] = 1;   -- ③
```

| ① 开事务前 | ② 事务里 | ③ 回滚后 |
|---|---|---|
| `1  20` | `1  15` | `1  20` |

**看到什么**：② 明明改成了 15，③ 又变回 20。中间那句 `ROLLBACK` 把改动**整个撤销**了。这一课就是把这件事讲透：为什么需要它、它怎么做到、什么时候会失效。

---

## 1 是什么（从刚才的现象里抽名字）

**① 事务（Transaction）**
把几条语句绑成一个**逻辑执行单元**：中间任何一条失败，前面已做的改动也能全部撤销。0 号实验里 `BEGIN TRAN` 到 `ROLLBACK` 之间就是一个事务。

> **不是什么**：事务**不是**锁（锁是实现隔离性的手段，第 21 课）；**不是**「撤销上一条语句」的快捷键（那是 `ROLLBACK` 且撤销整个事务）；SQL Server 默认**自动提交**（每条语句各自成一个事务），不是「默认就在一个大事务里」。

**② `COMMIT` / `ROLLBACK`**
`COMMIT` = 提交，改动永久生效、别人可见；`ROLLBACK` = 回滚，撤销本事务全部未提交改动。0 号实验若把 `ROLLBACK` 换成 `COMMIT`，③ 就会是 15。

**③ ACID 四项保证**（先记现象，别背字母）

| 字母 | 名字 | 0 号实验里对应什么 |
|---|---|---|
| **A** | 原子性 Atomicity | 两条 UPDATE 要么都生效、要么都不生效 |
| **C** | 一致性 Consistency | 改完还得满足约束（第 17 课 `CHECK`），不满足就失败 |
| **I** | 隔离性 Isolation | 别人看不到你 ② 的那个 15（第 21 课展开） |
| **D** | 持久性 Durability | `COMMIT` 之后断电也不丢 |

**④ `SET XACT_ABORT ON`**
开关：运行时错误时**自动回滚整个事务**。不加时某些错误只终止当前语句，事务仍开着 —— 实验 2 会让你亲眼看见这个坑。

**⑤ `TRY / CATCH` 与 `XACT_STATE()`**
捕获错误的固定写法；`XACT_STATE()` 返回 1（可提交）/ 0（无事务）/ -1（只能回滚），CATCH 里靠它决定要不要 `ROLLBACK`。

**⑥ `@@TRANCOUNT`**
当前连接嵌套了几层事务。0 号实验开事务后它是 1，`ROLLBACK` 后回到 0（实验 3）。

---

## 2 语法规范

### 2.1 本课先会这 3 句

```sql
BEGIN TRAN;    ...语句...    COMMIT;        -- 一起生效
BEGIN TRAN;    ...语句...    ROLLBACK;      -- 全部撤销（试 SQL 不留痕）
SELECT @@TRANCOUNT;                       -- 看当前嵌套层数
```

### 2.2 生产脚本的完整骨架（照抄，暂时不用全懂）

```sql
SET XACT_ABORT ON;            -- 建议每个写操作脚本开头都写
BEGIN TRY
    BEGIN TRAN;
        ... 若干语句 ...
    COMMIT;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK;
    THROW;
END CATCH;
```

**容易错的三条**：
- `THROW` 前一条语句**必须以分号结尾**（或写 `;THROW`），否则语法错误。
- `BEGIN TRAN` / `COMMIT` / `ROLLBACK` 可带事务名，但嵌套事务里 `ROLLBACK 名` 行为特殊，入门用无名字形式。
- `@@ROWCOUNT` 是**语句级**的（第 14 课），事务不会改变它的语义；中间插一句查询就会被冲掉。

---

## 3 为什么这样设计（4 个能看见的实验）

### 实验 1 · 「自己看得见、别人看不见」= I

窗口 A：

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Stock] = 0 WHERE [ProductId] = 1;
SELECT [Stock] FROM [dbo].[Product] WHERE [ProductId] = 1;   -- A 自己看到 0
```

窗口 B（另一个查询窗口，同一连接不行，要新开一个）：

```sql
SELECT [Stock] FROM [dbo].[Product] WHERE [ProductId] = 1;   -- 会一直转圈等待
```

| 窗口 | 现象 |
|---|---|
| A | 立刻返回 `0` |
| B | **卡住**，直到 A 执行 `COMMIT` 才返回 `0`；A 若 `ROLLBACK` 则返回 `20` |

回到窗口 A 执行 `ROLLBACK;` 收尾。

**结论**：同一事务内能看到自己的改动；别人必须等你提交。这就是 I（隔离性），靠锁实现（第 21 课）。**事务开得越久，锁持有越久 → 事务里别做人工确认、别等外部调用。**

### 实验 2 · 不加 `XACT_ABORT`，失败语句不会结束事务 = A 破功

```sql
-- 先确保有个会拦住我们的约束（第 17 课）
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE [name] = N'CK_Product_Price')
    ALTER TABLE [dbo].[Product] ADD CONSTRAINT [CK_Product_Price] CHECK ([Price] > 0);

SET XACT_ABORT OFF;
BEGIN TRAN;
    UPDATE [dbo].[Product] SET [Stock] = [Stock] - 1 WHERE [ProductId] = 1;   -- ① 成功
    UPDATE [dbo].[Product] SET [Price] = -1   WHERE [ProductId] = 1;   -- ② 报 547 CHECK 冲突
    SELECT @@TRANCOUNT AS [仍在事务中];       -- 打印 1
ROLLBACK;   -- 手动收尾，否则窗口一直挂着
```

| 观察点 | 结果 |
|---|---|
| ② | 报错 **547**，该语句被终止 |
| `@@TRANCOUNT` | **1**，事务**还开着** |
| ① 的改动 | 还留在事务里，没提交也没撤销 |

**结论**：这就是「要么全成要么全不成」破功的样子 —— 你以为失败了就没事，实际上 ① 悬在半空，还持着锁。修法就是 2.2 那段 `SET XACT_ABORT ON` + `TRY/CATCH`。

### 实验 3 · 嵌套事务，`@@TRANCOUNT` 看得见层数

```sql
SELECT @@TRANCOUNT AS [初始];       -- 0
BEGIN TRAN;
SELECT @@TRANCOUNT AS [第一层];     -- 1
BEGIN TRAN;
SELECT @@TRANCOUNT AS [第二层];     -- 2
COMMIT;
SELECT @@TRANCOUNT AS [内层提交后]; -- 1
ROLLBACK;
SELECT @@TRANCOUNT AS [回滚后];     -- 0
```

**结论**：内层 `COMMIT` 只把计数减 1，**最外层才真正提交**；而一次 `ROLLBACK` 会**全部回滚**。所以入门别嵌套，用一层就够。

### 实验 4 · `ROLLBACK` 不回退自增号

```sql
SELECT IDENT_CURRENT(N'dbo.Product') AS [回滚前种子];
BEGIN TRAN;
    INSERT INTO [dbo].[Product] ([ProductName], [Price], [Stock], [IsActive])
    VALUES (N'临时试插', 1.00, 1, 0);
    SELECT IDENT_CURRENT(N'dbo.Product') AS [事务内种子];   -- 变大
ROLLBACK;
SELECT IDENT_CURRENT(N'dbo.Product') AS [回滚后种子];       -- 不回退
SELECT COUNT(*) AS [行数] FROM [dbo].[Product];             -- 仍是 14
```

**结论**：数据行撤销了，但 `IDENTITY` 计数器**独立于事务**维护（第 03 课），下一次插入会跳过用过的号。这是设计取舍：换取并发分配效率。所以**别指望主键号连续**。

**其余原理一句话**：
- 日志同时保证 A 和 D：数据库先把改动写进事务日志再改数据页；`COMMIT` 只需日志落盘，崩溃后按日志重做/撤销（WAL）。
- 默认自动提交：每条 `SELECT`/`INSERT` 单独成事务，开销小、锁持有短；需要「多条一起」才显式 `BEGIN TRAN`。

---

## 4 怎么用

**决策表**

| 需求 | 写什么 |
|---|---|
| 多条写操作必须一起成功 | `BEGIN TRAN … COMMIT` |
| 试一下 SQL 不留痕 | `BEGIN TRAN … ROLLBACK`（本课实验都用这个） |
| 出错必回滚 | `SET XACT_ABORT ON` + `TRY/CATCH` |
| 交付生产 UPDATE 脚本 | 四步法 + 四重校验（第 23 课） |
| 只想单条语句 | 不写 `BEGIN TRAN`，用自动提交 |
| 想确认只改了预期行 | 事务 + `OUTPUT INTO` + `@@ROWCOUNT` 比对（第 14、23 课） |

**固定五步**：① `SET XACT_ABORT ON` → ② `BEGIN TRAN` → ③ 写操作并核对 `@@ROWCOUNT` / `OUTPUT` → ④ 复核结果符合预期 → ⑤ `COMMIT`；任何一步不符 `ROLLBACK`。

**本课最有用的一行**：`SELECT @@TRANCOUNT;` —— 事务是不是还挂在半空，一眼就知道（实验 2、3）。

**新手只记两条**：① 事务里写完**先查再提交**；② `ROLLBACK` 之后之前所有未提交改动全没了。

---

## 5 分步跑 → 先猜 → 对答案

### 第 1 步 · 两条一起改

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Stock] = [Stock] - 5 WHERE [ProductId] = 1;
UPDATE [dbo].[Product] SET [Stock] = [Stock] + 5 WHERE [ProductId] = 2;
SELECT [ProductId], [Stock] FROM [dbo].[Product] WHERE [ProductId] IN (1,2) ORDER BY [ProductId];
ROLLBACK;
SELECT [ProductId], [Stock] FROM [dbo].[Product] WHERE [ProductId] IN (1,2) ORDER BY [ProductId];
```

**先猜**：事务里第一次查，1、2 号库存各多少？回滚后呢？

| 事务内 | 回滚后 |
|---|---|
| `1  15`、`2  55`（20−5、50+5） | `1  20`、`2  50`，跟没动过一样 |

**只 `BEGIN TRAN` 不写 COMMIT/ROLLBACK 会怎样**：事务一直挂着、**锁住相关行**（实验 1 的窗口 B 会一直等），窗口关掉/连接断开时通常会回滚。

### 第 2 步 · 让一条失败，看 `XACT_ABORT ON` 的差别

```sql
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRAN;
    UPDATE [dbo].[Product] SET [Stock] = [Stock] - 1 WHERE [ProductId] = 1;
    UPDATE [dbo].[Product] SET [Price] = -1 WHERE [ProductId] = 1;   -- 547
    COMMIT;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK;
    SELECT ERROR_NUMBER() AS [错误号], ERROR_MESSAGE() AS [错误信息];
END CATCH;
SELECT [Stock] FROM [dbo].[Product] WHERE [ProductId] = 1;   -- 仍是 20
SELECT @@TRANCOUNT AS [剩余层数];                            -- 0
```

**对答案**：`错误号 547`，`剩余层数 0`，`Stock 仍是 20`。对比实验 2（`XACT_ABORT OFF` 时 `@@TRANCOUNT=1`、改动悬着），这就是 2.2 骨架存在的理由。

### 第 3 步 · `COMMIT` 之后再 `ROLLBACK`

```sql
BEGIN TRAN; UPDATE [dbo].[Product] SET [Stock] = 21 WHERE [ProductId] = 1; COMMIT;
ROLLBACK;
UPDATE [dbo].[Product] SET [Stock] = 20 WHERE [ProductId] = 1;   -- 还原基线
```

**先猜**：`ROLLBACK` 报什么？

**对答案**：报 **3903**（没有对应的 BEGIN TRANSACTION）。提交完事务就结束了，不能再回滚。

### 第 4 步 · 表变量不受回滚影响

```sql
DECLARE @Log TABLE ([Note] nvarchar(20));
BEGIN TRAN;
    INSERT INTO @Log VALUES (N'试一下');
ROLLBACK;
SELECT * FROM @Log;    -- 仍有「试一下」
```

**结论**：表变量**不受回滚影响**。第 23 课 `@Expected` / `@Changed` 靠这一点在回滚后还能复盘改了哪些行。

---

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 只 `BEGIN TRAN` 不结束 | 事务悬挂、持锁阻塞别人；务必 `COMMIT` 或 `ROLLBACK` |
| `XACT_ABORT` 为 OFF（默认） | 某些错误只终止当句，事务还开着（实验 2）；脚本开头显式 `ON` |
| CATCH 里忘了 `ROLLBACK` 或忘了 `THROW` | 悬挂事务 / 静默吞错 |
| `COMMIT` 后再 `ROLLBACK` | 报 **3903** |
| 嵌套 `BEGIN TRAN` | `@@TRANCOUNT` 递增；内层 `COMMIT` 只减 1，`ROLLBACK` 一次全滚（实验 3） |
| `ROLLBACK` 后查表变量 | 表变量不受回滚影响（第 4 步） |
| `ROLLBACK` 后 `IDENTITY` | 种子不回退，下一次插入跳过已用号码（实验 4） |
| 事务里做长时间人工确认/外部调用 | 长时间持锁，并发阻塞；移到事务外 |
| 事务里的 `@@ROWCOUNT` | 仍只表示**上一条语句**，中间插语句会被冲掉（第 14 课） |
| **以为报了错就「没事了」** | **不报错以外的坑**：错误只终止当句，事务还开着（实验 2） |

---

## 7 练习与对照

**①** 下面语句执行完，商品 1 的库存是多少？

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Stock] = [Stock] - 5 WHERE [ProductId] = 1;
ROLLBACK;
UPDATE [dbo].[Product] SET [Stock] = [Stock] + 5 WHERE [ProductId] = 1;
```

答案：**25**。第一条减法被回滚（回到 20），第二条的 +5 **不在事务里**，直接生效 → 20+5=25。**这条会真的改数据**，跑完记得 `UPDATE … SET [Stock] = 20 WHERE [ProductId] = 1;` 还原基线。

**②** 不执行，说出下面这段的问题：

```sql
BEGIN TRAN;
UPDATE [dbo].[Product] SET [Price] = -1 WHERE [ProductId] = 1;   -- 违反 CHECK
COMMIT;
```

答案：`UPDATE` 报 547 失败，但**事务没自动结束**（未开 `XACT_ABORT`），`COMMIT` 会提交一个只有失败语句的事务且连接仍处于事务中；正确做法是 `SET XACT_ABORT ON` + `TRY/CATCH` 里 `ROLLBACK`。

**③** 判断：`ROLLBACK` 能撤销 `ALTER TABLE` 吗？答案：**SQL Server 中大多数 DDL 可以在显式事务里回滚**，但不要依赖它做结构变更的保险，结构变更先备份/走 Migration（第 26 课）。

**这一课最小要会的一句话**：**事务里写完先 `SELECT` 核对，再 `COMMIT`；出错用 `SET XACT_ABORT ON` + `TRY/CATCH`，别让事务挂在半空。**

**卡住了回头看**：`14`（`@@ROWCOUNT`、`OUTPUT`）、`15`（TRUNCATE 与回滚）、`17`（约束保证一致性）、`21`（锁与隔离）、`23`（四步法完整脚本）、`27`（EF Core `SaveChanges` 本身就是事务）。

**下一课**：`21-隔离级别与并发.md`
