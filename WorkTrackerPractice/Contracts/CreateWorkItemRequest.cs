namespace WorkTrackerPractice.Contracts;

// 请求 DTO 只声明客户端创建工单时允许提交的字段。
public sealed record CreateWorkItemRequest(string? Title);
