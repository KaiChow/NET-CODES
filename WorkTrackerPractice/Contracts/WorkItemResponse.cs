namespace WorkTrackerPractice.Contracts;

// 响应 DTO 明确 API 返回给客户端的字段。
public sealed record WorkItemResponse(
    int Id,
    string Title,
    string Status);
