# 16 · 集合运算与 CTE：上下拼结果、给子查询起名

> 7 块结构见 `00-课程标准与读法.md`。前置：`06`（DISTINCT）、`10`（GROUP BY）、`12`（子查询）。

## 1 是什么

**集合运算** = 把**两条 `SELECT` 的结果**按行做并/交/差，结果仍是关系。

| 关键字 | 定义 |
|---|---|
| `UNION` | 合并两个结果，**去掉重复行** |
| `UNION ALL` | 合并，**不去重**（更快，通常用这个） |
| `INTERSECT` | 两个结果**都有**的行（交集，去重） |
| `EXCEPT` | 在第一个结果里、不在第二个结果里（差集，去重） |

**CTE（公用表表达式，Common Table Expression）** = 用 `WITH 名字 AS (SELECT …)` 给一段查询结果**起个名字**，后面紧跟着的那一条语句可以把它当表用。

**明确不是什么**：
- `UNION` **不是** `JOIN`：UNION 是**上下拼行**（列数不变、行数变多），JOIN 是**左右拼列**（第 13 课）。
- CTE **不是**临时表/视图：不存数据、不持久化、只在**紧随其后的一条语句**里有效。
- `EXCEPT` **不是** `NOT IN`：它按整行做集合差，NULL 被视为相等，没有三值逻辑的坑（第 12 课）。

## 2 语法规范

```sql
SELECT 列清单 FROM … [WHERE …]
{ UNION [ ALL ] | INTERSECT | EXCEPT }
SELECT 列清单 FROM … [WHERE …]
[ ORDER BY 列 ] ;        -- 只能写在整个表达式最后

WITH CTE名 [ (列别名, ...) ] AS (
    SELECT …
)
SELECT … FROM CTE名 [ WHERE … ] ;   -- 必须紧跟，只能是 SELECT/INSERT/UPDATE/DELETE/MERGE
```

- 参与集合运算的两条 `SELECT` **列数必须相同、对应列类型必须兼容**（并兼容，union-compatible）；**结果列名取第一句的**。
- 只有**最后一条** `SELECT` 后面能写 `ORDER BY`；单个分支里想排序得用 `TOP`/`OFFSET` 包一层。
- 多个集合运算符连用时，`INTERSECT` 优先级高于 `UNION` / `EXCEPT`，同级从左到右；加括号最稳。
- 多个 CTE 用逗号隔开：`WITH A AS (…), B AS (SELECT … FROM A) SELECT … FROM B;`。
- CTE 内**不能**单独写 `ORDER BY`（除非配 `TOP` / `OFFSET`）；可以引用前面定义的 CTE。
- `WITH` 前一条语句**必须以分号结尾**（或写成 `;WITH`），否则会被当作上一句的子句。

## 3 为什么这样设计

**① 为什么要求「并兼容」**：结果是关系，每一列必须有单一类型与含义；列数不同或类型不兼容，结果表就没有合法的模式（schema）。

**② 为什么 `UNION` 比 `UNION ALL` 慢**：去重需要额外一次排序或哈希。`UNION ALL` 只是把两段结果接起来，所以明确不需要去重时就用 `ALL`。

**③ 为什么 `INTERSECT` / `EXCEPT` 天然去重**：它们是集合运算，集合不含重复元素；SQL 实现里用「两边都出现」判断，NULL 与 NULL 被视为**相同**（与 `= NULL` 的三值逻辑不同，这是集合运算的专门约定）。

**④ 为什么需要 CTE**：子查询嵌套一深就没法读；CTE 给中间结果命名、可复用、能自引用（递归 CTE），让一条长查询变成「先算 A，再算 B，最后输出」的步骤式结构。

**⑤ 为什么 CTE 只管一条语句**：它是**查询内的具名表达式**，不是数据库对象。要跨语句复用得用视图或临时表（第 22 课）。

## 4 怎么用

**决策表**：

| 需求 | 写什么 |
|---|---|
| 把同类结果合成一份（允许重复） | `UNION ALL` |
| 合成一份并去重 | `UNION` |
| 同时满足两组条件 | `INTERSECT` 或 `AND`（条件简单时用 `AND` 更直接） |
| 在一组里、不在另一组里 | `EXCEPT` 或 `NOT EXISTS`（要保留 NULL 安全用 `NOT EXISTS`，第 12 课） |
| 子查询嵌套太深 / 中间结果要用多次 | CTE |
| 想左右拼出更多列 | `JOIN`（第 13 课），**不是** UNION |
| 按「分组结果」再筛 | CTE 包住 `GROUP BY`，外层 `WHERE`（第 11 课 `HAVING` 的替代） |

**固定步骤**：① 先分别跑两条 `SELECT` 看各自结果 → ② 对齐**列数与顺序**（用 `CAST` 或别名统一）→ ③ 选运算符（`UNION` 还是 `UNION ALL`）→ ④ 猜行数验证。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] = 3
UNION
SELECT [ProductName] FROM [dbo].[Product] WHERE [Price] < 100;

SELECT [ProductName] FROM [dbo].[Product] WHERE [Price] >= 500
INTERSECT
SELECT [ProductName] FROM [dbo].[Product] WHERE [Stock] < 5;

SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] = 2
EXCEPT
SELECT [ProductName] FROM [dbo].[Product] WHERE [Price] < 100;

WITH T AS (
    SELECT [CategoryId], COUNT(*) AS [商品数], SUM([Price]) AS [合计]
    FROM [dbo].[Product]
    GROUP BY [CategoryId]
)
SELECT * FROM T WHERE [商品数] >= 4;
```

**先猜**：分类 3 有 3 个、价格 <100 有 6 个，UNION 后是 9 还是 7？交集几个？差集是哪些？CTE 最后几行？

**对答案**：

- 第一条 **7 行**：分类 3 的坚果礼盒、咖啡豆、绿茶；价格 <100 的 C# 入门书、SQL 必知必会、咖啡豆、绿茶、编程笔记本、数据线；**咖啡豆、绿茶重复**，去重后 7 个（`UNION ALL` 是 9 行）。
- 第二条 **2 行**：机械键盘 Pro、未上架样品（既 ≥500 又库存 <5）。
- 第三条 **1 行**：算法导论（图书里唯一 ≥100 的）。
- 第四条 **2 行**：分类 1（6, 3624.00）、分类 2（4, 326.40）。注意 CTE 里 `GROUP BY` 出来的 NULL 组（1 行）被外层 `WHERE [商品数] >= 4` 筛掉了 —— **这正是 `HAVING` 的另一种写法**（第 11 课）。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| 两条 `SELECT` 列数不同 | 报错；补齐列或用 `NULL`/常量占位 |
| 对应列类型不兼容 | 报错或隐式转换；用 `CAST` 统一 |
| `UNION` 结果列名 | 取**第一句**的列名/别名；后续分支的别名不影响输出 |
| 分支内写 `ORDER BY` | 语法错误；只能放整个表达式末尾（或配 `TOP`） |
| 混用 `UNION` 与 `INTERSECT` 不加括号 | `INTERSECT` 优先，结果可能不是你以为的顺序；加括号 |
| `UNION` 当 `UNION ALL` 用 | 静默丢行（本例 9 → 7），**不报错** |
| CTE 后面隔了别的语句再引用 | 报 **208**（对象名无效）；CTE 只作用于紧随的一条语句 |
| 上一句漏分号直接写 `WITH` | 语法错误；写 `;WITH` 最稳 |
| 集合运算里的 NULL | `UNION`/`EXCEPT`/`INTERSECT` 把 NULL 视为**相等**（与 `= NULL` 不同） |

## 7 练习与对照

**①** 把第一条改成 `UNION ALL`，数几行；再解释 `UNION` 为什么少 2 行。

答案：**9 行**；`UNION` 把重复的「咖啡豆」「绿茶」各只留一份。

**②** 不执行，说出下面这段返回什么：

```sql
WITH T AS (SELECT [CategoryId], COUNT(*) AS [商品数] FROM [dbo].[Product] GROUP BY [CategoryId])
SELECT COUNT(*) AS [组数] FROM T;
```

答案：**1 行，值 4**（含 NULL 组）。CTE 的结果就是一张能继续查的表。

**③** 判断：想「合并两个查询结果、并且保留重复行」，写 `UNION` 还是 `UNION ALL`？答案：**`UNION ALL`**；`UNION` 会去重且更慢。

**卡住了回头看**：`06`（`DISTINCT`、`ORDER BY`）、`10`（`GROUP BY`）、`11`（`HAVING`）、`12`（子查询 / `NOT EXISTS`）、`13`（JOIN 是左右拼列）、`22`（视图与临时表）。

**下一课**：`17-主键约束CHECK-UNIQUE-DEFAULT.md`
