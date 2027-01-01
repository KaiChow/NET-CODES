# 09 · CASE WHEN：条件表达式，给每行贴标签

> 7 块结构见 `00-课程标准与读法.md`。前置：`04`、`05`、`08`。

## 1 是什么

**`CASE` 是表达式（expression），不是语句**：它对每一行求值，**返回单一一个值**。因为它能返回一个值，所以可以出现在任何允许放值的地方 —— `SELECT` 列表、`WHERE`、`ORDER BY`、`GROUP BY`、`HAVING`、`UPDATE SET`。

两种形式：

| 形式 | 骨架 | 适用 |
|---|---|---|
| **搜索式 CASE**（本课重点） | `CASE WHEN 谓词 THEN 值 … ELSE 值 END` | 条件带范围、多列、复杂判断 |
| **简单 CASE** | `CASE 列 WHEN 值1 THEN 结果1 … ELSE 结果 END` | 只做「列等于某值」的翻译 |

**明确不是什么**：`CASE` **不是**流程控制语句（T-SQL 的流程控制是 `IF` / `WHILE`，属存储过程，第 22 课）；**不改表里数据**；**不是** `WHERE`（它不筛行，只给留下的行算一个值）。

## 2 语法规范

```sql
CASE WHEN 谓词1 THEN 值1
     WHEN 谓词2 THEN 值2
     [ ELSE 值3 ]
END [ AS 别名 ]
```

- **从上往下判断，第一个成立的就返回，后面不再看**（短路）。
- 不写 `ELSE`，所有条件都不成立时返回 **NULL**。
- 所有 `THEN` / `ELSE` 的值**类型必须兼容**，数据库按类型优先级选一个结果类型。
- `CASE` 可以嵌套，也能放进聚合函数里做「条件聚合」：`SUM(CASE WHEN … THEN 1 ELSE 0 END)`。
- `GROUP BY` 里要用 `CASE`，得把**整段表达式**原样抄一遍（不能只写别名，第 10 课）。
- `CASE` 的别名**不能写进同一层 `WHERE`**（别名在 `SELECT` 阶段才产生，第 04、06 课），但能写进 `ORDER BY`。

## 3 为什么这样设计

**① 为什么是表达式而不是 `if` 语句**：SQL 是声明式，一条查询描述「结果集长什么样」，没有「先执行这句再执行那句」的流程。条件逻辑因此必须做成能返回值的表达式，才能嵌进 `SELECT` / `WHERE` / `ORDER BY`。

**② 为什么条件顺序决定结果**：短路求值。`WHEN [Price] >= 100` 写在 `WHEN [Price] >= 1000` 前面，1299 也会被第一个条件接住，`>= 1000` 永远轮不到。**规则：范围窄的、特殊的放前面**。

**③ 为什么所有分支类型要兼容**：结果的每一列必须有**单一数据类型**。分支一个返回 `nvarchar`、一个返回 `int`，数据库只能做隐式转换，可能报错或得到意外值。

**④ 为什么 `CASE` 能做「条件聚合」**：先给每行算 0/1 或金额，再用 `SUM` 压成一行，等于把 `WHERE` 的条件搬进了聚合内部 —— 多层筛选可以一次扫描算出多个指标。

**⑤ 为什么别名不能进同层 `WHERE`**：逻辑处理顺序 `WHERE` → `SELECT`（第 04 课）。想按 `CASE` 结果筛，用第 16 课 CTE 或第 12 课派生表包一层。

## 4 怎么用

**决策表**：

| 需求 | 写什么 |
|---|---|
| 按数值分档（大单/常规/小额） | 搜索式 `CASE`，阈值从大到小 |
| 把状态码翻译成文字 | 简单 `CASE [Status] WHEN 1 THEN N'已付款' …` |
| 自定义排序顺序 | `ORDER BY CASE WHEN … THEN 0 ELSE 1 END` |
| 一次扫描算多个指标 | `SUM(CASE WHEN … THEN 1 ELSE 0 END)` |
| 按 `CASE` 结果分组 | `GROUP BY` 里原样重复整段表达式 |
| 更新时按条件给不同值 | `UPDATE … SET [Status] = CASE WHEN … THEN … END` |

**固定步骤**：① 列出互斥条件并按「特殊→一般」排序 → ② 确认每个分支返回同一类型 → ③ 写 `ELSE` 兜底（别依赖隐式 NULL）→ ④ 猜各档数量并验证总和等于总行数。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName], [Price],
       CASE WHEN [Price] >= 1000 THEN N'高价'
            WHEN [Price] >= 100  THEN N'中价'
            ELSE N'低价' END AS [价位]
FROM [dbo].[Product]
ORDER BY [Price] DESC;
```

**先猜**：三个价位各几个？`未上架样品`（999.00）贴什么？

**对答案**：

- 高价（`>= 1000`）**1** 个：显示器 27寸 1299。`未上架样品` 999 差 1 块，落到中价。
- 中价（`>= 100` 且 `< 1000`）**7** 个：机械键盘 399、无线鼠标 129、降噪耳机 199、算法导论 128、坚果礼盒 168、机械键盘 Pro 599、未上架样品 999。
- 低价（`< 100`）**6** 个：C# 入门书 89.5、SQL 必知必会 69、咖啡豆 98、绿茶 45、编程笔记本 39.9、数据线 25。
- 1 + 7 + 6 = **14** ✓（分档结果行数必须等于原表行数，这是最省事的自检）。

再看短路与多列条件：

```sql
SELECT [ProductName], [Stock], [IsActive],
       CASE WHEN [IsActive] = 0 THEN N'已下架'
            WHEN [Stock]  = 0 THEN N'在售缺货'
            ELSE N'正常' END AS [状态]
FROM [dbo].[Product]
ORDER BY [ProductId];
```

已下架 3 个（降噪耳机、绿茶、未上架样品）、在售缺货 1 个（机械键盘 Pro）、正常 10 个。**注意未上架样品既是 `IsActive=0` 又是 `Stock=1`，第一个条件先接住它** —— 顺序决定归类。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `WHEN >= 100` 写在 `WHEN >= 1000` 前 | 高价永远轮不到，**不报错**；窄条件放前面 |
| 省略 `ELSE` | 不匹配时返回 **NULL**，可能被误读成「没算」；显式写兜底 |
| `CASE` 别名写进同层 `WHERE [价位] = N'高价'` | 报 **207**；用 CTE 包一层或重复整段表达式 |
| 分支类型混用 `N'高价'` 和 `1` | 隐式转换，可能报错或得到数字；统一类型 |
| 条件里用 `= NULL` | 恒 UNKNOWN，走 `ELSE`；用 `IS NULL`（第 07 课） |
| `GROUP BY [价位]`（别名） | 报 **207**；把整段 `CASE` 原样写进 `GROUP BY` |
| `CASE` 放进 `WHERE` 对列做复杂判断 | 能跑但影响索引；能用简单谓词就别套 |
| 条件不互斥但想多重命中 | `CASE` 只返回**一个**值；要多个标签就写多个 `CASE` 列 |

## 7 练习与对照

**①** 用 `CASE` 把 `CategoryId` 翻译成分类名并数个数：

```sql
SELECT CASE WHEN [CategoryId] = 1 THEN N'电子产品'
            WHEN [CategoryId] = 2 THEN N'图书'
            WHEN [CategoryId] = 3 THEN N'食品'
            ELSE N'未分类' END AS [分类],
       COUNT(*) AS [个数]
FROM [dbo].[Product]
GROUP BY CASE WHEN [CategoryId] = 1 THEN N'电子产品'
              WHEN [CategoryId] = 2 THEN N'图书'
              WHEN [CategoryId] = 3 THEN N'食品'
              ELSE N'未分类' END;
```

答案：电子产品 6、图书 4、食品 3、未分类 1（就是 `数据线`）。**这正是第 13 课 `LEFT JOIN` + `ISNULL(c.CategoryName, N'未分类')` 的另一种做法**：编码写死在 SQL 里，分类表改了它不会跟着变。

**②** 不执行，说出下面这句返回什么：

```sql
SELECT CASE WHEN [Price] >= 100 THEN N'中价'
            WHEN [Price] >= 1000 THEN N'高价'
            ELSE N'低价' END AS [价位], COUNT(*) AS [个数]
FROM [dbo].[Product] GROUP BY CASE WHEN [Price] >= 100 THEN N'中价'
            WHEN [Price] >= 1000 THEN N'高价' ELSE N'低价' END;
```

答案：中价 **8**、低价 **6**，**没有高价** —— 1299 被第一个条件接住了。

**③** 判断：`CASE` 能放进 `UPDATE` 的 `SET` 里吗？答案：**能**，`SET [Status] = CASE WHEN … THEN … END`，本质还是「给每行算一个值」。

**卡住了回头看**：`04`（表达式能放的位置、别名 207）、`07`（NULL / `IS NULL`）、`08`（表达式与函数）、`10`（`GROUP BY`）、`13`（`ISNULL` 与 JOIN 方案对比）、`23`（大单/常规/小额实战）。

**下一课**：`10-聚合函数与GROUP-BY.md`
