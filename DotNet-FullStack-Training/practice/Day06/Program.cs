Console.WriteLine("Hello, World!");

var tasks = new List<TaskItem> {
     new TaskItem { Id = 1, Title = "Task 1", Description = "Description for Task 1" },
     new TaskItem { Id = 2, Title = "Task 2", Description = "Description for Task 2" },
     new TaskItem { Id = 3, Title = "Task 3", Description = "Description for Task 3" },
};

var longTasks = tasks
    .Where(t => t.Description != null && t.Description.Length > 10)
    .OrderByDescending(x => x.Id)
    .Select(x => new { x.Id, x.Title })
    .ToList();

Console.WriteLine(string.Join(", ", longTasks.Select(t => $"Task {t.Id}: {t.Title}")));
public class TaskItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }
}

