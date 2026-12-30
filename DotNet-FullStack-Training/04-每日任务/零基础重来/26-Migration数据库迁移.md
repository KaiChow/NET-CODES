# 26 · Migration：用 C# 模型改表结构

## 讲一点

**Migration（迁移）**：你改实体类或配置 → EF Core 对比「上次的模型快照」和「现在的模型」，生成一份 C# 改动文件（`Up` 建/改结构，`Down` 撤销）→ 执行 `database update` 时把改动变成 SQL 跑到数据库上。

规矩：**表结构变了，就加一个新的 Migration**。别直接去 SSMS 手改表结构，否则模型和数据库对不上。

## 准备（新开一个小项目，用新库 `EFCoreLesson`）

```bash
dotnet tool install --global dotnet-ef
dotnet new console -n EfLesson
cd EfLesson
dotnet add package Microsoft.EntityFrameworkCore.SqlServer
dotnet add package Microsoft.EntityFrameworkCore.Design
```

`LessonDbContext.cs`：

```csharp
using Microsoft.EntityFrameworkCore;

public class LessonDbContext : DbContext
{
    public DbSet<Book> Books => Set<Book>();
    protected override void OnConfiguring(DbContextOptionsBuilder o) =>
        o.UseSqlServer("Server=localhost;Database=EFCoreLesson;Trusted_Connection=True;TrustServerCertificate=True;");
}

public class Book
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public decimal Price { get; set; }
}
```

`Program.cs` 里先写一句 `Console.WriteLine("ready");` 即可（`dotnet ef` 会自己找 `DbContext`）。

## 三条命令

```bash
dotnet ef migrations add InitialCreate
dotnet ef database update
```

- `migrations add` 在 `Migrations/` 下生成 `<时间>_InitialCreate.cs`（看 `Up` 和 `Down`）和 `LessonDbContextModelSnapshot.cs`（快照）
- `database update` 把迁移真正执行：数据库 `EFCoreLesson` 不存在会先建库，再建 `Books` 表，并写一行记录到 `__EFMigrationsHistory`

验证（SSMS）：

```sql
USE [EFCoreLesson];
SELECT name FROM sys.tables;
SELECT * FROM __EFMigrationsHistory;
```

## 先猜

执行完会出现哪几张表？`Books` 表有哪几列？

## 对答案

三张表：`dbo.Books`、`dbo.__EFMigrationsHistory`（还有可能没别的）。`Books` 三列：`Id`（主键，自增）、`Title`（nvarchar(max)）、`Price`（decimal(18,2)）。

## 常用命令

| 命令 | 作用 |
|---|---|
| `dotnet ef migrations add 名字` | 生成新迁移 |
| `dotnet ef database update` | 把未执行的迁移跑到数据库 |
| `dotnet ef database update 0` | 回滚所有迁移 |
| `dotnet ef migrations remove` | 删掉最近一次**还没执行**的迁移 |
| `dotnet ef migrations script -o init.sql` | 导出 SQL 脚本给 DBA 审 |

## 反过来：已有数据库生成模型（Database First）

```bash
dotnet ef dbcontext scaffold "Server=localhost;Database=EFCoreDiagnostic;Trusted_Connection=True;TrustServerCertificate=True" Microsoft.EntityFrameworkCore.SqlServer -o Models
```

会按现有表自动生成实体类和 `DbContext`（第 24 课手写的那些代码它都能代劳）。

## 1 分钟练习

给 `Book` 加一个属性 `public string? Author { get; set; }`，然后执行：

```bash
dotnet ef migrations add AddAuthor
dotnet ef database update
```

在 SSMS 里确认 `Books` 多了一列 `Author`。

## 下一课

`27-CRUD与SaveChanges.md`
