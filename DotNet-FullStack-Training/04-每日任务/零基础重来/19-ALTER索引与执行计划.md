# 19 · ALTER、索引与执行计划（细化版）：数据库打算怎么查

> 7 块结构见 `00-课程标准与读法.md`；19 课起按「先看见现象、再给术语」讲，每一步都有一条能跑的 SQL + 真实结果。前置：`01`（声明式）、`05`（半开区间）、`08`（函数）、`13`（JOIN）、`17`（主键）、`18`（外键）。

## 这一课只要记住一句话

**索引是另建的一本「目录」，执行计划是数据库决定「翻全表还是查目录」的那张说明书；你只写要什么，怎么查由它选。**

## 0 先跑这条（30 秒，看见现象）

```sql
USE [EFCoreDiagnostic];
SELECT [ProductId], [ProductName] FROM [dbo].[Product] WHERE [ProductId] = 7;
SELECT [ProductName], [Price]    FROM [dbo].[Product] WHERE [Price] >= 1000;
```

| 第一句结果 | 第二句结果 |
|---|---|
| `7  算法导论` | `显示器 27寸  1299.00` |

**看到什么**：两句都对了，但「数据库是怎么从 14 行里找到这一行的」屏幕上完全没显示。前面 18 课我们只关心**结果对不对**，这一课开始关心**它怎么找到的**。这个「怎么找」就是执行计划。

---

## 1 是什么（从刚才的现象里抽名字）

不要背下面这张表，按顺序看「现象 → 名字」，每个名字都是从你能看见的东西里长出来的。

**① 全表扫描（Table Scan）**
14 行的小表，找 `ProductId = 7` 最笨的办法：从第一行翻到最后一行，逐行比对。这就是「扫描」。它不快，但表小的时候**完全够用**。

**② 索引（Index）**
如果另有一本按 `ProductId` 排好序的小册子，写着「7 号 → 在第 3 页」，就能直接跳过去，不用翻 14 行。这本小册子就是**索引**。内部用 B 树（一种排好序、能折半查找的结构）实现，所以查找次数随数据量增长得很慢。

> **不是什么**：索引**不是**数据的副本（它只存键 + 指向数据行的位置）；**不是**「建了就一定用」。

**③ 聚集索引（Clustered Index）**
第 17 课建主键时，数据库顺手做了一件事：把**数据行本身**按 `ProductId` 的物理顺序排好。一张表的数据只能有一种物理顺序 → **一张表只能有一个聚集索引**，主键默认就是它。

**④ 非聚集索引（Nonclustered Index）**
额外再建的那本目录，不动数据行顺序，所以可以建很多个。第 0 步第二句 `WHERE [Price] >= 1000` 想快，就得给 `Price` 单独建一本。

**⑤ 执行计划（Execution Plan）**
数据库为一条查询挑出的**操作步骤清单**：是 Scan（翻全表）还是 Seek（查目录）、JOIN 用什么算法。SSMS 里 `Ctrl+M` 打开「包含实际执行计划」再执行，结果旁边会多出一个图。

> **不是什么**：执行计划**不是**执行日志，它是查询前就定好的步骤；真正读了多少页要看 `SET STATISTICS IO ON` 打印的「逻辑读取」。

**⑥ 优化器与统计信息（Optimizer / Statistics）**
谁决定 Scan 还是 Seek？**优化器**。它靠**统计信息**（关于列值分布的摘要，比如「Price>=1000 大概有几行」）估算代价，选便宜的那种。SQL 是声明式语言（第 01 课），「怎么查」交给它是**特性不是缺陷**。

**⑦ SARGability（可搜索性）**
第 08 课说过 `WHERE YEAR([CreatedAt]) = 2026` 不好。为什么？目录里存的是原始 `CreatedAt`，你却要求「先对每行算个函数再比」，目录没法定位 → 只能退回翻全表。谓词能不能被写成「索引可搜索」的形式，就叫 SARGability。

**⑧ `ALTER TABLE`**
DDL，改**表结构**（加/删列、改类型、加/删约束），不改数据行内容 —— 但加 `NOT NULL` 列、改小类型会影响已有行（第 6 块）。

---

## 2 语法规范

### 2.1 本课只用这 4 句（先会这些就够）

```sql
CREATE INDEX [IX_Product_CategoryId] ON [dbo].[Product] ([CategoryId]);   -- 建一本目录
SELECT [name], [type_desc] FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'dbo.Product');  -- 看有哪些目录
SET STATISTICS IO ON;   -- 打开后，每条查询在「消息」里打印读了多少页
SET STATISTICS IO OFF;
```

`Ctrl+M` = 包含实际执行计划（SSMS 菜单「查询」里也有），执行一次后看结果旁的「执行计划」选项卡。

### 2.2 完整骨架（了解，暂时不用记）

```sql
ALTER TABLE [dbo].[表名] ADD [列] 类型 [NULL|NOT NULL] [DEFAULT …];
ALTER TABLE [dbo].[表名] ALTER COLUMN [列] 新类型 [NULL|NOT NULL];
ALTER TABLE [dbo].[表名] DROP COLUMN [列];
ALTER TABLE [dbo].[表名] ADD/DROP CONSTRAINT [约束名] …;      -- 第 17、18 课

CREATE [ UNIQUE ] [ CLUSTERED | NONCLUSTERED ] INDEX [索引名]
    ON [dbo].[表名] ( [列] [ASC|DESC] [, ...] )
    [ INCLUDE ( [列] [, ...] ) ]      -- 把常用列附在目录叶子上，省得再回表
    [ WHERE 过滤谓词 ] ;               -- 筛选索引：只给符合谓词的行建目录
DROP INDEX [索引名] ON [dbo].[表名];
```

**顺序约束**（容易错的三条）：
- 复合索引 `(A, B)` 能服务 `WHERE A=…` 和 `WHERE A=… AND B=…`，**不能**单独高效服务 `WHERE B=…`（最左前缀）。
- `CREATE INDEX` 同名会报错，重复跑前先 `DROP INDEX`。
-  predicate 里对列套函数 / 隐式转换 → 失去 SARGability，计划里出现 Scan 或 `CONVERT_IMPLICIT`。

---

## 3 为什么这样设计（4 个能看见的实验）

每个实验：跑一条 → 看结果 → 一句话结论。**先猜再跑**。

### 实验 1 · 主键其实已经自带一本目录

```sql
SELECT [name], [type_desc] FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'dbo.Product');
```

| name | type_desc |
|---|---|
| `PK_Product` | `CLUSTERED` |

**结论**：你没写过 `CREATE INDEX`，但第 17 课的 `PRIMARY KEY` 自动建了聚集索引。**每张有主键的表都至少有一本目录**。（若第 17 课加过 `UQ_Product_Name`，还会多一个 NONCLUSTERED 的。）

### 实验 2 · 建了目录，数据库也可能不用

```sql
CREATE INDEX [IX_Product_CategoryId] ON [dbo].[Product] ([CategoryId]);
SET STATISTICS IO ON;
SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] = 2;
SET STATISTICS IO OFF;
```

消息里打印「表 'Product'。扫描计数 1，逻辑读取 2 页」这类很小的数字；`Ctrl+M` 看计划，多半还是 **Table Scan (聚集索引扫描)**。

**结论**：14 行的表，翻全表只要读 1~2 页，查目录再回表反而更贵。**索引不是「建了就一定用」，优化器按代价选**。这一条解释了为什么本课的实验 3 必须先把表放大。

### 实验 3 · 把表放大，才看得见索引的用处

```sql
-- 造一张 20000 行的临时表（只在当前连接有效，不碰你的练习表）
SELECT TOP (20000) p.[ProductName], p.[Price], p.[CategoryId]
INTO #Big
FROM [dbo].[Product] AS p
CROSS JOIN sys.all_objects AS a
CROSS JOIN sys.all_objects AS b;

SET STATISTICS IO ON;
SELECT COUNT(*) AS [Cnt] FROM #Big WHERE [CategoryId] = 2;     -- ① 无索引
CREATE INDEX [IX_Big_CategoryId] ON #Big ([CategoryId]);
SELECT COUNT(*) AS [Cnt] FROM #Big WHERE [CategoryId] = 2;     -- ② 有索引
SET STATISTICS IO OFF;
DROP TABLE #Big;
```

| 步骤 | 结果 | 消息里的逻辑读取 |
|---|---|---|
| ① 无索引 | `Cnt` 为一个固定值（20000 行里 CategoryId=2 的占比 × 20000） | **几百页**（要翻整张表） |
| ② 有索引 | `Cnt` **完全相同** | **几十页**（只需扫目录，COUNT 不用回表取数据） |

**结论**：结果一模一样，代价差一个数量级。**索引不改变结果，只改变找到结果要读多少页** —— 这就是本课最核心的一句。具体页数以你机器上打印的为准，看「几百 vs 几十」这个量级差别就够了。

> 注意：`#Big` 是临时表，`DROP TABLE #Big;` 之后什么都不会留在库里，可以放心跑。

### 实验 4 · 对列套个运算，目录就白建了

```sql
SELECT TOP (20000) p.[ProductName], p.[Price], p.[CategoryId]
INTO #Big FROM [dbo].[Product] AS p
CROSS JOIN sys.all_objects AS a CROSS JOIN sys.all_objects AS b;
CREATE INDEX [IX_Big_Price] ON #Big ([Price]);

SET STATISTICS IO ON;
SELECT [ProductName] FROM #Big WHERE [Price] + 0 >= 1000;   -- ① 对列做运算
SELECT [ProductName] FROM #Big WHERE [Price] >= 1000;      -- ② 裸列
SET STATISTICS IO OFF;
DROP TABLE #Big;
```

① 逻辑读明显更多（翻全表），② 少（走目录）。`YEAR([CreatedAt]) = 2026` 是同一类问题，只是把 `+0` 换成函数。

**结论与修法**：改写成**半开区间**（第 05 课）——

```sql
-- 不好：WHERE YEAR([CreatedAt]) = 2026
-- 好：
WHERE [CreatedAt] >= '2026-01-01' AND [CreatedAt] < '2027-01-01';
```

**为什么这样设计**：B 树按`原始列值`排序，只有「裸列 比较 常量」才能定位到一个范围；对列做任何运算都得逐行算，只能退回扫描。索引占空间、拖慢写入（每次 INSERT/UPDATE/DELETE 都要维护目录），所以**只在常用 WHERE/JOIN/ORDER BY 列上建**，外键列通常要建（第 18 课）。

---

## 4 怎么用

**决策表**

| 需求 | 写什么 / 看什么 |
|---|---|
| 加列、改类型、删列 | `ALTER TABLE` |
| 加/删约束 | `ALTER TABLE ... ADD/DROP CONSTRAINT`（第 17、18 课） |
| 查询慢，想知道为什么 | `Ctrl+M` 看实际执行计划 + `SET STATISTICS IO ON` 看逻辑读 |
| 计划里出现 Scan + 逻辑读很高 | 先改写谓词（去函数、用半开区间），**再**考虑建索引 |
| `WHERE` / `JOIN` / `ORDER BY` 常用的列 | 建非聚集索引；外键列通常要建 |
| 查询只取少数几列 | 考虑 `INCLUDE` 做成覆盖索引，省掉回表 |
| 表只有十几行 | **别急着建索引**，全表扫更快（实验 2） |

**固定步骤**：① 看计划 / `STATISTICS IO` → ② 找 Scan、高逻辑读、隐式转换 → ③ 改写谓词（优先）→ ④ 再考虑建索引 → ⑤ 复测对比。

**本课最有用的一行**：`SET STATISTICS IO ON` —— 让「读了多少页」从看不见变看得见，配合实验 3 的 `#Big` 就能亲眼看见索引的用处。

**新手只记两条**：① 结果一样不代表代价一样；② 优化器自己会选，别替它硬指定。

---

## 5 分步跑 → 先猜 → 对答案

### 第 1 步 · 加一列，看看旧行怎么办

```sql
ALTER TABLE [dbo].[Product] ADD [Supplier] nvarchar(50) NULL;
SELECT [ProductId], [Supplier] FROM [dbo].[Product] ORDER BY [ProductId];
ALTER TABLE [dbo].[Product] DROP COLUMN [Supplier];
```

**先猜**：14 行的 `Supplier` 是什么？

**对答案**：14 行全是 `NULL`。新加的列，旧行拿不到值。想给旧行填值要 `UPDATE`，想以后自动填要 `DEFAULT`（第 17 课）。跑完立刻 `DROP COLUMN` 还原基线。

### 第 2 步 · 看目录清单

```sql
SELECT [name], [type_desc] FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'dbo.Product');
```

**对答案**：至少 `PK_Product` (CLUSTERED)；若已跑过实验 2，还有 `IX_Product_CategoryId` (NONCLUSTERED)；第 17 课加过 `UQ_Product_Name` 的话再多一个。

### 第 3 步 · 建目录再查

```sql
CREATE INDEX [IX_Product_Price] ON [dbo].[Product] ([Price]);
SELECT [ProductName], [Price] FROM [dbo].[Product] WHERE [Price] >= 1000;
```

**先猜**：结果会变吗？

**对答案**：**不会变**，仍是 `显示器 27寸 1299.00` 一行。索引不改变结果，只改变怎么找到它（实验 3）。

### 第 4 步 · 看代价

```sql
SET STATISTICS IO ON;
SELECT [ProductName] FROM [dbo].[Product] WHERE [Price] >= 1000;
SET STATISTICS IO OFF;
```

**对答案**：14 行的小表打印的逻辑读是个位数页。看不出索引效果，因为优化器多半直接扫聚集索引（实验 2），**这不是索引没建**。

### 第 5 步 · 收尾还原

```sql
DROP INDEX [IX_Product_Price] ON [dbo].[Product];
DROP INDEX [IX_Product_CategoryId] ON [dbo].[Product];  -- 若没建过会报错，跳过这句
```

---

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 同名索引再 `CREATE INDEX` | 报错；先 `DROP INDEX` |
| `ALTER COLUMN` 把 `nvarchar(100)` 改小 | 已有数据超长则失败；可能丢精度，先备份 |
| 加 `NOT NULL` 列且表里有数据 | 失败；需同时给 `DEFAULT`，或先加 NULL 列回填后再改 |
| `DROP COLUMN` 被约束/索引引用 | 失败；先删依赖对象 |
| 复合索引 `(A,B)` 只按 `B` 查 | 用不上最左前缀；按查询顺序调整列顺序 |
| 索引很多 | 写入变慢、占空间；定期审视未使用索引 |
| `SELECT *` + 索引查找 | 还要回表取其余列，可能不如覆盖索引或全表扫 |
| **隐式转换 / 对列套函数** | 索引失效，计划出现 Scan 或 `CONVERT_IMPLICIT`：**不报错但变慢** |
| **`WITH (NOLOCK)` 之类「提速开关」** | 结果可能错，第 21 课 |
| 统计信息过时 | 优化器估算行数错、选错计划；可 `UPDATE STATISTICS` |
| 小表（14 行） | 优化器多半选全表扫，**不代表索引没建** |
| 语义等价的 JOIN 与子查询 | 常被优化器改写成同一计划（第 12 课半连接），别迷信「某种写法更快」 |

---

## 7 练习与对照

**①** 给 `Price` 建一个非聚集索引，确认它出现在 `sys.indexes` 里：

```sql
CREATE INDEX [IX_Product_Price] ON [dbo].[Product] ([Price]);
SELECT [name], [type_desc] FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'dbo.Product');
DROP INDEX [IX_Product_Price] ON [dbo].[Product];
```

答案：多出一个 `IX_Product_Price` (NONCLUSTERED)。

**②** 不执行，判断下面两句哪句更可能走索引：

```sql
SELECT [ProductName] FROM [dbo].[Product] WHERE YEAR([CreatedAt]) = 2026;
SELECT [ProductName] FROM [dbo].[Product]
WHERE [CreatedAt] >= '2026-01-01' AND [CreatedAt] < '2027-01-01';
```

答案：**第二句**。第一句对列套了函数，失去 SARGability（实验 4、第 08 课）。

**③** 判断：建了 `IX_Product_CategoryId` 后，`WHERE [CategoryId] = 2` 一定走它吗？答案：**不一定**，14 行小表全表扫更便宜（实验 2）。用 `Ctrl+M` 看实际计划确认。

**这一课最小要会的一句话**：**索引只改变「读多少页」，不改变「查出几行」；小表看不出效果，把表放大（实验 3）才看得见。**

**卡住了回头看**：`01`（声明式、优化器选路径）、`05`（半开区间）、`08`（函数与 SARGability）、`12`（子查询被改写成半连接）、`13`（JOIN 与放大行数）、`17`（主键即聚集索引）、`18`（外键列建议建索引）、`30`（EF Core 性能与常见坑）。

**下一课**：`20-事务与ACID.md`
