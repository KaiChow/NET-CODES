namespace WorkTrackerPractice.Models;

// Entity 表示需要持久化到数据库的数据形状。
public sealed class WorkItemEntity
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Status { get; set; } = "Open";
}
