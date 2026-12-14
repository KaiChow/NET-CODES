using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tracker.Data;

namespace Tracker.Controllers;

// ========================================================================
// DatabaseController：数据库连通性诊断端点
// ----------------------------------------------------------------------------
// 【它属于什么】运维视角的探活接口（health check 的极简版）。
// 标准做法里会区分 liveness（进程还活着吗）与 readiness（依赖就绪了吗），
// 本项目另有 /health 走标准健康检查框架（见 Diagnostics/DatabaseHealthCheck.cs），
// 这个接口合并成 GET /api/db/test，用来在 Swagger 里一键确认"配置对不对"。
//
// 【为什么可以直接注入 AppDbContext 而不经过 Service 层】
// 它不承载任何业务规则，只是读取基础设施状态，属于诊断端点而非业务端点。
// 强行套一层 Service 只会增加转发代码。分层是手段不是教条：
// 业务端点走 Controller → Service → Data，诊断端点直接取基础设施信息。
//
// 【为什么值得单独存在一个控制器】
// 连接串错误、SQL Server 没启动、防火墙不通、库名写错，表现都是"业务接口 500"，
// 但根因在基础设施而不是业务代码。有一个只测连接的端点，
// 排障时能立刻把问题范围切到"配置/网络"这一侧。
// ========================================================================
[ApiController]
[Route("api/db")]
public class DatabaseController : ControllerBase
{
    private readonly AppDbContext _context;

    // 这里用的是「传统构造函数注入」：声明字段 → 构造函数接参数 → 存进字段。
    // 与另两个控制器的「主构造函数注入」完全等价，都是 DI 容器按
    // AppDbContext 类型（Scoped，每请求一个实例）把实例递进来。
    // 两种写法同处一个项目，正好可以对照：主构造函数只是语法糖，机制一样。
    public DatabaseController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet("test")]
    public async Task<IActionResult> Test()
    {
        // CanConnectAsync 只尝试建立一次数据库连接，成功 true、失败 false，
        // 不会抛异常、也不执行任何业务 SQL。因此它检测的是"能不能连上"，
        // 而不是"表结构对不对 / 迁移有没有执行"——后者要靠真正的查询才能发现。
        // 它的重载可以接收 CancellationToken，本方法为保持原有行为未传入；
        // 诊断端点通常很快，若要与业务端点完全对齐可加参数并传进去。
        var connected = await _context.Database.CanConnectAsync();

        // GetDbConnection() 返回 EF Core 底层使用的 DbConnection（SqlConnection）。
        // 读 Database / DataSource 只是从已解析的连接串里取库名和服务器名，
        // 不会打开连接、也不会把密码等敏感信息带出来。
        // 返回匿名对象 → [ApiController] 的 JSON 格式化器自动序列化，
        // 属性名按 camelCase 输出（connected / database / server）。
        return Ok(new
        {
            Connected = connected,
            Database = _context.Database.GetDbConnection().Database,
            Server = _context.Database.GetDbConnection().DataSource
        });
        // 注意：服务器名与库名属于内部信息，生产环境应限制此端点的访问或移除，
        // 或者只暴露 /health 给监控系统。
    }
}
