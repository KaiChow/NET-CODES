# C04：EF Core

## 核心对象

- Entity：映射业务数据结构；
- DbContext：一次工作单元，管理实体和数据库交互；
- DbSet：实体集合入口；
- Migration：把模型变化转换为数据库结构变更的版本化记录。

## 示例

```csharp
public class WorkItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public DateTime CreatedAt { get; set; }
}

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
}
```

## 查询

```csharp
var items = await _db.WorkItems
    .AsNoTracking()
    .Where(x => x.Status == "Open")
    .OrderByDescending(x => x.CreatedAt)
    .ToListAsync();
```

`AsNoTracking()` 适用于只读查询场景，避免跟踪实体的额外开销；如果后续需要修改并保存实体，通常要使用跟踪查询或显式附加实体。

## 迁移安全

执行 Migration 前：
1. 查看当前分支和未提交改动；
2. 检查生成的 Migration 内容；
3. 确认连接字符串指向本地训练数据库；
4. 备份重要数据；
5. 不得未经明确授权删除数据库或重置数据。

## 练习

实现实体、DbContext、关系映射、异步 CRUD、分页查询，并检查生成 SQL。
