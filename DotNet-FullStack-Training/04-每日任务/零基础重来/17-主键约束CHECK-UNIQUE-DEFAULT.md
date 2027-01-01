# 17 · 主键与约束：数据库替你挡脏数据

> 7 块结构见 `00-课程标准与读法.md`。前置：`02`（列类型、NULL）、`03`（INSERT）。

## 1 是什么

**约束（constraint）** = 声明在表结构上、由**数据库在 `INSERT` / `UPDATE` 时强制执行**的完整性规则。应用代码漏了校验、别人用 SSMS 直接改、批量导入工具绕过业务层，都挡得住。

| 约束 | 保护什么 | 违反时 |
|---|---|---|
| `PRIMARY KEY` | **实体完整性**：唯一标识一行，不重复、不为 NULL | 2627 / 515 |
| `NOT NULL` | 该列必须有值 | 515 |
| `UNIQUE` | 该列（或列组合）不能有重复值 | 2627 / 2601 |
| `CHECK` | 每一行必须满足某个谓词 | 547 |
| `DEFAULT` | 不填该列时自动给的默认值 | — |
| `FOREIGN KEY` | **参照完整性**，第 18 课 | 547 |

**明确不是什么**：
- 约束**不是**应用层的替代品，是**最后一道**防线；业务提示仍要在前端/后端做。
- `DEFAULT` **不改已存在的行**，只影响之后省略该列的 `INSERT`。
- 约束**不是**触发器（第 22 课）：它是声明式的规则，不是可执行代码。
- `PRIMARY KEY` 一张表**只能一个**，但可以**复合**（多列组成）；`UNIQUE` 可以有多个。

## 2 语法规范

```sql
ALTER TABLE [dbo].[表名] ADD CONSTRAINT [约束名] 约束类型 (列或谓词);
ALTER TABLE [dbo].[表名] DROP CONSTRAINT [约束名];

-- 各类型的写法
ADD CONSTRAINT [PK_表名] PRIMARY KEY CLUSTERED ([列] ASC)
ADD CONSTRAINT [UQ_表名_列] UNIQUE ([列])
ADD CONSTRAINT [CK_表名_列] CHECK ([列] > 0)
ADD CONSTRAINT [DF_表名_列] DEFAULT (SYSDATETIME()) FOR [列]
```

- 命名惯例：`PK_` / `UQ_` / `CK_` / `DF_` / `FK_` + 表名 + 列名，方便以后 `DROP CONSTRAINT`。
- 主键**物理上就是一个唯一索引**（默认 `CLUSTERED`），这就是 `sp_helpindex` 能看到它的原因（第 19 课）。
- `CHECK` 里写的是**谓词**，可以引用同一行的多列：`CHECK ([Stock] >= 0 AND [Price] > 0)`。
- 查现有约束：`EXEC sp_helpindex N'dbo.Product';`、`SELECT [name], [definition] FROM sys.check_constraints;`。
- `ADD CONSTRAINT` 会**检查表里现有数据**；已有脏数据则添加失败。

## 3 为什么这样设计

**① 为什么校验要放在数据库**：同一张表可能被多个应用、报表工具、迁移脚本写入。只有把规则绑在表上，才能保证「不管谁写都一致」。这是关系数据库的核心价值之一。

**② 为什么 `CHECK` 对 UNKNOWN 放行**：`CHECK` 只在谓词为 **FALSE** 时拒绝，UNKNOWN（含 NULL）视为通过 —— 与 `WHERE` **只留 TRUE** 恰好互补（第 07 课）。所以 `CHECK ([Price] > 0)` 允许 `Price IS NULL`（若列允许 NULL），想禁止还得配 `NOT NULL`。

**③ 为什么主键/UNIQUE 靠索引实现**：每次插入都要快速判断「这个值是否已有」，没有索引就得全表扫，代价不可接受。所以声明唯一约束必然伴随一个唯一索引。

**④ 为什么 `DEFAULT` 只在插入时生效**：默认值是「缺值时的补充规则」，不是对已有数据的更新。想回填已有行要单独 `UPDATE`。

**⑤ 为什么要给约束起名字**：删除/禁用时必须按名字引用；系统自动生成的名字带随机串，脚本没法复现。

## 4 怎么用

**决策表**：

| 需求 | 用哪个 |
|---|---|
| 每行要一个稳定唯一标识 | `PRIMARY KEY`（配合 `IDENTITY`） |
| 业务号不能重复（订单号、手机号） | `UNIQUE` |
| 值域有限制（价格 > 0、库存 ≥ 0、状态 0~5） | `CHECK` |
| 每列必须有值 | `NOT NULL` |
| 创建时间自动填 | `DEFAULT (SYSDATETIME())` |
| 编号必须指向另一张表存在的行 | `FOREIGN KEY`（第 18 课） |
| 只是前端提示「请输入」 | **前端校验**，不是数据库约束 |

**固定步骤**：① 查现有约束与数据 → ② 确认现有数据满足新规则（不满足先清洗）→ ③ 用规范名字 `ADD CONSTRAINT` → ④ 故意违规一次确认报错号 → ⑤ 不想要就 `DROP CONSTRAINT`。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

EXEC sp_helpindex N'dbo.Product';

ALTER TABLE [dbo].[Product] ADD CONSTRAINT [CK_Product_Price] CHECK ([Price] > 0);
ALTER TABLE [dbo].[Product] ADD CONSTRAINT [UQ_Product_Name] UNIQUE ([ProductName]);

-- 预期报错，不会改到数据
UPDATE [dbo].[Product] SET [Price] = -1 WHERE [ProductId] = 1;
INSERT INTO [dbo].[Product] ([ProductName], [CategoryId], [Price], [Stock], [IsActive], [CreatedAt])
VALUES (N'机械键盘', 1, 9.90, 1, 1, SYSDATETIME());
INSERT INTO [dbo].[Product] ([ProductName], [CategoryId], [Price], [Stock], [IsActive], [CreatedAt])
VALUES (NULL, 1, 9.90, 1, 1, SYSDATETIME());
```

**先猜**：`sp_helpindex` 显示什么？三句各报什么错？

**对答案**：

- `sp_helpindex` 显示主键的索引（`PK_Product`，clustered，列 `ProductId`）—— 主键在物理上就是一个索引。
- `UPDATE [Price] = -1` 报 **547**：与 `CK_Product_Price` 冲突，**数据没变**。
- 插重复商品名报 **2627**：与 `UQ_Product_Name` 冲突，**没插进去**。
- `ProductName = NULL` 报 **515**：`NOT NULL` 列不能插入 NULL（第 03 课）。

`DEFAULT` 约束（了解）：

```sql
ALTER TABLE [dbo].[Product] ADD CONSTRAINT [DF_Product_CreatedAt] DEFAULT (SYSDATETIME()) FOR [CreatedAt];
```

加上后，以后 `INSERT` 不写 `CreatedAt` 就自动填当前时间；**已存在的 14 行不会变**。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `ADD CONSTRAINT` 时表里已有违规数据 | 添加失败并报错；先清洗数据（或临时 `WITH NOCHECK`，不推荐） |
| `CHECK` 与 NULL | 谓词为 UNKNOWN 时**放行**；要禁止 NULL 得同时 `NOT NULL` |
| `UNIQUE` 列插第二个 NULL | SQL Server 的 `UNIQUE` **只允许一个 NULL**，报 **2627**（第 07 课） |
| `DEFAULT` 想回填已有行 | 不会；需要单独 `UPDATE` |
| `DROP CONSTRAINT` 名字写错 | 报错；先查 `sys.check_constraints` / `sys.key_constraints` |
| 重复跑 `ADD CONSTRAINT 同名` | 报错（对象已存在）；先 `DROP CONSTRAINT` |
| 约束过多 | 每次写操作都要检查，写入变慢；只给关键业务规则建 |
| 2627 与 2601 | 都是唯一冲突，2627 多为 PRIMARY KEY/UNIQUE 约束，2601 多为唯一索引；处理一样 |
| 软删除 + `UNIQUE` | 行还在就仍占位，重用同名会 2627（第 15 课） |

## 7 练习与对照

**①** 给 `Stock` 加 `CHECK ([Stock] >= 0)`，试着改成 -5，再删掉约束：

```sql
ALTER TABLE [dbo].[Product] ADD CONSTRAINT [CK_Product_Stock] CHECK ([Stock] >= 0);
UPDATE [dbo].[Product] SET [Stock] = -5 WHERE [ProductId] = 1;   -- 预期 547
ALTER TABLE [dbo].[Product] DROP CONSTRAINT [CK_Product_Stock];
```

答案：UPDATE 被拒（547）；最后一句删掉约束后结构恢复原样。

**②** 不执行，说出下面这句会成功吗：

```sql
INSERT INTO [dbo].[Product] ([ProductName], [CategoryId], [Price], [Stock], [IsActive], [CreatedAt])
VALUES (N'新品', 1, NULL, 1, 1, SYSDATETIME());
```

答案：**报 515** —— `Price` 是 `NOT NULL`（第 02 课）；即使没加 `CK_Product_Price`，`CHECK` 也不会拦 NULL（UNKNOWN 放行），拦它的是 `NOT NULL`。

**③** 判断：主键和 `UNIQUE` 都能防重复，区别是什么？答案：主键**一张表一个、不允许 NULL、默认聚集索引**；`UNIQUE` 可多个、SQL Server 下最多允许**一个 NULL**、对应非聚集索引。业务号（订单号）通常用 `UNIQUE` 而不是主键。

**卡住了回头看**：`02`（`NOT NULL` / `IDENTITY`）、`03`（INSERT 报错 515/544）、`07`（NULL 与 UNKNOWN）、`15`（软删除与唯一冲突）、`18`（外键 547）、`19`（索引与 `sys.indexes`）、`26`（EF Core Migration 里怎么建约束）。

**下一课**：`18-外键与表关系设计.md`
