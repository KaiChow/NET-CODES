namespace WEB.API.Models
{

    public enum WorkItemStatus { Open, InProgress, Done, Cancelled }
    public enum WorkItemPriority { Low, Normal, High, Urgent }
    public class WorkItem
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public WorkItemStatus Status { get; set; }
        public WorkItemPriority Priority { get; set; }
        public int? AssigneeId { get; set; }
        public DateTime? DueDate { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
