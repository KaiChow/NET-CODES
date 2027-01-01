# 05 · 运算符：把谓词写全

> 7 块结构见 `00-课程标准与读法.md`。前置：`04`（谓词、投影、选择）。

## 1 是什么

**谓词（predicate）** 是求值为 TRUE / FALSE / UNKNOWN 的表达式。第 04 课只用了比较运算符，本课补全其余形式 —— 它们**都是谓词**，都写在 `WHERE` 里，逐行求值。

| 谓词 | 定义 |
|---|---|
| `列 IN (值1, …)` | 等价于 `列 = 值1 OR 列 = 值2 OR …` |
| `列 BETWEEN a AND b` | 等价于 `列 >= a AND 列 <= b`，**两端都含** |
| `列 LIKE N'模式'` | 字符串模式匹配，`%` = 任意多个字符（含 0 个），`_` = 恰好 1 个字符 |
| `列 IS NULL` / `IS NOT NULL` | 判断是否为未知值（唯一能和 NULL 比较的运算符） |
| `AND` / `OR` / `NOT` | 逻辑与 / 或 / 非，把谓词组合成复合谓词 |

**明确不是什么**：`BETWEEN` **不是**「开区间」，也不是「两个日期之间随便写」；它是闭区间的比较组合。`IN` **不是**子查询（第 12 课的 `IN (SELECT …)` 是另一种形式），本课只讲字面量列表。`LIKE` **不是**正则，`%` 和 `_` 之外的字符都按字面匹配。

## 2 语法规范

```sql
WHERE 列 [ NOT ] IN ( 字面量 [, ...] )
WHERE 列 [ NOT ] BETWEEN 下界 AND 上界
WHERE 列 [ NOT ] LIKE N'模式' [ ESCAPE '转义字符' ]
WHERE 列 IS [ NOT ] NULL
WHERE 谓词 { AND | OR } 谓词 [ ... ]
WHERE NOT ( 谓词 )
```

- **优先级**：`NOT` > `AND` > `OR`。不确定就加括号，别赌。
- `IN` 列表里**不要放 NULL**（`1, NULL` 会因 UNKNOWN 导致意外结果）；字面量类型要和列类型一致。
- `BETWEEN` 用在 `datetime2` 上是**陷阱**：`'2026-12-01' AND '2026-12-31'` 会漏掉 12/31 当天 00:00 之后的时间，日期范围一律用 `>= 月初 AND < 下月1日` 半开区间（第 23 课也这么做）。
- `LIKE` 模式里中文要带 `N`；要匹配字面量 `%` / `_` 得用 `ESCAPE`，或改用 `CHARINDEX`。
- 日期字面量写 `'YYYY-MM-DD'`；`bit` 写 `0/1`；中文 `N'...'`。

## 3 为什么这样设计

**① 为什么需要 `IN` / `BETWEEN`**：它们只是 `OR` / `AND` 组合的语法糖，让「等于若干值之一」「落在区间内」这两类高频需求写得更短，也让优化器更容易识别成一次范围扫描。

**② 为什么 `BETWEEN` 是闭区间**：SQL 标准定义 `BETWEEN a AND b` ≡ `>= a AND <= b`。这不是疏忽，但与「时间范围」直觉冲突 —— 时间列精度到毫秒时，上界用「当月最后一天」几乎必然漏数据，所以日期一律用半开区间。

**③ 为什么 `NULL` 必须单独用 `IS NULL`**：三值逻辑里 `NULL = NULL` 是 UNKNOWN，任何比较运算符遇到 NULL 都不会得到 TRUE（第 07 课细讲）。所以 SQL 必须另给一个「是不是未知值」的专用谓词。

**④ 为什么优先级是 `NOT > AND > OR`**：与布尔代数一致。但**依赖优先级的代码最难读**，统一加括号是工程规范。第 5 块那对 SQL 就是同一个表达式加不加括号的区别。

**⑤ 为什么 `LIKE N'前缀%'` 能用上索引，而 `LIKE N'%后缀'` 不能**：前者是「范围」，B 树能定位；后者必须全表扫（第 19 课）。

## 4 怎么用

**决策表**：

| 需求 | 写什么 |
|---|---|
| 等于若干离散值之一 | `IN (…)` |
| 落在连续区间内（数值） | `BETWEEN a AND b` |
| 落在时间区间内 | **不要** `BETWEEN`，用 `>= 起始 AND < 结束` |
| 找以某串开头/包含某串 | `LIKE N'机械%'` / `LIKE N'%键盘%'` |
| 判断空值 | `IS NULL` / `IS NOT NULL`，**永远不要** `= NULL` |
| 多个条件同时成立 / 任一成立 | `AND` / `OR` |
| 排除一组值 | `NOT IN (…)`，但**列表含 NULL 会返回空集**，改用 `NOT EXISTS`（第 12 课） |

**固定步骤**：① 把需求翻成「每行要满足的条件」→ ② 拆成单个谓词 → ③ 用 `AND`/`OR` 组合并加括号 → ④ 先跑 `COUNT(*)` 看行数是否合理。

## 5 跑一条 → 先猜 → 对答案

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] IN (1, 3);
SELECT [ProductName], [Price] FROM [dbo].[Product] WHERE [Price] BETWEEN 100 AND 200;
SELECT [ProductName] FROM [dbo].[Product] WHERE [ProductName] LIKE N'机械%';
SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] IS NULL;
```

**先猜**：四条各几行？`机械%` 会匹配到几个？

**对答案**：

- `IN (1,3)` → **9 行**（分类 1 的 6 个 + 分类 3 的 3 个；NULL 那条不算）。
- `BETWEEN 100 AND 200` → **4 行**：无线鼠标(129)、降噪耳机(199)、算法导论(128)、坚果礼盒(168)。注意 100 和 200 都含，但本数据没有正好等于边界的值。
- `LIKE N'机械%'` → **2 行**：机械键盘、机械键盘 Pro。
- `IS NULL` → **1 行**：数据线。

再看 `AND` / `OR` 的括号坑：

```sql
SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] = 1 OR [CategoryId] = 2 AND [Price] > 500;
SELECT [ProductName] FROM [dbo].[Product] WHERE ([CategoryId] = 1 OR [CategoryId] = 2) AND [Price] > 500;
```

- 第一条：`AND` 先算 → `CategoryId=2 且 Price>500` 无商品；再 `OR` → **分类 1 的 6 行**。
- 第二条：括号先算 → 分类 1 或 2 中价格 >500 的 **3 行**：显示器 27寸(1299)、机械键盘 Pro(599)、未上架样品(999)。

**两句都不报错，结果却完全不同** —— 这类错误只能靠「先猜行数」发现。

## 6 边界与反例

| 情况 | 结果 / 修法 |
|---|---|
| `WHERE [Remark] = NULL` | **0 行且不报错**；用 `IS NULL`（第 07 课） |
| `NOT IN (1, NULL)` | **0 行且不报错**：`列 <> NULL` 恒为 UNKNOWN，整个 AND 链断了；用 `NOT EXISTS` |
| `BETWEEN '2026-12-01' AND '2026-12-31'` 查 12 月订单 | 漏掉 12/31 00:00 之后的全部行；改 `>= '2026-12-01' AND < '2027-01-01'` |
| `LIKE N'%键盘%'` | 能跑但用不上索引；前缀固定才适合索引 |
| `LIKE N'机械_'` 想匹配「机械键盘」 | 0 行：`_` 只匹配 1 个字符，要写 `N'机械%'` |
| 忘加 `N`：`LIKE '机械%'` | 可能不匹配/隐式转换 |
| `IN` 列表类型不一致（如 `CategoryId IN (1, N'图书')`） | 隐式转换，可能报 **245** 或结果不对 |
| `WHERE [Price] BETWEEN 200 AND 100` | 不报错，**永远 0 行**（下界大于上界） |
| `OR` 与 `AND` 混用不加括号 | 不报错，结果错；统一加括号 |

## 7 练习与对照

**①** 查「分类 2 且价格小于 70」的商品名和价格：

```sql
SELECT [ProductName], [Price] FROM [dbo].[Product]
WHERE [CategoryId] = 2 AND [Price] < 70;
```

答案：**2 行** —— SQL 必知必会(69.00)、编程笔记本(39.90)。

**②** 不执行，说出下面这句会返回几行、为什么：

```sql
SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] NOT IN (1, NULL);
```

答案：**0 行**。`NOT IN` 展开成 `CategoryId<>1 AND CategoryId<>NULL`，第二个恒为 UNKNOWN，整行不可能是 TRUE。

**③** 写出 2026 年 12 月订单的正确范围条件：答案 `WHERE [CreatedAt] >= '2026-12-01' AND [CreatedAt] < '2027-01-01'`。

**卡住了回头看**：`04`（谓词、逐行求值、`WHERE` 别名限制）、`02`（`datetime2(3)` 精度）、`附录-环境自检.md`（12 月 40 行基线）。

**下一课**：`06-排序TOP-DISTINCT-分页.md`
