# 13 · JOIN 多表查询（细化版）：把编号换成名字

> 按 `00-课程标准与读法.md` 补齐前 4 块；下面 9 步是第 5、6 块的展开。前置：`04`、`07`、`10`。

## 是什么（标准块 1）

**连接（join）** = 把两个关系按**配对规则**组合成新关系的运算：拿左表每一行，去右表找 `ON` 成立的行，各拼成一行。

| 术语 | 定义 |
|---|---|
| 驱动表 / 左表 | `FROM` 后面那张表 |
| 被驱动表 / 右表 | `JOIN` 后面那张表 |
| 配对规则（`ON`） | 决定哪两行能拼在一起，本质是「连接条件」 |
| 连接结果 | 仍是一个关系（闭包性），列是两表列的并集 |

`INNER` = 只留配对成功的行；`LEFT` / `RIGHT` / `FULL` 统称**外连接（outer join）** = 额外保留某一侧没配上对的行，另一侧补 NULL。

**明确不是什么**：JOIN **不是**把两张表合并存储，磁盘上还是两张表；拼出来的只是查询期间的临时结果集，查询结束就没了。它也不是「给左表加一列」——一对多时左表一行会变成多行（第 8 步）。

## 语法规范（标准块 2）

```sql
SELECT 表别名.列 [, ...]
FROM   左表 [AS] 左别名
       { INNER | LEFT [OUTER] | RIGHT [OUTER] | FULL [OUTER] } JOIN 右表 [AS] 右别名
       ON 配对规则 [ AND 配对规则 ... ]
[ WHERE   筛选条件 ]
[ GROUP BY 列 ]
[ ORDER BY 列 ] ;
```

- `FROM` 必选；`JOIN` 与 `ON` **成对出现**（唯一例外是 `CROSS JOIN`，故意不写 `ON`）。
- `OUTER` 可省略，`LEFT JOIN` 即 `LEFT OUTER JOIN`。
- 多个 `JOIN` 时**从左往右依次结合**：`A JOIN B ON ... JOIN C ON ...`，第二个 `ON` 用的是「A+B 已拼好的结果」与 C 配对。
- 两张表有同名列时（如 `CategoryId`），**必须带别名前缀**，否则报 **209** Ambiguous column name。
- `ON` 后可用 `AND` 追加条件；`WHERE` 必须写在所有 `JOIN` 之后。
- `[Order]` 是关键字，拼真实库订单表要写 `[dbo].[Order] AS o`。

## 为什么这样设计（标准块 3）

**① 为什么表里只存编号、不存名字**：关系设计的**规范化** —— 把「分类名」这类重复信息拆到一张表，用外键编号引用。否则改一次分类名要更新 6 行商品，还可能出现「电子产品」「电子类产品」两种写法（更新异常）。**拆表是为了存得干净，JOIN 是为了查得回来**，两者是一对，第 18 课讲外键约束。

**② JOIN 在关系代数里是什么**：**笛卡尔积 + 选择**。先「两两试一遍」得到 42 行，再按 `ON` 挑出编号相等的 13 行 —— 这正是第 4 步用 `CROSS JOIN` + `WHERE` 演示的过程。`INNER JOIN ... ON ...` 只是它的简写，数据库不会真去物化 42 行（优化器会直接找匹配），但**语义**等价于它，所以用这个模型推结果永远不会错。

**③ 为什么 `ON` 和 `WHERE` 位置不同结果不同**：逻辑处理顺序是 `FROM/JOIN/ON` → `WHERE` → `SELECT` → `ORDER BY`。外连接「补 NULL 的保留行」是在 `ON` 阶段生成的，`WHERE` 在它之后执行，所以 `WHERE c.CategoryId = 1` 能把那些 NULL 行筛掉，让 `LEFT JOIN` 退化成 `INNER`。这不是 bug，是执行顺序的必然结果（第 6 步有对照实验）。

**④ 为什么结果能接着 `GROUP BY`**：闭包性 —— JOIN 输出的仍是关系，前面 12 课所有运算照用（第 7 步）。

## 怎么用（标准块 4）

**决策表**：

| 你的需求 | 用哪个 |
|---|---|
| 两边都配上才有意义（订单 + 客户、商品 + 分类明细） | `INNER JOIN` |
| 主表一行都不能少，附属信息可以缺（商品列表要显示「未分类」） | `LEFT JOIN` |
| 以右表为准列全量（按分类出报表，空分类也要显示 0） | `RIGHT JOIN`，或把右表放 `FROM` 用 `LEFT JOIN`（更常见） |
| 两侧都不能少 | `FULL JOIN`（少用，多用于数据比对） |
| 只要编号不要名字 | **不用 JOIN**，单表查询即可 |
| 只想判断「另一张表里有没有对应行」 | 第 12 课 `EXISTS`，比 JOIN 更合适且不会放大行数 |

**判断标准一句话**：**「没配上的那些行，我还想不想看见？」** 想 → 外连接；不想 → `INNER`。

**固定五步**：① 定驱动表（`FROM`）→ ② 定配对列（一般是外键对主键）→ ③ 定 JOIN 类型 → ④ **先 `SELECT COUNT(*)` 看行数对不对**（这是发现 `ON` 写错列的唯一可靠办法）→ ⑤ 再挑具体列、加 `WHERE` / `GROUP BY`。

**什么时候不该 JOIN 太多表**：每多一个一对多 JOIN，行数可能相乘，统计容易翻倍（第 8 步）；此时先聚合再 JOIN，或用 `COUNT(DISTINCT ...)`。

---

## 这一课只建一个模型

`JOIN` 就是三步：**拿左表每一行 → 去右表找 ON 条件成立的行 → 把两边拼成新的一行**。

拼完的结果是一张「临时拼出来的表」，前面 12 课学的 `WHERE`、`ORDER BY`、`GROUP BY`、`CASE WHEN` 全都能照用，一点不特殊。

本课分 9 步，每步一条能跑的 SQL，**先猜再跑**。数据用第 02、03 课建的 `Category`（3 行）和 `Product`（14 行）。

---

## 1 先看两张表分开长什么样

```sql
USE [EFCoreDiagnostic];

SELECT * FROM [dbo].[Category];
SELECT [ProductId], [ProductName], [CategoryId], [Price] FROM [dbo].[Product]
ORDER BY [ProductId];
```

`Category`（3 行）：

| CategoryId | CategoryName |
|---|---|
| 1 | 电子产品 |
| 2 | 图书 |
| 3 | 食品 |

`Product` 前 5 行（共 14 行）：

| ProductId | ProductName | CategoryId | Price |
|---|---|---|---|
| 1 | 机械键盘 | 1 | 399.00 |
| 2 | 无线鼠标 | 1 | 129.00 |
| 3 | 显示器 27寸 | 1 | 1299.00 |
| 4 | 降噪耳机 | 1 | 199.00 |
| 5 | C# 入门书 | 2 | 89.50 |
| … | … | … | … |
| 13 | 数据线 | **NULL** | 25.00 |
| 14 | 未上架样品 | 1 | 999.00 |

**关键**：`Product` 里只有 `1 / 2 / 3 / NULL` 这些编号，**没有「电子产品」这四个字**。名字只存在 `Category` 里。想让结果里同时出现商品名和分类名，就得把两张表拼起来 —— 这就是 JOIN 唯一的用途。

---

## 2 不用 JOIN 的笨办法

```sql
-- 第 1 步：从 Product 拿到编号
SELECT [CategoryId] FROM [dbo].[Product] WHERE [ProductId] = 1;   -- 1
-- 第 2 步：拿这个编号去 Category 查名字
SELECT [CategoryName] FROM [dbo].[Category] WHERE [CategoryId] = 1;  -- 电子产品
```

14 个商品要这么来回 14 次。`JOIN` 就是让数据库在一次查询里把这件事全做完。心里记住这个「两步查」，后面就不会觉得 JOIN 神秘。

---

## 3 第一句 JOIN，逐字拆开

```sql
SELECT p.[ProductName], c.[CategoryName], p.[Price]
FROM [dbo].[Product] AS p
INNER JOIN [dbo].[Category] AS c ON c.[CategoryId] = p.[CategoryId]
ORDER BY p.[Price] DESC;
```

逐行读：

| 片段 | 干什么 |
|---|---|
| `FROM [dbo].[Product] AS p` | 左表是 `Product`，给它起短名 `p` |
| `INNER JOIN [dbo].[Category] AS c` | 右表是 `Category`，短名 `c`；`INNER` = 两边对得上才留 |
| `ON c.[CategoryId] = p.[CategoryId]` | **配对规则**：右表的编号 = 左表的编号，才拼成一行 |
| `p.[ProductName], c.[CategoryName]` | 从拼好的行里挑列；谁的列就写谁的短名 |
| `ORDER BY p.[Price] DESC` | 对拼好的结果排序，和单表查询完全一样 |

**先猜**：返回 14 行还是 13 行？第一行是哪三列？

**对答案**：**13 行**（少了「数据线」，因为它的 `CategoryId` 是 NULL，没有分类能跟它配对，`INNER` 把它丢掉了）。全部 13 行按价格从高到低：

| ProductName | CategoryName | Price |
|---|---|---|
| 显示器 27寸 | 电子产品 | 1299.00 |
| 未上架样品 | 电子产品 | 999.00 |
| 机械键盘 Pro | 电子产品 | 599.00 |
| 机械键盘 | 电子产品 | 399.00 |
| 降噪耳机 | 电子产品 | 199.00 |
| 坚果礼盒 | 食品 | 168.00 |
| 无线鼠标 | 电子产品 | 129.00 |
| 算法导论 | 图书 | 128.00 |
| 咖啡豆 | 食品 | 98.00 |
| C# 入门书 | 图书 | 89.50 |
| SQL 必知必会 | 图书 | 69.00 |
| 绿茶 | 食品 | 45.00 |
| 编程笔记本 | 图书 | 39.90 |

注意「电子产品」出现了 6 次 —— 一个分类对 6 个商品，就拼出 6 行。这是 JOIN 最容易算错的地方，第 8 步再讲。

---

## 4 数据库内部是怎么拼出来的

数据库其实先「把左表每一行和右表每一行都试一遍」，再按 `ON` 挑出成立的组合。用 `CROSS JOIN` 可以把这个中间过程跑出来看：

```sql
-- 先两两试一遍：14 × 3 = 42 行
SELECT p.[ProductName], p.[CategoryId] AS [左编号],
       c.[CategoryId] AS [右编号], c.[CategoryName]
FROM [dbo].[Product] AS p
CROSS JOIN [dbo].[Category] AS c
ORDER BY p.[ProductId], c.[CategoryId];
```

前 3 行长这样（这是 `ProductId=1` 机械键盘试了 3 个分类）：

| ProductName | 左编号 | 右编号 | CategoryName |
|---|---|---|---|
| 机械键盘 | 1 | 1 | 电子产品 |
| 机械键盘 | 1 | 2 | 图书 |
| 机械键盘 | 1 | 3 | 食品 |

**先猜**：这语句共几行？其中「左编号 = 右编号」的有几行？

**对答案**：**42 行**，其中编号相等的 **13 行**。把「相等」写进 `WHERE`，就等价于第 3 步的 `INNER JOIN`：

```sql
SELECT p.[ProductName], p.[CategoryId] AS [左编号],
       c.[CategoryId] AS [右编号], c.[CategoryName]
FROM [dbo].[Product] AS p
CROSS JOIN [dbo].[Category] AS c
WHERE p.[CategoryId] = c.[CategoryId];   -- 13 行
```

所以 **`ON` 不是「筛选条件」，是「配对规则」**：它决定哪两行能拼在一起。`INNER JOIN ... ON ...` 只是「先试一遍再挑相等的」的简写。

---

## 5 四种 JOIN 用同一份数据对比

| 写法 | 规则 | 本例行数 |
|---|---|---|
| `INNER JOIN` | 两边都配上才留 | 13 |
| `LEFT JOIN` | **左表全留**，右表配不上就填 NULL | 14（多了「数据线」） |
| `RIGHT JOIN` | **右表全留**，左表配不上就填 NULL | 13（3 个分类都有商品，所以恰好也是 13） |
| `FULL JOIN` | 两边都全留 | 14 |

一次跑出四个数：

```sql
SELECT 'INNER' AS [类型], COUNT(*) AS [行数] FROM [dbo].[Product] p INNER JOIN [dbo].[Category] c ON c.[CategoryId]=p.[CategoryId]
UNION ALL SELECT 'LEFT',   COUNT(*) FROM [dbo].[Product] p LEFT  JOIN [dbo].[Category] c ON c.[CategoryId]=p.[CategoryId]
UNION ALL SELECT 'RIGHT',  COUNT(*) FROM [dbo].[Product] p RIGHT JOIN [dbo].[Category] c ON c.[CategoryId]=p.[CategoryId]
UNION ALL SELECT 'FULL',   COUNT(*) FROM [dbo].[Product] p FULL  JOIN [dbo].[Category] c ON c.[CategoryId]=p.[CategoryId];
```

`RIGHT` / `FULL` 看着和 `INNER` / `LEFT` 一样，是因为**每个分类下都有商品**。临时造一个空分类就能看出差别（事务里做，回滚后基线不变）：

```sql
BEGIN TRAN;
INSERT INTO [dbo].[Category] ([CategoryName]) VALUES (N'办公用品');   -- 没有任何商品引用它
SELECT 'RIGHT' AS [类型], COUNT(*) AS [行数] FROM [dbo].[Product] p RIGHT JOIN [dbo].[Category] c ON c.[CategoryId]=p.[CategoryId]
UNION ALL SELECT 'FULL', COUNT(*) FROM [dbo].[Product] p FULL JOIN [dbo].[Category] c ON c.[CategoryId]=p.[CategoryId];
ROLLBACK;
```

**对答案**：`RIGHT` **14**、`FULL` **15**（多出来的那行：分类名「办公用品」，商品列全是 NULL）。`INNER` 仍是 13、`LEFT` 仍是 14 —— 空分类跟它们无关。

想让 LEFT 的 NULL 好看一点，用第 08 课学过的 `ISNULL`：

```sql
SELECT p.[ProductName], ISNULL(c.[CategoryName], N'未分类') AS [分类名]
FROM [dbo].[Product] AS p
LEFT JOIN [dbo].[Category] AS c ON c.[CategoryId] = p.[CategoryId]
ORDER BY p.[ProductId];
```

14 行，最后一行 `数据线 / 未分类`。

**记法**：`LEFT` 保左、`RIGHT` 保右、`FULL` 都保。实际业务里 95% 是 `INNER` 和 `LEFT`，判断标准就一句：**「没配上的那些行，我还想不想看见？」** 想看见就 `LEFT`。

---

## 6 ON 和 WHERE 不是一回事（最容易错）

同一句 `LEFT JOIN`，条件放不同位置，结果完全不同：

```sql
-- A：条件放 WHERE
SELECT p.[ProductName], c.[CategoryName]
FROM [dbo].[Product] p
LEFT JOIN [dbo].[Category] c ON c.[CategoryId] = p.[CategoryId]
WHERE c.[CategoryId] = 1;

-- B：条件放 ON 里（用 AND 追加）
SELECT p.[ProductName], c.[CategoryName]
FROM [dbo].[Product] p
LEFT JOIN [dbo].[Category] c ON c.[CategoryId] = p.[CategoryId] AND c.[CategoryId] = 1
ORDER BY p.[ProductId];
```

**先猜**：A 几行？B 几行？

**对答案**：

- **A = 6 行**：`WHERE` 在**拼完之后**执行，`c.CategoryId = 1` 把 8 行（含「数据线」）全筛掉了，`LEFT JOIN` 白写了，等于 `INNER JOIN`。
- **B = 14 行**：`ON` 只改变「怎么配对」，左表 14 行照样全保留；其中 6 行配上「电子产品」，其余 8 行 `c.[CategoryName]` 是 NULL。

**结论**：`ON` 管配对，`WHERE` 管配对后留哪些行。想在 `LEFT JOIN` 里筛**右表**，条件写 `ON ... AND c.…`；想筛**左表**，写 `WHERE p.…`。

---

## 7 JOIN 之后，前面的课照样用

拼出来的结果就是一张表，所以 `WHERE` / `ORDER BY` / `GROUP BY` 直接接在后面：

```sql
-- WHERE + ORDER BY：电子产品里价格 >= 100 的
SELECT p.[ProductName], c.[CategoryName], p.[Price]
FROM [dbo].[Product] p INNER JOIN [dbo].[Category] c ON c.[CategoryId]=p.[CategoryId]
WHERE c.[CategoryName] = N'电子产品' AND p.[Price] >= 100
ORDER BY p.[Price] DESC;
```

6 行，第一行 `显示器 27寸 / 电子产品 / 1299.00`（电子产品的 6 个商品价格都 >= 100）。

```sql
-- GROUP BY：从 Category 出发，按分类名数商品
SELECT c.[CategoryName], COUNT(p.[ProductId]) AS [商品数]
FROM [dbo].[Category] c
LEFT JOIN [dbo].[Product] p ON p.[CategoryId] = c.[CategoryId]
GROUP BY c.[CategoryName]
ORDER BY c.[CategoryName];
```

**电子产品 6、图书 4、食品 3**（合计 13，不含「数据线」）。这里左表换成 `Category` 是刻意的：如果哪天有个空分类，它会显示 `0`；而 `COUNT(p.[ProductId])` 数的是商品编号，NULL 不算，所以用 `COUNT(*)` 会错数成 1。

第 23 课「张三一月订单核对」里 `INNER JOIN [dbo].[Customer] AS C ON C.[CustomerId] = O.[CustomerId]`，跟这里是同一句形状，只是把「商品↔分类」换成「订单↔客户」。

---

## 8 一对多会放大行数（统计最容易翻车）

```sql
SELECT c.[CategoryName], p.[ProductName]
FROM [dbo].[Category] c INNER JOIN [dbo].[Product] p ON p.[CategoryId] = c.[CategoryId]
WHERE c.[CategoryId] = 1;
```

6 行，**「电子产品」这 4 个字重复了 6 次**。JOIN 是「左表一行 × 它配上的右表行数」，不是「一行查一次名字补上去」。

推论：如果再 JOIN 一张「每个商品有多条评价」的表，行数会变成 `商品数 × 评价数`，此时 `COUNT(*)` 数的是拼出来的行数，不是商品数。要数商品得写 `COUNT(DISTINCT p.[ProductId])`。**发现统计数字比预期大，第一反应就该是「是不是 JOIN 放大了」。**

---

## 9 常见报错与坑

| 现象 | 原因 / 修法 |
|---|---|
| `Ambiguous column name 'CategoryId'`（209） | 两张表都有这列，必须写 `p.[CategoryId]` 或 `c.[CategoryId]` |
| `ON c.[CategoryId] = p.[ProductId]` 写错列 | **不报错**，但结果只有 3 行且分类名全错（`ProductId` 1/2/3 恰好碰上 `CategoryId` 1/2/3）。写完 JOIN 一定先看行数对不对 |
| `INNER JOIN` 忘写 `ON` | 语法错误；故意要两两组合才用 `CROSS JOIN` |
| 拼真实库的订单表 | `[Order]` 是关键字，写 `[dbo].[Order] AS o`，方括号不能省 |

---

## 1 分钟练习

**①** 查「图书」分类里价格最低的商品名、分类名、价格。

```sql
SELECT TOP 1 p.[ProductName], c.[CategoryName], p.[Price]
FROM [dbo].[Product] p INNER JOIN [dbo].[Category] c ON c.[CategoryId]=p.[CategoryId]
WHERE c.[CategoryName] = N'图书'
ORDER BY p.[Price] ASC;
```

答案：`编程笔记本 / 图书 / 39.90`。

**②** 先猜再跑：把第 3 步那条 SQL 的 `INNER` 换成 `LEFT`，共几行？第一行和最后一行各是什么？

答案：**14 行**；第一行 `显示器 27寸 / 电子产品 / 1299.00`，最后一行 `数据线 / NULL / 25.00`。

**③** 先猜：`SELECT COUNT(*) FROM [dbo].[Product] p INNER JOIN [dbo].[Category] c ON c.[CategoryId]=p.[CategoryId] WHERE p.[IsActive] = 0;` 是几？

答案：**3**（降噪耳机、绿茶、未上架样品；三个都能配上分类）。

---

## 卡住了回头看

- 第 04 课 `WHERE`、第 06 课 `ORDER BY`、第 10 课 `GROUP BY`：JOIN 之后照用
- 第 07 课 NULL：`LEFT JOIN` 配不上填的就是 NULL
- 第 08 课 `ISNULL`：把 NULL 显示成「未分类」
- 第 18 课外键：解释「为什么 `Product` 里只存编号」，以及编号填错时报的 547

## 下一课

`14-UPDATE与ROWCOUNT.md`
