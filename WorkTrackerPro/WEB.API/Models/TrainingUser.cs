namespace WEB.API.Models
{
    public class TrainingUser
    {
        public int Id { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public bool IsActive { get; set; }
    }
}
