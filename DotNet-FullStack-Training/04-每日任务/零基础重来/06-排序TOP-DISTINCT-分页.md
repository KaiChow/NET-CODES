# 06 · 排序、去重、分页：给结果定形状

> 7 块结构见 `00-课程标准与读法.md`。前置：`04`、`05`。

## 1 是什么

| 运算 | 定义 | 作用 |
|---|---|---|
| `ORDER BY` | 对**结果集**按列排序 | 决定行的先后顺序（唯一手段） |
| `TOP n` | 只返回前 n 行 | 限制行数 |
| `DISTINCT` | 从结果中**去掉重复行**（整行重复才去掉） | 去重 |
| `OFFSET … FETCH` | 跳过 n 行再取 m 行 | 分页 |

**明确不是什么**：
- `ORDER BY` **不是**改变表里数据的物理顺序，表仍是集合、无序；它只给这一次查询的结果排序。
- `TOP` 不写 `ORDER BY` 时，**取哪 n 行没有保证**。
- `DISTINCT` **不是**「按某列分组」，那是 `GROUP BY`（第 10 课）；它是对 `SELECT` 出来的整行去重。
- 分页不是 `WHERE` 能做的事：`WHERE` 管「留哪些行」，`OFFSET FETCH` 管「从第几行开始给」。

## 2 语法规范

```sql
SELECT [ ALL | DISTINCT ] [ TOP (n) [ PERCENT ] [ WITH TIES ] ] 列清单
FROM   表名
[ WHERE 谓词 ]
[ ORDER BY 列 [ ASC | DESC ] [, ...] ]
[ OFFSET n ROWS FETCH NEXT m ROWS ONLY ] ;
```

- `ASC` 升序（默认）、`DESC` 降序；多个列逗号隔开，先按第一个排、相同再按第二个。
- `ORDER BY` **可以用 `SELECT` 里起的别名**；`WHERE` 不行（逻辑处理顺序，第 04 课）。
- `OFFSET … FETCH` **必须有 `ORDER BY`**；`OFFSET` 可单独写，`FETCH` 不能单独写。
- `DISTINCT` 作用于 `SELECT` 的**整个列清单**；`ALL` 是默认（不去重）。
- `TOP` 与 `OFFSET FETCH` 在同一条语句里不能同时用。
- SQL Server 升序时 **NULL 排在最前**。

## 3 为什么这样设计

**① 为什么表无序**：关系是集合（第 01 课）。优化器可以并行扫描、走不同索引、用不同连接算法，返回顺序是执行路径的副产品。**只有 `ORDER BY` 构成顺序保证**，这对分页、导出对账尤其要命。

**② 为什么别名在 `ORDER BY` 能用、`WHERE` 不能用**：逻辑处理顺序 `FROM` → `WHERE` → `SELECT`（起别名）→ `ORDER BY`。`WHERE` 时别名还没出生（报 **207**），`ORDER BY` 时已出生。

**③ 为什么 `DISTINCT` 会慢**：数据库要对结果做一次排序或哈希来识别重复行；先用 `WHERE` 缩小范围，或改用 `GROUP BY` / `EXISTS`。

**④ 为什么分页必须配 `ORDER BY`**：没有稳定顺序，「第 2 页」在不同次执行里可能重复行或漏行。`OFFSET` 是按排序后的位置跳过的。

**⑤ 为什么 `OFFSET` 深分页慢**：数据库仍要扫描并跳过前面所有行；页码很大时改用「键值续传」（`WHERE 上一页最后的主键 < … ORDER BY …`）。

## 4 怎么用

**决策表**：

| 需求 | 写什么 |
|---|---|
| 结果要稳定顺序 | `ORDER BY 列`，**加唯一列兜底**（如 `, [ProductId]`），避免并列时随机 |
| 只要前 n 名 | `TOP n` + `ORDER BY` |
| 看某列有哪些取值 | `SELECT DISTINCT 列` |
| 第 k 页、每页 m 条 | `ORDER BY … OFFSET (k-1)*m ROWS FETCH NEXT m ROWS ONLY` |
| 只要「有没有」 | 第 12 课 `EXISTS` / `TOP 1`，别先取全部 |
| 按组统计 | 第 10 课 `GROUP BY`，**不是** `DISTINCT` |

**固定步骤**：① `WHERE` 缩小范围 → ② `ORDER BY` 定顺序（含唯一列兜底）→ ③ 套 `TOP` 或 `OFFSET FETCH` → ④ 猜行数验证。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName], [Price] FROM [dbo].[Product] ORDER BY [Price] DESC;
SELECT TOP 3 [ProductName], [Price] FROM [dbo].[Product] ORDER BY [Price] DESC;
SELECT DISTINCT [CategoryId] FROM [dbo].[Product];
SELECT [ProductName], [Price] FROM [dbo].[Product] ORDER BY [ProductId]
OFFSET 3 ROWS FETCH NEXT 3 ROWS ONLY;
```

**先猜**：第一条最贵/最便宜是什么？第二条是哪 3 个？第三条几个值？最后一条是哪些？

**对答案**：

- 第一条 **14 行**：最贵 `显示器 27寸` 1299.00，最便宜 `数据线` 25.00。
- 第二条：**显示器 27寸(1299.00)、未上架样品(999.00)、机械键盘 Pro(599.00)**。
- 第三条：**4 个值** `1`、`2`、`3`、`NULL` —— `DISTINCT` 把 NULL 也当成一个值保留。
- 第四条：**降噪耳机、C# 入门书、SQL 必知必会**（ProductId 4、5、6）。

两个补充实验：

```sql
SELECT [CategoryId], [ProductName] FROM [dbo].[Product] ORDER BY [CategoryId];
```

SQL Server 升序时 **NULL 排在最前**。不想让 NULL 冒头，先 `WHERE [CategoryId] IS NOT NULL`。

```sql
SELECT [Price] AS [价格] FROM [dbo].[Product] ORDER BY [价格] DESC;   -- 能跑
SELECT [Price] AS [价格] FROM [dbo].[Product] WHERE [价格] >= 100;     -- 报 207
```

别名在 `ORDER BY` 生效、在 `WHERE` 还没出生 —— 第 3 块执行顺序的直接证据。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `TOP 3` 不写 `ORDER BY` | **能跑，但哪 3 行不保证**；必须加 `ORDER BY` |
| `ORDER BY` 有并列值且无唯一列兜底 | 并列行之间顺序随机，分页可能重复/漏行；加 `, [ProductId]` |
| `WHERE` 里用 `SELECT` 别名 | 报 **207**；换回真实列名 |
| `OFFSET` 没配 `ORDER BY` | 语法错误 |
| `DISTINCT` 用于多列 | 按**整行**去重，不是按第一列 |
| `DISTINCT` 的查询里 `ORDER BY` 用了不在列清单的列 | 不允许；排序列必须出现在结果里 |
| `OFFSET 1000 ROWS` 深分页 | 能跑但慢，要扫过并丢弃前 1000 行 |
| `TOP` 与 `OFFSET FETCH` 同时写 | 语法错误，二选一 |
| `ORDER BY nvarchar` 中文 | 按排序规则（collation）而非笔画/拼音，别假设顺序 |

## 7 练习与对照

**①** 查价格最低的 3 个商品名和价格：

```sql
SELECT TOP 3 [ProductName], [Price] FROM [dbo].[Product] ORDER BY [Price] ASC;
```

答案：**数据线(25.00)、编程笔记本(39.90)、绿茶(45.00)**。

**②** 不执行，说出下面两句各返回什么：

```sql
SELECT DISTINCT [IsActive] FROM [dbo].[Product];
SELECT COUNT(DISTINCT [CategoryId]) FROM [dbo].[Product];
```

答案：第一句 **2 行**（0、1）；第二句 **3**（1、2、3，NULL 不计入 `COUNT(列)`，第 07、10 课）。

**③** 判断：「表里的行本来就有顺序，所以 `TOP 3` 取的是最早插入的 3 行」对吗？答案：**错**。表是集合无序，要 `ORDER BY [ProductId]` 才是插入顺序的近似（自增 ID 递增）。

**卡住了回头看**：`01`（集合无序）、`04`（逻辑处理顺序、别名 207）、`05`（`IS NOT NULL`）、`03`（14 行基线）。

**下一课**：`07-NULL与三值逻辑.md`
