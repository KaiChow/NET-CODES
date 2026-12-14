# C01：C# 基础（面向前端工程师）

## 学习目标

把 JavaScript / TypeScript 的经验迁移到 C#，理解静态类型、类、接口、集合、LINQ 和异步编程。重点不是背语法，而是能读懂并修改业务代码。

## 1. 类型与变量

```csharp
string customerName = "ABC Logistics";
int quantity = 3;
decimal unitPrice = 125.50m;
bool isConfirmed = false;
DateTime createdAt = DateTime.UtcNow;
```

业务金额优先使用 `decimal`，不要用 `double` 表示需要精确计算的货币金额。

## 2. 方法

```csharp
static decimal CalculateTotal(decimal unitPrice, int quantity)
{
    if (quantity < 0) throw new ArgumentOutOfRangeException(nameof(quantity));
    return unitPrice * quantity;
}
```

理解参数、返回值、局部变量、异常和方法职责。

## 3. 类与对象

```csharp
public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
}
```

类描述数据和行为；对象是类的实例。`string?` 表示该属性允许为空（具体还要结合项目 Nullable 配置）。

## 4. 接口与依赖

```csharp
public interface ICustomerService
{
    Task<CustomerDto?> GetByIdAsync(int id);
}
```

接口定义调用方依赖的能力；实现类负责具体逻辑。不要为了“看起来分层”而给每个简单方法机械创建接口，应结合项目约定和可测试性。

## 5. 集合与 LINQ

```csharp
var activeTasks = tasks
    .Where(x => x.IsActive)
    .OrderByDescending(x => x.CreatedAt)
    .ToList();
```

熟悉 `Where`、`Select`、`OrderBy`、`Any`、`FirstOrDefault`、`GroupBy`。理解 LINQ to Objects 与 EF Core LINQ 的差异：后者通常会翻译为 SQL。

## 6. 异步

```csharp
public async Task<Customer?> FindAsync(int id)
{
    return await _db.Customers
        .FirstOrDefaultAsync(x => x.Id == id);
}
```

I/O 操作（数据库、HTTP、文件）通常使用 async API。不要无理由使用 `.Result` / `.Wait()` 阻塞线程。

## 练习

1. 创建 `OrderLine` 类，包含数量、单价和金额计算。
2. 编写方法，拒绝负数数量和负数单价。
3. 用 List 保存多条明细，计算总金额。
4. 用 LINQ 找出金额大于指定阈值的明细。
5. 将计算逻辑写成可测试的方法。

## 独立验收题

不看 AI：定义客户和订单两个类；一个客户可有多个订单；计算客户累计订单金额，并处理空集合。提交代码并解释每个类型的职责。
