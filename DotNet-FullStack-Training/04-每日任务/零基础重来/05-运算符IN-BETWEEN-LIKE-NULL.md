# 05 · 运算符：IN / BETWEEN / LIKE / IS NULL / AND OR NOT

## 讲一点

| 写法 | 含义 | 例子 |
|---|---|---|
| `IN (…)` | 等于其中任意一个 | `CategoryId IN (1, 3)` |
| `BETWEEN a AND b` | a 到 b 之间（**两头都含**） | `Price BETWEEN 100 AND 200` |
| `LIKE N'…'` | 文字模式匹配，`%` 任意多个字符，`_` 一个字符 | `ProductName LIKE N'机械%'` |
| `IS NULL` / `IS NOT NULL` | 是否为空 | `CategoryId IS NULL` |
| `AND` / `OR` / `NOT` | 与 / 或 / 非 | 见下 |

**优先级：`NOT` > `AND` > `OR`**。不确定就加括号，别赌。

## 跑一条

```sql
USE [EFCoreDiagnostic];

SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] IN (1, 3);
SELECT [ProductName], [Price] FROM [dbo].[Product] WHERE [Price] BETWEEN 100 AND 200;
SELECT [ProductName] FROM [dbo].[Product] WHERE [ProductName] LIKE N'机械%';
SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] IS NULL;
```

## 先猜

四条各几行？`机械%` 会匹配到几个？

## 对答案

- `IN (1,3)` → **9 行**（分类 1 有 6 个 + 分类 3 有 3 个）
- `BETWEEN 100 AND 200` → **4 行**：无线鼠标(129)、降噪耳机(199)、算法导论(128)、坚果礼盒(168)
- `LIKE N'机械%'` → **2 行**：机械键盘、机械键盘 Pro
- `IS NULL` → **1 行**：数据线

再看 `AND` 和 `OR` 的坑：

```sql
SELECT [ProductName] FROM [dbo].[Product] WHERE [CategoryId] = 1 OR [CategoryId] = 2 AND [Price] > 500;
SELECT [ProductName] FROM [dbo].[Product] WHERE ([CategoryId] = 1 OR [CategoryId] = 2) AND [Price] > 500;
```

- 第一条：先算 `AND` → `CategoryId = 2` 且 `Price > 500` 没有商品，再算 `OR` → 结果是**分类 1 的 6 行**。
- 第二条：括号先算 → 分类 1 或 2 里价格大于 500 的：**3 行** —— 显示器 27寸(1299)、机械键盘 Pro(599)、未上架样品(999)。

## 1 分钟练习

查「分类 2 且价格小于 70」的商品名：

```sql
SELECT [ProductName], [Price] FROM [dbo].[Product]
WHERE [CategoryId] = 2 AND [Price] < 70;
```

答案：**2 行** —— SQL 必知必会(69.00)、编程笔记本(39.90)。

## 下一课

`06-排序TOP-DISTINCT-分页.md`
