namespace WEB.API.Models
{
    public class WorkItemLog
    {
        public int Id { get; set; }
        public int WorkItemId { get; set; }
        public string Action { get; set; } = string.Empty;
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }
        public string Operator { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
