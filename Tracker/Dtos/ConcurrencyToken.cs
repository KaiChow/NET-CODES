namespace Tracker.Dtos;

// ============================================================================
// 并发令牌的「表示与编码」：byte[8] ↔ Base64 ↔ 强 ETag
// ----------------------------------------------------------------------------
// 【为什么单独成文件、放在 Dtos/】
// 版本的编解码规则是契约的一部分：Service 需要把实体的 byte[] 编成响应里的
// version 字符串，Controller 需要把 If-Match 头解回 byte[] 交给 Service。
// 两处若各写一套 Convert.ToBase64String / 去引号逻辑，迟早出现格式漂移
// （例如一边带引号一边不带），而 HTTP 条件请求对格式是严格比较的。
// 放在契约层，Service 与 Controller 都能引用，依赖方向仍然单向无环。
//
// 【这一层刻意不碰 HTTP】
// 没有 HttpContext、没有 Request.Headers、也不返回 IActionResult。
// 读取请求头、决定 428/412 属于接口层职责（Controllers/WorkItemsController.cs）；
// 这里只回答"这个字符串是不是一个合法的版本令牌"。这样的分工让编解码
// 可以被单元测试直接调用，也不需要起一个 Web 宿主。
// ============================================================================
public static class ConcurrencyToken
{
    // SQL Server rowversion 固定 8 字节。长度校验能在进数据库之前就挡下
    // 手滑传错的值，避免用一个必然不匹配的 0x 参数白跑一次 UPDATE。
    public const int Length = 8;

    /// <summary>把实体的 rowversion 编成响应契约里的 version 字符串。</summary>
    public static string? Encode(byte[]? rowVersion) =>
        rowVersion is null ? null : Convert.ToBase64String(rowVersion);

    /// <summary>
    /// 把强 ETag（形如 "AAAAAAAAB9E="，含双引号）解回 8 字节版本。
    /// 返回 false 时 reason 说明原因，由接口层翻译成 428 或 400。
    /// </summary>
    public static bool TryDecode(string? etag, out byte[] version, out string reason)
    {
        version = Array.Empty<byte>();
        reason = string.Empty;

        if (string.IsNullOrWhiteSpace(etag))
        {
            reason = "缺少 If-Match 头";
            return false;
        }

        var value = etag.Trim();

        // RFC 7232：If-Match 必须使用强比较，弱标签 W/"..." 不允许出现。
        // 弱标签表示"语义等价"，而并发控制要求"字节级完全一致"，语义不同。
        if (value.StartsWith("W/", StringComparison.OrdinalIgnoreCase))
        {
            reason = "If-Match 不接受弱 ETag（W/ 前缀），必须使用强 ETag";
            return false;
        }

        // 强 ETag 的语法是 opaque-tag = DQUOTE *etagc DQUOTE，引号是语法的一部分，
        // 不是装饰。去掉两端引号后剩下的才是我们要的 Base64 内容。
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            value = value[1..^1];
        }
        else
        {
            reason = "If-Match 必须是带双引号的强 ETag，例如 If-Match: \"AAAAAAAAB9E=\"";
            return false;
        }

        // 若出现逗号，说明是多个 ETag 的列表。规范允许，但本项目只支持单一版本：
        // 多值会让"客户端基于哪个版本"变得含糊，明确拒绝比悄悄取第一个更安全。
        if (value.Contains(','))
        {
            reason = "If-Match 只支持单一 ETag，不接受逗号分隔的多个值";
            return false;
        }

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            reason = "If-Match 中的版本不是合法的 Base64 字符串";
            return false;
        }

        if (decoded.Length != Length)
        {
            reason = $"版本长度应为 {Length} 字节（SQL Server rowversion），实际 {decoded.Length} 字节";
            return false;
        }

        version = decoded;
        return true;
    }

    /// <summary>把 version 字符串包成响应头的强 ETag（补回双引号）。</summary>
    public static string FormatETag(string? version) =>
        version is null ? string.Empty : $"\"{version}\"";
}
