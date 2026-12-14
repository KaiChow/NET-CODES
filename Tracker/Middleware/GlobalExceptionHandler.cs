using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Tracker.Middleware;

// ============================================================================
// GlobalExceptionHandler：全局异常处理（横切关注点）
// ----------------------------------------------------------------------------
// 【为什么需要它】
// [ApiController] 已经把 400 / 404 统一成 RFC 7807 ProblemDetails，
// 但"未捕获异常"此前仍走框架默认的 500 响应：前端拿不到稳定结构，
// 开发环境还可能把堆栈直接吐给客户端。专业项目要有统一的错误契约：
// 所有失败都能被前端用同一套逻辑解析，且能靠 traceId 关联服务端日志。
//
// 【实现机制：IExceptionHandler（.NET 8+）】
// Program.cs 里 AddExceptionHandler<T>() 把本类注册进 DI，
// UseExceptionHandler() 启用的 ExceptionHandlerMiddleware 会依次调用所有
// IExceptionHandler，直到某个返回 true。TryHandleAsync 返回 true 表示
// "我已处理，不要再往下游传"，返回 false 则交给下一个处理器或默认行为。
// 这比在每个控制器里写 try/catch 更集中，也不会把业务代码淹没在错误处理里。
//
// 【为什么放在 Middleware/ 目录】
// 它不属于任何业务层，而是横跨所有请求的"横切关注点"，与 CORS、日志、
// HTTPS 重定向同属管道层。放在独立目录能让依赖关系保持单向：
// 业务代码不需要知道异常处理器的存在。
// ============================================================================
public sealed class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger,
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = httpContext.TraceIdentifier;

        // 完整异常只写进服务端日志（含堆栈），绝不直接返回给客户端。
        // 结构化占位符 {TraceId} / {Path} 让日志系统能按字段检索。
        logger.LogError(exception, "未处理的异常，TraceId={TraceId}, Path={Path}",
            traceId, httpContext.Request.Path);

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "服务器内部错误",
            // 开发环境给出异常消息便于排障；生产环境只给通用提示 + traceId，
            // 避免泄漏 SQL、连接串、类名等内部信息。
            Detail = environment.IsDevelopment()
                ? exception.Message
                : "请求处理失败，请联系管理员并提供 traceId。",
            Instance = httpContext.Request.Path.ToString(),
            Type = "https://tools.ietf.org/html/rfc9110#section-15.5.6"
        };
        problem.Extensions["traceId"] = traceId;
        if (environment.IsDevelopment())
        {
            problem.Extensions["exceptionType"] = exception.GetType().FullName;
        }

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        // 交给 IProblemDetailsService 写出，而不是自己 JsonSerializer.Serialize：
        // 它会选用已注册的 ProblemDetailsWriter，自动设置
        // application/problem+json 内容类型，并与 [ApiController] 的 400/404 格式一致。
        // AddProblemDetails() 在 Program.cs 注册该服务。
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem
        });
    }
}
