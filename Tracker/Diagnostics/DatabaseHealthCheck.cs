using Microsoft.Extensions.Diagnostics.HealthChecks;
using Tracker.Data;

namespace Tracker.Diagnostics;

// ============================================================================
// DatabaseHealthCheck：标准健康检查端点背后的探测器
// ----------------------------------------------------------------------------
// 【与 /api/db/test 的区别】
// /api/db/test 是手写的诊断接口，返回库名与服务器名，适合开发时排障；
// /health 走 ASP.NET Core 标准健康检查框架（AddHealthChecks / MapHealthChecks），
// 返回 Healthy / Degraded / Unhealthy，供容器编排、负载均衡、监控系统消费。
// 两者并存：一个给人看，一个给机器看。
//
// 【liveness 与 readiness】
// 专业部署会区分：liveness（进程是否活着，失败则重启容器）与
// readiness（依赖是否就绪，失败则摘除流量）。数据库属于 readiness：
// 数据库短暂不可用时，重启应用毫无帮助，应该停止接流量。
// 本项目只有一个探测器，注册时可用 tags 或不同路径在阶段 3 继续拆分。
//
// 【为什么要 catch】探测器自身绝不能抛异常，否则健康检查端点会变成
// 另一个 500，监控系统反而收不到明确的"不健康"信号。
// ============================================================================
public sealed class DatabaseHealthCheck(AppDbContext db, ILogger<DatabaseHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // CanConnectAsync 只尝试建立连接，不执行业务 SQL：
            // 检测"能不能连上"，而不是"表结构对不对 / 迁移有没有执行"。
            // 把 CancellationToken 传下去，请求超时或取消时数据库探测也能停止。
            var connected = await db.Database.CanConnectAsync(cancellationToken);
            return connected
                ? HealthCheckResult.Healthy("数据库可连接")
                : HealthCheckResult.Unhealthy("数据库不可连接");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "数据库健康检查异常");
            return HealthCheckResult.Unhealthy("数据库健康检查异常", exception);
        }
    }
}
