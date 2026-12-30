# 25 · 实体类与配置：约定、特性、Fluent API

## 讲一点

EF Core 靠三样东西知道「类怎么对应表」：

1. **约定**（不用写）：属性叫 `Id` 或 `<类名>Id` → 主键；`CategoryId` → 外键；`Category` 导航属性 → 关系。
2. **特性**（Data Annotations）：直接标在属性上。
3. **Fluent API**：写在 `OnModelCreating` 里。

优先级：**Fluent API > 特性 > 约定**。一个项目选一种风格，别混着写。

## 特性写法（了解）

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

[Table("Product")]
public class Product
{
    [Key]
    public int ProductId { get; set; }

    [Required, MaxLength(100)]
    public string ProductName { get; set; } = "";

    [Column(TypeName = "decimal(18,2)")]
    public decimal Price { get; set; }

    public int? CategoryId { get; set; }

    [ForeignKey(nameof(CategoryId))]
    public Category? Category { get; set; }
}
```

## Fluent API 写法（推荐）

```csharp
protected override void OnModelCreating(ModelBuilder mb)
{
    mb.Entity<Category>(e =>
    {
        e.ToTable("Category");
        e.HasKey(x => x.CategoryId);
        e.Property(x => x.CategoryName).HasMaxLength(50).IsRequired();
    });

    mb.Entity<Product>(e =>
    {
        e.ToTable("Product");
        e.HasKey(x => x.ProductId);
        e.Property(x => x.ProductName).HasMaxLength(100).IsRequired();
        e.Property(x => x.Price).HasColumnType("decimal(18,2)").IsRequired();
        e.Property(x => x.Remark).HasMaxLength(200);

        e.HasOne(x => x.Category)            // 一个商品有一个分类
         .WithMany(c => c.Products)         // 一个分类有多个商品
         .HasForeignKey(x => x.CategoryId)  // 外键是 CategoryId
         .OnDelete(DeleteBehavior.SetNull); // 删分类时把商品的 CategoryId 置空
    });
}
```

导航属性要补在两个类上：

```csharp
public class Category
{
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public List<Product> Products { get; set; } = new();
}
// Product 里加：
public Category? Category { get; set; }
```

## 先猜

`e.Property(x => x.Price).HasColumnType("decimal(18,2)")` 去掉会怎样？`HasMaxLength(100)` 去掉会怎样？

## 对答案

- 去掉 `HasColumnType`：`decimal` 默认映射为 `decimal(18,2)`，这里恰好一样；如果填 `decimal(10,4)` 就必须写。
- 去掉 `HasMaxLength(100)`：`string` 默认映射成 `nvarchar(max)`，和表里的 `nvarchar(100)` 对不上。**类型/长度要跟真实表一致**，否则迁移会改表结构。

## 1 分钟练习

给 `Remark` 配上限长 200、可空。写出这一行：

```csharp
e.Property(x => x.Remark).HasMaxLength(200);
```

（`string?` 类型本身就表示可空，不用再写 `IsRequired(false)`。）

## 下一课

`26-Migration数据库迁移.md`
