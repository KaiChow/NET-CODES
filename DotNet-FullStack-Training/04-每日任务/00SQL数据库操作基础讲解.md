# 00 · SQL 数据库操作基础讲解：从一张表查出想要的数据

> 配套专题：`专题-SQL数据库操作与关键字详解.md`（38 节深水版）
> 编写标准：`知识点讲解模版.md`（统一知识点教学标准，12 段结构）
> 本文件只讲**一个**知识点：**用 SELECT 从一张表里查出想要的行和列**。它是进入上面那份专题前的第 00 级台阶——先把「一条 SQL 语句的骨架」立起来，专题里那些关键字才有地方挂。
> 举例沿用专题的通用电商业务域（`Customer` / `Order` / `OrderItem` / `Product`），不引入该专题与模板之外的任何资料。

## 本次学习信息

- 技术领域：SQL Server / T-SQL（以 DQL 查询为主，附带最小 DML 闭环）
- 当前知识点：`SELECT` 查询语句（`SELECT` / `FROM` / `WHERE` / `ORDER BY`）
- 当前技术版本：SQL Server T-SQL 方言（C# 侧对应 `net10.0` + EF Core 10）；语法一律以 SQL Server 为准，不混用 MySQL / PostgreSQL 写法
- 学习目标：全部掌握（理解原理 → 掌握使用 → 能在真实业务中判断何时使用）

---

## 01. 知识点定位

- **知识点名称**：SQL 查询语句，即 `SELECT` - `FROM` - `WHERE` - `ORDER BY` 四子句骨架
- **所属技术领域**：关系数据库 / SQL Server / T-SQL 中的 DQL（Data Query Language，数据查询语言）
- **在后端开发中的作用**：后端从数据库取数据的**唯一入口**。订单列表、订单详情、下拉选项、导出、统计报表、页面分页，源头都是一条 `SELECT`。C# 里 EF Core 写的 LINQ，最终也被翻译成它
- **为什么需要学习它**：配套专题有 38 节，从 `MERGE`、`OVER`、`APPLY` 到执行计划、参数嗅探，几乎每个 T-SQL 关键字都讲到了。但那些关键字**全是挂在这条骨架上的子句或选项**。没有骨架，`HAVING`、`GROUP BY`、`OFFSET FETCH` 只是一堆记不住的单词；有了骨架，只需知道「新关键字插在哪个位置、在流水线哪一层生效」
- **实际项目中通常在哪里使用**：`Service` 层拼查询条件 → EF Core 生成参数化 SQL → 数据库执行 → 结果映射成 DTO 返回给 Controller；以及运维/数据修复时直接在 SSMS 里跑的只读核对脚本
- **学习这个知识点之前需要掌握什么**：① 知道「表 = 若干行 × 若干列，一行是一条记录」；② 知道 C# 里的变量、布尔条件 `&&` / `||`；③ 知道字符串要加引号。**不需要**会 `JOIN`、分组、事务、索引——那些是专题后面的事

> 一句话定位：这是「会写一条能被数据库听懂的、能查到正确数据的句子」的能力，不是背关键字表。

---

## 02. 通俗理解（先建立认知）

先把数据库想象成**公司档案室里的一个 Excel 工作表**：`Order` 这张表就是一张表，第一行是表头（订单号、客户、金额、下单时间、状态），往下每一行是一张订单。表里可能有几十万行，你不可能把整张表打印出来用眼睛找。

你要做的事其实是三步，跟在 Excel 里操作完全一样：

1. **选列**：我只看「订单号、金额、下单时间」这三列，不关心备注、创建人 → 对应 `SELECT` 后面写列名
2. **筛行**：只要「2026 年 1 月之后、还没删除、金额大于 100」的那些行 → 对应 `WHERE`
3. **排序**：按「下单时间从新到旧」排好给我看 → 对应 `ORDER BY`

关键在于你**只描述「我要什么结果」，不描述「怎么找」**。你不会告诉档案员「先从第 3 个柜子开始逐行翻，翻到 1 月的就停下来」——那是过程式思维。你只递一张纸条写清条件，档案员（数据库优化器）自己决定是翻目录、走索引还是全表扫。这就是 SQL 和 C# 最根本的思维差异：

| | C# / TypeScript | SQL |
|---|---|---|
| 你怎么写 | `list.Where(...).OrderBy(...).Select(...)`，一步接一步 | 一条句子，子句位置固定 |
| 谁决定执行方式 | 你写的顺序就是执行顺序 | 优化器根据索引、统计信息决定 |
| 顺序保证 | 数组天然有下标顺序 | **行集合无序**，只有 `ORDER BY` 才保证顺序 |

还有一个反直觉的点：**`SELECT` 写在最前面，却几乎最后才被计算**。数据库是先找到表、筛掉不要的行、排好序，最后才「从剩下的行里挑出你要的那几列」。这就解释了为什么 `WHERE` 里不能用在 `SELECT` 里刚起的别名——别名那一刻还没出生。

**一句话总结**：SQL 查询 = 用固定位置的子句，向数据库声明「从哪张表、留下哪些行、按什么顺序、返回哪些列」，具体怎么取由数据库自己决定。

---

## 03. 核心原理（真正讲透）

### 3.1 它本质上是什么

`SELECT` 在关系模型里对应**关系代数**的「投影（π） + 选择（σ） + 排序」组合。关系模型规定「关系 = 元组的集合」，集合有四条硬性质，全部会反映到写法上：

1. **行无序** → 没有 `ORDER BY` 时，「上次查出来是这个顺序」不构成任何保证
2. **列无序** → 列的物理顺序不影响语义，但 `SELECT *` 会依赖物理顺序，所以生产禁用
3. **属性值原子** → 一个格子里只能放一个标量，不能放数组或逗号串（这是另一份专题里 1NF 的根据）
4. **不允许重复元组** → 所以表必须有键来唯一标识一行，也需要 `DISTINCT` 这种显式去重手段

### 3.2 它解决了什么问题、为什么这样设计

早期数据库语言要求程序员写「怎么取」（打开哪个文件、走哪条指针），一旦数据物理结构变了，程序全得改。SQL 的设计目标就是**数据独立性**：程序只声明结果，物理访问路径由优化器选。好处是加个索引不用改代码；代价是你得理解「书写顺序 ≠ 逻辑执行顺序」，否则会写出「我以为先起了别名再过滤」这类错误。

### 3.3 内部是如何工作的（逻辑执行顺序）

```text
书写顺序（你敲键盘的顺序）
  SELECT 列 / 表达式 / AS 别名
  FROM   表 [AS 别名]
  WHERE  行级谓词
  GROUP BY ...        ← 专题第 13 节
  HAVING ...          ← 专题第 14 节
  ORDER BY ...
  OFFSET ... FETCH ...← 专题第 15 节

逻辑执行顺序（数据库"心里"的顺序）
  ① FROM          确定数据源，把表读入流水线
  ② WHERE         逐行求值谓词，只留 TRUE 的行（最早、最划算的过滤）
  ③ GROUP BY      把行压成组            ← 本讲不涉及
  ④ HAVING        过滤分组后的组         ← 本讲不涉及
  ⑤ SELECT        计算表达式、起列别名   ← 别名在这一刻才存在
  ⑥ DISTINCT      去重                  ← 专题第 16 节
  ⑦ ORDER BY      定序（唯一保证顺序的子句，可用 ⑤ 的别名）
  ⑧ TOP / OFFSET  取前 N 行 / 翻页      ← 专题第 15 节
```

这条顺序能直接推出三条初学者必踩的报错原因：

- `WHERE` 里用 `SELECT` 别名 → 报 207「列名无效」，因为 ⑤ 还没发生
- `WHERE` 里写 `COUNT(*)` → 报 147，因为 ③ 分组还没发生，应放 `HAVING`
- `ORDER BY` 里**可以**用别名，因为它在 ⑤ 之后

### 3.4 执行流程（从发语句到拿到结果）

```text
[你的脚本 / EF Core 生成的参数化 SQL]
        │
        ▼
  ① 解析 Parse：检查关键字位置、括号、分号 —— 语法错在这里报（如 102、156）
        │
        ▼
  ② 绑定 Bind：把 [Order]、[TotalAmount] 解析成真实对象 id、列 id
        —— 列名写错在这里报 207
        │
        ▼
  ③ 优化 Optimize：根据索引、统计信息、参数值，选物理算子
        —— Index Seek / Index Scan / Sort / Join 等（专题第 28~34 节）
        │
        ▼
  ④ 执行 Execute：按算子树逐行/逐批产出结果行
        │
        ▼
  ⑤ 返回：结果集（列 + 行），客户端或 EF Core 映射成对象 / DTO
```

**为什么优化器这一步重要**：同样一句 `WHERE [CreatedAt] >= '20260101'`，列上有索引时可能走 Seek 只读几百页，没索引就 Scan 全表。这不是「写法不同」，是**同一条声明式语句由优化器选了不同物理路径**——所以「SQL 慢」时先看执行计划，而不是先改关键字顺序。

### 3.5 涉及的重要概念及相互关系

- **谓词（predicate）**：`WHERE` 后面结果为 `TRUE` / `FALSE` / `UNKNOWN` 的表达式。只有 `TRUE` 的行留下，`UNKNOWN` 被丢弃（NULL 三值逻辑，专题第 32 节）
- **SARGable（可搜索参数化）**：条件能否让优化器定位到索引区间。`WHERE [CreatedAt] >= @from` 可以，`WHERE YEAR([CreatedAt]) = 2026` 不行——列上套了函数，索引失效（专题第 30 节）
- **结果集（result set）**：`SELECT` 返回的仍是「一张虚拟表」，所以可以被 `INSERT ... SELECT` 落表、被 CTE 包起来、被外层再查（专题第 20 节）
- **与 C# 的关系**：EF Core 把 LINQ 表达式树翻译成参数化 T-SQL，本质仍是这条骨架；`Where` → `WHERE`，`OrderBy` → `ORDER BY`，`Select` → `SELECT` 列清单

---

## 04. 语法与核心组成

最小完整语法（本讲只用到这四行，其余子句留待专题）：

```sql
SELECT 列清单                  -- 必写：要返回哪些列 / 表达式
FROM   表名 [AS 别名]          -- 必写：从哪张表取
WHERE  谓词                    -- 可选：哪些行留下
ORDER BY 排序列 [ASC|DESC], ...; -- 可选：唯一保证顺序的子句
```

| 组成 | 关键字 | 参数含义 | 返回/结果含义 | 使用限制 |
|---|---|---|---|---|
| 投影 | `SELECT` | 列名、`*`、表达式、`AS 别名` | 结果集的列 | `SELECT *` 依赖物理列顺序；`AS` 别名只能在 `ORDER BY` 及更外层引用 |
| 数据源 | `FROM` | 表名，可带 `AS 别名` | 参与流水线的数据源 | 表名与关键字冲突时用 `[Order]` 方括号包住 |
| 行过滤 | `WHERE` | 结果为 `TRUE/FALSE/UNKNOWN` 的谓词 | 只留 `TRUE` 的行 | 不能用 `SELECT` 别名、不能用聚合函数 |
| 定序 | `ORDER BY` | 列名 / 别名 / 表达式 + `ASC`(默认) / `DESC` | 有顺序保证的结果集 | 无此子句则顺序不保证；`SELECT DISTINCT` 时排序列须在选择列表内 |

**核心关键字逐个配示例**：

```sql
-- ① SELECT + AS：列别名只在 ⑤ 产生
SELECT [OrderNo] AS 单号, [TotalAmount] AS 金额 FROM [Order];

-- ② FROM + AS：多表时用别名前缀（本讲只用单表，先建立习惯）
SELECT o.[OrderNo] FROM [Order] AS o;

-- ③ WHERE：比较、AND/OR/NOT、括号
SELECT [OrderNo] FROM [Order]
WHERE [IsDeleted] = 0
  AND ([Status] IN (0, 1) OR [TotalAmount] >= 1000.00);

-- ④ ORDER BY：DESC 降序、ASC 升序，多键用逗号
SELECT [OrderNo], [CreatedAt] FROM [Order]
ORDER BY [CreatedAt] DESC, [OrderId] DESC;   -- 第二键兜底，避免相同时间乱序
```

**常见写法及其区别**（这几个差别会一路带到专题里）：

```sql
-- 区别 1：方括号与 N 前缀
SELECT [OrderNo] FROM [Order] WHERE [OrderNo] = N'SO-20261221-0001';
-- [Order] 必须包：ORDER 是关键字，不包会被解析成 ORDER BY 而报语法错
-- N'' 表示 Unicode 字符串字面量，与 nvarchar 列匹配；不加 N 会按 varchar 代码页处理，中文可能变问号

-- 区别 2：<> 是标准写法，!= 是 T-SQL 扩展，公司脚本统一用 <>
SELECT [OrderNo] FROM [Order] WHERE [Status] <> 3;

-- 区别 3：= NULL 与 IS NULL（见第 08 节）
SELECT [OrderNo] FROM [Order] WHERE [Remark] IS NULL;      -- 正确
-- SELECT [OrderNo] FROM [Order] WHERE [Remark] = NULL;    -- 恒 UNKNOWN，0 行且不报错

-- 区别 4：分号是语句终止符，公司规范一律写
SELECT 1;
```

> 本讲刻意**不展开** `GROUP BY` / `HAVING` / `JOIN` / `TOP` / `OFFSET` / `DISTINCT` 的完整语法。它们分别对应专题第 13、14、11、15、15、16 节，都属于「在骨架上再挂一层」；先把四子句骨架跑通，再加层才不会乱。

---

## 05. 基础代码示例

下面是一份**完整、可直接执行**的脚本：建两张表 → 插入几行 → 由浅入深查 6 次。用 SSMS 或任意 SQL Server 客户端整段执行即可（SQL Server 2016+）。

```sql
-- ========== 准备：可重复执行 ==========
DROP TABLE IF EXISTS [OrderDetail];
DROP TABLE IF EXISTS [Order];
DROP TABLE IF EXISTS [Customer];
GO

CREATE TABLE [Customer] (
    [CustomerId] INT IDENTITY(1,1) NOT NULL,      -- 引擎发号的自增主键
    [Name]       NVARCHAR(100)     NOT NULL,      -- N 类型，存中文
    [Email]      NVARCHAR(256)     NULL,          -- 允许 NULL
    CONSTRAINT [PK_Customer] PRIMARY KEY ([CustomerId])
);

CREATE TABLE [Order] (
    [OrderId]     INT IDENTITY(1,1) NOT NULL,
    [OrderNo]     NVARCHAR(32)      NOT NULL,
    [CustomerId]  INT               NOT NULL,      -- 外键：指向 Customer
    [TotalAmount] DECIMAL(18,2)     NOT NULL,      -- 精确十进制，金额专用
    [Status]      TINYINT           NOT NULL,      -- 0 待付款 1 已付款 2 已发货 3 已完成
    [IsDeleted]   BIT               NOT NULL,
    [Remark]      NVARCHAR(500)     NULL,
    [CreatedAt]   DATETIME2(3)      NOT NULL,
    CONSTRAINT [PK_Order] PRIMARY KEY ([OrderId]),
    CONSTRAINT [FK_Order_Customer] FOREIGN KEY ([CustomerId])
        REFERENCES [Customer]([CustomerId]) ON DELETE NO ACTION
);
GO

INSERT INTO [Customer] ([Name], [Email]) VALUES
    (N'张三', N'zhang@example.com'),
    (N'李四', NULL),
    (N'王五', N'wang@example.com');

INSERT INTO [Order] ([OrderNo], [CustomerId], [TotalAmount], [Status], [IsDeleted], [Remark], [CreatedAt]) VALUES
    (N'SO-20260105-0001', 1, 268.50, 1, 0, NULL,            '20260105 10:00:00'),
    (N'SO-20260112-0002', 1,  99.00, 0, 0, N'待补发票',      '20260112 09:30:00'),
    (N'SO-20260120-0003', 2, 1290.00, 2, 0, NULL,           '20260120 14:15:00'),
    (N'SO-20260203-0004', 3,  59.00, 3, 1, N'误录已删除',    '20260203 16:40:00'),
    (N'SO-20260210-0005', 2, 320.00, 1, 0, NULL,            '20260210 11:05:00');
GO

-- ========== 查询 1：最简单，看清表里有什么 ==========
SELECT * FROM [Order];
-- * 表示全部列。基础学习可以用；生产禁用（见第 08、09 节）
-- 执行结果：5 行 × 8 列，行顺序不保证（本例通常按聚集键 OrderId，但那只是巧合）

-- ========== 查询 2：只选要看的列 + 起别名 ==========
SELECT [OrderNo] AS 单号,
       [TotalAmount] AS 金额,
       [CreatedAt] AS 下单时间
FROM [Order];
-- 执行结果：5 行 × 3 列，列名显示为中文别名

-- ========== 查询 3：WHERE 筛行 ==========
SELECT [OrderNo], [TotalAmount]
FROM [Order]
WHERE [IsDeleted] = 0;
-- 逐行求值 [IsDeleted] = 0，只留 TRUE 的行
-- 执行结果：4 行（SO-...-0004 被剔除）

-- ========== 查询 4：多条件 + 括号显式定优先级 ==========
SELECT [OrderNo], [Status], [TotalAmount]
FROM [Order]
WHERE [IsDeleted] = 0
  AND ([Status] IN (0, 1) OR [TotalAmount] >= 1000.00);
-- AND 优先级高于 OR，不加括号含义完全不同
-- 执行结果：0001(状态1)、0002(状态0)、0005(状态1)

-- ========== 查询 5：ORDER BY 定序 ==========
SELECT [OrderNo], [CreatedAt], [TotalAmount]
FROM [Order]
WHERE [IsDeleted] = 0
ORDER BY [CreatedAt] DESC, [OrderId] DESC;
-- 执行结果：0005 → 0003 → 0002 → 0001（按时间倒序）

-- ========== 查询 6：WHERE 里用表达式、ORDER BY 里用别名 ==========
SELECT [OrderNo], [TotalAmount] * 0.9 AS 折后金额
FROM [Order]
WHERE [TotalAmount] >= 100.00
ORDER BY 折后金额 DESC;
-- 别名在 ⑤ 产生，⑦ 的 ORDER BY 可以用；若把「折后金额」写进 WHERE 会报 207
-- 执行结果：0003(1161.00) → 0005(288.00) → 0001(241.65)
```

**逐行解释关键代码**：

- `DROP TABLE IF EXISTS` 按「先子表后父表」顺序删，否则外键会挡住（报 3726/547）；`GO` 是客户端的批处理分隔符，把前面的语句一次性发给服务器，不是 SQL 关键字（专题第 2 节）
- `IDENTITY(1,1)` 让引擎在 `INSERT` 时发号，所以 `INSERT` 的列清单里不写 `CustomerId` / `OrderId`；值不能 `UPDATE`，也不保证连续
- `DECIMAL(18,2)` 的 18 是总精度（含小数位）、2 是小数位；金额用 `float` 会有二进制误差，账目对不上
- `INSERT ... VALUES (...), (...)` 是表值构造，一次语句插多行，比多条 `INSERT` 少往返
- `WHERE [IsDeleted] = 0` 是「软删除」的常见过滤，业务上「已删除」的行不参与任何查询
- `ORDER BY [CreatedAt] DESC, [OrderId] DESC` 的第二键是唯一 tie-breaker：时间相同时用主键兜底，保证翻页不重不漏（专题第 15 节深讲）

**为什么这样写**：先建表并插入确定的 5 行，是为了让每条查询的**结果可预期**。学 SQL 最容易卡在「语句跑了但不知道对不对」，有固定数据就能一眼核对。

**多种写法的区别**：`SELECT *` 与列清单（生产只用后者）；`<>` 与 `!=`（公司统一 `<>`）；`AS 别名` 可省略写成 `[Order] o`（多表时不建议省）；`ORDER BY 2` 用列序号（可读性差，公司禁用）。

---

## 06. 进阶示例与实际业务场景

### 6.1 业务需求

「订单列表页」要显示：有效订单（未删除）、指定时间范围内的、可按状态筛选的、金额大的排前面，并给出中文状态文案与「大单/常规/小额」分档，只取前 20 条。这是后端最典型的列表查询。

### 6.2 技术实现思路

1. `FROM [Order]` 定数据源
2. `WHERE` 一次性放完所有行级条件：软删除、半开区间时间、状态 `IN`、单号前缀 `LIKE`
3. `SELECT` 里用 `CASE WHEN` 把数字状态/金额转成文案（表达式在 ⑤ 计算）
4. `ORDER BY` 按金额倒序 + 主键兜底，`TOP (20)` 限定返回行数
5. 所有外部输入用**参数**（`@from`、`@to`、`@status`），不拼字符串

### 6.3 代码实现

```sql
DECLARE @from     DATETIME2(3) = '20260101';
DECLARE @to       DATETIME2(3) = '20260301';   -- 半开区间右边界
DECLARE @statuses TABLE ([Status] TINYINT NOT NULL);
INSERT INTO @statuses ([Status]) VALUES (0), (1), (2);

SELECT TOP (20)
       o.[OrderId],
       o.[OrderNo],
       o.[TotalAmount],
       o.[CreatedAt],
       CASE WHEN o.[Status] = 0 THEN N'待付款'
            WHEN o.[Status] = 1 THEN N'已付款'
            WHEN o.[Status] = 2 THEN N'已发货'
            WHEN o.[Status] = 3 THEN N'已完成'
            ELSE N'未知状态' END AS StatusText,     -- 搜索 CASE，ELSE 明确兜底
       CASE WHEN o.[TotalAmount] >= 1000.00 THEN N'大单'
            WHEN o.[TotalAmount] >= 100.00  THEN N'常规'
            ELSE N'小额' END AS AmountLevel
FROM [Order] AS o
WHERE o.[IsDeleted] = 0
  AND o.[CreatedAt] >= @from AND o.[CreatedAt] < @to   -- 半开区间，含 2 月全天
  AND o.[Status] IN (SELECT [Status] FROM @statuses)   -- 参数化列表，避免超长 IN
  AND o.[OrderNo] LIKE N'SO-2026%'                     -- 前缀匹配，可走索引 Seek
ORDER BY o.[TotalAmount] DESC, o.[OrderId] DESC;       -- 稳定排序
```

### 6.4 完整执行过程

```text
① FROM [Order] AS o                    → 把订单表接入流水线
② WHERE 逐行求值四个条件（AND 连接）
     [IsDeleted]=0        剔掉 0004
     [CreatedAt] 半开区间  留下 1~2 月的 4 行
     [Status] IN 列表     剔掉状态 3
     [OrderNo] 前缀 LIKE  全部命中（前缀匹配可用索引）
⑤ SELECT 计算每个 CASE 表达式，产生 StatusText / AmountLevel 两列
⑦ ORDER BY TotalAmount DESC, OrderId DESC  → 1290.00, 320.00, 268.50, 99.00
⑧ TOP (20)                              → 取前 20 条（本例 4 条全返回）
返回：4 行 × 6 列的结果集，EF Core 会映射成 DTO 交给 Controller
```

**为什么时间用半开区间**：`BETWEEN '20260101' AND '20260228'` 会漏掉 2 月 28 日 00:00 之后的全部数据（`DATETIME2` 带时间部分）。`>= @from AND < @to` 把右边界设成 3 月 1 日，覆盖整个 2 月且不受精度影响——这是公司里日期范围的标准写法。

**分页去哪了**：列表页真正上线要 `OFFSET ... FETCH NEXT ... ROWS ONLY`，属于专题第 15 节；本讲先用 `TOP (20)` 建立「取子集」的概念。

### 6.5 顺带闭合「增删改」最小形状

「SQL 数据库操作」不能只会查，但本讲只给**最小可用形状**，`OUTPUT` / `MERGE` / 事务全留给专题第 6~9、23 节：

```sql
-- 增：列清单不省（加列时不会错位）
INSERT INTO [Order] ([OrderNo], [CustomerId], [TotalAmount], [Status], [IsDeleted], [CreatedAt])
VALUES (N'SO-20260215-0006', 3, 88.00, 0, 0, SYSDATETIME());

-- 改：必须带 WHERE，并用状态条件做乐观并发保护
UPDATE [Order] SET [Status] = 1
WHERE [OrderId] = 6 AND [Status] = 0;
SELECT @@ROWCOUNT AS AffectedRows;   -- 0 = 未命中或状态已变，是明确结果而非异常

-- 删：软删除（公司业务表极少物理删）
UPDATE [Order] SET [IsDeleted] = 1 WHERE [OrderId] = 6;
-- 物理删（有 WHERE、可被外键挡住）：
-- DELETE FROM [Order] WHERE [OrderId] = 6;
```

---

## 07. 完整执行流程

把第 03 节的原理和真实后端链路接起来。注意**不要机械套用不相关步骤**：本知识点不涉及中间件与 Controller 的业务逻辑，链路从「Service 决定查什么」开始。

```text
[浏览器 / 前端请求「订单列表」]
        │
        ▼
[Controller 接收参数] → [Service 把参数整理成 @from / @to / @status]
        │
        ▼
[EF Core：LINQ 表达式树 → 参数化 T-SQL]
        │  例：db.Orders.Where(...).OrderByDescending(...).Take(20)
        │  → SELECT TOP(@p) ... WHERE [CreatedAt] >= @from ...
        ▼
[ADO.NET 连接 / 连接池 → 发送语句与参数值]   ← 参数与 SQL 文本分开传，防注入
        │
        ▼
[SQL Server]
  ① 解析：检查子句位置、括号、分号
  ② 绑定：把 [Order]、[TotalAmount] 绑定到对象 id / 列 id（写错报 207）
  ③ 优化：读统计信息，估行数，选 Seek / Scan / Sort，生成执行计划并缓存
  ④ 执行：算子树逐行产出；WHERE 先过滤，CASE 后计算，ORDER BY 最后定序
        │
        ▼
[结果集（列 + 行）经网络返回]
        │
        ▼
[EF Core 物化成实体 / 投影 DTO] → [Controller 序列化 JSON] → [前端渲染]
```

**两个容易混淆的「顺序」要分开**：上面是**请求处理链路**（谁把语句送到库里），第 03 节的是**单条语句的逻辑执行顺序**（库内部先算哪一层）。面试和排查慢查询时说的是后者，排查「接口为什么没数据」时看的是前者。

**失败发生在哪一段**：语法错在 ①，列名/表名错在 ②，超时/阻塞/死锁 1205 在 ④，网络与序列化问题在返回段。会分段定位，就不会把「报 207」当成「数据库连不上」。

---

## 08. 常见错误与易混淆知识点

### 8.1 初学者最容易犯的六个错（错误代码 vs 正确代码）

**错误 1：`WHERE` 里用 `SELECT` 别名**

```sql
-- 错：报 207「列名 '折后金额' 无效」
SELECT [OrderNo], [TotalAmount] * 0.9 AS 折后金额
FROM [Order] WHERE 折后金额 > 200.00;

-- 正：重复写表达式，或套一层 CTE/派生表在外层过滤
SELECT [OrderNo], [TotalAmount] * 0.9 AS 折后金额
FROM [Order] WHERE [TotalAmount] * 0.9 > 200.00;
```
根因：别名在逻辑顺序 ⑤ 才产生，`WHERE` 在 ②。**为什么不报错说「不能用别名」而说「列名无效」**：绑定阶段（②）根本不认识这个名字，按未知列处理。

**错误 2：用 `= NULL` 判空**

```sql
-- 错：恒为 UNKNOWN，返回 0 行且不报错（最隐蔽）
SELECT [OrderNo] FROM [Order] WHERE [Remark] = NULL;

-- 正
SELECT [OrderNo] FROM [Order] WHERE [Remark] IS NULL;
```
根因：NULL 是「未知」，三值逻辑下任何与 NULL 的比较都得 `UNKNOWN`，而 `WHERE` 只留 `TRUE`。用 `IS NULL` / `IS NOT NULL` 是唯一正确写法（专题第 32 节）。

**错误 3：`BETWEEN` 漏掉日期边界**

```sql
-- 错：漏掉 1/31 00:00:00.003 之后的所有数据
WHERE [CreatedAt] BETWEEN '20260101' AND '20260131';
-- 正：半开区间
WHERE [CreatedAt] >= '20260101' AND [CreatedAt] < '20260201';
```

**错误 4：以为没有 `ORDER BY` 也有顺序**

```sql
-- 错：结果「看起来」按 OrderId，但无任何保证；加了索引或并行度就变
SELECT [OrderNo] FROM [Order] WHERE [IsDeleted] = 0;
-- 正：显式定序 + 唯一兜底键
SELECT [OrderNo] FROM [Order] WHERE [IsDeleted] = 0
ORDER BY [CreatedAt] DESC, [OrderId] DESC;
```

**错误 5：`AND` / `OR` 不加括号**

```sql
-- 错：AND 优先级更高，实际含义变成「状态 0 且未删」或「金额≥1000（含已删）」
WHERE [IsDeleted] = 0 AND [Status] = 0 OR [TotalAmount] >= 1000.00;
-- 正：括号显式表达业务意图
WHERE [IsDeleted] = 0 AND ([Status] = 0 OR [TotalAmount] >= 1000.00);
```

**错误 6：`UPDATE` / `DELETE` 忘写 `WHERE`**

```sql
-- 错：全表更新，事故级写法
UPDATE [Order] SET [Status] = 3;
-- 正：先用相同条件 SELECT COUNT(*) 核对，再包事务执行
BEGIN TRAN;
UPDATE [Order] SET [Status] = 3 WHERE [OrderId] = 6 AND [Status] = 0;
SELECT @@ROWCOUNT AS AffectedRows;   -- 确认是 1 再 COMMIT，否则 ROLLBACK
COMMIT;
```

### 8.2 容易混淆的概念对比

| 容易混 | 实际区别 |
|---|---|
| `WHERE` vs `HAVING` | 都过滤，但 `WHERE` 过滤分组前的**行**，`HAVING` 过滤分组后的**组**；本讲不涉及，专题第 14 节 |
| `SELECT *` vs 列清单 | 前者依赖物理列顺序、多传无用列、可能阻碍覆盖索引；生产一律列清单 |
| `ORDER BY` vs 索引顺序 | 索引决定「怎么找得快」，只有 `ORDER BY` 决定「返回顺序有保证」 |
| `=` 与 `LIKE` | `=` 精确比较（受排序规则影响），`LIKE` 模式匹配；`'SO-2026%'` 前缀可走索引，`'%0001'` 前导通配必然全表扫 |
| `GO` vs `;` | `GO` 是客户端批处理分隔符（引擎不认识），`;` 是语句终止符（引擎认识） |
| `[]` vs `N''` | `[]` 包标识符（表名/列名），`N''` 标记 Unicode 字符串字面量 |
| `DELETE` vs `TRUNCATE` vs `DROP` | 逐行可回滚带日志 / 页释放重置 IDENTITY / 删对象本身，专题第 8 节 |

### 8.3 实际开发中的注意事项

- 报错号是**明确的失败结果**，不是「数据库炸了」：207 列名无效、147 聚合不该在 `WHERE`、515 缺 `NOT NULL` 值、2627 唯一冲突、547 外键/CHECK 冲突、8152 字符串超长。看到号就能定位到上面链路的某一段
- 查询「返回 0 行」是**正常结果**（条件没命中），不等于语句失败；`@@ROWCOUNT = 0` 同理，业务上要给出明确提示而不是抛异常兜底
- 不要把「上次执行是这个顺序 / 这次只查了 0.1 秒」当保证，数据量和统计信息变了优化器会换计划

---

## 09. 真实项目最佳实践

### 9.1 推荐 / 不推荐

| 推荐 | 不推荐 | 原因 |
|---|---|---|
| 显式列清单 | `SELECT *` | 加列不改变结果形状，减少网络传输，能被覆盖索引满足 |
| 参数化（`@from` / `@kw`） | 字符串拼接 `"... WHERE OrderNo = '" + kw + "'"` | 防 SQL 注入；参数与文本分开传，计划可复用 |
| `N'中文'`、`[Order]`、每句 `;` | 裸 `'中文'`、裸 `Order`、省略分号 | 匹配 `nvarchar`、避开关键字、符合现代规范 |
| 半开区间 `>= @from AND < @to` | `BETWEEN` 日期 | 不受时间精度与 `DATEFORMAT` 影响 |
| `ORDER BY ... , 主键` | 只按可能重复的列排序 | 稳定排序，翻页不重不漏 |
| 条件放 `WHERE` 尽早过滤 | 把行级条件下放到更后面的层 | 越少行进入后续计算越省 |
| 事务 + `@@ROWCOUNT` 核对后再改 | 直接跑 `UPDATE` 凭感觉 | 可回滚、影响行数可审查 |

### 9.2 基础学习写法 vs 生产项目写法

```sql
-- 基础学习写法（本讲用，便于聚焦骨架）
SELECT * FROM [Order] WHERE [Status] = 1;

-- 生产项目写法：列清单 + 别名 + 参数 + 软删除 + 稳定排序 + 分页
DECLARE @status TINYINT = 1, @pageSize INT = 20, @pageIndex INT = 0;
SELECT o.[OrderId], o.[OrderNo], o.[TotalAmount], o.[CreatedAt]
FROM [Order] AS o
WHERE o.[IsDeleted] = 0 AND o.[Status] = @status
ORDER BY o.[CreatedAt] DESC, o.[OrderId] DESC
OFFSET @pageIndex * @pageSize ROWS FETCH NEXT @pageSize ROWS ONLY;
```
差别不在「高级语法」，而在**每一处都把不确定性收掉**：列固定、值参数化、软删除必带、顺序有保证、行数有上限。这正是公司代码评审会逐条看的东西。

### 9.3 代码组织建议

- 一个查询一个意图，长语句按子句换行并对齐关键字，关键条件写 `-- 注释` 说明业务口径（如「半开区间含 2 月全天」）
- 公司脚本要求**可重复执行**：建表前 `DROP ... IF EXISTS`、发布脚本用 `CREATE OR ALTER`（专题第 5 节）
- 复杂查询先用 CTE 分层（专题第 20 节），别把五层子查询塞进一个 `WHERE`
- 业务规则（哪些状态算有效、金额怎么分档）应先在业务定义里说清，不靠 SQL 里硬编码猜；本讲示例中的状态含义仅为教学示例

### 9.4 性能与安全注意事项

- **SARGable 直觉版**：让列「裸着」和参数比较。列上套函数（`YEAR([CreatedAt])`）、隐式类型转换（`nvarchar` 列比 `int`）、前导通配 `LIKE '%x'` 都会让索引失效（专题第 30 节）
- **前缀匹配** `LIKE N'SO-2026%'` 可用索引 Seek；高频的「包含」搜索应改用全文检索，不是加 `DISTINCT` 硬扛
- **安全**：所有外部输入参数化；`EXEC()` 拼动态 SQL 需要 `QUOTENAME` / `sp_executesql`（专题第 25 节），本阶段不要碰
- **不过早引入复杂架构**：现在不要考虑分区、列存储索引、读写分离、`WITH (NOLOCK)` 脏读提示。这些是数据量上来之后由执行计划证据驱动的决定

### 9.5 什么场景该用 / 不该用

- **该用**：任何「从关系库取数据」的场景，包括列表、详情、统计、校验存在性、导出
- **不该用**：把业务规则全塞进一条巨型 SQL（可维护性差，规则应在 Service 层）；用 `SELECT` 做循环式的逐行处理（应改集合写法）；用查询结果当「锁」或流程控制（应用状态机另有职责）

---

## 10. 动手实战

### 10.1 业务需求

你是订单模块的后端新人，需要交付一份**「客户一月订单核对脚本」**：给定客户「张三」，查出他 2026 年 1 月的所有有效订单，按金额从大到小展示，并标出「大单/常规/小额」；再统计共几单、合计金额多少。做完后，把其中状态为「待付款」的订单改成「已付款」，并确认只改了预期的行。

### 10.2 需要完成的功能

1. 一个只读查询：客户名关联 + 时间范围 + 软删除过滤 + 排序 + 分档
2. 一个统计查询：单数与合计金额
3. 一个带 `WHERE` 和 `@@ROWCOUNT` 核对的更新
4. 全部条件使用参数，不拼接字符串

### 10.3 项目环境和准备工作

- 环境：任意 SQL Server 实例 + SSMS / Azure Data Studio / `sqlcmd`（SQL Server 2016+ 即可）
- 准备：先整段执行第 05 节的「准备 + 插入数据」脚本，得到确定的 3 个客户、5 张订单
- 确认数据就绪：`SELECT COUNT(*) FROM [Order];` 应返回 5；`SELECT COUNT(*) FROM [Customer];` 应返回 3
- 不需要建 C# 项目、不需要 EF Core，本练习只在数据库客户端里完成

### 10.4 按步骤逐步实现

**步骤 1**：先只做「按客户名查订单」，用 `JOIN` 把 `Customer` 和 `Order` 连起来（若还没学 `JOIN`，可先查出 `CustomerId` 再用变量，两种做法都接受，重点是理解「先定数据源」）：

```sql
-- 提示：先看看这两张表靠哪一列关联
SELECT c.[CustomerId], c.[Name] FROM [Customer] AS c WHERE c.[Name] = N'张三';
```

**步骤 2**：在步骤 1 基础上加时间半开区间、`[IsDeleted] = 0`，并显式写列清单。

**步骤 3**：加 `CASE WHEN` 分档与 `ORDER BY [TotalAmount] DESC, [OrderId] DESC`。

**步骤 4**：另写一条统计查询，用 `COUNT(*)` 与 `SUM([TotalAmount])`，注意空结果时 `SUM` 返回 NULL 而不是 0。

**步骤 5**：写更新。先 `BEGIN TRAN`，用与查询相同的条件 `SELECT COUNT(*)` 核对预期行数，再 `UPDATE ... WHERE [Status] = 0 AND ...`，紧跟 `SELECT @@ROWCOUNT`，数字对得上才 `COMMIT`，否则 `ROLLBACK`。

### 10.5 预期运行结果

- 步骤 3 的查询：张三在 1 月有 2 张有效订单（`SO-20260105-0001` 268.50、`SO-20260112-0002` 99.00），按金额倒序为 0001 在前；分档分别是「常规」「小额」
- 步骤 4 的统计：2 单，合计 367.50
- 步骤 5：`@@ROWCOUNT` 应为 1（只有 0002 状态为 0）；改完再跑步骤 3，分档与排序不变

### 10.6 验证方法

1. 每条语句单独执行，核对返回行数与上面预期一致——**行数对不上先查 `WHERE` 的每个条件，不要急着改 `SELECT`**
2. `SELECT [OrderId], [Status], [IsDeleted] FROM [Order] ORDER BY [OrderId];` 确认只有目标行状态变化，`IsDeleted` 全表未被误改
3. 把 `@from` / `@to` 改成 `'20260201'` / `'20260301'` 再跑一次，验证参数确实生效、结果随之变化
4. 若出现 207 / 147 / 515 等报错，按第 08 节的表定位到「链路的哪一段」，记录错误号与你的解释

---

## 11. 课后练习与能力检验

> 先给出题目，**不要立即展示答案**。把你的答案（SQL 脚本 + 简短思路）提交给我，我会逐条检查代码和思路、指出具体问题、解释错误原因、给出改进方案，并判断是否真正掌握；没理解的地方我会换一种表达方式重新讲解并增加示例。

**基础题（检验概念与基础语法）**
1. 写出 `SELECT` 语句的书写顺序，以及对应的逻辑执行顺序，并说明为什么 `WHERE` 里不能用 `SELECT` 别名、`ORDER BY` 里却可以。
2. 写出四条「判空 / 日期范围 / 排序 / 多条件优先级」的正确写法，并各配一条对应的错误写法。
3. 解释 `GO`、`;`、`[Order]`、`N''` 分别由谁识别、各挡住什么问题。

**理解题（检验是否真正理解原理）**
4. 为什么说 SQL 是声明式语言？「同一条语句，加个索引就变快」说明了优化器的什么职责？
5. 一句 `SELECT ... FROM [Order] WHERE ...` 没有 `ORDER BY`，两次执行顺序不同，是不是数据库 bug？请从关系模型的性质解释。
6. `WHERE [Remark] = NULL` 返回 0 行但不报错，而 `WHERE 折后金额 > 200` 报 207。两者失败机制有何不同（提示：分别发生在执行链路的哪一段）？

**实战题（检验能否独立应用）**
7. 在第 05 节的数据上，写一个「订单列表」查询：有效订单、状态在 `(1,2)` 内、单号以 `SO-2026` 开头、按金额倒序且稳定、只返回前 3 条，并把状态转成中文文案。所有外部值用参数。
8. 把第 10 节实战里的 `UPDATE` 改成「先把待付款订单软删除再恢复」的两步写法，要求每一步都能用 `@@ROWCOUNT` 核对出明确结果，并说明如果中途失败会留下什么状态、怎么回滚。
9. 打开配套专题，找出 `HAVING`（第 14 节）与 `OFFSET FETCH`（第 15 节）分别挂在骨架的哪个位置、在逻辑执行顺序的第几层，用本讲的步骤图格式画出来。

---

## 12. 知识点总结

### 12.1 核心概念总结

`SELECT` 查询是**声明式**的：你用固定位置的子句描述「从哪张表、留哪些行、按什么顺序、返回哪些列」，数据库优化器决定物理访问路径。书写顺序不等于逻辑执行顺序（`SELECT` 最先写、几乎最后算），这一条能解释初学者大半的报错与怪现象。

### 12.2 最重要的知识点

1. 逻辑执行顺序 `FROM → WHERE → GROUP BY → HAVING → SELECT → DISTINCT → ORDER BY → TOP/OFFSET`
2. 行无序是关系模型的性质，`ORDER BY` 是唯一顺序保证，且要加唯一兜底键
3. NULL 用 `IS NULL` 判；三值逻辑下 `UNKNOWN` 不留下
4. 日期范围用半开区间，条件放 `WHERE` 尽早过滤
5. 外部输入一律参数化，生产一律显式列清单

### 12.3 必须记住的语法或 API

```sql
SELECT 列清单 FROM 表名 [AS 别名] WHERE 谓词 ORDER BY 列 [ASC|DESC], ...;
-- AS 别名 / IN / AND / OR / NOT / IS NULL / LIKE '前缀%' / CASE WHEN ... END
-- <> / DECIMAL(18,2) / N'' / [] / ; / GO / @@ROWCOUNT
-- INSERT INTO 表 (列清单) VALUES (...); UPDATE 表 SET ... WHERE ...; DELETE FROM 表 WHERE ...;
```

### 12.4 实际开发中的应用场景

订单列表与详情、下拉选项、导出与报表、数据核对脚本、EF Core 生成的参数化查询、发布脚本里的只读验证。凡是「从关系库取数据」，都是这条骨架加子句。

### 12.5 与其他知识点的关联

- **本专题内部**：`JOIN`（11）→ `GROUP BY`/`HAVING`（13/14）→ 分页（15）→ 集合运算（16）→ 表达式与转换（17/18）→ CTE/窗口函数（20/21）→ 事务与原理（23/28~34）→ 综合链路（35~38）
- **与 C# / EF Core**：LINQ 的 `Where` / `OrderBy` / `Select` / `Take` 一一对应到本讲四个子句；`net10.0` 项目里最终由 EF Core 翻译成参数化 T-SQL
- **与表设计的关系**：本讲默认「表已经建好、列已经定好」，只管怎么查；「这张表为什么这样建、列和约束从哪来」属于建模那一侧的知识，两边通过 `FROM` 后面的表名和 `WHERE` 后面的列名衔接

### 12.6 学完应达到的能力

能用自己的话解释声明式与逻辑执行顺序；看懂并写出单表查询与最小增删改；判断某个条件该放 `WHERE` 还是更后面的层；看到 207 / 147 / 515 能定位到链路哪一段；在公司代码里认出列清单、参数化、半开区间、稳定排序这些写法并说出理由。

### 12.7 知识掌握检查清单

- [ ] 能默画书写顺序与逻辑执行顺序两张图
- [ ] 能解释「`WHERE` 不能用别名、`ORDER BY` 可以」而不需要背结论
- [ ] 能独立写出带 `AND`/`OR` 括号、半开区间、`IS NULL`、稳定排序的列表查询
- [ ] 能说明 `SELECT *`、字符串拼接、`BETWEEN` 日期、无 `ORDER BY` 各自的风险
- [ ] 能用 `@@ROWCOUNT` 核对 `UPDATE` 影响行数，并区分「0 行」与「语句失败」
- [ ] 能把报错号映射到解析/绑定/优化/执行四段之一
- [ ] 完成第 10 节实战并核对出 2 单 / 367.50 / `@@ROWCOUNT = 1`
- [ ] 能说出配套专题中至少 3 个关键字该挂在骨架哪个位置


```sql
USE [EFCoreDiagnostic];
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* ===== 0. 配置区：执行前必须对照 EF Core 枚举 / Customer 表结构确认 ===== */
DECLARE @CustomerName   nvarchar(64)  = N'张三';
DECLARE @MonthStart     datetime2(3)  = '2026-01-01';
DECLARE @MonthEnd       datetime2(3)  = '2026-02-01';  -- 半开区间上界，不含
DECLARE @Status_Pending tinyint       = 0;   -- 待付款
DECLARE @Status_Paid    tinyint       = 1;   -- 已付款
DECLARE @Status_Cancel  tinyint       = 4;   -- 已取消（有效订单排除项）
DECLARE @Status_Refund  tinyint       = 5;   -- 已退款（有效订单排除项）
DECLARE @BigLine        decimal(18,2) = 1000.00;  -- >= 视为「大单」
DECLARE @SmallLine      decimal(18,2) = 200.00;   -- <  视为「小额」

/* ===== 1. 按姓名解析客户：不硬编码 CustomerId，同名则停下 ===== */
DECLARE @CustomerIds TABLE ([CustomerId] int PRIMARY KEY);
INSERT INTO @CustomerIds([CustomerId])
SELECT [CustomerId] FROM [dbo].[Customer] WHERE [CustomerName] = @CustomerName;

IF (SELECT COUNT(*) FROM @CustomerIds) = 0
BEGIN THROW 50001, N'未找到该客户，请确认 Customer 表姓名列名。', 1; END;
IF (SELECT COUNT(*) FROM @CustomerIds) > 1
BEGIN THROW 50002, N'存在同名客户，请先人工确认 CustomerId 再执行更新段。', 1; END;

/* ===== 2. 明细：有效订单、金额降序、分档 + 汇总 ===== */
SELECT O.[OrderId], O.[OrderNo], C.[CustomerId], O.[CreatedAt],
       O.[TotalAmount], O.[Status],
       CASE WHEN O.[TotalAmount] >= @BigLine   THEN N'大单'
            WHEN O.[TotalAmount] <  @SmallLine THEN N'小额'
            ELSE N'常规' END AS [金额分档],
       COUNT(*) OVER()             AS [共几单],
       SUM(O.[TotalAmount]) OVER() AS [合计金额]
FROM [dbo].[Order] AS O
INNER JOIN @CustomerIds AS C ON C.[CustomerId] = O.[CustomerId]
WHERE O.[IsDeleted] = 0
  AND O.[Status] NOT IN (@Status_Cancel, @Status_Refund)
  AND O.[CreatedAt] >= @MonthStart AND O.[CreatedAt] < @MonthEnd
ORDER BY O.[TotalAmount] DESC, O.[OrderId] ASC;

/* ===== 3. 独立汇总行（便于贴进核对单） ===== */
SELECT COUNT(*) AS [共几单], SUM(O.[TotalAmount]) AS [合计金额]
FROM [dbo].[Order] AS O
INNER JOIN @CustomerIds AS C ON C.[CustomerId] = O.[CustomerId]
WHERE O.[IsDeleted] = 0
  AND O.[Status] NOT IN (@Status_Cancel, @Status_Refund)
  AND O.[CreatedAt] >= @MonthStart AND O.[CreatedAt] < @MonthEnd;

/* ===== 4. 待更新行快照 = 预期集合 ===== */
DECLARE @Expected TABLE ([OrderId] int PRIMARY KEY, [OrderNo] nvarchar(32), [TotalAmount] decimal(18,2));
INSERT INTO @Expected([OrderId],[OrderNo],[TotalAmount])
SELECT [OrderId], [OrderNo], [TotalAmount] FROM [dbo].[Order]
WHERE [IsDeleted] = 0
  AND [CustomerId] IN (SELECT [CustomerId] FROM @CustomerIds)
  AND [CreatedAt] >= @MonthStart AND [CreatedAt] < @MonthEnd
  AND [Status] = @Status_Pending;
SELECT * , N'待付款→已付款' AS [预期变更] FROM @Expected;

/* ===== 5. 事务更新 + 四重校验，不符即回滚 ===== */
DECLARE @Changed TABLE ([OrderId] int, [OldStatus] tinyint, [NewStatus] tinyint);
DECLARE @ExpectedCount int = (SELECT COUNT(*) FROM @Expected);
DECLARE @ChangedCount  int, @Unexpected int;
IF @ExpectedCount = 0 PRINT N'提示：本次没有待付款的有效订单，UPDATE 将影响 0 行。';

BEGIN TRY
    BEGIN TRAN;
    UPDATE [dbo].[Order]
    SET [Status] = @Status_Paid
    OUTPUT deleted.[OrderId], deleted.[Status], inserted.[Status] INTO @Changed
    WHERE [IsDeleted] = 0
      AND [CustomerId] IN (SELECT [CustomerId] FROM @CustomerIds)
      AND [CreatedAt] >= @MonthStart AND [CreatedAt] < @MonthEnd
      AND [Status] = @Status_Pending
      AND [OrderId] IN (SELECT [OrderId] FROM @Expected);  -- 硬约束：只能命中快照里的行
    SET @ChangedCount = @@ROWCOUNT;

    -- 校验1/2/3：条数一致、无预期外的行、旧值与新值符合预期
    SELECT @Unexpected = COUNT(*) FROM @Changed AS X
    WHERE X.[OldStatus] <> @Status_Pending OR X.[NewStatus] <> @Status_Paid
       OR NOT EXISTS (SELECT 1 FROM @Expected AS E WHERE E.[OrderId] = X.[OrderId]);
    IF @ChangedCount <> @ExpectedCount OR @Unexpected > 0
    BEGIN THROW 50003, N'更新行数或内容与预期不符，已回滚。', 1; END;

    -- 校验4：该客户一月有效订单中已无待付款
    IF EXISTS (SELECT 1 FROM [dbo].[Order]
               WHERE [IsDeleted] = 0
                 AND [CustomerId] IN (SELECT [CustomerId] FROM @CustomerIds)
                 AND [CreatedAt] >= @MonthStart AND [CreatedAt] < @MonthEnd
                 AND [Status] = @Status_Pending)
    BEGIN THROW 50004, N'仍存在待付款订单，已回滚。', 1; END;
    COMMIT;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK;
    THROW;
END CATCH;

/* ===== 6. 变更审计 & 事后复查 ===== */
SELECT [OrderId], [OldStatus], [NewStatus] FROM @Changed ORDER BY [OrderId];  -- 表变量不受回滚影响（回滚时仅表示尝试变更的行）
SELECT [Status], COUNT(*) AS [订单数] FROM [dbo].[Order]
WHERE [OrderId] IN (SELECT [OrderId] FROM @Changed)
GROUP BY [Status];   -- 应只剩「已付款」一种状态
```


> 下一步：以上打勾后，进入 `专题-SQL数据库操作与关键字详解.md`，从第 1 节「一条 SQL 语句的骨架」开始，按节推进；遇到卡住的关键字，回到本讲第 03 节的顺序图定位它属于哪一层。
