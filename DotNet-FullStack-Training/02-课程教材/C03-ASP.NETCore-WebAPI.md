# C03：ASP.NET Core Web API

## 请求链路

浏览器 / 前端 → HTTP 请求 → Middleware → Routing → Controller → Service → EF Core → SQL Server → HTTP 响应。

## Controller 示例

```csharp
[ApiController]
[Route("api/[controller]")]
public class WorkItemsController : ControllerBase
{
    private readonly IWorkItemService _service;

    public WorkItemsController(IWorkItemService service)
    {
        _service = service;
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<WorkItemDto>> GetById(int id)
    {
        var item = await _service.GetByIdAsync(id);
        if (item is null) return NotFound();
        return Ok(item);
    }
}
```

示例只用于说明结构；实际属性、命名、返回类型和 DI 注册必须以仓库版本及团队约定为准。

## 必须理解

- HTTP 方法：GET、POST、PUT / PATCH、DELETE；
- 常见状态码：200、201、204、400、401、403、404、409、500；
- 路由、模型绑定、DTO、模型验证；
- 依赖注入生命周期：Transient、Scoped、Singleton；
- Middleware 的执行顺序；
- 配置文件、环境变量、Swagger / OpenAPI。

## 练习

建立一个最小 API：GET 列表、GET 详情、POST 新增、PUT 更新、DELETE 删除。先用内存集合，再替换为数据库。
